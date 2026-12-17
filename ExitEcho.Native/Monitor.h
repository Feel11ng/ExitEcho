#pragma once
#include <winternl.h>
#include <map>
#include <memory>
#include <algorithm>
#include <cstring>

using u64 = unsigned long long;
struct Packet : std::vector<BYTE> {
    explicit Packet(char tag) { push_back(tag); }
    template<class T> void put(T value) {
        auto p = reinterpret_cast<const BYTE*>(&value);
        insert(end(),p,p+sizeof(value));
    }
    void text(const std::wstring& s) {
        put(DWORD(s.size()));
        auto p = reinterpret_cast<const BYTE*>(s.data());
        insert(end(),p,p+2*s.size());
    }
};
static const wchar_t* const systemNames[] = {
#include "SystemNames.h"
};
static const wchar_t* const infrastructure[] = {
#include "TestInfrastructureNames.h"
};
static const wchar_t* const launchers[] = {
#include "Launchers.h"
};
template<size_t N> bool listed(const std::wstring& name,const wchar_t* const (&list)[N]) {
    for(auto item:list) if(!_wcsicmp(name.c_str(),item)) return true;
    return false;
}
struct Node {
    DWORD pid{},parentPid{};
    u64 born{},epoch{},sequence{};
    std::wstring name,path;
    std::shared_ptr<Node> parent;
    HWND visible{},previous{};
    bool internal{},owner{},ignored{};
    void id(Packet& p) const {p.put(pid);p.put(born);}
};
using Ref=std::shared_ptr<Node>;
struct Session {
    Ref root;
    ULONGLONG gone{};
    bool done{},reported{};
    std::map<std::pair<DWORD,u64>,u64> baseline;
    std::vector<Ref> members;
    explicit Session(Ref n):root(std::move(n)){}
};

