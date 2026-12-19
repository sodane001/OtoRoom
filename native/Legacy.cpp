#include "Host.h"
#include "Legacy.h"

namespace room {
using namespace legacy;
struct Legacy final:Plugin {
    Unit* unit=nullptr;
    bool active=false;
    std::vector<double> defaults;
    std::vector<std::array<float,Block>> ins,outs;
    std::vector<float*> in,out;
    std::recursive_mutex stateLock;
    static inline Legacy* current=nullptr;
    static Result callback(Unit*,int op,int index,Result value,void* data,float) {
        switch(op){
        case 0:case 42:case 44:if(current)current->dirty();return 1;
        case 1:return 2400;
        case 7:{
            thread_local Time time{};
            time.frame=bus->frame;time.rate=Rate;time.tempo=std::max(1,bus->bpm);
            time.ppq=bus->musical?bus->musicalQuarter:time.frame*time.tempo/(60.*Rate);time.numerator=std::max(1,bus->num);time.denominator=std::max(1,bus->den);
            double beats=4.*time.numerator/time.denominator;time.bar=bus->musical?bus->barQuarter:std::floor(time.ppq/beats)*beats;
            time.flags=(bus->count>0?2:0)|512|1024|2048|8192;
            return reinterpret_cast<Result>(&time);
        }
        case 15:return current&&current->fit(index,(int)value);
        case 16:return Rate;
        case 17:return Block;
        case 23:return 2;
        case 32:case 33:if(data)memcpy(data,"OtoRoom",8);return 1;
        case 34:return 3;
        case 37:return data&&(!strcmp((char*)data,"sizeWindow")||!strcmp((char*)data,"sendVstTimeInfo"));
        case 38:return 1;
        default:return 0;
        }
    }
    Result send(int op,int index=0,Result value=0,void* ptr=nullptr,float opt=0){
        return unit->call(unit,op,index,value,ptr,opt);
    }
    string get(int op,int i=0){
        char buf[512]{};send(op,i,0,buf);return text(buf,sizeof buf);
    }
    explicit Legacy(HMODULE dll){
        auto create=(Factory)GetProcAddress(dll,"VSTPluginMain");
        if(!create)create=(Factory)GetProcAddress(dll,"main");
        if(!create)fail("Not a VST2 effect");
        current=this;unit=create(callback);
        if(!unit||unit->magic!=0x56737450||!unit->call)fail("Invalid VST2 effect");
        send(0);
        if((unit->flags&256)||unit->inputs<1||unit->outputs<1||unit->inputs>64||unit->outputs>64||
            unit->params<0||unit->params>MaxParams||(!unit->replace&&!unit->process))
            fail("Only VST2 audio effects are supported");
        if(unit->params>0&&(!unit->read||!unit->write))fail("Invalid VST2 parameters");
        meta={"VST2:"+std::to_string((unsigned)unit->uid),get(45),get(47)};
        if(meta.name.empty())meta.name=get(48);
        if(meta.name.empty())meta.name="VST2";
        if(meta.vendor.empty())meta.vendor="VST2";
    }
    ~Legacy(){
        if(unit){if(active){send(72);send(12,0,0);}send(1);}
        current=nullptr;
    }
    std::vector<Description> list() override {return {meta};}
    void start(const string& key,const Bytes& state) override{
        if(key!=meta.key)fail("VST2 effect ID changed");
        send(10,0,0,nullptr,(float)Rate);send(11,0,Block);send(77,0,0);
        ins.resize(std::max(unit->inputs,2));outs.resize(std::max(unit->outputs,2));
        for(auto& b:ins)in.push_back(b.data());
        for(auto& b:outs)out.push_back(b.data());
        for(int i=0;i<unit->params;i++)defaults.push_back(normal(unit->read(unit,i)));
        if(!state.empty()){
            Packet p(state);
            if(p.get<int>()!=2)fail("Invalid VST2 state");
            auto chunk=p.bytes();
            if(!chunk.empty()&&(unit->flags&32))send(24,0,chunk.size(),chunk.data());
            int count=p.get<int>();
            if(count<0||count>MaxParams)fail("Invalid parameter count");
            for(int i=0;i<count;i++){
                double x=normal(p.get<double>());
                if(i<unit->params&&std::abs(x-unit->read(unit,i))>.000001)unit->write(unit,i,(float)x);
            }
        }
        send(12,0,1);send(71);active=true;bus->latency=std::max(0,unit->delay);
    }
    std::vector<Parameter> parameters() override{
        std::vector<Parameter> params;
        for(int i=0;i<unit->params;i++)
            params.push_back({(unsigned)i,0,unit->read(unit,i),defaults[i],get(8,i),get(6,i),get(7,i)});
        return params;
    }
    void set(unsigned id,double value) override{
        if(id>=(unsigned)unit->params)fail("Unknown VST2 parameter");
        std::lock_guard lock(stateLock);
        unit->write(unit,id,(float)value);
    }
    string display(unsigned id,double) override{
        if(id>=(unsigned)unit->params)return {};
        return get(7,id);
    }
    Bytes save() override{
        std::lock_guard lock(stateLock);
        Packet state;state.put(2);Bytes chunk;
        if(unit->flags&32){
            uint8_t* data=nullptr;
            auto n=send(23,0,0,&data);
            if(n>Payload)fail("Preset larger than 8 MB");
            if(n>0&&data)chunk.assign(data,data+n);
        }
        state.blob(chunk);state.put(unit->params);
        for(int i=0;i<unit->params;i++)state.put(normal(unit->read(unit,i)));
        return state.data;
    }
    void process(int n,bool reset) override{
        std::lock_guard lock(stateLock);
        if(reset){send(72);send(12,0,0);send(12,0,1);send(71);}
        int ramps=std::clamp(bus->rampCount,0,MaxRamps);
        float before[MaxRamps]{};
        for(int i=0;i<ramps;++i){
            auto r=bus->ramps[i];
            if(r.id<(unsigned)unit->params){
                before[i]=unit->read(unit,r.id);
                unit->write(unit,r.id,(float)normal(r.first));
            }
        }
        for(auto& b:ins)std::fill_n(b.data(),n,0.f);
        for(auto& b:outs)std::fill_n(b.data(),n,0.f);
        for(int i=0;i<n;i++){
            float l=bus->samples[2*i],r=bus->samples[2*i+1];
            in[0][i]=unit->inputs==1?(l+r)*.5f:l;in[1][i]=r;
        }
        (unit->replace?unit->replace:unit->process)(unit,in.data(),out.data(),n);
        for(int i=ramps-1;i>=0;--i){
            auto id=bus->ramps[i].id;
            if(id<(unsigned)unit->params)unit->write(unit,id,before[i]);
        }
        for(int i=0;i<n;i++){
            bus->samples[2*i]=out[0][i];bus->samples[2*i+1]=out[unit->outputs==1?0:1][i];
        }
    }
    bool hasUI() override{return (unit->flags&1)!=0;}
    bool attach() override{
        Bounds* r=nullptr;
        send(13,0,0,&r);if(r)fit(r->right-r->left,r->bottom-r->top);
        auto ok=send(14,0,0,window);
        r=nullptr;send(13,0,0,&r);if(r)fit(r->right-r->left,r->bottom-r->top);
        if(!ok&&!GetWindow(window,GW_CHILD)&&!r){send(15);return false;}
        return true;
    }
    void idle() override{send(19);}
    void detach() override{send(15);}
};
std::unique_ptr<Plugin> make2(HMODULE dll){return std::make_unique<Legacy>(dll);}
}
