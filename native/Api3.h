#pragma once
#include "Host.h"
#include "pluginterfaces/base/ibstream.h"
#include "pluginterfaces/base/ipluginbase.h"
#include "pluginterfaces/gui/iplugview.h"
#include "pluginterfaces/vst/ivstaudioprocessor.h"
#include "pluginterfaces/vst/ivsteditcontroller.h"
#include "pluginterfaces/vst/ivsthostapplication.h"
#include "pluginterfaces/vst/ivstmessage.h"
#include "pluginterfaces/vst/ivstparameterchanges.h"
#include "pluginterfaces/vst/ivstprocesscontext.h"
#include "pluginterfaces/vst/ivsttransportcontrol.h"
#include "pluginterfaces/vst/ivstevents.h"

namespace api3 {
using namespace Steinberg;
using namespace Steinberg::Vst;
using room::Bytes;
using std::string;
inline bool eq(const TUID a,const TUID b){return memcmp(a,b,16)==0;}
inline string toString(const TChar* p,size_t size=128){
    auto w=reinterpret_cast<const wchar_t*>(p);
    return room::utf8({w,wcsnlen_s(w,size)});
}
inline void copyText(TChar* p,const wchar_t* w,size_t n=128){
    if(n)wcsncpy_s(reinterpret_cast<wchar_t*>(p),n,w,_TRUNCATE);
}
template<class I> I* query(FUnknown* obj,const TUID iid){
    I* result=nullptr;
    if(obj)obj->queryInterface(iid,(void**)&result);
    return result;
}
template<class I> void drop(I*& p){if(p)p->release();p=nullptr;}
#define STATIC_INTERFACE(I) \
    tresult PLUGIN_API queryInterface(const TUID a,void** p) override { \
        if(!p)return kInvalidArgument;*p=nullptr; \
        if(!eq(a,FUnknown_iid)&&!eq(a,I##_iid))return kNoInterface;*p=static_cast<I*>(this);addRef();return kResultOk; } \
    uint32 PLUGIN_API addRef() override{return 2;} \
    uint32 PLUGIN_API release() override{return 1;}
#define OWNED_INTERFACE(I) \
    std::atomic<uint32> refs{1}; \
    tresult PLUGIN_API queryInterface(const TUID a,void** p) override{ \
        if(!p)return kInvalidArgument;*p=nullptr; \
        if(!eq(a,FUnknown_iid)&&!eq(a,I##_iid))return kNoInterface;*p=static_cast<I*>(this);addRef();return kResultOk;} \
    uint32 PLUGIN_API addRef() override{return ++refs;} \
    uint32 PLUGIN_API release() override{auto n=--refs;if(n==0)delete this;return n;}
struct Stream final:IBStream {
    STATIC_INTERFACE(IBStream)
    Bytes data;int64 cursor=0;bool overflow=false;
    Stream()=default;
    explicit Stream(Bytes bytes):data(std::move(bytes)){}
    tresult PLUGIN_API read(void* buf,int32 count,int32* read) override{
        if(read)*read=0;
        if(!buf||count<0)return kInvalidArgument;
        int n=(int)std::min<int64>(count,std::max<int64>(0,(int64)data.size()-cursor));
        if(n)memcpy(buf,data.data()+cursor,n);
        cursor+=n;if(read)*read=n;return n==count?kResultOk:kResultFalse;
    }
    tresult PLUGIN_API write(void* buf,int32 count,int32* written) override{
        if(written)*written=0;
        if(cursor+count>room::Payload){overflow=true;return kInvalidArgument;}
        if(!buf||count<0)return kInvalidArgument;
        if(cursor+count>(int64)data.size())data.resize(cursor+count);
        if(count)memcpy(data.data()+cursor,buf,count);
        cursor+=count;if(written)*written=count;return kResultOk;
    }
    tresult PLUGIN_API seek(int64 pos,int32 mode,int64* result) override{
        int64 base=mode==kIBSeekSet?0:mode==kIBSeekCur?cursor:mode==kIBSeekEnd?(int64)data.size():-1;
        if(base<0||pos< -base||pos>room::Payload-base)return kInvalidArgument;
        cursor=base+pos;if(result)*result=cursor;return kResultOk;
    }
    tresult PLUGIN_API tell(int64* pos) override{if(!pos)return kInvalidArgument;*pos=cursor;return kResultOk;}
};
struct Attributes final:IAttributeList {
    OWNED_INTERFACE(IAttributeList)
    std::unordered_map<string,int64> ints;
    std::unordered_map<string,double> numbers;
    std::unordered_map<string,std::wstring> strings;
    std::unordered_map<string,Bytes> data;
    tresult PLUGIN_API setInt(AttrID id,int64 v) override{ints[id]=v;return kResultOk;}
    tresult PLUGIN_API getInt(AttrID id,int64& v) override{if(!ints.count(id))return kResultFalse;v=ints.at(id);return kResultOk;}
    tresult PLUGIN_API setFloat(AttrID id,double v) override{numbers[id]=v;return kResultOk;}
    tresult PLUGIN_API getFloat(AttrID id,double& v) override{if(!numbers.count(id))return kResultFalse;v=numbers.at(id);return kResultOk;}
    tresult PLUGIN_API setString(AttrID id,const TChar* s) override{strings[id]=(const wchar_t*)s;return kResultOk;}
    tresult PLUGIN_API getString(AttrID id,TChar* s,uint32 n) override{
        if(!strings.count(id)||!s||n<2)return kResultFalse;copyText(s,strings.at(id).c_str(),n/2);return kResultOk;
    }
    tresult PLUGIN_API setBinary(AttrID id,const void* p,uint32 n) override{
        if(n>room::Payload||(!p&&n))return kInvalidArgument;data[id].resize(n);if(n)memcpy(data[id].data(),p,n);return kResultOk;
    }
    tresult PLUGIN_API getBinary(AttrID id,const void*& p,uint32& n) override{
        if(!data.count(id))return kResultFalse;auto& block=data.at(id);p=block.data();n=(uint32)block.size();return kResultOk;
    }
};
struct Message final:IMessage {
    OWNED_INTERFACE(IMessage)
    string id;
    Attributes* props=new Attributes();
    ~Message(){props->release();}
    FIDString PLUGIN_API getMessageID() override{return id.c_str();}
    void PLUGIN_API setMessageID(FIDString s) override{id=s?s:"";}
    IAttributeList* PLUGIN_API getAttributes() override{return props;}
};
// A block may carry the two endpoints of an automation ramp.
struct PointQueue final:IParamValueQueue {
    STATIC_INTERFACE(IParamValueQueue)
    ParamID id{};double value{},first{};int32 offset{};bool set=false,ramp=false;
    ParamID PLUGIN_API getParameterId() override{return id;}
    int32 PLUGIN_API getPointCount() override{return set?(ramp?2:1):0;}
    tresult PLUGIN_API getPoint(int32 i,int32& t,ParamValue& v) override{
        if(!set||i<0||i>=getPointCount())return kResultFalse;
        t=ramp&&i==0?0:offset;v=ramp&&i==0?first:value;return kResultOk;
    }
    tresult PLUGIN_API addPoint(int32 t,ParamValue v,int32& i) override{
        i=0;ramp=false;offset=t;value=room::normal(v);set=true;return kResultOk;
    }
};
struct Changes final:IParameterChanges {
    STATIC_INTERFACE(IParameterChanges)
    int32 count=0;
    std::vector<PointQueue> changes;
    void reserve(int n){changes.resize(n+16);}
    int32 PLUGIN_API getParameterCount() override{return count;}
    IParamValueQueue* PLUGIN_API getParameterData(int32 i) override{return i>=0&&i<count?&changes[i]:nullptr;}
    IParamValueQueue* PLUGIN_API addParameterData(const ParamID& id,int32& index) override{
        for(int i=0;i<count;i++)if(changes[i].id==id){index=i;return &changes[i];}
        if(count>=(int)changes.size())return nullptr;
        index=count++;auto& q=changes[index];q.id=id;q.set=false;q.ramp=false;return &q;
    }
    void append(ParamID id,double value){
        if(count>=(int32)changes.size())return;
        auto& q=changes[count++];q.id=id;q.set=true;q.ramp=false;q.value=value;q.offset=0;
    }
};
struct NoteEvents final:IEventList {
    STATIC_INTERFACE(IEventList)
    std::array<Event,room::MaxEvents> notes{};
    int32 count=0;
    int32 PLUGIN_API getEventCount() override{return count;}
    tresult PLUGIN_API getEvent(int32 index,Event& out) override{
        if(index<0||index>=count)return kResultFalse;
        out=notes[index];return kResultOk;
    }
    tresult PLUGIN_API addEvent(Event& e) override{
        if(count>=room::MaxEvents)return kResultFalse;
        notes[count++]=e;return kResultOk;
    }
};
struct EmptyEvents final:IEventList {
    STATIC_INTERFACE(IEventList)
    int32 PLUGIN_API getEventCount() override{return 0;}
    tresult PLUGIN_API getEvent(int32,Event&) override{return kResultFalse;}
    tresult PLUGIN_API addEvent(Event&) override{return kResultFalse;}
};
}
