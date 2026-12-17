#define UNICODE
// Inno owns validation, files, rollback, shortcuts and the uninstall record.
// This child window only renders the three standard-path states.
#define NOMINMAX
#include <windows.h>
#include <gdiplus.h>
#include <dwmapi.h>
#include <algorithm>
#include <cmath>
#include <string>
using namespace Gdiplus;
#pragma comment(linker,"/EXPORT:Mount=_Mount@28")
#pragma comment(linker,"/EXPORT:Unmount=_Unmount@0")
#pragma comment(linker,"/EXPORT:Screen=_Screen@4")
#pragma comment(linker,"/EXPORT:Progress=_Progress@8")
static HWND panel,form,nextButton,options;
static ULONG_PTR token;
static Bitmap *mark,*studio,*buffer,*glow;
static int page=-1,hover=0,pressed=0,focus=1;
static bool first=true,motion=true,keyboard=false;
static ULONGLONG born,changed,last;
static float value,target,hot;
static std::wstring version;
struct Labels { PCWSTR lang,description,install,custom,working,done,launch; };
static const Labels languages[]={
 {L"english",L"See which apps keep running after you close them.",L"Install ExitEcho",L"Customize installation",L"Installing ExitEcho",L"Installation complete",L"Launch ExitEcho"},
 {L"russian",L"Узнайте, какие программы работают после закрытия.",L"Установить ExitEcho",L"Настроить установку",L"Устанавливаем ExitEcho",L"Установка завершена",L"Запустить ExitEcho"},
 {L"german",L"Erkennen Sie Apps, die nach dem Schließen weiterlaufen.",L"ExitEcho installieren",L"Installation anpassen",L"ExitEcho wird installiert",L"Installation abgeschlossen",L"ExitEcho starten"},
 {L"french",L"Repérez les applications encore actives après leur fermeture.",L"Installer ExitEcho",L"Personnaliser l’installation",L"Installation d’ExitEcho",L"Installation terminée",L"Lancer ExitEcho"},
 {L"spanish",L"Descubre qué aplicaciones siguen activas después de cerrarlas.",L"Instalar ExitEcho",L"Personalizar instalación",L"Instalando ExitEcho",L"Instalación completada",L"Iniciar ExitEcho"},
 {L"ukrainian",L"Дізнайтеся, які програми працюють після закриття.",L"Установити ExitEcho",L"Налаштувати встановлення",L"Установлення ExitEcho",L"Установлення завершено",L"Запустити ExitEcho"}
};
static const Labels* l=languages;
static float unit(float x){return std::clamp(x,0.f,1.f);}
static float ease(float x){x=1-unit(x);return 1-x*x*x;}
static Color ink(255,241,245,255),accent(255,150,185,255);
static void label(Graphics& g,PCWSTR text,float x,float y,float width,float size,Color c,bool bold=false,StringAlignment align=StringAlignmentCenter){
 FontFamily family(bold?L"Segoe UI Semibold":L"Segoe UI");
 Font font(&family,size,FontStyleRegular,UnitPixel);
 StringFormat format;
 format.SetAlignment(align);format.SetLineAlignment(StringAlignmentCenter);
 format.SetFormatFlags(StringFormatFlagsNoWrap);
 SolidBrush brush(c);
 g.DrawString(text,-1,&font,RectF(x,y-26,width,52),&format,&brush);
}
static void box(Graphics& g,float x,float y,float w,float h,float r,Color color){
 GraphicsPath path;
 float d=r*2;
 path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
 path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
 path.CloseFigure();
 SolidBrush brush(color);g.FillPath(&brush,&path);
}
static void paint(HWND h,HDC dc){
 RECT rect;GetClientRect(h,&rect);
 int w=rect.right,b=rect.bottom;
 if(w<1||b<1)return;
 if(!buffer||int(buffer->GetWidth())!=w||int(buffer->GetHeight())!=b){
  delete glow;glow=nullptr;delete buffer;buffer=new Bitmap(w,b,PixelFormat32bppPARGB);
 }
 auto now=GetTickCount64();
 if(first){first=false;born=changed=now;last=now-40;}
 if(motion&&now-last<12&&glow){Graphics out(dc);out.DrawImage(buffer,0,0,w,b);return;}
 float dt=std::min(.15f,float(now-last)/1000);last=now;
 float time=motion?float(now-born)/1000:0;
 float entry=motion?ease(time/.78f):1;
 float age=float(now-changed);
 float show=motion?ease(age/420):1;
 float appear=motion&&page==2?ease((age-450)/330):show;
 value+=(target-value)*(motion?1-expf(-dt*11):1);
 hot+=((hover==1?1.f:0.f)-hot)*(motion?1-expf(-dt*17):1);
 {
 Graphics g(buffer);
 g.ScaleTransform(w/600.f,b/432.f);
 g.SetSmoothingMode(SmoothingModeAntiAlias);
 g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
 g.SetInterpolationMode(InterpolationModeHighQualityBicubic);
 g.Clear(Color(16,23,34));
 // Oscillating contour lines around a quiet center.
 for(int i=0;i<26;i++){
  float u=i/25.f;
  PointF points[81];
  for(int j=0;j<=80;j++){
   float x=j*7.5f,d=(x-300)/300;
   float amp=(.35f+.65f*fabsf(d))*(page==1?1.24f:1);
   float wave=44*sinf(d*5.7f+u*3.1f+time*.76f)+18*cosf(d*8-u*3-time*.52f);
   points[j]={x,144+entry*(amp*wave+(u-.5f)*72)};
  }
  Pen pen(Color(BYTE(28+68*u),BYTE(103+64*u),BYTE(142+56*u),BYTE(207+48*u)),.85f);
  g.DrawLines(&pen,points,81);
 }
 if(!glow){
 glow=new Bitmap(362,288,PixelFormat32bppPARGB);
 Graphics layer(glow);layer.TranslateTransform(-119,-1);
 GraphicsPath path;path.AddEllipse(119,1,362,288);
 PathGradientBrush aura(&path);aura.SetCenterColor(Color(124,63,113,196));
 Color transparent(0,16,23,34);int count=1;aura.SetSurroundColors(&transparent,&count);
 layer.FillPath(&aura,&path);
 }
 g.DrawImage(glow,119,1,362,288);
 g.DrawImage(studio,RectF(23-10*(1-entry),14,130,36));
 label(g,version.c_str(),360,31,214,13,Color(169,185,210),false,StringAlignmentFar);
 auto saved=g.Save();
 g.TranslateTransform(300,141+22*(1-entry)+3*sinf(time*1.65f));
 g.RotateTransform(-22*(1-entry)+2*sinf(time*1.27f));
 float z=(.55f+.45f*entry)*(1+.08f*(1-show));
 g.ScaleTransform(z,z);
 g.DrawImage(mark,RectF(-66,-60,132,132));
 g.Restore(saved);
 float rise=10*(1-show);
 label(g,L"ExitEcho",0,238+rise,600,39,ink,true);
 label(g,page==0?l->description:page==1?l->working:l->done,8,279+rise,584,16,page==2?accent:Color(169,185,210));
 if(page==1||(page==2&&motion&&now-changed<450)){
  if(page==2)value=1;
  int pct=page==2?100:std::min(99,int(value*100));
  box(g,100,346,400,7,3.5f,Color(43,59,80));
  if(value>.018f)box(g,100,346,400*value,7,3.5f,accent);
  label(g,(std::to_wstring(pct)+L"%").c_str(),0,380,600,16,accent,true);
 }else{
  float dy=(pressed==1?2.f:-hot*2)+12*(1-appear);
  if(keyboard&&focus==1)box(g,142,310+dy,316,62,18,ink);
  box(g,145,313+dy,310,56,15,Color(16,23,34));
  box(g,148,316+dy,304,50,12,Color(BYTE(150+23*hot),BYTE(185+20*hot),255));
  label(g,page==2?l->launch:l->install,155,340+dy,255,17,Color(10,27,59),true);
  Pen arrow(Color(10,27,59),2.f);float x=416+hot*4,y=341+dy;
  g.DrawLine(&arrow,x-9,y,x+8,y);g.DrawLine(&arrow,x+1,y-7,x+8,y);g.DrawLine(&arrow,x+1,y+7,x+8,y);
  if(page==0)label(g,l->custom,0,393+rise,600,14,
    (hover==2||(keyboard&&focus==2))?accent:Color(169,185,210));
 }
 }
 Graphics output(dc);output.DrawImage(buffer,0,0,w,b);
}
static int hit(HWND h,LPARAM lp){
 RECT r;GetClientRect(h,&r);
 int x=short(LOWORD(lp))*600/std::max(1L,r.right),y=short(HIWORD(lp))*432/std::max(1L,r.bottom);
 if(page==1||(page==2&&motion&&GetTickCount64()-changed<450))return 0;
 if(x>=148&&x<=452&&y>=314&&y<=369)return 1;
 return page==0&&x>=183&&x<=417&&y>=375&&y<=411?2:0;
}
static void action(int n){
 if(page==1||(page==2&&motion&&GetTickCount64()-changed<450))return;
 if(n==1)PostMessageW(nextButton,BM_CLICK,0,0);
 if(n==2&&page==0)PostMessageW(options,BM_CLICK,0,0);
}
static LRESULT CALLBACK proc(HWND h,UINT m,WPARAM wp,LPARAM lp){
 switch(m){
 case WM_ERASEBKGND:return 1;
 case WM_PAINT:{
  // Give the extraction loop time to run even when rendering exceeds a frame.
  PAINTSTRUCT ps;auto dc=BeginPaint(h,&ps);paint(h,dc);EndPaint(h,&ps);
  if(motion){
   auto spent=GetTickCount64()-last;
   UINT interval=GetTickCount64()-changed>18000&&page!=1?80:33;
   SetTimer(h,1,spent+15<interval?interval-UINT(spent):16,nullptr);
  }
  return 0;
 }
 case WM_PRINTCLIENT:if(buffer){Graphics out((HDC)wp);out.DrawImage(buffer,0,0,int(buffer->GetWidth()),int(buffer->GetHeight()));}return 0;
 case WM_TIMER:
  if(!IsIconic(form)&&IsWindowVisible(h)){
   KillTimer(h,1);InvalidateRect(h,nullptr,FALSE);
  }else SetTimer(h,1,250,nullptr);
  return 0;
 case WM_MOUSEMOVE:{
  TRACKMOUSEEVENT e{sizeof(e),TME_LEAVE,h,0};TrackMouseEvent(&e);
  keyboard=false;hover=hit(h,lp);
  SetCursor(LoadCursorW(nullptr,hover?IDC_HAND:IDC_ARROW));
  if(!motion)InvalidateRect(h,nullptr,FALSE);
  return 0;
 }
 case WM_MOUSELEAVE:hover=0;InvalidateRect(h,nullptr,FALSE);return 0;
 case WM_LBUTTONDOWN:pressed=hit(h,lp);SetCapture(h);InvalidateRect(h,nullptr,FALSE);return 0;
 case WM_LBUTTONUP:{
  int n=pressed;pressed=0;ReleaseCapture();InvalidateRect(h,nullptr,FALSE);
  if(n==hit(h,lp))action(n);return 0;
 }
 case WM_GETDLGCODE:return DLGC_WANTALLKEYS;
 case WM_KEYDOWN:
  if(wp==VK_TAB&&page==0){keyboard=true;focus=3-focus;InvalidateRect(h,nullptr,FALSE);}
  if(wp==VK_RETURN||wp==VK_SPACE)action(focus);
  if(wp==VK_F2)action(2);
  if(wp==VK_ESCAPE)PostMessageW(form,WM_CLOSE,0,0);
  return 0;
 }
 return DefWindowProcW(h,m,wp,lp);
}
static HINSTANCE module;
static constexpr auto name=L"Feelven.Setup";
extern "C" void WINAPI Unmount(){
 if(panel&&IsWindow(panel)){
  DestroyWindow(panel);
  BOOL dark=FALSE;DwmSetWindowAttribute(form,20,&dark,sizeof(dark));
  COLORREF reset=0xffffffff;DwmSetWindowAttribute(form,35,&reset,sizeof(reset));
 }
 panel=nullptr;
 UnregisterClassW(name,module);
 delete mark;delete studio;delete buffer;delete glow;mark=studio=buffer=glow=nullptr;
 if(token)GdiplusShutdown(token);
 token=0;
}
extern "C" BOOL WINAPI Mount(HWND parent,HWND next,HWND custom,PCWSTR logo,PCWSTR brand,PCWSTR locale,PCWSTR ver){
 HIGHCONTRASTW hc{sizeof(hc)};
 if(SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0)&&(hc.dwFlags&HCF_HIGHCONTRASTON))return FALSE;
 BOOL anim=TRUE;SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION,0,&anim,0);
 motion=anim!=FALSE;
 GdiplusStartupInput input;
 if(GdiplusStartup(&token,&input,nullptr)!=Ok)return FALSE;
 form=parent;nextButton=next;options=custom;version=ver;
 for(auto& row:languages)if(!wcscmp(locale,row.lang))l=&row;
 {
  Bitmap source(logo);
  if(!source.GetWidth()){Unmount();return FALSE;}
  mark=new Bitmap(320,320,PixelFormat32bppPARGB);
  Graphics thumbnail(mark);
  thumbnail.SetInterpolationMode(InterpolationModeHighQualityBicubic);
  if(thumbnail.DrawImage(&source,0,0,320,320)!=Ok){delete mark;mark=nullptr;}
 }
 studio=new Bitmap(brand);
 if(!mark||!studio->GetWidth()){Unmount();return FALSE;}
 GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,(PCWSTR)&module,&module);
 WNDCLASSW cls{};cls.hInstance=module;cls.lpszClassName=name;cls.lpfnWndProc=proc;
 cls.hCursor=LoadCursorW(nullptr,IDC_ARROW);
 if(!RegisterClassW(&cls)){Unmount();return FALSE;}
 panel=CreateWindowExW(0,name,l->install,WS_CHILD|WS_TABSTOP|WS_CLIPSIBLINGS,0,0,0,0,form,nullptr,module,nullptr);
 if(!panel){Unmount();return FALSE;}
 BOOL dark=TRUE;DwmSetWindowAttribute(form,20,&dark,sizeof(dark));
 COLORREF color=RGB(16,23,34);DwmSetWindowAttribute(form,35,&color,sizeof(color));
 born=last=GetTickCount64();
 if(motion)SetTimer(panel,1,32,nullptr);
 return TRUE;
}
extern "C" void WINAPI Screen(int stage){
 if(stage<0){ShowWindow(panel,SW_HIDE);return;}
 if(page!=stage){page=stage;changed=GetTickCount64();focus=1;hover=pressed=0;}
 RECT r;GetClientRect(form,&r);
 SetWindowPos(panel,HWND_TOP,0,0,r.right,r.bottom,SWP_SHOWWINDOW|SWP_NOACTIVATE);
 SetWindowTextW(panel,page==0?l->install:page==1?l->working:l->launch);
 SetFocus(panel);InvalidateRect(panel,nullptr,FALSE);
}
extern "C" void WINAPI Progress(int current,int total){
 if(total>0)target=unit(float(current)/total);
 if(!motion&&GetTickCount64()-last>=60)InvalidateRect(panel,nullptr,FALSE);
}
