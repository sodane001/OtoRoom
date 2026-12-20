#include "Host.h"

namespace room {
Shared* bus=nullptr;
static constexpr wchar_t ClassName[]=L"OtoRoomEffectView";
static constexpr UINT closeEditor=WM_APP+9;
static LRESULT CALLBACK editorProc(HWND hwnd,UINT msg,WPARAM wp,LPARAM lp){
    auto fx=reinterpret_cast<Plugin*>(GetWindowLongPtrW(hwnd,GWLP_USERDATA));
    if(msg==WM_NCCREATE){
        fx=static_cast<Plugin*>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams);
        SetWindowLongPtrW(hwnd,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(fx));
    }
    if(fx) {
        switch(msg){
        case WM_CLOSE:PostMessageW(hwnd,closeEditor,0,0);return 0;
        case closeEditor:fx->close();return 0;
        case WM_SIZE:
            if(fx->attached&&!fx->sizing&&!fx->opening&&wp!=SIZE_MINIMIZED&&fx->flexible())
                fx->resized(LOWORD(lp),HIWORD(lp));
            break;
        case WM_TIMER:if(fx->attached)fx->idle();return 0;
        case WM_ERASEBKGND:if(fx->attached)return 1;break;
        }
    }
    return DefWindowProcW(hwnd,msg,wp,lp);
}
bool Plugin::fit(int width,int height){
    if(!window||width<1||height<1||width>16384||height>16384)return false;
    if(sizing)return true;
    sizing=true;
    RECT r{0,0,width,height};
    AdjustWindowRectEx(&r,GetWindowLongW(window,GWL_STYLE),FALSE,GetWindowLongW(window,GWL_EXSTYLE));
    int w=r.right-r.left,h=r.bottom-r.top;
    if(GetWindowLongW(window,GWL_STYLE)&WS_CHILD){
        // The dock owns the child origin, including its scroll position.
        SetWindowPos(window,nullptr,0,0,w,h,SWP_NOMOVE|SWP_NOACTIVATE|SWP_NOZORDER);
        sizing=false;return true;
    }
    MONITORINFO monitor{sizeof(MONITORINFO)};
    GetMonitorInfoW(MonitorFromWindow(window,MONITOR_DEFAULTTONEAREST),&monitor);
    auto work=monitor.rcWork;
    RECT position{};GetWindowRect(window,&position);
    int x=opening?work.left+(work.right-work.left-w)/2:position.left;
    int y=opening?work.top+(work.bottom-work.top-h)/2:position.top;
    SetWindowPos(window,nullptr,std::max<int>(work.left,x),std::max<int>(work.top,y),w,h,SWP_NOACTIVATE|SWP_NOZORDER);
    sizing=false;return true;
}
bool Plugin::open(bool show){
    if(!hasUI())return false;
    if(!window){
        auto title=wide(meta.name)+L"   —   OtoRoom";
        opening=true;
        DWORD style=WS_OVERLAPPED|WS_CAPTION|WS_SYSMENU|WS_MINIMIZEBOX|WS_CLIPCHILDREN;
        if(flexible())style|=WS_THICKFRAME|WS_MAXIMIZEBOX;
        window=CreateWindowExW(0,ClassName,title.c_str(),style,CW_USEDEFAULT,CW_USEDEFAULT,640,380,
            nullptr,nullptr,GetModuleHandleW(nullptr),this);
        if(!window){opening=false;return false;}
        attached=attach();opening=false;
        if(!attached){close();return false;}
        SetTimer(window,1,33,nullptr);
    }
    if(show){ShowWindow(window,IsIconic(window)?SW_RESTORE:SW_SHOW);SetForegroundWindow(window);}
    bus->editorHandle=(intptr_t)window;bus->editor=1;return true;
}
void Plugin::close(){
    if(window){
        KillTimer(window,1);
        if(attached){attached=false;detach();dirty();}
        SetWindowLongPtrW(window,GWLP_USERDATA,0);
        DestroyWindow(window);window=nullptr;
    }
    bus->editor=0;bus->editorHandle=0;
}
static void report(const char* message){
    auto w=wide(message);
    wcsncpy_s(bus->error,w.c_str(),_TRUNCATE);
    bus->size=0;bus->result=-1;
}
static void audioLoop(Plugin& fx,HANDLE parent,HANDLE audio,HANDLE done,HANDLE stop){
    SetThreadPriority(GetCurrentThread(),THREAD_PRIORITY_HIGHEST);
    CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    HANDLE wait[]{parent,stop,audio};
    int reset=-1;
    while(WaitForMultipleObjects(3,wait,FALSE,INFINITE)==WAIT_OBJECT_0+2){
        try{
            int frames=bus->count;
            if(frames<=0||frames>Block)fail("Invalid audio block");
            fx.process(frames,reset!=bus->reset);
            reset=bus->reset;bus->audioStatus=1;
        }catch(...){bus->audioStatus=-1;}
        SetEvent(done);
    }
    CoUninitialize();
}
static void run(const wstring& name,HANDLE parent){
    auto get=[&](const wchar_t* suffix){return OpenEventW(SYNCHRONIZE|EVENT_MODIFY_STATE,FALSE,(name+suffix).c_str());};
    HANDLE command=get(L".command"),answer=get(L".answer"),audio=get(L".audio"),done=get(L".done");
    if(!command||!answer||!audio||!done)return;
    HANDLE stop=CreateEventW(nullptr,TRUE,FALSE,nullptr);
    HMODULE library=nullptr;
    std::unique_ptr<Plugin> fx;
    std::thread worker;
    try{
        if(bus->protocol!=6)fail("Host protocol mismatch");
        auto init=Packet::input();
        auto path=wide(init.str());auto key=init.str();auto state=init.bytes();
        if(path.size()<5)fail("Invalid file");
        bool v3=_wcsicmp(path.c_str()+path.size()-5,L".vst3")==0;
        if(!v3&&_wcsicmp(path.c_str()+path.size()-4,L".dll")!=0)fail("Unsupported format");
        library=LoadLibraryExW(path.c_str(),nullptr,LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR|LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
        if(!library)fail("Cannot load Windows x64 module or its dependencies");
        fx=v3?make3(library):make2(library);
        Packet out;
        if(key.empty()){
            auto plugins=fx->list();
            out.put((int)plugins.size());for(auto& p:plugins)p.write(out);
        }else{
            fx->start(key,state);
            fx->describe(out);
            worker=std::thread(audioLoop,std::ref(*fx),parent,audio,done,stop);
        }
        out.reply();bus->result=1;SetEvent(answer);
        bool running=!key.empty();
        HANDLE events[]{parent,command};
        while(running){
            auto w=MsgWaitForMultipleObjects(2,events,FALSE,INFINITE,QS_ALLINPUT);
            if(w==WAIT_OBJECT_0||w==WAIT_FAILED)break;
            if(w==WAIT_OBJECT_0+1){
                try {
                    Packet in=Packet::input(),reply;
                    switch(bus->cmd){
                    case 1:fx->describe(reply);break;
                    case 2:{
                        unsigned id=in.get<unsigned>();
                        double value=normal(in.get<double>());
                        fx->set(id,value);reply.str(fx->display(id,value));break;
                    }
                    case 3:reply.blob(fx->save());break;
                    case 4:reply.put(fx->open(in.get<int>()!=0)?1:0);break;
                    case 5:fx->close();break;
                    case 6:running=false;break;
                    case 9:fx->renderMode(in.get<int>()!=0);break;
                    case 10:{
                        int revision=in.get<int>();
                        fx->applySequence(in.bytes(),revision);break;
                    }
                    case 7:{
                        unsigned id=in.get<unsigned>();
                        reply.str(fx->display(id,normal(in.get<double>())));break;
                    }
                    case 8:{
                        unsigned id=in.get<unsigned>();double value=0.;
                        bool ok=fx->parse(id,in.str(),value);
                        reply.put(ok&&std::isfinite(value)&&value>=0&&value<=1?value:-1.);break;
                    }
                    default:fail("Invalid command");
                    }
                    reply.reply();bus->result=1;
                }catch(const std::exception& e){report(e.what());}
                SetEvent(answer);
            }
            MSG msg;
            for(int i=0;i<100&&PeekMessageW(&msg,nullptr,0,0,PM_REMOVE);i++){
                if(msg.message==WM_QUIT){running=false;break;}
                TranslateMessage(&msg);DispatchMessageW(&msg);
            }
        }
    }catch(const std::exception& ex){report(ex.what());SetEvent(answer);}
    catch(...){report("Plug-in exception");SetEvent(answer);}
    SetEvent(stop);if(worker.joinable())worker.join();
    if(fx){fx->close();fx.reset();}
    if(library)FreeLibrary(library);
    for(HANDLE h:{stop,command,answer,audio,done})CloseHandle(h);
}
}
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE,PWSTR,int){
    using namespace room;
    SetErrorMode(SEM_FAILCRITICALERRORS|SEM_NOGPFAULTERRORBOX|SEM_NOOPENFILEERRORBOX);
    int n=0;auto argv=CommandLineToArgvW(GetCommandLineW(),&n);
    if(n!=3||!argv)return 1;
    wstring name=argv[1];DWORD pid=wcstoul(argv[2],nullptr,10);
    LocalFree(argv);
    if(!name.starts_with(L"Local\\OtoRoomFX.")||!pid)return 2;
    auto parent=OpenProcess(SYNCHRONIZE,FALSE,pid);
    auto mapping=OpenFileMappingW(FILE_MAP_ALL_ACCESS,FALSE,name.c_str());
    if(!mapping||!parent)return 3;
    bus=(Shared*)MapViewOfFile(mapping,FILE_MAP_ALL_ACCESS,0,0,sizeof(Shared));
    if(!bus)return 4;
    SetProcessDpiAwarenessContext(bus->sequencer?DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2:DPI_AWARENESS_CONTEXT_SYSTEM_AWARE);
    OleInitialize(nullptr);
    WNDCLASSEXW wc{sizeof(WNDCLASSEXW)};
    wc.hInstance=instance;wc.lpszClassName=ClassName;wc.lpfnWndProc=editorProc;
    wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);wc.hbrBackground=(HBRUSH)(COLOR_WINDOW+1);
    RegisterClassExW(&wc);
    run(name,parent);
    OleUninitialize();UnmapViewOfFile(bus);CloseHandle(mapping);CloseHandle(parent);
    return 0;
}
