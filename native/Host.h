#pragma once
#include <windows.h>
#include <shellapi.h>
#include <objbase.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <memory>
#include <mutex>
#include <string>
#include <string_view>
#include <thread>
#include <vector>
#include <unordered_map>
#include <stdexcept>
#include <type_traits>

namespace room {
using std::string;
using std::wstring;
using Bytes=std::vector<uint8_t>;
constexpr int Rate=44100, Block=512, MaxParams=16384, Payload=8*1024*1024;
constexpr int MaxEvents=2048;
struct MidiMessage { int offset,id,pitch,velocity; };
struct ParameterRamp { uint32_t id; float first,last; };
constexpr int MaxRamps=240;
struct Shared {
    int cmd,result,size,protocol;
    int count,audioStatus,bpm,num,den,frame,reset,editor;
    volatile LONG revision;
    int last,latency,stopped;
    wchar_t error[512];
    int64_t editorHandle;
    int sequencer;
    volatile LONG transportAction;
    double transportQuarter;
    int allowTransport;
    int musical;
    double musicalQuarter,barQuarter;
    int rampCount,transportUsesSamples;
    ParameterRamp ramps[MaxRamps];
    char padding[4096-1144-MaxRamps*sizeof(ParameterRamp)];
    float samples[Block*2];
    uint8_t payload[Payload];
    int eventCount,offline;
    MidiMessage midi[MaxEvents];
};
static_assert(offsetof(Shared,musical)==1116 && offsetof(Shared,musicalQuarter)==1120 && offsetof(Shared,ramps)==1144);
static_assert(offsetof(Shared,transportAction)==1100 && offsetof(Shared,transportQuarter)==1104 && offsetof(Shared,allowTransport)==1112);
static_assert(offsetof(Shared,stopped)==60 && offsetof(Shared,sequencer)==1096);
static_assert(offsetof(Shared,editorHandle)==1088 && offsetof(Shared,samples)==4096 && offsetof(Shared,payload)==8192);
static_assert(offsetof(Shared,midi)==8192+Payload+8 && sizeof(MidiMessage)==16);
extern Shared* bus;
inline void fail(const char* message){throw std::runtime_error(message);}
inline double normal(double x){return std::isfinite(x)?std::clamp(x,0.,1.):0.;}
inline wstring wide(std::string_view s,UINT page=CP_UTF8){
    if(s.empty())return {};
    auto n=MultiByteToWideChar(page,0,s.data(),(int)s.size(),nullptr,0);
    wstring out(n,L'\0');
    MultiByteToWideChar(page,0,s.data(),(int)s.size(),out.data(),n);return out;
}
inline string utf8(std::wstring_view s){
    if(s.empty())return {};
    auto n=WideCharToMultiByte(CP_UTF8,0,s.data(),(int)s.size(),nullptr,0,nullptr,nullptr);
    string out(n,'\0');WideCharToMultiByte(CP_UTF8,0,s.data(),(int)s.size(),out.data(),n,nullptr,nullptr);return out;
}
inline string text(const char* p,size_t limit){
    if(!p)return {};
    int n=(int)strnlen_s(p,limit);
    if(MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,p,n,nullptr,0)>0)return string(p,n);
    return utf8(wide(std::string_view(p,n),CP_ACP));
}
struct Packet {
    Bytes data;
    size_t pos=0;
    Packet()=default;
    explicit Packet(Bytes bytes):data(std::move(bytes)){}
    static Packet input(){
        if(bus->size<0||bus->size>Payload)fail("Bad command length");
        return Packet(Bytes(bus->payload,bus->payload+bus->size));
    }
    void reply() const{
        if(data.size()>Payload)fail("State too large");
        if(!data.empty())memcpy(bus->payload,data.data(),data.size());
        bus->size=(int)data.size();
    }
    template<typename T> void put(T x) {
        static_assert(std::is_arithmetic_v<T>);
        auto ptr=reinterpret_cast<const uint8_t*>(&x);data.insert(data.end(),ptr,ptr+sizeof x);
    }
    template<typename T> T get(){
        if(pos+sizeof(T)>data.size())fail("Invalid plug-in data");
        T value;memcpy(&value,data.data()+pos,sizeof value);pos+=sizeof value;return value;
    }
    void blob(const Bytes& b){put((int)b.size());data.insert(data.end(),b.begin(),b.end());}
    void str(const string& s){put((int)s.size());data.insert(data.end(),s.begin(),s.end());}
    Bytes bytes(){
        int n=get<int>();if(n<0||pos+n>data.size())fail("Invalid plug-in data length");
        auto i=data.begin()+pos;pos+=n;return Bytes(i,i+n);
    }
    string str(){auto b=bytes();return string(b.begin(),b.end());}
};
struct Description {
    string key,name,vendor;
    void write(Packet& p) const{p.str(key);p.str(name);p.str(vendor);}
};
struct Parameter {
    unsigned id;
    int steps;
    double current,initial;
    string name,unit,display;
    void write(Packet& p) const {
        p.put(id);p.put(steps);p.put(normal(current));p.put(normal(initial));
        p.str(name);p.str(unit);p.str(display);
    }
};
struct Plugin {
    Description meta;
    HWND window=nullptr;
    bool opening=false,sizing=false,attached=false;
    virtual ~Plugin()=default;
    virtual std::vector<Description> list()=0;
    virtual void start(const string& key,const Bytes& state)=0;
    virtual void process(int samples,bool reset)=0;
    virtual void renderMode(bool){}
    virtual bool hasUI()=0;
    virtual bool attach()=0;
    virtual void detach()=0;
    virtual bool flexible(){return false;}
    virtual void resized(int,int){}
    virtual void idle(){}
    virtual std::vector<Parameter> parameters()=0;
    virtual void set(unsigned id,double value)=0;
    virtual string display(unsigned id,double value)=0;
    virtual bool parse(unsigned,const string&,double&){return false;}
    virtual Bytes save()=0;
    virtual void applySequence(Bytes,int){fail("Sequence editing requires a VST3 sequencer");}
    void dirty(){InterlockedIncrement(&bus->revision);}
    void describe(Packet& out){
        meta.write(out);
        out.put(hasUI()?1:0);
        auto params=parameters();
        if(params.size()>MaxParams)fail("Too many parameters");
        out.put((int)params.size());
        for(auto& p:params)p.write(out);
    }
    bool open(bool show);
    void close();
    bool fit(int width,int height);
};
std::unique_ptr<Plugin> make3(HMODULE);
std::unique_ptr<Plugin> make2(HMODULE);
}
