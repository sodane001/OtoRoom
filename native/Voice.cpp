// OtoRoom's offline preparation for recorded UTAU voices. WORLD is distributed
// under its original license in vendor/World and licenses/World.txt.
#include <algorithm>
#include <cmath>
#include <vector>
#include "world/cheaptrick.h"
#include "world/d4c.h"
#include "world/dio.h"
#include "world/stonemask.h"
#include "world/synthesis.h"

namespace {
constexpr int Rate=44100,FrameMs=5;
struct Matrix {
    std::vector<double> data;
    std::vector<double*> rows;
    Matrix(int frames,int bins):data(size_t(frames)*bins),rows(frames){
        for(int i=0;i<frames;i++)rows[i]=data.data()+size_t(i)*bins;
    }
};
bool fftValid(int n){return n==1024||n==2048;}

// A bright vowel (especially Japanese /i/) can fail D4C's initial
// low-band energy gate despite having a very stable, pitched waveform.
// Check actual period repetition, independently of formant position.
double repetition(const double* x,int length,double time,double f0){
    const int at=int(std::round(time*Rate));
    const double lag=Rate/f0;
    int first=std::max(1,int(std::floor(lag*.972))),last=int(std::ceil(lag*1.028));
    int radius=std::max(620,last+160);
    const int begin=std::max(0,at-radius),end=std::min(length,at+radius);
    if(end-begin<last+160)return 0;
    double best=0;
    for(int k=first;k<=last;k++){
        double aa=0,bb=0,ab=0;
        for(int j=begin;j<end-k;j+=2){
            double a=x[j],b=x[j+k];
            aa+=a*a;bb+=b*b;ab+=a*b;
        }
        if(aa>1.e-4 && bb>1.e-4)best=std::max(best,ab/std::sqrt(aa*bb));
    }
    return best;
}
void recoverVoicedFrames(const std::vector<double>& x,const std::vector<double>& f0,
    const std::vector<double>& time,int fft,Matrix& ap){
    std::vector<int> indices;
    std::vector<double> locations,pitch,weights;
    for(size_t i=1;i+1<f0.size();i++){
        if(f0[i]<=0 || ap.rows[i][0]<.999)continue;
        // Do not re-voice unpitched consonants, isolated detections or breath.
        if(std::abs(f0[i-1]-f0[i])>.09*f0[i] && std::abs(f0[i+1]-f0[i])>.09*f0[i])continue;
        double r=repetition(x.data(),int(x.size()),time[i],f0[i]);
        if(r<=.69)continue;
        double u=std::min(1.,(r-.69)/.205);
        indices.push_back(int(i));locations.push_back(time[i]);pitch.push_back(f0[i]);
        weights.push_back(u*u*(3-2*u));
    }
    if(indices.empty())return;
    // Re-estimate only confirmed frames. Keep D4C's per-frequency noise
    // spectrum rather than replacing it with a synthetic harmonic source.
    int count=int(indices.size()),bins=fft/2+1;
    Matrix recovered(count,bins);
    D4COption option;InitializeD4COption(&option);option.threshold=0;
    D4C(x.data(),int(x.size()),Rate,locations.data(),pitch.data(),count,fft,&option,recovered.rows.data());
    for(int i=0;i<count;i++){
        auto* row=ap.rows[indices[i]];const double w=weights[i];
        for(int k=0;k<bins;k++){
            double a=recovered.rows[i][k];
            if(std::isfinite(a))row[k]=std::sqrt((1-w)*row[k]*row[k]+w*a*a);
        }
    }
}
}

// One packed row = F0 (zero when unvoiced), power spectrum, aperiodicity.
// All buffers belong to the caller. No callbacks into the audio thread.
extern "C" __declspec(dllexport) int AnalyzeVoice(const float* pcm,int count,
    float* packed,int capacity,int fft) noexcept {
    if(!pcm||!packed||count<200||count>Rate*15||!fftValid(fft))return 0;
    try{
        int length=std::max(count,Rate/8);
        int frames=GetSamplesForDIO(Rate,length,FrameMs);
        int bins=fft/2+1,stride=1+2*bins;
        if(frames<3||capacity<frames*stride)return 0;
        std::vector<double> x(length),f0(frames),time(frames),refined(frames);
        for(int i=0;i<count;++i)x[i]=std::isfinite(pcm[i])?std::clamp(double(pcm[i]),-2.,2.):0;
        DioOption dio;InitializeDioOption(&dio);
        dio.speed=4;dio.f0_floor=71;dio.f0_ceil=950;dio.frame_period=FrameMs;
        Dio(x.data(),length,Rate,&dio,time.data(),f0.data());
        StoneMask(x.data(),length,Rate,time.data(),f0.data(),frames,refined.data());
        for(int i=0;i<frames;i++){
            if(!std::isfinite(refined[i])||refined[i]<60||refined[i]>1100)refined[i]=0;
        }
        Matrix power(frames,bins),ap(frames,bins);
        CheapTrickOption ct;InitializeCheapTrickOption(Rate,&ct);
        ct.fft_size=fft;
        CheapTrick(x.data(),length,Rate,time.data(),refined.data(),frames,&ct,power.rows.data());
        D4COption a;InitializeD4COption(&a);
        D4C(x.data(),length,Rate,time.data(),refined.data(),frames,fft,&a,ap.rows.data());
        recoverVoicedFrames(x,refined,time,fft,ap);
        for(int i=0;i<frames;i++){
            float* row=packed+i*stride;
            *row=float(refined[i]);
            for(int k=0;k<bins;k++){
                double p=power.rows[i][k],q=ap.rows[i][k];
                row[1+k]=std::isfinite(p)?float(std::clamp(p,1.e-18,1.e5)):1.e-18f;
                row[1+bins+k]=std::isfinite(q)?float(std::clamp(q,0.0001,1.)):1.f;
            }
        }
        return frames;
    }catch(...){return 0;}
}

extern "C" __declspec(dllexport) int RenderVoice(const float* packed,int sourceCount,int fft,
    const double* positions,const double* hz,int frames,float* pcm,int count) noexcept {
    if(!packed||!positions||!hz||!pcm||!fftValid(fft)||sourceCount<2||sourceCount>3010||
       count<1||count>Rate*16||frames<2||frames>3210||frames*FrameMs*Rate<count*1000)return 0;
    try{
        int bins=fft/2+1,stride=2*bins+1;
        Matrix power(frames,bins),ap(frames,bins);
        std::vector<double> f0(frames),wave(count);
        for(int i=0;i<frames;++i){
            if(!std::isfinite(positions[i])||!std::isfinite(hz[i]))return 0;
            double u=std::clamp(positions[i],0.,sourceCount-1.);
            int j=std::min(sourceCount-2,int(u));double mix=u-j;
            const float* a=packed+j*stride;
            const float* b=a+stride;
            if((mix<.5?a:b)[0]>0)
                f0[i]=std::clamp(hz[i],std::max(40.,double(Rate)/fft+2.),1900.);
            for(int k=0;k<bins;k++){
                int s=1+k,r=1+bins+k;
                power.rows[i][k]=a[s]+mix*(b[s]-a[s]);
                ap.rows[i][k]=a[r]+mix*(b[r]-a[r]);
            }
        }
        Synthesis(f0.data(),frames,power.rows.data(),ap.rows.data(),fft,FrameMs,Rate,count,wave.data());
        for(int i=0;i<count;i++)pcm[i]=std::isfinite(wave[i])?float(std::clamp(wave[i],-4.,4.)):0.f;
        return 1;
    }catch(...){return 0;}
}
