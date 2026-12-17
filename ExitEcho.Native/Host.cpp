#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define UNICODE
#define _UNICODE
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <string>
#include <vector>
#include <winrt/Windows.Data.Json.h>
#include "Monitor.h"
#include "ExitEchoVersion.h"

struct Language {const wchar_t *code,*open,*pause,*resume,*settings,*exit;};
static constexpr Language languages[]={
#include "languages.h"
};
static std::wstring directory;
static HWND window;
static HANDLE activate;
static NOTIFYICONDATAW icon{sizeof(icon)};
static UINT taskbar;
static bool paused,quitting,fallback;
static Monitor monitor;
static constexpr UINT callback=WM_APP+1;

struct Options {
    int delay=8;
    bool games=false;
    const Language* language=nullptr;
    void read(){
        std::wstring code=L"system";
        delay=8;games=false;
        wchar_t local[MAX_PATH];
        if(SUCCEEDED(SHGetFolderPathW(nullptr,CSIDL_LOCAL_APPDATA,nullptr,0,local))){
            auto path=std::wstring(local)+L"\\ExitEcho\\settings.json";
            HANDLE h=CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,0,nullptr);
            if(h!=INVALID_HANDLE_VALUE){
                DWORD n=GetFileSize(h,nullptr),readBytes=0;
                std::string data(n<=4*1024*1024?n:0,'\0');
                bool ok=ReadFile(h,data.data(),DWORD(data.size()),&readBytes,nullptr)!=FALSE;
                CloseHandle(h);
                if(ok && readBytes==n) try {
                    if(data.starts_with("\xef\xbb\xbf"))data.erase(0,3);
                    auto json=winrt::Windows::Data::Json::JsonObject::Parse(winrt::to_hstring(data));
                    code=json.GetNamedString(L"Language",L"system").c_str();
                    delay=std::clamp(int(json.GetNamedNumber(L"NotificationDelaySeconds",8)),3,60);
                    games=json.GetNamedBoolean(L"GameMode",false);
                }catch(const winrt::hresult_error&){}
            }
        }
        if(code==L"system"){
            wchar_t name[LOCALE_NAME_MAX_LENGTH]={};
            LCIDToLocaleName(MAKELCID(GetUserDefaultUILanguage(),SORT_DEFAULT),name,LOCALE_NAME_MAX_LENGTH,0);
            code=name;
        }
        for(auto& row:languages)if(!_wcsicmp(row.code,code.c_str())){language=&row;return;}
        auto prefix=code.substr(0,code.find(L'-'));
        if(prefix==L"no")prefix=L"nb";
        if(prefix==L"zh")prefix=(code.find(L"Hant")!=code.npos || code.ends_with(L"HK") || code.ends_with(L"MO"))?L"zh-TW":L"zh-CN";
        for(auto& row:languages){
            if(!_wcsicmp(row.code,L"en"))language=&row;
            if(!_wcsnicmp(row.code,prefix.c_str(),prefix.size())){language=&row;return;}
        }
    }
} options;

static void closeHandle(HANDLE& h){ if(h && h!=INVALID_HANDLE_VALUE)CloseHandle(h);h=nullptr; }

// Only the two anonymous pipe ends intended for the worker are inheritable.
// No event data, process paths or UI state are persisted by the host.
struct Worker {
    HANDLE process{},input{},output{};
    DWORD pid{},serial{};
    bool retiring=false;
    std::string state,lines;
    bool write(const Packet& p){
        DWORD n=DWORD(p.size()),done=0;
        if(!WriteFile(input,&n,4,&done,nullptr)||done!=4 ||
           !WriteFile(input,p.data(),n,&done,nullptr)||done!=n)return false;
        ++serial;
        return true;
    }
    void clear(){
        closeHandle(input);closeHandle(output);closeHandle(process);
        lines.clear();pid=serial=0;retiring=false;
    }
    bool start(){
        SECURITY_ATTRIBUTES sa{sizeof(sa),nullptr,TRUE};
        HANDLE reader=nullptr,writer=nullptr;
        auto exe=directory+L"ExitEcho.UI.exe";
        auto command=L"\""+exe+L"\" --native "+std::to_wstring(GetCurrentProcessId());
        STARTUPINFOW si{sizeof(si)};
        PROCESS_INFORMATION pi{};
        if(CreatePipe(&reader,&input,&sa,65536) && SetHandleInformation(input,HANDLE_FLAG_INHERIT,0) &&
           CreatePipe(&output,&writer,&sa,4096) && SetHandleInformation(output,HANDLE_FLAG_INHERIT,0)){
            si.dwFlags=STARTF_USESTDHANDLES;
            si.hStdInput=reader;si.hStdOutput=writer;si.hStdError=writer;
            if(CreateProcessW(exe.c_str(),command.data(),nullptr,nullptr,TRUE,CREATE_NO_WINDOW,nullptr,directory.c_str(),&si,&pi)){
                process=pi.hProcess;pid=pi.dwProcessId;CloseHandle(pi.hThread);
            }
        }
        closeHandle(reader);closeHandle(writer);
        if(!process){clear();return false;}
        Packet init('I');init.put(BYTE(paused));init.text(std::wstring(state.begin(),state.end()));
        return write(init);
    }
    bool send(const Packet& p,bool wake){
        if(process && WaitForSingleObject(process,0)==WAIT_OBJECT_0)clear();
        if(retiring && !wake)return true;
        if(retiring){
            if(WaitForSingleObject(process,4000)!=WAIT_OBJECT_0)return false;
            clear();
        }
        if(!process && !wake)return true;
        if(!process && !start())return false;
        if(p[0]=='O' || p[0]=='S')AllowSetForegroundWindow(pid);
        return write(p);
    }
} worker;

