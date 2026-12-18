#pragma once
#include <cstdint>

// Wire layout of a Win64 legacy effect. No legacy SDK or import library is needed.
namespace legacy {
struct Unit;
using Result=intptr_t;
using Dispatch=Result (*)(Unit*,int,int,Result,void*,float);
using Samples=void (*)(Unit*,float**,float**,int);
using Factory=Unit* (*)(Dispatch);
struct Unit {
    int magic;
    Dispatch call;
    Samples process;
    void (*write)(Unit*,int,float);
    float (*read)(Unit*,int);
    int programs,params,inputs,outputs,flags;
    intptr_t reserved[2];
    int delay,unused[2];
    float ratio;
    void* object;
    void* user;
    int uid,version;
    Samples replace;
    void (*replace64)(Unit*,double**,double**,int);
    char extension[56];
};
static_assert(sizeof(Unit)==192);
struct Bounds { int16_t top,left,bottom,right; };
struct Time {
    double frame,rate,nanos,ppq,tempo,bar,cycleStart,cycleEnd;
    int numerator,denominator,offset,fps,toNext,flags;
};
}