// Older Windows builds use a full snapshot for creation times and ancestry.
// The documented header leaves these fields reserved. Check the ABI against
// this process before trusting a snapshot, and fall back on incompatibility.
// SDKs predating the lightweight process list do not declare its layout.
struct BasicEntry {
    ULONG NextEntryOffset;
    HANDLE UniqueProcessId, InheritedFromUniqueProcessId;
    ULONG64 SequenceNumber;
    UNICODE_STRING ImageName;
};
struct Snapshot {
    using Query=NTSTATUS(NTAPI*)(SYSTEM_INFORMATION_CLASS,PVOID,ULONG,PULONG);
    Query query=reinterpret_cast<Query>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"),"NtQuerySystemInformation"));
    std::vector<BYTE> data;
    std::map<DWORD,Ref> live;
    u64 epoch{},selfBorn{};
    Snapshot(){
        FILETIME c,e,k,u;
        if(GetProcessTimes(GetCurrentProcess(),&c,&e,&k,&u)) memcpy(&selfBorn,&c,8);
    }
    bool lightweight=true;
    // The basic process list omits thread and accounting data. Its sequence
    // number changes on PID reuse, so only new processes need a time query.
    bool basic(){
        ULONG len=0;
        for(;;){
            auto status=query(static_cast<SYSTEM_INFORMATION_CLASS>(252),data.data(),ULONG(data.size()),&len);
            if(status>=0) break;
            if(ULONG(status)!=0xc0000004UL || len>128*1024*1024 || len<data.size())return false;
            data.resize(size_t(len)+16384);
        }
        if(len>data.size())return false;
        ++epoch;
        size_t pos=0;
        bool checked=false;
        for(;;){
            if(pos+sizeof(BasicEntry)>len)return false;
            auto& e=*reinterpret_cast<BasicEntry*>(data.data()+pos);
            DWORD pid=HandleToULong(e.UniqueProcessId);
            if(pid){
                auto& n=live[pid];
                if(!n || n->sequence!=e.SequenceNumber){
                    n=std::make_shared<Node>();
                    n->pid=pid;n->sequence=e.SequenceNumber;n->parentPid=HandleToULong(e.InheritedFromUniqueProcessId);
                    if(e.ImageName.Buffer && e.ImageName.Length){
                        auto ptr=reinterpret_cast<BYTE*>(e.ImageName.Buffer);
                        if(ptr<data.data() || ptr+e.ImageName.Length>data.data()+len)return false;
                        n->name.assign(e.ImageName.Buffer,e.ImageName.Length/2);
                        if(n->name.size()>=4 && !_wcsicmp(n->name.c_str()+n->name.size()-4,L".exe"))
                            n->name.resize(n->name.size()-4);
                    }
                    n->internal=pid==GetCurrentProcessId() || listed(n->name,infrastructure);
                    n->ignored=listed(n->name,systemNames);
                    HANDLE h=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid);
                    if(h){
                        FILETIME c,x,k,u;
                        if(GetProcessTimes(h,&c,&x,&k,&u))memcpy(&n->born,&c,8);
                        CloseHandle(h);
                    }
                    if(!n->born)n->ignored=true;
                }
                n->epoch=epoch;n->visible=nullptr;
                if(pid==GetCurrentProcessId())checked=n->born==selfBorn;
            }
            if(!e.NextEntryOffset) break;
            if(e.NextEntryOffset<sizeof(e))return false;
            pos+=e.NextEntryOffset;
        }
        return checked;
    }
    bool read(){
        if(!query || !selfBorn) return false;
        if(lightweight && !basic())lightweight=false;
        if(!lightweight && !full())return false;
        connect();
        return true;
    }
    bool full(){
        ULONG len=0;
        for(;;){
            auto status=query(SystemProcessInformation,data.data(),ULONG(data.size()),&len);
            if(status>=0) break;
            if(ULONG(status)!=0xc0000004UL || len>128*1024*1024 || len<data.size()) return false;
            data.resize(size_t(len)+65536);
        }
        if(len>data.size()) return false;
        ++epoch;
        size_t pos=0;
        bool checked=false;
        for(;;){
            if(pos+sizeof(SYSTEM_PROCESS_INFORMATION)>len) return false;
            auto& e=*reinterpret_cast<SYSTEM_PROCESS_INFORMATION*>(data.data()+pos);
            DWORD pid=HandleToULong(e.UniqueProcessId);
            u64 born=0;
            memcpy(&born,e.Reserved1+24,8);
            if(pid==GetCurrentProcessId()){
                if(born!=selfBorn) return false;
                checked=true;
            }
            if(pid && born){
                auto& n=live[pid];
                if(!n || n->born!=born){
                    n=std::make_shared<Node>();
                    n->pid=pid; n->born=born; n->parentPid=HandleToULong(e.Reserved2);
                    if(e.ImageName.Buffer && e.ImageName.Length){
                        auto ptr=reinterpret_cast<BYTE*>(e.ImageName.Buffer);
                        if(ptr<data.data() || ptr+e.ImageName.Length>data.data()+len) return false;
                        n->name.assign(e.ImageName.Buffer,e.ImageName.Length/2);
                        if(n->name.size()>=4 && !_wcsicmp(n->name.c_str()+n->name.size()-4,L".exe"))
                            n->name.resize(n->name.size()-4);
                    }
                    n->internal=pid==GetCurrentProcessId() || listed(n->name,infrastructure);
                    n->ignored=listed(n->name,systemNames);
                }
                n->epoch=epoch; n->visible=nullptr;
            }
            if(!e.NextEntryOffset) break;
            if(e.NextEntryOffset<sizeof(e)) return false;
            pos+=e.NextEntryOffset;
        }
        return checked;
    }
    void connect(){
        for(auto& [pid,n]:live){
            if(n->epoch!=epoch || !n->born || n->parent || !n->parentPid) continue;
            auto i=live.find(n->parentPid);
            if(i!=live.end() && i->second->born && i->second->born<=n->born && i->second!=n){
                auto a=i->second;
                while(a && a!=n) a=a->parent;
                if(!a) n->parent=i->second;
            }
        }
        std::erase_if(live,[&](auto& it){return it.second->epoch!=epoch;});
    }
    static BOOL CALLBACK window(HWND h,LPARAM ctx){
        if(!IsWindowVisible(h)) return TRUE;
        DWORD pid=0; GetWindowThreadProcessId(h,&pid);
        auto& self=*reinterpret_cast<Snapshot*>(ctx);
        auto it=self.live.find(pid);
        if(it!=self.live.end() && !it->second->visible) it->second->visible=h;
        return TRUE;
    }
    bool readWindows(){return EnumWindows(window,reinterpret_cast<LPARAM>(this))!=FALSE;}
};

static bool image(Node& n){
    HANDLE h=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,n.pid);
    if(!h) return false;
    FILETIME c,e,k,u;
    bool ok=GetProcessTimes(h,&c,&e,&k,&u) && memcmp(&c,&n.born,8)==0;
    if(ok){
        wchar_t shortPath[512]; DWORD count=512;
        if(QueryFullProcessImageNameW(h,0,shortPath,&count)) n.path.assign(shortPath,count);
        else if(GetLastError()==ERROR_INSUFFICIENT_BUFFER){
            std::vector<wchar_t> big(32768);count=32768;
            if(QueryFullProcessImageNameW(h,0,big.data(),&count)) n.path.assign(big.data(),count);
        }
    }
    CloseHandle(h);
    return ok;
}

