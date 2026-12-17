#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <dcomp.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <cmath>
#include <algorithm>
#pragma comment(lib,"dxgi.lib")
#pragma comment(lib,"dcomp.lib")
#pragma comment(lib,"d3d11.lib")
using Microsoft::WRL::ComPtr;

namespace {
void check(HRESULT hr) { if (FAILED(hr)) throw hr; }
struct Scene {
    ComPtr<ID3D11Device> gpu;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<IDCompositionDevice> compositor;
    ComPtr<IDCompositionTarget> target;
    ComPtr<IDCompositionVisual> root, body, groups[3];
    ComPtr<IDCompositionEffectGroup> fades[3];
    ComPtr<IDCompositionScaleTransform> aspect[3];
    int current = -1;

    explicit Scene(HWND window) {
        check(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr,0,D3D11_SDK_VERSION,&gpu,nullptr,&context));
        ComPtr<IDXGIDevice> dxgi;
        check(gpu.As(&dxgi));
        check(DCompositionCreateDevice(dxgi.Get(),IID_PPV_ARGS(&compositor)));
        check(compositor->CreateTargetForHwnd(window,TRUE,&target));
        check(compositor->CreateVisual(&root));
        check(compositor->CreateVisual(&body));
        check(root->AddVisual(body.Get(),TRUE,nullptr));
        check(target->SetRoot(root.Get()));
    }

    // All timelines run in the Windows compositor without application frame callbacks.
    ComPtr<IDCompositionAnimation> wave(float center,float amplitude,float hz,float phase) {
        ComPtr<IDCompositionAnimation> anim;
        check(compositor->CreateAnimation(&anim));
        check(anim->AddSinusoidal(0,center,amplitude,hz,phase));
        return anim;
    }

    void layer(int index,const void* pixels,int w,int h,int mode,int left,int top) {
        bool game = mode==1;
        if(!groups[mode]) {
            check(compositor->CreateVisual(&groups[mode]));
            check(compositor->CreateEffectGroup(&fades[mode]));
            check(fades[mode]->SetOpacity(0.f));
            check(groups[mode]->SetEffect(fades[mode].Get()));
            check(body->AddVisual(groups[mode].Get(),TRUE,nullptr));
        }
        ComPtr<IDCompositionSurface> surface;
        check(compositor->CreateSurface(w,h,DXGI_FORMAT_B8G8R8A8_UNORM,DXGI_ALPHA_MODE_PREMULTIPLIED,&surface));
        ComPtr<ID3D11Texture2D> texture;
        POINT pos{};
        check(surface->BeginDraw(nullptr,IID_PPV_ARGS(&texture),&pos));
        D3D11_BOX box{UINT(pos.x),UINT(pos.y),0,UINT(pos.x+w),UINT(pos.y+h),1};
        context->UpdateSubresource(texture.Get(),0,&box,pixels,4*w,0);
        check(surface->EndDraw());
        ComPtr<IDCompositionVisual> visual;
        check(compositor->CreateVisual(&visual));
        // Preserve the original rotation and scale origin in the parent visual.
        ComPtr<IDCompositionVisual> tile;
        check(compositor->CreateVisual(&tile));
        check(tile->SetContent(surface.Get()));
        check(tile->SetOffsetX(float(left)));
        check(tile->SetOffsetY(float(top)));
        check(visual->AddVisual(tile.Get(),TRUE,nullptr));
        w=index<4 ? 1056 : 600;
        h=440;
        ComPtr<IDCompositionEffectGroup> effect;
        check(compositor->CreateEffectGroup(&effect));
        if (index<4 && mode!=2) {
            float t=(index+.5f)/4;
            check(visual->SetOffsetX(wave(-108,56,.17f,t*2.8f).Get()));
            check(visual->SetOffsetY(wave(0,9,.21f,4*t).Get()));
            ComPtr<IDCompositionScaleTransform> scale;
            check(compositor->CreateScaleTransform(&scale));
            check(scale->SetCenterY(220));
            float height=game ? .66f : 1;
            check(scale->SetScaleY(wave(.94f*height,.1f*height,.215f,1.57f-3*t).Get()));
            check(visual->SetTransform(scale.Get()));
            float alpha=game ? .52f : 1;
            check(effect->SetOpacity(wave(.87f*alpha,.13f*alpha,.215f,5*t).Get()));
        } else if(mode==2 && index<4) {
            check(visual->SetOffsetX(-108.f));
            D2D_MATRIX_3X2_F flat{1,0,0,.26f,0,162.8f};
            check(visual->SetTransform(flat));
        } else {
            if(!aspect[mode]) {
                check(compositor->CreateScaleTransform(&aspect[mode]));
                check(aspect[mode]->SetCenterX(496));
                check(aspect[mode]->SetCenterY(220));
            }
            check(visual->SetOffsetX(496.f-w/2.f));
            if(mode==2) check(visual->SetOffsetY(220.f-h/2.f));
            else check(visual->SetOffsetY(wave(220.f-h/2.f,14,.236f,0).Get()));
            ComPtr<IDCompositionRotateTransform> rotation;
            check(compositor->CreateRotateTransform(&rotation));
            check(rotation->SetCenterX(w/2.f)); check(rotation->SetCenterY(h/2.f));
            if(game) check(rotation->SetAngle(wave(-12,4,.204f,0).Get()));
            check(visual->SetTransform(rotation.Get()));
            if(game && index==4) check(effect->SetOpacity(wave(.7f,.28f,.34f,0).Get()));
        }
        check(visual->SetEffect(effect.Get()));
        if(index>=4) {
            ComPtr<IDCompositionVisual> holder;
            check(compositor->CreateVisual(&holder));
            check(holder->SetTransform(aspect[mode].Get()));
            check(holder->AddVisual(visual.Get(),TRUE,nullptr));
            check(groups[mode]->AddVisual(holder.Get(),FALSE,nullptr));
        } else check(groups[mode]->AddVisual(visual.Get(),TRUE,nullptr));
    }

