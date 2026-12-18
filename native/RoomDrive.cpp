#include "RoomPanel.h"
#include "Legacy.h"
using namespace legacy;

struct Drive {
    Unit unit{};
    Dispatch host;
    std::array<std::atomic<float>,3> parameters{.5f,.5f,.5f};
    RoomPanel panel;float memory[2]{};
    Bounds bounds{0,0,RoomPanel::Height,RoomPanel::Width};
    static Drive& of(Unit* e){return *static_cast<Drive*>(e->object);}
    explicit Drive(Dispatch cb):host(cb){
        unit.magic=0x56737450;unit.object=this;unit.programs=1;unit.params=3;unit.inputs=unit.outputs=2;
        unit.flags=1|16;unit.uid=0x4F524456;unit.version=1000;
        unit.ratio=1;unit.call=send;unit.process=process;unit.replace=process;
        unit.write=[](Unit* u,int i,float v){if(i>=0&&i<3){of(u).parameters[i]=(float)room::normal(v);of(u).panel.refresh();}};
        unit.read=[](Unit* u,int i){return i>=0&&i<3?of(u).parameters[i].load():0.f;};
    }
    static Result send(Unit* u,int op,int index,Result value,void* ptr,float){
        auto& fx=of(u);
        switch(op){
        case 0:return 1;
        case 1:delete &fx;return 1;
        case 6:if(ptr)strcpy_s((char*)ptr,8,"%");return 1;
        case 7:if(ptr)sprintf_s((char*)ptr,8,"%.1f",u->read(u,index)*100);return 1;
        case 8:if(ptr)strcpy_s((char*)ptr,8,index==0?"Drive":index==1?"Tone":"Output");return 1;
        case 12:if(!value)fx.memory[0]=fx.memory[1]=0;return 1;
        case 13:if(ptr)*(Bounds**)ptr=&fx.bounds;return 1;
        case 14:return fx.panel.open((HWND)ptr,L"Room Drive",{L"Drive",L"Tone",L"Output"},
            [u](int i){return u->read(u,i);},[u,&fx](int i,double x){
                fx.host(u,43,i,0,nullptr,0);u->write(u,i,(float)x);fx.host(u,0,i,0,nullptr,(float)x);fx.host(u,44,i,0,nullptr,0);
            });
        case 15:fx.panel.close();return 1;
        case 26:return 1;
        case 35:return 1;
        case 45:case 48:if(ptr)strcpy_s((char*)ptr,32,"Room Drive");return 1;
        case 47:if(ptr)strcpy_s((char*)ptr,32,"OtoRoom");return 1;
        case 49:return 1000;
        case 58:return 2400;
        default:return 0;
        }
    }
    static void process(Unit* e,float** input,float** output,int n){
        auto& fx=of(e);float amount=1+12*fx.parameters[0].load(),tone=.05f+.95f*fx.parameters[1].load(),level=.96f*fx.parameters[2].load();
        for(int c=0;c<2;c++)for(int i=0;i<n;i++){
            float raw=std::tanh(input[c][i]*amount);
            fx.memory[c]+=(raw-fx.memory[c])*tone;output[c][i]=fx.memory[c]*level;
        }
    }
};
extern "C" __declspec(dllexport) Unit* VSTPluginMain(Dispatch host){
    if(!host||host(nullptr,1,0,0,nullptr,0)<2000)return nullptr;
    return &(new Drive(host))->unit;
}
