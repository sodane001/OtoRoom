#include "RoomComponent.h"
static const TUID trimClass=INLINE_UID(0x4f746f52,0x544d4b31,0x9eff664a,0x2063c579);
static const TUID airClass=INLINE_UID(0x4f746f52,0x41494b31,0x9eff664a,0x2063c583);
struct Factory final:IPluginFactory {
    STATIC_INTERFACE(IPluginFactory)
    tresult PLUGIN_API getFactoryInfo(PFactoryInfo* info) override{
        if(!info)return kInvalidArgument;*info=PFactoryInfo("OtoRoom","","",PFactoryInfo::kUnicode);return kResultOk;
    }
    int32 PLUGIN_API countClasses() override{return 2;}
    tresult PLUGIN_API getClassInfo(int32 index,PClassInfo* out) override{
        if(index<0||index>=2||!out)return kInvalidArgument;
        *out=PClassInfo(index==0?trimClass:airClass,PClassInfo::kManyInstances,kVstAudioEffectClass,index==0?"Room Trim":"Room Air");return kResultOk;
    }
    tresult PLUGIN_API createInstance(FIDString cid,FIDString iid,void** out) override{
        if(!eq(cid,trimClass)&&!eq(cid,airClass))return kNoInterface;
        auto fx=new Trim(eq(cid,airClass));auto r=fx->queryInterface(iid,out);fx->release();return r;
    }
};
extern "C" __declspec(dllexport) IPluginFactory* PLUGIN_API GetPluginFactory(){static Factory factory;return &factory;}
extern "C" __declspec(dllexport) bool InitDll(){return true;}
extern "C" __declspec(dllexport) bool ExitDll(){return true;}