static void failure(){
    if(fallback || quitting)return;
    fallback=true;
    PostQuitMessage(0);
}
static void send(const Packet& p,bool wake=true){
    if(!quitting && !fallback && !worker.send(p,wake))failure();
}
static void pauseWatch(bool value){
    if(paused==value)return;
    paused=value;monitor.reset();
    send(Packet(paused?'P':'R'),false);
}
static bool maintenanceFile(const wchar_t* name){
    return GetFileAttributesW((directory+L"Maintenance\\"+name).c_str())!=INVALID_FILE_ATTRIBUTES;
}
// Setup owns registration. Never create an entry or change another installation.
static void syncInstalledVersion(){
    if(!maintenanceFile(L"ExitEcho.Update.exe"))return;
    const std::wstring arch=sizeof(void*)==8 ? L"x64" : L"x86";
    const auto path=L"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ExitEcho-"+arch+L"_is1";
    HKEY key{};
    if(RegOpenKeyExW(HKEY_CURRENT_USER,path.c_str(),0,KEY_QUERY_VALUE|KEY_SET_VALUE,&key)!=ERROR_SUCCESS)return;
    auto read=[&](const wchar_t* name){
        DWORD bytes=0;
        if(RegGetValueW(key,nullptr,name,RRF_RT_REG_SZ,nullptr,nullptr,&bytes)!=ERROR_SUCCESS || bytes>65536)return std::wstring{};
        std::wstring value(bytes/sizeof(wchar_t)+1,0);
        if(RegGetValueW(key,nullptr,name,RRF_RT_REG_SZ,nullptr,value.data(),&bytes)!=ERROR_SUCCESS)return std::wstring{};
        value.resize(wcslen(value.c_str()));
        return value;
    };
    auto update=[&](const wchar_t* name,const std::wstring& value){
        if(read(name)!=value)RegSetValueExW(key,name,0,REG_SZ,reinterpret_cast<const BYTE*>(value.c_str()),
            static_cast<DWORD>((value.size()+1)*sizeof(wchar_t)));
    };
    if(CompareStringOrdinal(read(L"InstallLocation").c_str(),-1,directory.c_str(),-1,TRUE)==CSTR_EQUAL){
        update(L"DisplayName",std::wstring(L"ExitEcho ")+appVersion+L" ("+arch+L")");
        update(L"DisplayVersion",appVersion);
    }
    RegCloseKey(key);
}

