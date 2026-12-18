#include "Api3.h"
#include "RoomPanel.h"
using namespace api3;
using namespace Steinberg;
using namespace Steinberg::Vst;
static const TUID trimClass=INLINE_UID(0x4f746f52,0x544d4b31,0x9eff664a,0x2063c579);
static const TUID airClass=INLINE_UID(0x4f746f52,0x41494b31,0x9eff664a,0x2063c583);
struct Trim final:IComponent,IAudioProcessor,IEditController {
    bool air;
    std::atomic<uint32> refs{1};
    IComponentHandler* handler=nullptr;
    double ui[4]{.5,.5,.5,0},dsp[4]{.5,.5,.5,0};
    float low[2]{};
    RoomPanel panel;
    explicit Trim(bool air):air(air){}
    uint32 PLUGIN_API addRef() override{return ++refs;}
    uint32 PLUGIN_API release() override{auto n=--refs;if(!n)delete this;return n;}
    tresult PLUGIN_API queryInterface(const TUID id,void** out) override{
        if(!out)return kInvalidArgument;*out=nullptr;
        if(eq(id,FUnknown_iid)||eq(id,IComponent_iid)||eq(id,IPluginBase_iid))*out=static_cast<IComponent*>(this);
        if(eq(id,IAudioProcessor_iid))*out=static_cast<IAudioProcessor*>(this);
        if(eq(id,IEditController_iid))*out=static_cast<IEditController*>(this);
        if(!*out)return kNoInterface;addRef();return kResultOk;
    }
    tresult PLUGIN_API initialize(FUnknown*) override{return kResultOk;}
    tresult PLUGIN_API terminate() override{setComponentHandler(nullptr);return kResultOk;}
    tresult PLUGIN_API getControllerClassId(TUID) override{return kResultFalse;}
    tresult PLUGIN_API setIoMode(IoMode) override{return kResultOk;}
    int32 PLUGIN_API getBusCount(MediaType t,BusDirection) override{return t==kAudio?1:0;}
    tresult PLUGIN_API getBusInfo(MediaType t,BusDirection d,int32 i,BusInfo& b) override{
        if(t!=kAudio||i!=0)return kInvalidArgument;
        b.mediaType=t;b.direction=d;b.channelCount=2;b.busType=kMain;b.flags=BusInfo::kDefaultActive;
        copyText(b.name,d==kInput?L"Stereo In":L"Stereo Out");return kResultOk;
    }
    tresult PLUGIN_API getRoutingInfo(RoutingInfo&,RoutingInfo&) override{return kNotImplemented;}
    tresult PLUGIN_API activateBus(MediaType,BusDirection,int32,TBool) override{return kResultOk;}
    tresult PLUGIN_API setActive(TBool) override{return kResultOk;}
    tresult PLUGIN_API setState(IBStream* s) override{
        if(!s||s->read(ui,sizeof ui)!=kResultOk)return kResultFalse;
        for(int i=0;i<4;i++)ui[i]=dsp[i]=room::normal(ui[i]);
        panel.refresh();return kResultOk;
    }
    tresult PLUGIN_API getState(IBStream* s) override{return s?s->write(ui,sizeof ui):kInvalidArgument;}
    tresult PLUGIN_API setBusArrangements(SpeakerArrangement* in,int32 n,SpeakerArrangement* out,int32 m) override{
        return n==1&&m==1&&*in==SpeakerArr::kStereo&&*out==SpeakerArr::kStereo?kResultOk:kResultFalse;
    }
    tresult PLUGIN_API getBusArrangement(BusDirection,int32,SpeakerArrangement& a) override{a=SpeakerArr::kStereo;return kResultOk;}
    tresult PLUGIN_API canProcessSampleSize(int32 type) override{return type==kSample32?kResultOk:kResultFalse;}
    uint32 PLUGIN_API getLatencySamples() override{return 0;}
    tresult PLUGIN_API setupProcessing(ProcessSetup&) override{return kResultOk;}
    tresult PLUGIN_API setProcessing(TBool) override{low[0]=low[1]=0;return kResultOk;}
    uint32 PLUGIN_API getTailSamples() override{return 0;}
    tresult PLUGIN_API process(ProcessData& buffer) override{
        auto changes=buffer.inputParameterChanges;
        if(changes)for(int i=0;i<changes->getParameterCount();i++){
            auto q=changes->getParameterData(i);if(!q)continue;
            auto id=q->getParameterId();int32 t;double v;
            if(id>=101&&id<=104&&q->getPoint(q->getPointCount()-1,t,v)==kResultOk)dsp[id-101]=room::normal(v);
        }
        if(buffer.numSamples<=0||!buffer.numInputs||!buffer.numOutputs)return kResultOk;
        auto in=buffer.inputs[0].channelBuffers32;auto out=buffer.outputs[0].channelBuffers32;
        for(int i=0;i<buffer.numSamples;i++){
            if(air){
                for(int c=0;c<2;c++){
                    float x=in[c][i];low[c]+=(x-low[c])*(float)(.03+.59*dsp[1]);
                    out[c][i]=(float)((x+(x-low[c])*(dsp[0]*3-1))*dsp[2]*2);
                }
            }else{
                double mid=(in[0][i]+in[1][i])*.5,side=(in[0][i]-in[1][i])*dsp[1];
                double gain=2*dsp[0]*(dsp[3]>=.5?-1:1);
                out[0][i]=(float)((mid+side)*gain*std::min(1.,2-2*dsp[2]));
                out[1][i]=(float)((mid-side)*gain*std::min(1.,2*dsp[2]));
            }
        }
        return kResultOk;
    }
    tresult PLUGIN_API setComponentState(IBStream* s) override{return setState(s);}
    int32 PLUGIN_API getParameterCount() override{return air?3:4;}
    tresult PLUGIN_API getParameterInfo(int32 i,ParameterInfo& p) override{
        if(i<0||i>=getParameterCount())return kInvalidArgument;
        p={};p.id=101+i;p.defaultNormalizedValue=i==3?0:.5;p.stepCount=i==3?1:0;p.flags=ParameterInfo::kCanAutomate;
        const wchar_t* trimNames[]{L"ゲイン / Gain",L"ステレオ幅 / Width",L"バランス / Pan",L"極性を反転 / Invert"};
        const wchar_t* airNames[]{L"Air",L"Focus",L"Output"};
        copyText(p.title,air?airNames[i]:trimNames[i]);copyText(p.shortTitle,air?airNames[i]:trimNames[i],8);
        copyText(p.units,i==3?L"":L"%");return kResultOk;
    }
    tresult PLUGIN_API getParamStringByValue(ParamID id,ParamValue v,String128 text) override{
        wchar_t buf[128]{};
        if(id==104)copyText(text,v>.5?L"オン":L"オフ");
        else{swprintf_s(buf,L"%.1f",normalizedParamToPlain(id,v));copyText(text,buf);}
        return kResultOk;
    }
    tresult PLUGIN_API getParamValueByString(ParamID id,TChar* text,ParamValue& v) override{
        v=plainParamToNormalized(id,wcstod((const wchar_t*)text,nullptr));return kResultOk;
    }
    double PLUGIN_API normalizedParamToPlain(ParamID id,double v) override{return air?v*100:id==104?v:v*200-(id==103?100:0);}
    double PLUGIN_API plainParamToNormalized(ParamID id,double x) override{return room::normal(air?x/100:id==104?x:(x+(id==103?100:0))/200);}
    double PLUGIN_API getParamNormalized(ParamID id) override{return id>=101&&id<=104?ui[id-101]:0;}
    tresult PLUGIN_API setParamNormalized(ParamID id,double v) override{
        if(id<101||id>104)return kInvalidArgument;ui[id-101]=room::normal(v);panel.refresh();return kResultOk;
    }
    tresult PLUGIN_API setComponentHandler(IComponentHandler* h) override{
        if(h)h->addRef();if(handler)handler->release();handler=h;return kResultOk;
    }
    IPlugView* PLUGIN_API createView(FIDString) override;
};
struct View final:IPlugView {
    OWNED_INTERFACE(IPlugView)
    Trim* fx;
    explicit View(Trim* p):fx(p){p->addRef();}
    ~View(){fx->panel.close();fx->release();}
    tresult PLUGIN_API isPlatformTypeSupported(FIDString platform) override{return strcmp(platform,kPlatformTypeHWND)==0?kResultOk:kResultFalse;}
    tresult PLUGIN_API attached(void* parent,FIDString) override{
        return fx->panel.open((HWND)parent,L"Room Air",{L"Air",L"Focus",L"Output"},[this](int i){return fx->ui[i];},
            [this](int i,double x){
                unsigned id=101+i;fx->setParamNormalized(id,x);
                if(auto cb=fx->handler){cb->beginEdit(id);cb->performEdit(id,x);cb->endEdit(id);}
            })?kResultOk:kResultFalse;
    }
    tresult PLUGIN_API removed() override{fx->panel.close();return kResultOk;}
    tresult PLUGIN_API onWheel(float) override{return kResultFalse;}
    tresult PLUGIN_API onKeyDown(char16,int16,int16) override{return kResultFalse;}
    tresult PLUGIN_API onKeyUp(char16,int16,int16) override{return kResultFalse;}
    tresult PLUGIN_API getSize(ViewRect* r) override{if(!r)return kInvalidArgument;*r=ViewRect(0,0,RoomPanel::Width,RoomPanel::Height);return kResultOk;}
    tresult PLUGIN_API onSize(ViewRect*) override{return kResultOk;}
    tresult PLUGIN_API onFocus(TBool) override{return kResultOk;}
    tresult PLUGIN_API setFrame(IPlugFrame*) override{return kResultOk;}
    tresult PLUGIN_API canResize() override{return kResultFalse;}
    tresult PLUGIN_API checkSizeConstraint(ViewRect* r) override{return getSize(r);}
};
IPlugView* PLUGIN_API Trim::createView(FIDString name){return air&&strcmp(name,ViewType::kEditor)==0?new View(this):nullptr;}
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
