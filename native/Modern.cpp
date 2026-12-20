#include "Api3.h"
#include <chrono>

namespace room {
using namespace api3;

struct Channels {
    struct Storage {
        std::vector<std::array<float,Block>> buffers;
        std::vector<float*> pointers;
    };
    std::vector<AudioBusBuffers> buses;
    std::vector<Storage> memory;
    int main=-1;
    std::vector<SpeakerArrangement> layout;
    void read(IComponent* comp,IAudioProcessor* proc,BusDirection dir){
        int count=comp->getBusCount(kAudio,dir);
        if(count==0&&dir==kInput)return;
        if(count<1||count>64)fail("An audio output is required");
        layout.resize(count);buses.resize(count);memory.resize(count);
        for(int i=0;i<count;i++){
            BusInfo info{};
            if(comp->getBusInfo(kAudio,dir,i,info)!=kResultOk)fail("Unknown VST3 bus");
            if(main<0&&info.busType==kMain)main=i;
            if(proc->getBusArrangement(dir,i,layout[i])!=kResultOk)
                layout[i]=info.channelCount==1?SpeakerArr::kMono:SpeakerArr::kStereo;
        }
        if(main<0)main=0;
        layout[main]=SpeakerArr::kStereo;
    }
    void prepare(IComponent* comp,BusDirection dir){
        for(int i=0;i<(int)buses.size();i++){
            BusInfo info{};
            if(comp->getBusInfo(kAudio,dir,i,info)!=kResultOk||info.channelCount<0||info.channelCount>64)
                fail("Unsupported VST3 channel configuration");
            int count=info.channelCount;
            if(i==main&&count<1)fail("Empty VST3 bus");
            comp->activateBus(kAudio,dir,i,i==main);
            auto& m=memory[i];m.buffers.resize(count);
            for(auto& a:m.buffers)m.pointers.push_back(a.data());
            auto& b=buses[i];b.numChannels=count;b.channelBuffers32=m.pointers.data();
        }
    }
    float** clear(int n){
        for(int i=0;i<(int)buses.size();i++){
            buses[i].silenceFlags=i==main?0:~uint64(0);
            for(float* p:memory[i].pointers)std::fill_n(p,n,0.f);
        }
        return main<0?nullptr:memory[main].pointers.data();
    }
};
static string keyFor(const TUID cid){
    static constexpr char digits[]="0123456789ABCDEF";
    string key="VST3:";
    for(int i=0;i<16;i++){uint8_t b=(uint8_t)cid[i];key+=digits[b>>4];key+=digits[b&15];}
    return key;
}

// The editor does not always notify setDirty for lyric edits. Check the exact
// last component again on the VST UI thread before replacing it. V7 rebuilds
// the ZIP on every getState, so the DOS time in each paired header can change.
static bool sameSequence(const Bytes& a,const Bytes& b){
    if(a.empty()||a.size()!=b.size())return false;
    if(a==b)return true;
    constexpr size_t base=6;
    if(a.size()<base+22)return false;
    auto word=[&](size_t at)->size_t{return a[at]|(a[at+1]<<8);};
    auto dword=[&](size_t at){return word(at)|(word(at+2)<<16);};
    auto end=a.size()-22;
    if(dword(end)!=0x06054b50||word(end+10)>4096)return false;
    size_t entry=base+dword(end+16);
    // Work on the fresh copy. All offsets are checked against the first,
    // immutable snapshot before permitting any timestamp to differ.
    Bytes copy=b;
    for(size_t i=0;i<word(end+10);i++){
        if(entry+46>end||dword(entry)!=0x02014b50)return false;
        auto local=base+dword(entry+42);
        if(local+30>entry||dword(local)!=0x04034b50)return false;
        std::copy_n(a.data()+local+10,4,copy.data()+local+10);
        std::copy_n(a.data()+entry+12,4,copy.data()+entry+12);
        entry+=46+word(entry+28)+word(entry+30)+word(entry+32);
    }
    return entry==end&&a==copy;
}

struct Modern final:Plugin,IHostApplication,IComponentHandler,IComponentHandler2,IPlugFrame,ITransportControl {
    using Term=bool(*)();
    Term exitModule=nullptr;
    IPluginFactory* factory=nullptr;
    IPluginFactory2* f2=nullptr;
    IPluginFactory3* f3=nullptr;
    IComponent* comp=nullptr;
    IAudioProcessor* proc=nullptr;
    IEditController* ctrl=nullptr;
    IConnectionPoint* left=nullptr;
    IConnectionPoint* right=nullptr;
    IPlugView* view=nullptr;
    bool initialized=false,ownCtrl=false,active=false,playing=false,uiAttempted=false;
    std::recursive_timed_mutex processLock;
    // Audio-thread only. Keep the transport and the other instruments running
    // if the editor needs several blocks to reload a changed vocal phrase.
    bool resumingSequence=false;
    float tailL=0,tailR=0;
    Bytes lastSequence;
    std::mutex valuesLock;
    std::atomic<int> restart{0};
    std::vector<ParameterInfo> infos;
    std::unordered_map<ParamID,size_t> indices;
    std::vector<double> pending,returned,baseline;
    std::vector<unsigned char> automated;
    Changes incoming,outgoing;
    NoteEvents notes;
    EmptyEvents events;
    bool generator=false,acceptsNotes=false;
    std::atomic<bool> rendering=false;
    Channels input,output;
    FUnknown* context(){return static_cast<IHostApplication*>(this);}
    uint32 PLUGIN_API addRef() override{return 2;}
    uint32 PLUGIN_API release() override{return 1;}
    tresult PLUGIN_API queryInterface(const TUID id,void** ptr) override{
        if(!ptr)return kInvalidArgument;
        *ptr=nullptr;
        if(eq(id,FUnknown_iid)||eq(id,IHostApplication_iid))*ptr=static_cast<IHostApplication*>(this);
        if(eq(id,IComponentHandler_iid))*ptr=static_cast<IComponentHandler*>(this);
        if(eq(id,IComponentHandler2_iid))*ptr=static_cast<IComponentHandler2*>(this);
        if(eq(id,ITransportControl_iid)&&bus->allowTransport)*ptr=static_cast<ITransportControl*>(this);
        if(eq(id,IPlugFrame_iid))*ptr=static_cast<IPlugFrame*>(this);
        if(!*ptr)return kNoInterface;
        addRef();return kResultOk;
    }
    tresult PLUGIN_API getName(String128 name) override{copyText(name,L"OtoRoom");return kResultOk;}
    tresult PLUGIN_API createInstance(TUID cid,TUID iid,void** obj) override{
        if(!obj)return kInvalidArgument;
        *obj=nullptr;
        if(eq(cid,IMessage_iid)&&eq(iid,IMessage_iid))*obj=static_cast<IMessage*>(new Message());
        if(eq(cid,IAttributeList_iid)&&eq(iid,IAttributeList_iid))*obj=static_cast<IAttributeList*>(new Attributes());
        return *obj?kResultOk:kNoInterface;
    }
    tresult PLUGIN_API beginEdit(ParamID) override{return kResultOk;}
    tresult PLUGIN_API performEdit(ParamID id,ParamValue v) override{
        queue(id,v);dirty();return kResultOk;
    }
    tresult PLUGIN_API endEdit(ParamID) override{dirty();return kResultOk;}
    tresult PLUGIN_API setDirty(TBool state) override{if(state)dirty();return kResultOk;}
    // The editor may request transport changes from its UI thread. OtoRoom
    // accepts them on its own dispatcher, never from an audio callback.
    tresult PLUGIN_API isActionSupported(int32 action) override{
        return bus->allowTransport&&!rendering&&action>=Locate&&action<=PlaybackStopAndLocate?kResultOk:kResultFalse;
    }
    tresult queueTransport(int action,double position,bool samples=false){
        if(!bus->allowTransport||rendering||InterlockedCompareExchange(&bus->transportAction,-1,0)!=0)return kResultFalse;
        bus->transportUsesSamples=samples;bus->transportQuarter=position;
        InterlockedExchange(&bus->transportAction,action+1);return kResultOk;
    }
    tresult PLUGIN_API requestAction(int32 action,TransportPosition* position) override{
        if(isActionSupported(action)!=kResultOk)return kResultFalse;
        double q=0;bool samples=false;
        if(action==Locate||action==LocateAndPlaybackStart||action==PlaybackStopAndLocate){
            if(!position)return kInvalidArgument;
            if(position->type==TransportPositionType::Samples){samples=true;q=double(position->samples);}
            else if(position->type==TransportPositionType::QuarterNotes)q=position->quarterNotes;
            else return kInvalidArgument;
            if(!std::isfinite(q)||q<0||q>(samples?2.e9:1e6))return kInvalidArgument;
        }
        return queueTransport(action,q,samples);
    }
    tresult PLUGIN_API requestOpenEditor(FIDString name) override{
        if(name&&strcmp(name,ViewType::kEditor)!=0)return kResultFalse;
        return queueTransport(16,0);
    }
    tresult PLUGIN_API startGroupEdit() override{return kResultOk;}
    tresult PLUGIN_API finishGroupEdit() override{dirty();return kResultOk;}
    tresult PLUGIN_API restartComponent(int32 flags) override{
        restart.fetch_or(flags);dirty();return kResultOk;
    }
    tresult PLUGIN_API resizeView(IPlugView* editor,ViewRect* size) override{
        if(editor!=view||!size||!window)return kInvalidArgument;
        if(sizing)return kResultOk;
        if(!fit(size->getWidth(),size->getHeight()))return kResultFalse;
        sizing=true;auto value=editor->onSize(size);sizing=false;return value;
    }
    explicit Modern(HMODULE module){
        auto init=(bool(*)())GetProcAddress(module,"InitDll");
        if(init&&!init())fail("VST3 InitDll failed");
        exitModule=(Term)GetProcAddress(module,"ExitDll");
        auto entry=(IPluginFactory*(*)())GetProcAddress(module,"GetPluginFactory");
        if(!entry||!(factory=entry()))fail("Missing VST3 factory");
        f2=query<IPluginFactory2>(factory,IPluginFactory2_iid);
        f3=query<IPluginFactory3>(factory,IPluginFactory3_iid);
        if(f3)f3->setHostContext(context());
    }
    ~Modern(){
        drop(view);
        if(playing)proc->setProcessing(false);
        if(active)comp->setActive(false);
        if(left&&right){left->disconnect(right);right->disconnect(left);}
        drop(left);drop(right);
        if(ctrl){ctrl->setComponentHandler(nullptr);if(ownCtrl)ctrl->terminate();}
        drop(ctrl);drop(proc);
        if(initialized)comp->terminate();
        drop(comp);drop(f3);drop(f2);drop(factory);
        if(exitModule)exitModule();
    }
    std::vector<Description> list() override{
        PFactoryInfo info{};factory->getFactoryInfo(&info);
        std::vector<Description> items;
        int count=factory->countClasses();
        if(count<0||count>4096)fail("Unexpected VST3 class count");
        for(int i=0;i<count;i++){
            PClassInfo c{};
            if(factory->getClassInfo(i,&c)!=kResultOk||text(c.category,sizeof(c.category))!=kVstAudioEffectClass)continue;
            Description d{keyFor(c.cid),text(c.name,sizeof c.name),text(info.vendor,sizeof info.vendor)};
            PClassInfo2 more{};
            if(f2&&f2->getClassInfo2(i,&more)==kResultOk){
                string category=text(more.subCategories,sizeof more.subCategories);
                if(category.find("Instrument")!=string::npos||category.find("Generator")!=string::npos)d.key.insert(4,"i");
                if(more.vendor[0])d.vendor=text(more.vendor,sizeof more.vendor);
            }
            PClassInfoW unicode{};
            if(f3&&f3->getClassInfoUnicode(i,&unicode)==kResultOk){
                string tags=text(unicode.subCategories,sizeof unicode.subCategories);
                if(!d.key.starts_with("VST3i:")&&(tags.find("Instrument")!=string::npos||tags.find("Generator")!=string::npos))d.key.insert(4,"i");
                if(unicode.name[0])d.name=toString(unicode.name,std::size(unicode.name));
                if(unicode.vendor[0])d.vendor=toString(unicode.vendor,std::size(unicode.vendor));
            }
            if(d.name.empty())d.name="VST3";
            items.push_back(d);
        }
        return items;
    }
    void start(const string& key,const Bytes& state) override{
        for(auto& d:list())if(d.key==key)meta=d;
        if(meta.key.empty())fail("VST3 ID changed");
        generator=key.starts_with("VST3i:");
        string classKey=generator?"VST3:"+key.substr(6):key;
        for(int i=0;i<factory->countClasses();i++){
            PClassInfo c{};
            if(factory->getClassInfo(i,&c)!=kResultOk||keyFor(c.cid)!=classKey)continue;
            factory->createInstance(c.cid,IComponent_iid,(void**)&comp);break;
        }
        if(!comp)fail("Cannot create VST3 component");
        comp->setIoMode(kSimple);
        if(comp->initialize(context())!=kResultOk)fail("Cannot initialize VST3 component");
        initialized=true;
        proc=query<IAudioProcessor>(comp,IAudioProcessor_iid);
        if(!proc||proc->canProcessSampleSize(kSample32)!=kResultOk)fail("Requires VST3 32-bit float audio");
        ctrl=query<IEditController>(comp,IEditController_iid);
        if(!ctrl){
            TUID controllerID{};
            if(comp->getControllerClassId(controllerID)==kResultOk)
                factory->createInstance(controllerID,IEditController_iid,(void**)&ctrl);
            if(ctrl){
                if(ctrl->initialize(context())!=kResultOk)fail("Cannot initialize VST3 controller");
                ownCtrl=true;
            }
        }
        if(ctrl){
            ctrl->setComponentHandler(this);
            if(ownCtrl){
                left=query<IConnectionPoint>(comp,IConnectionPoint_iid);
                right=query<IConnectionPoint>(ctrl,IConnectionPoint_iid);
                if(left&&right){left->connect(right);right->connect(left);}
            }
        }
        input.read(comp,proc,kInput);output.read(comp,proc,kOutput);
        if(!generator&&input.buses.empty())fail("VST3 audio effect has no input");
        proc->setBusArrangements(input.layout.data(),(int)input.layout.size(),output.layout.data(),(int)output.layout.size());
        ProcessSetup setup{kRealtime,kSample32,Block,Rate};
        if(proc->setupProcessing(setup)!=kResultOk)fail("VST3 rejected 44.1 kHz, float32");
        input.prepare(comp,kInput);output.prepare(comp,kOutput);
        if(generator&&comp->getBusCount(kEvent,kInput)>0){
            comp->activateBus(kEvent,kInput,0,true);acceptsNotes=true;
        }
        Packet stored(state);
        Stream component,controller;
        if(!state.empty()){
            if(stored.get<int>()!=3)fail("Incompatible VST3 state");
            component.data=stored.bytes();controller.data=stored.bytes();
            if(!component.data.empty()&&comp->setState(&component)!=kResultOk&&bus->sequencer)
                fail("VOCALOID7 が保存済みのシーケンスを復元できませんでした。");
        }else if(ctrl)comp->getState(&component);
        if(ctrl){
            component.cursor=0;if(!component.data.empty())ctrl->setComponentState(&component);
            if(!controller.data.empty())ctrl->setState(&controller);
            int count=ctrl->getParameterCount();
            if(count<0||count>MaxParams)fail("Too many VST3 parameters");
            for(int i=0;i<count;i++){
                ParameterInfo p{};
                if(ctrl->getParameterInfo(i,p)!=kResultOk)continue;
                indices[p.id]=infos.size();infos.push_back(p);
            }
        }
        pending.assign(infos.size(),-1);returned.assign(infos.size(),-1);
        automated.assign(infos.size(),0);baseline.assign(infos.size(),0);
        for(size_t j=0;j<infos.size();++j)baseline[j]=normal(ctrl->getParamNormalized(infos[j].id));
        incoming.reserve((int)infos.size());outgoing.reserve((int)infos.size());
        if(!state.empty()){
            int n=stored.get<int>();
            if(n<0||n>MaxParams)fail("Corrupt VST3 state");
            for(int i=0;i<n;i++){
                auto id=stored.get<unsigned>();double value=normal(stored.get<double>());
                if(ctrl&&indices.count(id))set(id,value);
            }
        }
        if(comp->setActive(true)!=kResultOk)fail("VST3 activation failed");
        active=true;bus->latency=(int)proc->getLatencySamples();
        proc->setProcessing(true);playing=true;
    }
    void queue(ParamID id,double value){
        std::lock_guard guard(valuesLock);
        auto it=indices.find(id);
        if(it!=indices.end()&&it->second<pending.size())pending[it->second]=normal(value);
    }
    void sync(){
        auto flags=restart.exchange(0);
        if(flags&kLatencyChanged)bus->latency=(int)proc->getLatencySamples();
        if((flags&kParamValuesChanged)&&ctrl)for(const auto& p:infos)
            if(!(p.flags&ParameterInfo::kIsReadOnly))queue(p.id,ctrl->getParamNormalized(p.id));
        for(size_t i=0;i<infos.size();i++){
            double value;
            {std::lock_guard guard(valuesLock);value=returned[i];returned[i]=-1;}
            if(value>=0&&ctrl)ctrl->setParamNormalized(infos[i].id,value);
        }
    }
    std::vector<Parameter> parameters() override{
        sync();std::vector<Parameter> params;
        for(auto& p:infos){
            if(p.flags&(ParameterInfo::kIsReadOnly|ParameterInfo::kIsHidden))continue;
            double v=normal(ctrl->getParamNormalized(p.id));
            String128 display{};ctrl->getParamStringByValue(p.id,v,display);
            params.push_back({p.id,std::max(0,(int)p.stepCount),v,p.defaultNormalizedValue,toString(p.title),toString(p.units),toString(display)});
        }
        return params;
    }
    void set(unsigned id,double value) override{
        if(!ctrl||!indices.count(id))fail("Unknown VST3 parameter");
        auto& p=infos[indices[id]];
        if(p.flags&ParameterInfo::kIsReadOnly)return;
        if(p.stepCount>0)value=std::round(value*p.stepCount)/p.stepCount;
        ctrl->setParamNormalized(id,value);queue(id,value);
    }
    string display(unsigned id,double value) override{
        String128 text{};
        if(!ctrl||!indices.count(id)||ctrl->getParamStringByValue(id,value,text)!=kResultOk)return {};
        return toString(text);
    }
    bool parse(unsigned id,const string& s,double& value) override{
        if(!ctrl||!indices.count(id))return false;
        auto data=wide(s);
        if(data.size()>=128||data.empty())return false;
        String128 text{};copyText(text,data.c_str());
        return ctrl->getParamValueByString(id,text,value)==kResultOk;
    }
    Bytes save() override{
        sync();
        std::lock_guard guard(processLock);
        Stream processor,controller;
        auto ok=comp->getState(&processor);if(ctrl)ctrl->getState(&controller);
        if(processor.overflow||controller.overflow||processor.data.size()+controller.data.size()+16>Payload)
            fail("プラグインのデータが 8 MB を超えています。専用画面で別途保存してください。");
        if(bus->sequencer&&ok!=kResultOk&&controller.data.empty())
            fail("VOCALOID7 のシーケンスを取得できません。エディターの処理が完了してから再試行してください。");
        if(bus->sequencer)lastSequence=processor.data;
        Packet p;p.put(3);p.blob(processor.data);p.blob(controller.data);
        int count=0;
        for(auto& i:infos)if(!(i.flags&ParameterInfo::kIsReadOnly))count++;
        p.put(count);
        for(auto& i:infos)if(!(i.flags&ParameterInfo::kIsReadOnly)){
            auto j=indices[i.id];
            p.put(i.id);p.put(automated[j]?baseline[j]:normal(ctrl->getParamNormalized(i.id)));
        }
        return p.data;
    }
    // Run on the host UI thread. A sequence edit changes the component only,
    // keeping the same controller, open editor, parameters and audio routing.
    void applySequence(Bytes data,int expected) override{
        if(!bus->sequencer||!generator||rendering||data.empty())fail("The sequencer is unavailable");
        std::lock_guard guard(processLock);
        Stream current;
        if(bus->revision!=expected||comp->getState(&current)!=kResultOk||current.overflow||
           !sameSequence(lastSequence,current.data)||bus->revision!=expected)
            fail("編集画面の状態が変わりました。歌声を読み直してください。");
        // setComponentState can reset writable controller values even though
        // the edited score contains no DAW parameter changes. Preserve them
        // before touching either interface. Leave automation lanes intact.
        std::vector<std::pair<ParamID,double>> controls;
        if(ctrl)for(auto& p:infos)if(!(p.flags&ParameterInfo::kIsReadOnly)){
            auto j=indices[p.id];
            controls.emplace_back(p.id,automated[j]?baseline[j]:normal(ctrl->getParamNormalized(p.id)));
        }
        lastSequence.clear();
        Stream component;component.data=std::move(data);
        if(comp->setState(&component)!=kResultOk)fail("VOCALOID7 が歌声の変更を受け付けませんでした。");
        if(ctrl){component.cursor=0;ctrl->setComponentState(&component);}
        for(auto [id,value]:controls)
            if(normal(ctrl->getParamNormalized(id))!=value)set(id,value);
        bus->latency=(int)proc->getLatencySamples();
    }
    // setupProcessing must run on the main thread while the processor is inactive.
    void renderMode(bool offline) override{
        std::lock_guard guard(processLock);
        if(rendering==offline)return;
        proc->setProcessing(false);playing=false;
        comp->setActive(false);active=false;
        ProcessSetup setup{offline?kOffline:kRealtime,kSample32,Block,Rate};
        auto ok=proc->setupProcessing(setup)==kResultOk;
        if(!ok&&offline){
            setup.processMode=kRealtime;
            if(proc->setupProcessing(setup)!=kResultOk)fail("Cannot restore real-time VST3 processing");
        }else if(!ok)fail("Cannot restore real-time VST3 processing");
        if(comp->setActive(true)!=kResultOk)fail("VST3 reactivation failed");
        active=true;proc->setProcessing(true);playing=true;
        rendering=ok&&offline;bus->latency=(int)proc->getLatencySamples();
        if(!ok)fail("オフライン処理に対応していません。専用画面から WAV を書き出してください。");
    }
    void process(int n,bool reset) override{
        std::unique_lock guard(processLock,std::defer_lock);
        if(bus->sequencer&&!rendering){
            if(!guard.try_lock_for(std::chrono::milliseconds(resumingSequence?0:20))){
                const int fade=std::min(96,n);
                for(int i=0;i<n;i++){
                    float g=i<fade?(float)(fade-i-1)/fade:0.f;
                    bus->samples[2*i]=tailL*g;bus->samples[2*i+1]=tailR*g;
                }
                tailL=tailR=0;resumingSequence=true;
                return;
            }
        }else guard.lock();
        const bool resume=resumingSequence&&!rendering;
        resumingSequence=false;
        reset|=resume;
        if(reset){proc->setProcessing(false);proc->setProcessing(true);}
        auto ins=input.clear(n);auto outs=output.clear(n);
        bool mono=ins&&input.buses[input.main].numChannels==1;
        for(int i=0;ins&&i<n;i++){
            float l=bus->samples[2*i],r=bus->samples[2*i+1];
            if(mono)ins[0][i]=(l+r)*.5f;
            else{ins[0][i]=l;ins[1][i]=r;}
        }
        incoming.count=outgoing.count=0;
        {
            std::lock_guard lock(valuesLock);
            // Re-send the unautomated controller value once after a lane is removed.
            // A new ramp below updates this same queue rather than duplicating it.
            for(size_t i=0;i<pending.size();i++)if(pending[i]>=0||automated[i]){
                if(pending[i]>=0)baseline[i]=pending[i];
                incoming.append(infos[i].id,baseline[i]);pending[i]=-1;automated[i]=0;
            }
        }
        for(int i=0;i<std::clamp(bus->rampCount,0,MaxRamps);++i){
            auto r=bus->ramps[i];
            auto it=indices.find(r.id);
            if(it==indices.end()||(infos[it->second].flags&ParameterInfo::kIsReadOnly))continue;
            int32 index=0;
            if(incoming.addParameterData(r.id,index)){
                automated[it->second]=1;
                auto& param=incoming.changes[index];
                param.first=normal(r.first);param.value=normal(r.last);param.set=true;
                param.ramp=n>1&&param.first!=param.value;param.offset=param.ramp?n-1:0;
            }
        }
        ProcessContext clock{};
        clock.state=ProcessContext::kTempoValid|ProcessContext::kTimeSigValid|
                    ProcessContext::kProjectTimeMusicValid|ProcessContext::kBarPositionValid;
        if(!bus->stopped)clock.state|=ProcessContext::kPlaying;
        clock.sampleRate=Rate;clock.projectTimeSamples=bus->frame;clock.tempo=bus->bpm;
        clock.timeSigNumerator=bus->num;clock.timeSigDenominator=bus->den;
        clock.projectTimeMusic=bus->musical?bus->musicalQuarter:clock.projectTimeSamples*clock.tempo/(60.*Rate);
        double beats=4.*bus->num/bus->den;
        clock.barPositionMusic=bus->musical?bus->barQuarter:std::floor(clock.projectTimeMusic/beats)*beats;
        ProcessData block;
        block.numSamples=n;block.processMode=rendering?kOffline:kRealtime;block.symbolicSampleSize=kSample32;
        block.numInputs=(int)input.buses.size();block.inputs=input.buses.data();
        block.numOutputs=(int)output.buses.size();block.outputs=output.buses.data();
        block.processContext=&clock;block.inputParameterChanges=&incoming;block.outputParameterChanges=&outgoing;
        notes.count=0;
        if(acceptsNotes){
            for(int i=0;i<std::clamp(bus->eventCount,0,MaxEvents);i++){
                auto& v=bus->midi[i];
                if(v.offset<0||v.offset>=n||v.pitch<0||v.pitch>127)continue;
                Event e{};
                e.busIndex=0;e.sampleOffset=v.offset;
                e.ppqPosition=clock.projectTimeMusic+v.offset*clock.tempo/(60.*Rate);
                if(v.velocity>0){
                    e.type=Event::kNoteOnEvent;e.noteOn.channel=0;e.noteOn.pitch=(int16)v.pitch;
                    e.noteOn.velocity=v.velocity/127.f;e.noteOn.noteId=v.id;
                }else{
                    e.type=Event::kNoteOffEvent;e.noteOff.channel=0;e.noteOff.pitch=(int16)v.pitch;
                    e.noteOff.velocity=0.f;e.noteOff.noteId=v.id;
                }
                notes.addEvent(e);
            }
        }
        block.inputEvents=&notes;block.outputEvents=&events;
        if(proc->process(block)!=kResultOk)fail("VST3 processing failed");
        if(outgoing.count){
            std::lock_guard lock(valuesLock);
            for(int i=0;i<outgoing.count;i++){
                auto& q=outgoing.changes[i];
                auto it=indices.find(q.id);
                if(q.set&&it!=indices.end()&&!automated[it->second])returned[it->second]=baseline[it->second]=q.value;
            }
        }
        int rightIndex=output.buses[output.main].numChannels>1?1:0;
        for(int i=0;i<n;i++){
            float gain=resume&&i<96?(i+1)/96.f:1.f;
            bus->samples[2*i]=outs[0][i]*gain;bus->samples[2*i+1]=outs[rightIndex][i]*gain;
        }
        if(bus->sequencer&&n>0){tailL=bus->samples[2*n-2];tailR=bus->samples[2*n-1];}
    }
    bool hasUI() override{
        if(!uiAttempted&&ctrl){
            uiAttempted=true;view=ctrl->createView(ViewType::kEditor);
            if(view&&view->isPlatformTypeSupported(kPlatformTypeHWND)!=kResultOk)drop(view);
        }
        return view!=nullptr;
    }
    bool flexible() override{return view&&view->canResize()==kResultOk;}
    bool attach() override{
        ViewRect rect{};
        view->setFrame(this);
        if(view->getSize(&rect)==kResultOk)fit(rect.getWidth(),rect.getHeight());
        if(view->attached(window,kPlatformTypeHWND)!=kResultOk){
            view->setFrame(nullptr);drop(view);return false;
        }
        if(view->getSize(&rect)==kResultOk&&fit(rect.getWidth(),rect.getHeight()))view->onSize(&rect);
        return true;
    }
    void resized(int w,int h) override{
        ViewRect rect{0,0,w,h};view->checkSizeConstraint(&rect);
        if(w!=rect.getWidth()||h!=rect.getHeight())fit(rect.getWidth(),rect.getHeight());
        sizing=true;view->onSize(&rect);sizing=false;
    }
    void idle() override{sync();}
    void detach() override{view->removed();view->setFrame(nullptr);drop(view);uiAttempted=false;}
};
std::unique_ptr<Plugin> make3(HMODULE module){return std::make_unique<Modern>(module);}
}
