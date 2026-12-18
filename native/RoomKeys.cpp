#include "RoomComponent.h"
#include <numbers>
using namespace Steinberg::Vst;

static const TUID keysClass=INLINE_UID(0x4f746f52,0x4B455931,0x9eff664a,0x2063c595);

// A small polyphonic FM keyboard for trying the host's instrument path.
struct RoomKeys final:Trim {
    struct Voice{
        double phase=0,step=0,envelope=0,t=0;
        int id=-1,pitch=-1,channel=0;
        bool release=false;
    };
    std::array<Voice,48> keys{};
    double rate=44100;
    RoomKeys():Trim(true){editorTitle=L"Room Keys";knobTitles={L"Brightness",L"Release",L"Output"};}
    int32 PLUGIN_API getBusCount(MediaType t,BusDirection d) override{
        return (t==kEvent&&d==kInput)||(t==kAudio&&d==kOutput)?1:0;
    }
    tresult PLUGIN_API getBusInfo(MediaType t,BusDirection d,int32 i,BusInfo& info) override{
        if(i!=0||!getBusCount(t,d))return kInvalidArgument;
        info={};info.mediaType=t;info.direction=d;info.busType=kMain;info.flags=BusInfo::kDefaultActive;
        info.channelCount=t==kEvent?16:2;copyText(info.name,t==kEvent?L"Notes":L"Stereo Out");return kResultOk;
    }
    tresult PLUGIN_API getBusArrangement(BusDirection d,int32 i,SpeakerArrangement& a) override{
        if(d!=kOutput||i!=0)return kResultFalse;a=SpeakerArr::kStereo;return kResultOk;
    }
    tresult PLUGIN_API setBusArrangements(SpeakerArrangement*,int32 n,SpeakerArrangement* out,int32 m) override{
        return n==0&&m==1&&out&&*out==SpeakerArr::kStereo?kResultOk:kResultFalse;
    }
    tresult PLUGIN_API setupProcessing(ProcessSetup& setup) override{
        if(setup.sampleRate<1000||setup.symbolicSampleSize!=kSample32)return kResultFalse;
        rate=setup.sampleRate;return kResultOk;
    }
    tresult PLUGIN_API setProcessing(TBool) override{keys.fill(Voice{});return kResultOk;}
    uint32 PLUGIN_API getTailSamples() override{return static_cast<uint32>(rate*2);}
    void key(const Event& e){
        if(e.type==Event::kNoteOnEvent){
            auto& n=e.noteOn;
            auto p=std::min_element(keys.begin(),keys.end(),[](auto& a,auto& b){return a.envelope<b.envelope;});
            p->pitch=n.pitch;p->id=n.noteId;p->channel=n.channel;p->phase=p->t=0;p->release=false;
            p->step=2*std::numbers::pi*440*std::exp2((n.pitch-69+n.tuning*.01)/12.)/rate;
            p->envelope=room::normal(n.velocity)*.29;
        }else if(e.type==Event::kNoteOffEvent){
            auto& n=e.noteOff;
            for(auto& p:keys)if(n.noteId>=0?p.id==n.noteId:(p.pitch==n.pitch&&p.channel==n.channel))p.release=true;
        }
    }
    tresult PLUGIN_API process(ProcessData& b) override{
        parameters(b);
        if(b.numSamples<=0||b.numOutputs<1||!b.outputs||b.outputs[0].numChannels<2||!b.outputs[0].channelBuffers32)return kResultOk;
        auto out=b.outputs[0].channelBuffers32;
        int total=b.inputEvents?b.inputEvents->getEventCount():0,id=0;
        Event e{};
        auto next=[&](){while(id<total)if(b.inputEvents->getEvent(id++,e)==kResultOk)return true;return false;};
        bool more=next(),silent=true;
        double damping=std::exp(-1.9/rate),release=std::exp(-6.9/((.035+1.68*dsp[1])*rate));
        for(int i=0;i<b.numSamples;i++){
            while(more&&e.sampleOffset<=i){key(e);more=next();}
            double left=0,right=0;
            for(auto& v:keys){
                if(v.envelope<.00001){v.envelope=0;continue;}
                double p=v.phase,t=v.t,k=dsp[0]*std::exp(-5.6*t);
                double amp=v.envelope*std::min(1.,t*345)*dsp[2]*2;
                double x=std::sin(p+1.78*k*std::sin(p*2.001))+.22*std::sin(2*p);
                left+=amp*(x+.14*std::sin(p*.996));
                right+=amp*(x+.14*std::sin(p*1.004));
                v.phase+=v.step;v.t+=1/rate;v.envelope*=v.release?release:damping;
            }
            out[0][i]=static_cast<float>(std::tanh(left));out[1][i]=static_cast<float>(std::tanh(right));
            if(left!=0||right!=0)silent=false;
        }
        b.outputs[0].silenceFlags=silent?3:0;
        return kResultOk;
    }
};
struct KeysFactory final:IPluginFactory2 {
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
        if(i!=0||!out)return kInvalidArgument;
        *out=PClassInfo(keysClass,PClassInfo::kManyInstances,kVstAudioEffectClass,"Room Keys");return kResultOk;
    }
    tresult PLUGIN_API getClassInfo2(int32 i,PClassInfo2* out) override{
        if(i!=0||!out)return kInvalidArgument;
        *out=PClassInfo2(keysClass,PClassInfo::kManyInstances,kVstAudioEffectClass,"Room Keys",0,"Instrument|Synth","OtoRoom","1.0.0",kVstVersionString);
        return kResultOk;
    }
    tresult PLUGIN_API createInstance(FIDString cid,FIDString iid,void** out) override{
        if(!eq(cid,keysClass))return kNoInterface;
        auto fx=new RoomKeys;auto r=fx->queryInterface(iid,out);fx->release();return r;
    }
};
extern "C" __declspec(dllexport) IPluginFactory* PLUGIN_API GetPluginFactory(){static KeysFactory factory;return &factory;}
extern "C" __declspec(dllexport) bool InitDll(){return true;}
extern "C" __declspec(dllexport) bool ExitDll(){return true;}
