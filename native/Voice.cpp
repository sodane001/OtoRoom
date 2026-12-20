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
// A lost 5 ms F0 estimate in the interior of a vowel can become a long
// aperiodic burst after stretching. DIO sometimes reports a subharmonic for
// several frames on the way to that dropout. Test the waveform itself before
// replacing a run. Two directions let the steady vowel after a plosive guide
// the attack without filling the preceding unvoiced consonant.
struct Cycle {
    double hz=0,quality=0;
};
Cycle localCycle(const std::vector<double>& x,double time,double guide){
    int at=int(std::round(time*Rate)),n=int(x.size());
    int first=int(std::floor(Rate/guide*.943)),last=int(std::ceil(Rate/guide*1.062));
    int radius=std::max(545,2*last);
    if(at-radius<0 || at+radius>=n)return {};
    auto match=[&](int lag){
        double xx=0,yy=0,xy=0;
        for(int j=at-radius;j<at+radius-lag;j+=2){
            double a=x[j],b=x[j+lag];xx+=a*a;yy+=b*b;xy+=a*b;
        }
        return std::min(xx,yy)<.002?0.:2.*xy/(xx+yy);
    };
    double high=0;int peak=first;
    for(int lag=first;lag<=last;lag++){
        double c=match(lag);
        if(c>high){high=c;peak=lag;}
    }
    if(peak==first || peak==last || high<.80)return {};
    double a=match(peak-1),b=match(peak+1);
    double fine=std::clamp(.5*(b-a)/std::max(1.e-10,2*high-a-b),-.5,.5);
    return {Rate/(peak+fine),high};
}
bool longerPattern(const std::vector<double>& x,int at,double fast,int multiple);
void repairPitchGaps(const std::vector<double>& x,const std::vector<double>& time,
                     std::vector<double>& f0){
    int n=int(f0.size());
    std::vector<Cycle> repair(n);
    for(int step:{1,-1}){
        int start=step>0?1:n-2;
        int streak=0,extension=0;
        double guide=0;
        for(int i=start;i>0&&i<n-1;i+=step){
            double value=f0[i];
            if(value>0 && (guide<=0 || std::abs(value-guide)<.072*guide)){
                guide=guide>0?.75*value+.25*guide:value;
                streak++;extension=0;
                continue;
            }
            if(streak>=3 && guide>=65 && guide<=1000){
                auto candidate=localCycle(x,time[i],guide);
                // Long extensions require stronger evidence at every step.
                // A time limit alone can cut a continuous vowel mid-cycle.
                if(candidate.quality>=(extension<48?.82:.92)){
                    double old=value>0?repetition(x.data(),int(x.size()),time[i],value):0;
                    // Two periods also correlate well with a pitched sample.
                    // Never halve a credible F0. Prefer the shorter period only
                    // when the signal reproduces it nearly perfectly.
                    double ratio=value>0?candidate.hz/value:0;
                    bool harmonic=ratio>1.85 && ratio<4.15 && std::abs(ratio-std::round(ratio))<.07;
                    bool shorter=harmonic && candidate.quality>.942 && candidate.quality+.051>=old && !longerPattern(x,int(std::round(time[i]*Rate)),candidate.hz,int(std::round(ratio)));
                    if(value==0 || shorter || (old<.78 && candidate.quality>old+.09)){
                        auto prior=repair[i];
                        // If both neighbours agree on the waveform but one
                        // counts every second pulse, keep the shorter cycle.
                        auto fast=candidate.hz>prior.hz?candidate:prior;
                        auto slow=candidate.hz>prior.hz?prior:candidate;
                        double multiple=slow.hz>0?fast.hz/slow.hz:0;
                        if(multiple>1.85 && multiple<4.15 && std::abs(multiple-std::round(multiple))<.07 &&
                            fast.quality>.94 && fast.quality+.04>=slow.quality)repair[i]=fast;
                        else if(candidate.quality>prior.quality)repair[i]=candidate;
                        guide=candidate.hz;extension++;continue;
                    }
                }
            }
            guide=value;streak=value>0?1:0;extension=0;
        }
    }
    for(int i=1;i<n-1;i++)if(repair[i].hz>0)f0[i]=repair[i].hz;
}
// Detect a consistent low component which a faster period would erase.
// Average cycles before testing so breath and surface noise do not count.
bool longerPattern(const std::vector<double>& x,int at,double fast,int multiple){
    constexpr int slices=32,cycles=10;
    constexpr int maxMultiple=5;
    const double step=Rate/(fast*slices);
    int width=slices*multiple;
    if(width>slices*maxMultiple)return false;
    double start=at-.5*cycles*width*step;
    if(x.size()<cycles*width*step+2)return true;
    start=std::clamp(start,0.,x.size()-cycles*width*step-2);
    double energy=0;
    double folded[slices*maxMultiple]={};
    for(int k=0;k<cycles*width;k++){
        double pos=start+k*step;
        int i=int(pos);
        double v=x[i]+(x[i+1]-x[i])*(pos-i);
        double phase=(2*k+1.)/(cycles*width)-1;
        double w=(1-phase*phase);
        w*=w*1.875/cycles;
        folded[k%width]+=v*w;
        energy+=v*v*w;
    }
    double residual=0;
    for(int i=0;i<slices;i++){
        double average=0;
        for(int k=i;k<width;k+=slices)average+=folded[k]/multiple;
        for(int k=i;k<width;k+=slices){
            double odd=folded[k]-average;residual+=odd*odd;
        }
    }
    return residual>energy*.006;
}
// Compare the estimated period with actual pulse spacing. A weak
// fundamental can make a harmonic or a subharmonic look deceptively steady.
Cycle independentCycle(const std::vector<double>& x,int at,double guess){
    constexpr int width=704,lo=46,hi=620;
    if(at<width||at+width>=int(x.size()))return {};
    auto match=[&](int lag){
        double aa=0,bb=0,ab=0;
        for(int j=at-width;j<at+width-lag;j+=3){
            double a=x[j],b=x[j+lag];aa+=a*a;bb+=b*b;ab+=a*b;
        }
        return std::min(aa,bb)<.002?0.:2.*ab/(aa+bb);
    };
    auto lookup=[&](int first,int last,int step){
        int peak=0;double best=0;
        for(int k=first;k<=last;k+=step){
            double q=match(k);
            if(q>best){peak=k;best=q;}
        }
        if(!peak)return Cycle{};
        if(step>1){
            double left=match(peak-1),right=match(peak+1);
            if(left>best&&left>=right){peak--;best=left;}
            else if(right>best){peak++;best=right;}
        }
        double a=match(peak-1),b=match(peak+1);
        double fine=std::clamp(.5*(b-a)/std::max(1.e-10,2*best-a-b),-.5,.5);
        return Cycle{Rate/(peak+fine),best};
    };
    int lag=guess>0?int(std::round(Rate/guess)):120;
    int d=std::max(2,lag/55);
    auto original=guess>0?lookup(lag-d,lag+d,1):Cycle{};
    Cycle candidate{};
    if(original.quality<.83){
        candidate=lookup(lo,hi,2);
        if(candidate.quality<.855 || candidate.quality<original.quality+.08)return {};
    }else candidate=original;
    // A real cycle repeats at every integer multiple. Prefer the shortest
    // credible period when the longer match adds very little information.
    double base=Rate/candidate.hz;
    if(base*2<hi&&candidate.quality>.845&&candidate.quality<.992&&
       20*base+2<x.size()){
        int across=int(std::round(base*2));
        auto longer=lookup(across-3,across+3,1);
        if(longer.quality>.95&&longer.quality>candidate.quality+.009&&longerPattern(x,at,candidate.hz,2))
            return longer;
    }
    for(int m=std::min(5,int(base/lo));m>=2;m--){
        int atLag=int(std::round(base/m));
        auto shorter=lookup(atLag-2,atLag+2,1);
        if(shorter.quality>=.889&&shorter.quality+.051>=candidate.quality){
            if(longerPattern(x,at,shorter.hz,m))continue;
            candidate=shorter;break;
        }
    }
    return candidate;
}
void recheckPitch(const std::vector<double>& x,const std::vector<double>& time,std::vector<double>& pitch){
    int n=int(pitch.size());
    std::vector<Cycle> candidates(n);
    const auto original=pitch;
    bool noFundamental=std::count_if(pitch.begin(),pitch.end(),[](double v){return v>0;})*8<n;
    for(int j=2;j<n-2;j++){
        if(pitch[j]<=0&&!noFundamental)continue;
        auto best=independentCycle(x,int(std::round(time[j]*Rate)),pitch[j]);
        if(best.hz>68&&best.hz<970)candidates[j]=best;
    }
    for(int j=2;j<n-2;j++){
        auto target=candidates[j];
        if(target.quality<.855||std::abs(target.hz-pitch[j])<.06*pitch[j])continue;
        int agree=0;
        for(int k=std::max(0,j-3);k<=std::min(n-1,j+3);k++)
            if(std::abs(target.hz-candidates[k].hz)<.065*target.hz)agree++;
        // A subharmonic from a bright vowel can correlate for several
        // frames. Lower an otherwise stable pitch only with sustained
        // evidence or an adjacent section already at the proposed pitch.
        if(pitch[j]>0&&target.hz<pitch[j]*.72){
            int run=1;bool anchor=false;
            for(int step:{-1,1}){
                for(int k=j+step; k>0&&k<n-1&&std::abs(k-j)<=14;k+=step){
                    if(std::abs(original[k]-target.hz)<.085*target.hz){anchor=true;break;}
                    if(std::abs(candidates[k].hz-target.hz)>.075*target.hz)break;
                    run++;
                }
            }
            if(!anchor&&run<14)continue;
        }
        if(agree>=3&&pitch[j]>0)pitch[j]=target.hz;
        else if(agree>=7&&target.quality>.96&&target.hz<690)pitch[j]=target.hz;
    }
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

// When the pitch sits well above a recorded vowel's lowest resonance,
// the harmonic grid can miss it entirely. Gently open the vowel around
// its first partial in proportion to the recorded low-band energy.
static void supportVowel(double* power,int fft,double hz,double confidence,double air){
    if(hz<=415.||confidence<=0.)return;
    double perBin=double(Rate)/fft;
    double center=hz/perBin;
    int at=int(center);
    double primary=power[at]+(center-at)*(power[at+1]-power[at]);
    double low=0.;
    for(int k=2;k<=std::min(at,int(850./perBin));k++)low=std::max(low,power[k]);
    double u=std::clamp((hz-415.)/250.,0.,1.);
    // As partials spread, less spectral density is needed at each one.
    // The noise component still uses the whole band, so allow a little
    // more room for the first partial when singing with breath.
    double missing=low*(39.+68.*air)/hz-primary;
    if(missing<=0.)return;
    double weight=confidence*u*u*(3.-2.*u);
    double width=std::max(158.,hz*.29)/perBin;
    int end=std::min(fft/2,int(center+width));
    for(int k=std::max(1,int(center-width)+1);k<=end;k++){
        double x=(k-center)/width;
        double shape=1.-x*x;
        power[k]+=weight*missing*shape*shape;
    }
}

// Analysis-only path for recorded vocal clips. The host submits overlapping
// blocks (the outer context is discarded) so even a long take can be
// cancelled. No spectral envelope or synthesis model is needed here.
extern "C" __declspec(dllexport) int MeasureSinger(const float* pcm,int count,
    float* hz,int capacity) noexcept {
    if(!pcm||!hz||count<200||count>Rate*15)return 0;
    try {
        constexpr int stride=Rate/100;
        int length=std::max(count,Rate/8);
        int frames=GetSamplesForDIO(Rate,length,FrameMs);
        int result=(count+stride-1)/stride;
        if(capacity<result||frames<3)return 0;
        std::vector<double> x(length),f0(frames),time(frames),refined(frames);
        double dc=0;
        for(int i=0;i<count;i++){
            double v=std::isfinite(pcm[i])?std::clamp(double(pcm[i]),-2.,2.):0;
            dc+=.003*(v-dc);
            x[i]=v-dc;
        }
        DioOption dio;InitializeDioOption(&dio);
        dio.speed=4;dio.f0_floor=64;dio.f0_ceil=1080;dio.frame_period=FrameMs;
        Dio(x.data(),length,Rate,&dio,time.data(),f0.data());
        StoneMask(x.data(),length,Rate,time.data(),f0.data(),frames,refined.data());
        for(auto& v:refined)if(!std::isfinite(v)||v<61||v>1100)v=0;
        recheckPitch(x,time,refined);
        repairPitchGaps(x,time,refined);
        for(int i=0;i<result;i++){
            int j=std::min(2*i+1,frames-1);
            double f=refined[j];
            // DIO can mistake a consonant transient for one pitched frame.
            // Require periodic energy in the source before shifting it.
            if(f>0){
                auto cycle=localCycle(x,time[j],f);
                if(cycle.quality>.93)f=cycle.hz;
                else if(repetition(x.data(),length,time[j],f)<.56)f=0;
            }
            hz[i]=float(f);
        }
        return result;
    }catch(...){return 0;}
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
        recheckPitch(x,time,refined);
        repairPitchGaps(x,time,refined);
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

extern "C" __declspec(dllexport) int RenderStyledVoice(const float* packed,int sourceCount,int fft,
    const double* positions,const double* hz,int frames,float* pcm,int count,const double* air,const double* tract) noexcept {
    if(!packed||!positions||!hz||!pcm||!fftValid(fft)||sourceCount<2||sourceCount>3010||
       count<1||count>Rate*16||frames<2||frames>3210||frames*FrameMs*Rate<count*1000)return 0;
    try{
        int bins=fft/2+1,stride=2*bins+1;
        Matrix power(frames,bins),ap(frames,bins);
        std::vector<double> f0(frames),wave(count);
        // Move the resonances of a voiced vowel without moving the singer's
        // fundamental or transposing a fricative. Taper at both edges so
        // the spectral interpolation never reaches outside the recorded bins.
        std::vector<double> warp(bins);
        if(tract)for(int k=1;k<bins;k++){
            double f=double(k)*Rate/fft;
            double v=f*f/(f*f+320.*320.);
            double cut=std::clamp((7600.-f)/2900.,0.,1.);
            warp[k]=v*k*cut*cut*(3.-2.*cut);
        }
        for(int i=0;i<frames;++i){
            if(!std::isfinite(positions[i])||!std::isfinite(hz[i]))return 0;
            double u=std::clamp(positions[i],0.,sourceCount-1.);
            int j=std::min(sourceCount-2,int(u));double mix=u-j;
            const float* a=packed+j*stride;
            const float* b=a+stride;
            if((mix<.5?a:b)[0]>0)
                f0[i]=std::clamp(hz[i],std::max(40.,double(Rate)/fft+2.),1900.);
            // Unvoiced consonants and silence already have their own excitation.
            double amount=air&&f0[i]>0&&std::isfinite(air[i])?std::clamp(air[i],0.,1.):0.;
            double voiced=std::clamp((.94-a[1+bins]-(b[1+bins]-a[1+bins])*mix)*1.4,0.,1.);
            double openness=tract&&f0[i]>0&&std::isfinite(tract[i])?std::clamp(tract[i],-.07,.07)*voiced:0.;
            // Shape noise only inside the voiced portion of the take. Keep
            // the lowest partials clear enough to follow a sung whisper at
            // high pitches, leaving turbulence to the higher harmonics.
            amount*=voiced;
            double knee=std::max(1160.,f0[i]*2.80);
            double drive=amount*(.30+.70*amount);
            for(int k=0;k<bins;k++){
                int s=1+k,r=1+bins+k;
                if(openness!=0&&warp[k]>0){
                    double pos=std::clamp(k-warp[k]*openness,0.,bins-1.);
                    int first=std::min(int(pos),bins-2);double f=pos-first;
                    double left=a[first+1]+mix*(b[first+1]-a[first+1]);
                    double right=a[first+2]+mix*(b[first+2]-a[first+2]);
                    power.rows[i][k]=(left+f*(right-left))*(1.-openness);
                }else power.rows[i][k]=a[s]+mix*(b[s]-a[s]);
                double q=a[r]+mix*(b[r]-a[r]);
                if(drive>0){
                    double f=double(k)*Rate/fft;
                    double upper=f*f/(f*f+knee*knee);
                    double tilt=f*f/(f*f+2480.*2480.);
                    double share=drive*(.095+.88*upper);
                    power.rows[i][k]*=1.-amount*(.21*(1.-upper)+.82*tilt);
                    q=std::sqrt(q*q+(1.-q*q)*share);
                }
                ap.rows[i][k]=q;
            }
            if(tract||air)supportVowel(power.rows[i],fft,f0[i],voiced,amount);
        }
        Synthesis(f0.data(),frames,power.rows.data(),ap.rows.data(),fft,FrameMs,Rate,count,wave.data());
        for(int i=0;i<count;i++)pcm[i]=std::isfinite(wave[i])?float(std::clamp(wave[i],-4.,4.)):0.f;
        return 1;
    }catch(...){return 0;}
}

// Keep the original entry points for older clients and dry voice tests.
extern "C" __declspec(dllexport) int RenderExpressiveVoice(const float* packed,int sourceCount,int fft,
    const double* positions,const double* hz,int frames,float* pcm,int count,const double* air) noexcept {
    return RenderStyledVoice(packed,sourceCount,fft,positions,hz,frames,pcm,count,air,nullptr);
}

extern "C" __declspec(dllexport) int RenderVoice(const float* packed,int sourceCount,int fft,
    const double* positions,const double* hz,int frames,float* pcm,int count) noexcept {
    return RenderExpressiveVoice(packed,sourceCount,fft,positions,hz,frames,pcm,count,nullptr);
}