    void select(int mode) {
        if(current==mode) return;
        for(int i=0;i<3;i++) if(fades[i]) {
            float end = i==mode?1.f:0.f;
            if(current<0 || (current!=i && mode!=i)) check(fades[i]->SetOpacity(end));
            else {
                ComPtr<IDCompositionAnimation> anim;
                check(compositor->CreateAnimation(&anim));
                float delta = 2*end-1;
                check(anim->AddCubic(0,1-end,0,delta*18.75f,-delta*31.25f));
                check(anim->End(.4,end));
                check(fades[i]->SetOpacity(anim.Get()));
            }
        }
        current=mode;
    }

    void place(float x,float y,float width,float height,float top,float bottom,int mode) {
        select(mode);
        check(root->SetOffsetX(x)); check(root->SetOffsetY(y));
        D2D_RECT_F clip{0,top,width,bottom};
        check(root->SetClip(clip));
        D2D_MATRIX_3X2_F scale{width/840,0,0,height/440,0,0};
        check(body->SetTransform(scale));
        float zoom=(std::min)(height/440,width/700);
        for(auto& step:aspect) if(step){
            check(step->SetScaleX(zoom*840/width));
            check(step->SetScaleY(zoom*440/height));
        }
        check(compositor->Commit());
    }
};
}

// Inspect the default adapter without starting a D3D device or an animation.
extern "C" __declspec(dllexport) int HasHardwareAdapter() noexcept {
    ComPtr<IDXGIFactory1> factory;
    ComPtr<IDXGIAdapter1> adapter;
    DXGI_ADAPTER_DESC1 desc{};
    if (FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory))) ||
        FAILED(factory->EnumAdapters1(0, &adapter)) || FAILED(adapter->GetDesc1(&desc)))
        return -1;
    return !(desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) &&
        !(desc.VendorId == 0x1414 && desc.DeviceId == 0x8c);
}

extern "C" __declspec(dllexport) Scene* StartScene(HWND hwnd) noexcept {
    try { return new Scene(hwnd); } catch(...) {return nullptr;}
}
extern "C" __declspec(dllexport) int AddTile(Scene* scene,int index,const void* pixels,int w,int h,int mode,int left,int top) noexcept {
    try {scene->layer(index,pixels,w,h,mode,left,top); return 1;} catch(...) {return 0;}
}
extern "C" __declspec(dllexport) int PlaceScene(Scene* scene,float x,float y,float width,float height,float top,float bottom,int mode) noexcept {
    try {scene->place(x,y,width,height,top,bottom,mode); return 1;} catch(...) {return 0;}
}
extern "C" __declspec(dllexport) void StopScene(Scene* scene) noexcept {
    scene->target->SetRoot(nullptr);
    scene->compositor->Commit();
    delete scene;
}