static bool maintenance(std::wstring action,bool wait=false,HANDLE* child=nullptr){
    auto exe=directory+L"Maintenance\\ExitEcho.Update.exe";
    auto cmd=L"\""+exe+L"\" "+action;
    STARTUPINFOW si{sizeof(si)};
    PROCESS_INFORMATION pi{};
    if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,FALSE,0,nullptr,directory.c_str(),&si,&pi))return false;
    CloseHandle(pi.hThread);
    if(child){*child=pi.hProcess;return true;}
    DWORD rc=0;
    bool ok=!wait || (WaitForSingleObject(pi.hProcess,30000)==WAIT_OBJECT_0 && GetExitCodeProcess(pi.hProcess,&rc) && rc==0);
    CloseHandle(pi.hProcess);
    return ok;
}
// Older installed helpers report the exception type in error.txt on exit code 1.
static HANDLE checking=nullptr;
static ULONGLONG retryAt=0;
static unsigned retries=0;
static bool timedOut(){
    HANDLE f=CreateFileW((directory+L"Maintenance\\error.txt").c_str(),GENERIC_READ,FILE_SHARE_READ,
                         nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(f==INVALID_HANDLE_VALUE)return false;
    char data[64]{};
    DWORD n=0;
    bool ok=ReadFile(f,data,sizeof(data),&n,nullptr)!=FALSE;
    CloseHandle(f);
    std::string error(data,n);
    return ok && (error=="TaskCanceledException" || error=="OperationCanceledException" || error=="TimeoutException");
}
static void checkUpdates(bool retry=false){
    if(checking || retryAt)return;
    if(!retry)retries=0;
    if(maintenanceFile(L"enabled") && !maintenanceFile(L"ready.txt"))
        maintenance(L"check",false,&checking);
}
static void pollUpdate(){
    if(checking && WaitForSingleObject(checking,0)==WAIT_OBJECT_0){
        DWORD rc=0;
        GetExitCodeProcess(checking,&rc);
        CloseHandle(checking);checking=nullptr;
        if(rc==1 && retries<2 && maintenanceFile(L"enabled") && timedOut()){
            retryAt=GetTickCount64()+(retries==0?15000:60000);
            ++retries;
        }
    }
    if(retryAt && GetTickCount64()>=retryAt){
        retryAt=0;
        checkUpdates(true);
    }
}
static void pump(){
    if(!worker.process)return;
    if(WaitForSingleObject(worker.process,0)==WAIT_OBJECT_0){worker.clear();SetTimer(window,3,500,nullptr);return;}
    DWORD available=0;
    while(PeekNamedPipe(worker.output,nullptr,0,nullptr,&available,nullptr) && available){
        char b[512];DWORD read=0;
        if(!ReadFile(worker.output,b,std::min<DWORD>(sizeof b,available),&read,nullptr)||!read)break;
        worker.lines.append(b,read);
        size_t e;
        while((e=worker.lines.find('\n'))!=std::string::npos){
            auto line=worker.lines.substr(0,e);worker.lines.erase(0,e+1);
            if(worker.retiring || line.empty())continue;
            if(line=="P" || line=="R")pauseWatch(line=="P");
            if(line=="U")options.read();
            if(line=="A")checkUpdates();
            if(line.starts_with("I ")){
                auto i=line.find(' ',2);
                if(i==std::string::npos)continue;
                if(strtoul(line.c_str()+2,nullptr,10)==worker.serial){
                    worker.state=line.substr(i+1);
                    if(worker.write(Packet('D')))worker.retiring=true;
                }else send(Packet('W'),false);
            }
        }
    }
}

static void menu(){
    POINT at;GetCursorPos(&at);
    auto m=CreatePopupMenu();if(!m)return;
    const auto& l=*options.language;
    AppendMenuW(m,MF_STRING,1,l.open);
    AppendMenuW(m,MF_STRING,2,paused?l.resume:l.pause);
    AppendMenuW(m,MF_STRING,3,l.settings);
    AppendMenuW(m,MF_STRING,4,l.exit);
    SetForegroundWindow(window);
    auto cmd=TrackPopupMenu(m,TPM_RETURNCMD|TPM_RIGHTBUTTON,at.x,at.y,0,window,nullptr);
    DestroyMenu(m);PostMessageW(window,WM_NULL,0,0);
    if(cmd==1)send(Packet('O'));
    if(cmd==2)pauseWatch(!paused);
    if(cmd==3)send(Packet('S'));
    if(cmd==4){quitting=true;PostQuitMessage(0);}
}
static WNDPROC original;
static LRESULT CALLBACK handle(HWND h,UINT msg,WPARAM wp,LPARAM lp){
    static ULONGLONG lastClick=0, lastDouble=0;
    static bool inMenu=false;
    if(msg==taskbar && taskbar){Shell_NotifyIconW(NIM_ADD,&icon);return 0;}
    if(msg==callback && wp==1){
        // Both gestures open the same dashboard. Dispatch the first release
        // immediately, then consume the trailing double-click and release.
        auto now=GetTickCount64();
        if(lp==WM_LBUTTONUP && (!lastDouble || now-lastDouble>=GetDoubleClickTime())){
            lastClick=now;send(Packet('O'));
        }
        if(lp==WM_LBUTTONDBLCLK){
            lastDouble=now;
            if(!lastClick || now-lastClick>GetDoubleClickTime())send(Packet('O'));
            lastClick=0;
        }
        if(lp==WM_RBUTTONUP && !inMenu){inMenu=true;menu();inMenu=false;}
        return 0;
    }
    // Give back startup or menu pages once, never on a recurring timer.
    if(msg==WM_TIMER && wp==3){
        KillTimer(h,3);
        if(!worker.process && !monitor.pending)SetProcessWorkingSetSize(GetCurrentProcess(),SIZE_T(-1),SIZE_T(-1));
        return 0;
    }
    if(msg==WM_TIMER && wp==4){
        checkUpdates();
        SetTimer(h,4,86400000,nullptr);
        return 0;
    }
    if(msg==WM_TIMER && wp==1){
        if(checking || retryAt)pollUpdate();
        pump();
        if(!paused && !monitor.scan(options.delay,options.games,send))failure();
        SetTimer(h,1,monitor.pending?200:350,nullptr);
        return 0;
    }
    if(msg==WM_CLOSE){quitting=true;PostQuitMessage(0);return 0;}
    return CallWindowProcW(original,h,msg,wp,lp);
}

int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR,int){
    wchar_t file[32768];
    DWORD size=GetModuleFileNameW(nullptr,file,32768);
    if(!size || size>=32768)return 1;
    directory.assign(file,size);directory.resize(directory.find_last_of(L'\\')+1);
    if(maintenanceFile(L"transaction") && !maintenance(L"recover",true)){
        MessageBoxW(nullptr,L"ExitEcho needs repair. Run Setup again.",L"ExitEcho",MB_ICONERROR);
        return 4;
    }
    if(GetFileAttributesW((directory+L"ExitEcho.UI.exe").c_str())==INVALID_FILE_ATTRIBUTES){
        MessageBoxW(nullptr,L"Extract the complete folder including ExitEcho.UI.exe.",L"ExitEcho",MB_ICONERROR);
        return 3;
    }
    activate=CreateEventW(nullptr,FALSE,FALSE,L"Local\\ExitEcho.Gui.Activate");
    HANDLE guard=CreateMutexW(nullptr,TRUE,L"Local\\ExitEcho.Gui");
    if(!guard || !activate)return 2;
    if(GetLastError()==ERROR_ALREADY_EXISTS){
        SetEvent(activate);return 0;
    }
    syncInstalledVersion();
    SetProcessDPIAware();
    winrt::init_apartment(winrt::apartment_type::single_threaded);
    options.read();
    taskbar=RegisterWindowMessageW(L"TaskbarCreated");
    window=CreateWindowExW(WS_EX_TOOLWINDOW,L"STATIC",L"ExitEcho.Tray",WS_POPUP,0,0,0,0,nullptr,nullptr,nullptr,nullptr);
    if(window)original=reinterpret_cast<WNDPROC>(SetWindowLongPtrW(window,GWLP_WNDPROC,reinterpret_cast<LONG_PTR>(handle)));
    icon.hWnd=window;icon.uID=1;icon.uFlags=NIF_ICON|NIF_MESSAGE|NIF_TIP;icon.uCallbackMessage=callback;
    wcscpy_s(icon.szTip,L"ExitEcho");
    ExtractIconExW(file,0,nullptr,&icon.hIcon,1);
    if(!original || !icon.hIcon || !Shell_NotifyIconW(NIM_ADD,&icon) ||
       !monitor.scan(options.delay,options.games,send) || !SetTimer(window,1,350,nullptr))fallback=true;
    if(!fallback)SetTimer(window,3,1800,nullptr);
    if(!fallback && maintenanceFile(L"ExitEcho.Update.exe"))SetTimer(window,4,60000,nullptr);
    while(!fallback && !quitting){
        auto result=MsgWaitForMultipleObjectsEx(1,&activate,INFINITE,QS_ALLINPUT,MWMO_INPUTAVAILABLE);
        if(result==WAIT_OBJECT_0)send(Packet('O'));
        if(result==WAIT_FAILED){fallback=true;break;}
        MSG m;
        while(PeekMessageW(&m,nullptr,0,0,PM_REMOVE)){
            if(m.message==WM_QUIT){quitting=true;break;}
            TranslateMessage(&m);DispatchMessageW(&m);
        }
    }
    Shell_NotifyIconW(NIM_DELETE,&icon);
    if(icon.hIcon)DestroyIcon(icon.hIcon);
    if(window)DestroyWindow(window);
    if(worker.process){
        if(!worker.retiring)worker.write(Packet('Q'));
        closeHandle(worker.input);
        WaitForSingleObject(worker.process,5000);
        worker.clear();
    }
    if(checking)CloseHandle(checking);
    if(quitting && !fallback && maintenanceFile(L"enabled") && maintenanceFile(L"ready.txt"))
        maintenance(L"apply "+std::to_wstring(GetCurrentProcessId()));
    ReleaseMutex(guard);closeHandle(guard);closeHandle(activate);
    if(fallback){
        auto exe=directory+L"ExitEcho.UI.exe";
        if(INT_PTR(ShellExecuteW(nullptr,L"open",exe.c_str(),L"--standalone",directory.c_str(),SW_HIDE))<=32){
            MessageBoxW(nullptr,L"ExitEcho.UI.exe is missing or could not start.",L"ExitEcho",MB_ICONERROR);return 3;
        }
    }
    return 0;
}
