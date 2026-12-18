// Test-only VST3 instrument. Its own class ID and factory are independent of
// third-party plug-ins. Encode the received DAW clock in the state chunk.
#include "../native/RoomComponent.h"
static const TUID clockClass=INLINE_UID(0x4f746f52,0x54455354,0x9eff664a,0x2063c599);
struct Clock final:Trim {
    Clock():Trim(true){editorTitle=L"OtoRoom Clock Test";}
    tresult PLUGIN_API setParamNormalized(ParamID id,double value) override{
        if(handler&&id==101){
            if(auto transport=query<ITransportControl>(handler,ITransportControl_iid)){
                auto at=TransportPosition::fromQuarterNotes(value*4);
                transport->requestAction(value>0?ITransportControl::LocateAndPlaybackStart:ITransportControl::PlaybackStop,&at);
                transport->release();
            }
        }
        return Trim::setParamNormalized(id,value);
    }
    tresult PLUGIN_API process(ProcessData& b) override{
        auto p=b.processContext;
        unsigned flags=ProcessContext::kTempoValid|ProcessContext::kTimeSigValid|
            ProcessContext::kProjectTimeMusicValid|ProcessContext::kBarPositionValid;
        if(!p||p->sampleRate!=44100.||(p->state&flags)!=flags||b.numOutputs!=1)return kResultFalse;
        double music=p->projectTimeSamples*p->tempo/(60.*44100.);
        double bar=4.*p->timeSigNumerator/p->timeSigDenominator;
        if(std::abs(music-p->projectTimeMusic)>1e-6||std::abs(bar*std::floor(music/bar)-p->barPositionMusic)>1e-6)return kResultFalse;
        bool playing=(p->state&ProcessContext::kPlaying)!=0;
        ui[0]=playing?1:0;ui[1]=p->projectTimeSamples;ui[2]=p->tempo;ui[3]=p->timeSigNumerator*100+p->timeSigDenominator;
        auto out=b.outputs[0].channelBuffers32;
        for(int i=0;i<b.numSamples;i++)out[0][i]=out[1][i]=playing?(b.processMode==kOffline?.6f:.3f):-.3f;
        return kResultOk;
    }
};
struct ClockFactory final:IPluginFactory2 {
    tresult PLUGIN_API queryInterface(const TUID id,void** p) override{
        if(!p)return kInvalidArgument;*p=nullptr;
        if(!eq(id,FUnknown_iid)&&!eq(id,IPluginFactory_iid)&&!eq(id,IPluginFactory2_iid))return kNoInterface;
        *p=static_cast<IPluginFactory2*>(this);addRef();return kResultOk;
    }
    uint32 PLUGIN_API addRef() override{return 2;}
    uint32 PLUGIN_API release() override{return 1;}
    tresult PLUGIN_API getFactoryInfo(PFactoryInfo* info) override{
        if(!info)return kInvalidArgument;*info=PFactoryInfo("OtoRoom","","",PFactoryInfo::kUnicode);return kResultOk;
    }
    int32 PLUGIN_API countClasses() override{return 1;}
    tresult PLUGIN_API getClassInfo(int32 i,PClassInfo* out) override{
        if(i||!out)return kInvalidArgument;
        *out=PClassInfo(clockClass,PClassInfo::kManyInstances,kVstAudioEffectClass,"OtoRoom Clock Test");return kResultOk;
    }
    tresult PLUGIN_API getClassInfo2(int32 i,PClassInfo2* out) override{
        if(i||!out)return kInvalidArgument;
        *out=PClassInfo2(clockClass,PClassInfo::kManyInstances,kVstAudioEffectClass,"OtoRoom Clock Test",0,"Instrument","OtoRoom","1",kVstVersionString);
        return kResultOk;
    }
    tresult PLUGIN_API createInstance(FIDString cid,FIDString iid,void** out) override{
        if(!eq(cid,clockClass))return kNoInterface;
        auto fx=new Clock;auto r=fx->queryInterface(iid,out);fx->release();return r;
    }
};
extern "C" __declspec(dllexport) IPluginFactory* PLUGIN_API GetPluginFactory(){static ClockFactory factory;return &factory;}
extern "C" __declspec(dllexport) bool InitDll(){return true;}
extern "C" __declspec(dllexport) bool ExitDll(){return true;}