static bool ioBytes(Node& n,u64& total){
    HANDLE h=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,n.pid);
    if(!h)return false;
    FILETIME c,e,k,u;
    IO_COUNTERS io{};
    bool ok=GetProcessTimes(h,&c,&e,&k,&u) && !memcmp(&c,&n.born,8) && GetProcessIoCounters(h,&io);
    CloseHandle(h);
    if(ok)total=io.ReadTransferCount+io.WriteTransferCount;
    return ok;
}

struct Monitor {
    Snapshot processes;
    std::map<Node*,Session> sessions;
    std::vector<u64> visible,lastVisible;
    bool pending=false;
    void reset(){sessions.clear();processes.live.clear();lastVisible.clear();pending=false;}
    // A visible child is always the root of its own application. Parent links
    // survive an exit but never point at a later process with the same PID.
    static Node* group(Node* p){
        while(p && !p->owner && !p->internal) p=p->parent.get();
        return p && !p->internal ? p : nullptr;
    }
    template<class Send> bool scan(int delay,bool games,Send send){
        if(!processes.read() || !processes.readWindows()) return false;
        pending=false;visible.clear();
        for(auto& [pid,n]:processes.live){
            if(!n->visible || n->internal || n->ignored) continue;
            if(!n->owner){
                for(auto p=n->parent.get();p;p=p->parent.get())
                    if(p->internal){ n->internal=true; break; }
                if(n->internal || !image(*n)) continue;
                n->owner=true;
                sessions.try_emplace(n.get(),n);
            }
            n->previous=n->visible;
            visible.push_back(n->born);visible.push_back(pid);
        }
        if(visible!=lastVisible){lastVisible=visible;send(Packet('V'),false);}
        for(auto& [r,s]:sessions) s.members.clear();
        for(auto& [pid,n]:processes.live){
            auto r=group(n.get());
            if(!r || !n->born) continue;
            auto i=sessions.find(r);
            if(i!=sessions.end()) i->second.members.push_back(n);
        }
        auto now=GetTickCount64();
        for(auto& [root,s]:sessions){
            if(root->epoch==processes.epoch && root->visible){
                if(s.reported){Packet p('C');root->id(p);send(p,false);s.reported=false;}
                s.gone=0;s.done=false;s.baseline.clear();
                continue;
            }
            if(s.done) continue;
            if(!s.gone){
                s.gone=now;
                for(auto& n:s.members){
                    u64 bytes;
                    if(ioBytes(*n,bytes))s.baseline[{n->pid,n->born}]=bytes;
                }
            }
            pending=true;
            if(now-s.gone<ULONGLONG(delay)*1000) continue;
            bool busy=false;
            for(auto& n:s.members){
                auto i=s.baseline.find({n->pid,n->born});
                u64 bytes;
                if(i!=s.baseline.end() && ioBytes(*n,bytes) && bytes>i->second && bytes-i->second>=1048576) busy=true;
            }
            if(busy && now-s.gone<ULONGLONG(delay+5)*1000) continue;
            Node* launcher=nullptr;
            if(games){
                auto p=root->parent.get();
                for(int depth=0;p && depth<12;++depth,p=p->parent.get())
                    if(p->epoch==processes.epoch && listed(p->name,launchers)){launcher=p;break;}
            }
            if(!s.members.empty() || launcher){
                Packet p('F');root->id(p);p.text(root->name);p.text(root->path);
                p.put(u64(reinterpret_cast<uintptr_t>(root->previous)));p.put(BYTE(busy));
                p.put(DWORD(s.members.size()));
                for(auto& member:s.members){
                    member->id(p);
                    p.text(member->parent ? member->parent->name : L"");
                }
                p.put(BYTE(launcher!=nullptr));
                if(launcher){
                    launcher->id(p);
                    for(auto& [pid,n]:processes.live)
                        if(n->parent.get()==launcher){p.put(BYTE(1));n->id(p);p.text(n->name);}
                    p.put(BYTE(0));
                }
                send(p,true);
                s.reported=true;
            }
            s.done=true; s.baseline.clear();
        }
        std::erase_if(sessions,[&](auto& it){
            auto& s=it.second;
            if(!s.done || !s.members.empty() || s.root->epoch==processes.epoch || now-s.gone<=30000) return false;
            // Forget the reopen token without waking an idle UI or cancelling live notifications.
            if(s.reported){ Packet p('E');s.root->id(p);send(p,false); }
            return true;
        });
        return true;
    }
};

