// Offline MPEG-4 muxer. The parent writes one top-down BGRA picture followed
// by its share of interleaved 44.1 kHz PCM to stdin. All clocks use integer
// frame counts so non-integral samples per frame never accumulate drift.
#include <Windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <cstdio>
#include <algorithm>
#include <cstdint>
#include <cwchar>
#include <io.h>
#include <fcntl.h>
#include <vector>
using Microsoft::WRL::ComPtr;
using i64=long long;
static void check(HRESULT hr,int line) {
    if(FAILED(hr)){ std::fprintf(stderr,"Media Foundation %08lX (%d)\n",static_cast<unsigned long>(hr),line); throw hr; }
}
#define MF_OK(x) check((x),__LINE__)
constexpr i64 Hz=44100;
static ComPtr<IMFMediaType> video(int w,int h,int fps,bool out)
{
    ComPtr<IMFMediaType> t;
    MF_OK(MFCreateMediaType(&t));
    MF_OK(t->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video));
    MF_OK(t->SetGUID(MF_MT_SUBTYPE,out?MFVideoFormat_H264:MFVideoFormat_RGB32));
    MF_OK(t->SetUINT32(MF_MT_INTERLACE_MODE,MFVideoInterlace_Progressive));
    MF_OK(MFSetAttributeSize(t.Get(),MF_MT_FRAME_SIZE,w,h));
    MF_OK(MFSetAttributeRatio(t.Get(),MF_MT_FRAME_RATE,fps,1));
    MF_OK(MFSetAttributeRatio(t.Get(),MF_MT_PIXEL_ASPECT_RATIO,1,1));
    if(out){
        MF_OK(t->SetUINT32(MF_MT_AVG_BITRATE,(w==1920?10000000:w==1280?6000000:3500000)*(fps==60?3:2)/2));
        MF_OK(t->SetUINT32(MF_MT_MPEG2_PROFILE,77)); // AVC Main
    } else {
        MF_OK(t->SetUINT32(MF_MT_DEFAULT_STRIDE,w*4));
        MF_OK(t->SetUINT32(MF_MT_FIXED_SIZE_SAMPLES,1));
        MF_OK(t->SetUINT32(MF_MT_SAMPLE_SIZE,w*h*4));
    }
    return t;
}
static ComPtr<IMFMediaType> sound(bool out)
{
    ComPtr<IMFMediaType> t;
    MF_OK(MFCreateMediaType(&t));
    MF_OK(t->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Audio));
    MF_OK(t->SetGUID(MF_MT_SUBTYPE,out?MFAudioFormat_AAC:MFAudioFormat_PCM));
    MF_OK(t->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS,2));
    MF_OK(t->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND,Hz));
    MF_OK(t->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE,16));
    MF_OK(t->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND,out?24000:Hz*4));
    if(!out)MF_OK(t->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT,4));
    return t;
}
static void send(IMFSinkWriter* writer,DWORD stream,int size,i64 start,i64 end)
{
    ComPtr<IMFSample> sample;ComPtr<IMFMediaBuffer> data;
    MF_OK(MFCreateSample(&sample));MF_OK(MFCreateMemoryBuffer(size,&data));
    BYTE* target=nullptr;
    MF_OK(data->Lock(&target,nullptr,nullptr));
    auto n=std::fread(target,1,size,stdin);
    MF_OK(data->Unlock());
    if(n!=static_cast<size_t>(size))throw E_ABORT;
    MF_OK(data->SetCurrentLength(size));MF_OK(sample->AddBuffer(data.Get()));
    MF_OK(sample->SetSampleTime(start));MF_OK(sample->SetSampleDuration(end-start));
    MF_OK(writer->WriteSample(stream,sample.Get()));
}
int wmain(int argc,wchar_t** argv)
{
    if(argc!=6)return 2;
    int w=_wtoi(argv[2]),h=_wtoi(argv[3]),fps=_wtoi(argv[4]),frames=_wtoi(argv[5]);
    if((w!=960&&w!=1280&&w!=1920)||h!=w*9/16||(fps!=24&&fps!=30&&fps!=60)||frames<1)return 2;
    _setmode(_fileno(stdin),_O_BINARY);
    if(FAILED(CoInitializeEx(nullptr,COINIT_MULTITHREADED)))return 3;
    if(FAILED(MFStartup(MF_VERSION)))return 4;
    int result=0;
    try {
        ComPtr<IMFSinkWriter> writer;ComPtr<IMFAttributes> attr;
        MF_OK(MFCreateAttributes(&attr,2));
        MF_OK(attr->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING,TRUE));
        MF_OK(MFCreateSinkWriterFromURL(argv[1],nullptr,attr.Get(),&writer));
        DWORD v=0,a=0;
        MF_OK(writer->AddStream(video(w,h,fps,true).Get(),&v));
        MF_OK(writer->AddStream(sound(true).Get(),&a));
        MF_OK(writer->SetInputMediaType(v,video(w,h,fps,false).Get(),nullptr));
        MF_OK(writer->SetInputMediaType(a,sound(false).Get(),nullptr));
        MF_OK(writer->BeginWriting());
        for(i64 i=0;i<frames;i++){
            i64 from=i*Hz/fps,to=(i+1)*Hz/fps;
            send(writer.Get(),v,w*h*4,i*10000000/fps,(i+1)*10000000/fps);
            send(writer.Get(),a,static_cast<int>((to-from)*4),from*10000000/Hz,to*10000000/Hz);
        }
        MF_OK(writer->Finalize());
    } catch(...) { result=5; }
    MFShutdown();CoUninitialize();
    return result;
}
