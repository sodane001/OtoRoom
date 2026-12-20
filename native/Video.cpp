// Offline MP3 and MPEG-4 encoder. The parent writes one top-down BGRA picture followed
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
#include <cstring>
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
        MF_OK(t->SetUINT32(MF_MT_AVG_BITRATE,(w*h>=1080*1080?10000000:w*h>=720*720?6000000:3500000)*(fps==60?3:2)/2));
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
static void send(IMFSinkWriter* writer,DWORD stream,int size,i64 start,i64 end,int pad=0)
{
    ComPtr<IMFSample> sample;ComPtr<IMFMediaBuffer> data;
    MF_OK(MFCreateSample(&sample));MF_OK(MFCreateMemoryBuffer(size,&data));
    BYTE* target=nullptr;
    MF_OK(data->Lock(&target,nullptr,nullptr));
    auto n=std::fread(target,1,size-pad,stdin);
    if(pad>0)std::memset(target+size-pad,0,pad);
    MF_OK(data->Unlock());
    if(n!=static_cast<size_t>(size-pad))throw E_ABORT;
    MF_OK(data->SetCurrentLength(size));MF_OK(sample->AddBuffer(data.Get()));
    MF_OK(sample->SetSampleTime(start));MF_OK(sample->SetSampleDuration(end-start));
    MF_OK(writer->WriteSample(stream,sample.Get()));
}
// The audio renderer pipes PCM in blocks. The byte stream is explicit so
// the parent can use a private temporary name until encoding succeeds.
static void encodeMp3(const wchar_t* path,int rate,int channels,int kbps,i64 count)
{
    ComPtr<IMFCollection> types;
    MF_OK(MFTranscodeGetAudioOutputAvailableTypes(MFAudioFormat_MP3,MFT_ENUM_FLAG_ALL,nullptr,&types));
    DWORD size=0;
    MF_OK(types->GetElementCount(&size));
    ComPtr<IMFMediaType> target;
    for(DWORD i=0;i<size;i++){
        ComPtr<IUnknown> entry;
        ComPtr<IMFMediaType> t;
        MF_OK(types->GetElement(i,&entry));
        MF_OK(entry.As(&t));
        if(MFGetAttributeUINT32(t.Get(),MF_MT_AUDIO_SAMPLES_PER_SECOND,0)==UINT32(rate)&&
           MFGetAttributeUINT32(t.Get(),MF_MT_AUDIO_NUM_CHANNELS,0)==UINT32(channels)&&
           MFGetAttributeUINT32(t.Get(),MF_MT_AUDIO_AVG_BYTES_PER_SECOND,0)==UINT32(kbps*125)){
            target=t;break;
        }
    }
    if(!target){
        std::fprintf(stderr,"MP3 profile %d Hz, %d ch, %d kbps not available.\n",rate,channels,kbps);
        throw E_INVALIDARG;
    }
    ComPtr<IMFMediaType> input;
    MF_OK(MFCreateMediaType(&input));
    MF_OK(input->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Audio));
    MF_OK(input->SetGUID(MF_MT_SUBTYPE,MFAudioFormat_PCM));
    MF_OK(input->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS,channels));
    MF_OK(input->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND,rate));
    MF_OK(input->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE,16));
    MF_OK(input->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT,2*channels));
    MF_OK(input->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND,rate*2*channels));
    ComPtr<IMFByteStream> output;
    MF_OK(MFCreateFile(MF_ACCESSMODE_WRITE,MF_OPENMODE_FAIL_IF_EXIST,MF_FILEFLAGS_NONE,path,&output));
    ComPtr<IMFMediaSink> sink;
    MF_OK(MFCreateMP3MediaSink(output.Get(),&sink));
    // The MP3 sink has one fixed stream; configure its existing media type.
    ComPtr<IMFStreamSink> track;
    ComPtr<IMFMediaTypeHandler> typesOut;
    MF_OK(sink->GetStreamSinkByIndex(0,&track));
    MF_OK(track->GetMediaTypeHandler(&typesOut));
    MF_OK(typesOut->SetCurrentMediaType(target.Get()));
    ComPtr<IMFAttributes> attr;
    MF_OK(MFCreateAttributes(&attr,2));
    MF_OK(attr->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING,TRUE));
    ComPtr<IMFSinkWriter> encoder;
    MF_OK(MFCreateSinkWriterFromMediaSink(sink.Get(),attr.Get(),&encoder));
    DWORD stream=0;
    MF_OK(encoder->SetInputMediaType(stream,input.Get(),nullptr));
    MF_OK(encoder->BeginWriting());
    for(i64 at=0;at<count;){
        // A short final PCM packet can be discarded by the encoder.
        // Fold it into the preceding block and pad only sub-block files.
        const i64 block=8192/(2*channels);
        i64 to=count-at<2*block?count:at+block;
        i64 padded=std::max(block,to);
        send(encoder.Get(),stream,int((padded-at)*2*channels),at*10000000/rate,
             padded*10000000/rate,int(padded-to)*2*channels);
        at=to;
    }
    MF_OK(encoder->Finalize());
    encoder.Reset();
    sink->Shutdown();
}
static void encodeVideo(const wchar_t* path,int w,int h,int fps,int frames)
{
    ComPtr<IMFSinkWriter> writer;ComPtr<IMFAttributes> attr;
    MF_OK(MFCreateAttributes(&attr,2));
    MF_OK(attr->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING,TRUE));
    MF_OK(MFCreateSinkWriterFromURL(path,nullptr,attr.Get(),&writer));
    DWORD v=0,a=0;
    MF_OK(writer->AddStream(video(w,h,fps,true).Get(),&v));
    MF_OK(writer->AddStream(sound(true).Get(),&a));
    // Reordered B pictures shift the first presentation timestamp by one
    // video frame in the MF MP4 sink. Keep PCM timing unchanged and request
    // in-order pictures on just the H.264 encoder (retain AVC Main).
    ComPtr<IMFAttributes> motion;
    MF_OK(MFCreateAttributes(&motion,1));
    MF_OK(motion->SetUINT32(MF_LOW_LATENCY,TRUE));
    auto source=video(w,h,fps,false);
    HRESULT hr=writer->SetInputMediaType(v,source.Get(),motion.Get());
    if(FAILED(hr))MF_OK(writer->SetInputMediaType(v,source.Get(),nullptr));
    MF_OK(writer->SetInputMediaType(a,sound(false).Get(),nullptr));
    MF_OK(writer->BeginWriting());
    for(i64 i=0;i<frames;i++){
        i64 from=i*Hz/fps,to=(i+1)*Hz/fps;
        send(writer.Get(),v,w*h*4,i*10000000/fps,(i+1)*10000000/fps);
        send(writer.Get(),a,static_cast<int>((to-from)*4),from*10000000/Hz,to*10000000/Hz);
    }
    MF_OK(writer->Finalize());
}
int readReference(const wchar_t* path);
int wmain(int argc,wchar_t** argv)
{
    const bool mp3=argc==7&&std::wcscmp(argv[1],L"--mp3")==0;
    const bool read=argc==3&&std::wcscmp(argv[1],L"--read-reference")==0;
    if(!read&&!mp3&&argc!=6)return 2;
    _setmode(_fileno(stdin),_O_BINARY);
    if(FAILED(CoInitializeEx(nullptr,COINIT_MULTITHREADED)))return 3;
    if(FAILED(MFStartup(MF_VERSION))){CoUninitialize();return 4;}
    int result=0;
    try {
        if(read)result=readReference(argv[2]);
        else if(mp3){
            int rate=_wtoi(argv[3]),channels=_wtoi(argv[4]),kbps=_wtoi(argv[5]);
            i64 samples=_wtoi64(argv[6]);
            if((rate!=44100&&rate!=48000)||(channels!=1&&channels!=2)||
               kbps<32||kbps>320||samples<1||samples>5000000000LL)result=2;
            else encodeMp3(argv[2],rate,channels,kbps,samples);
        }else{
            int w=_wtoi(argv[2]),h=_wtoi(argv[3]),fps=_wtoi(argv[4]),frames=_wtoi(argv[5]);
            bool wide=(w==960||w==1280||w==1920)&&h==w*9/16;
            bool tall=(h==960||h==1280||h==1920)&&w==h*9/16;
            bool square=w==h&&(w==540||w==720||w==1080);
            if((!wide&&!tall&&!square)||(fps!=24&&fps!=30&&fps!=60)||frames<1)result=2;
            else encodeVideo(argv[1],w,h,fps,frames);
        }
    } catch(...) { result=5; }
    MFShutdown();CoUninitialize();
    return result;
}
