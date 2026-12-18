#pragma once
#include "Host.h"
#include <windowsx.h>
#include <functional>

// Native editors for the two optional example effects. They do not require OtoRoom.
struct RoomPanel {
    static constexpr int Width=468, Height=248;
    HWND child=nullptr;
    WNDPROC base{};
    std::function<double(int)> get;
    std::function<void(int,double)> set;
    std::array<const wchar_t*,3> labels;
    const wchar_t* title;
    int drag=-1;
    bool open(HWND parent,const wchar_t* caption,const std::array<const wchar_t*,3>& names,
              std::function<double(int)> read,std::function<void(int,double)> write){
        close();
        title=caption;labels=names;get=read;set=write;
        child=CreateWindowExW(0,L"STATIC",caption,WS_CHILD|WS_VISIBLE|SS_NOTIFY,0,0,Width,Height,parent,nullptr,GetModuleHandleW(nullptr),nullptr);
        if(!child)return false;
        SetWindowLongPtrW(child,GWLP_USERDATA,(LONG_PTR)this);
        base=(WNDPROC)SetWindowLongPtrW(child,GWLP_WNDPROC,(LONG_PTR)proc);
        InvalidateRect(child,nullptr,FALSE);return true;
    }
    void refresh(){if(child)InvalidateRect(child,nullptr,FALSE);}
    void close(){
        if(child&&IsWindow(child)){SetWindowLongPtrW(child,GWLP_WNDPROC,(LONG_PTR)base);DestroyWindow(child);}
        child=nullptr;
    }
    ~RoomPanel(){close();}
    void paint(HDC dc){
        auto box=[&](int x,int y,int w,int h,COLORREF color){
            RECT rc{x,y,x+w,y+h};SetDCBrushColor(dc,color);FillRect(dc,&rc,(HBRUSH)GetStockObject(DC_BRUSH));
        };
        auto label=[&](const wchar_t* s,int x,int y,int size,COLORREF color,int weight=FW_NORMAL){
            auto font=CreateFontW(-size,0,0,0,weight,FALSE,FALSE,FALSE,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,
                CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,L"Segoe UI");
            auto prev=SelectObject(dc,font);SetTextColor(dc,color);SetBkMode(dc,TRANSPARENT);
            TextOutW(dc,x,y,s,(int)wcslen(s));SelectObject(dc,prev);DeleteObject(font);
        };
        auto mint=RGB(100,225,204),white=RGB(232,235,240),muted=RGB(173,181,191);
        box(0,0,Width,Height,RGB(34,36,39));box(0,0,Width,54,RGB(26,28,31));
        for(int j=0;j<5;j++){int h=8+(int)(17*std::abs(std::sin(j*1.24)));box(20+j*5,27-h/2,3,h,mint);}
        label(title,58,11,22,white,FW_SEMIBOLD);label(L"OtoRoom  /  FX",349,17,13,mint,FW_SEMIBOLD);
        for(int i=0;i<3;i++){
            int y=68+i*53;double k=room::normal(get(i));int x=24+(int)(k*418);
            label(labels[i],24,y,14,white,FW_SEMIBOLD);
            wchar_t buf[40]{};swprintf_s(buf,L"%5.1f %%",100*k);label(buf,381,y,14,mint);
            box(24,y+28,418,5,RGB(15,17,19));box(24,y+28,x-24,5,mint);box(x-3,y+21,6,19,white);
        }
        label(L"Drag to adjust    /    Double-click to reset",24,225,12,muted);
    }
    static LRESULT CALLBACK proc(HWND hwnd,UINT msg,WPARAM w,LPARAM l){
        auto p=(RoomPanel*)GetWindowLongPtrW(hwnd,GWLP_USERDATA);
        if(!p)return DefWindowProcW(hwnd,msg,w,l);
        int x=GET_X_LPARAM(l),y=GET_Y_LPARAM(l);
        switch(msg){
        case WM_PAINT:{PAINTSTRUCT ps;HDC dc=BeginPaint(hwnd,&ps);p->paint(dc);EndPaint(hwnd,&ps);return 0;}
        case WM_PRINTCLIENT:p->paint((HDC)w);return 0;
        case WM_LBUTTONDBLCLK:if(y>63&&y<222){p->set((y-63)/53,.5);p->refresh();}return 0;
        case WM_LBUTTONDOWN:
            if(y<63||y>=222)return 0;
            p->drag=(y-63)/53;SetCapture(hwnd);[[fallthrough]];
        case WM_MOUSEMOVE:
            if(p->drag>=0&&(w&MK_LBUTTON)){p->set(p->drag,room::normal((x-24)/418.));p->refresh();}
            return 0;
        case WM_LBUTTONUP:p->drag=-1;ReleaseCapture();return 0;
        case WM_CAPTURECHANGED:p->drag=-1;return 0;
        case WM_SETCURSOR:SetCursor(LoadCursorW(nullptr,IDC_HAND));return TRUE;
        }
        return CallWindowProcW(p->base,hwnd,msg,w,l);
    }
};
