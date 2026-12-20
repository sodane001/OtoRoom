// Local MP4 preview for AI attachments. No network sources, saved frames,
// external decoders or user-controlled output paths. Write to an anonymous pipe.
#include <Windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <wrl/client.h>
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <vector>
#include <io.h>
#include <fcntl.h>

namespace {
using Microsoft::WRL::ComPtr;
using ClockTime=LONGLONG;
constexpr ClockTime second=10000000;
constexpr UINT32 sampleRate=16000;
constexpr UINT32 maxSeconds=20*60;
void require(bool ok){if(!ok)throw E_INVALIDARG;}
void good(HRESULT hr){if(FAILED(hr))throw hr;}
void write(const void* data,size_t count){if(count&&std::fwrite(data,1,count,stdout)!=count)throw E_ABORT;}
void number(UINT32 value){write(&value,sizeof value);}

ComPtr<IMFSourceReader> openMovie(const wchar_t* path)
{
    require(path&&std::wcslen(path)>3&&path[1]==L':'&&path[2]==L'\\'&&!std::wcschr(path+2,L':'));
    ComPtr<IMFByteStream> stream;
    good(MFCreateFile(MF_ACCESSMODE_READ,MF_OPENMODE_FAIL_IF_NOT_EXIST,MF_FILEFLAGS_NONE,path,&stream));
    BYTE head[12];ULONG got=0;
    good(stream->Read(head,sizeof head,&got));
    require(got==sizeof head&&!std::memcmp(head+4,"ftyp",4));
    good(stream->SetCurrentPosition(0));
    ComPtr<IMFAttributes> props;
    good(stream.As(&props));good(props->SetString(MF_BYTESTREAM_CONTENT_TYPE,L"video/mp4"));
    ComPtr<IMFAttributes> options;
    good(MFCreateAttributes(&options,1));
    good(options->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING,TRUE));
    ComPtr<IMFSourceReader> reader;
    good(MFCreateSourceReaderFromByteStream(stream.Get(),options.Get(),&reader));
    return reader;
}

struct Buffer {
    ComPtr<IMFMediaBuffer> buffer;
    BYTE* first=nullptr;
    DWORD length=0;
    explicit Buffer(IMFSample* sample){
        good(sample->ConvertToContiguousBuffer(&buffer));
        good(buffer->Lock(&first,nullptr,&length));
    }
    ~Buffer(){buffer->Unlock();}
};
void select(IMFSourceReader* reader,DWORD stream,REFGUID major,REFGUID subtype){
    good(reader->SetStreamSelection(MF_SOURCE_READER_ALL_STREAMS,FALSE));
    good(reader->SetStreamSelection(stream,TRUE));
    ComPtr<IMFMediaType> desired;
    good(MFCreateMediaType(&desired));
    good(desired->SetGUID(MF_MT_MAJOR_TYPE,major));
    good(desired->SetGUID(MF_MT_SUBTYPE,subtype));
    if(major==MFMediaType_Audio)good(desired->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE,16));
    good(reader->SetCurrentMediaType(stream,nullptr,desired.Get()));
}
ComPtr<IMFSample> next(IMFSourceReader* reader,DWORD stream,ClockTime& time){
    for(int tries=0;tries<1024;tries++){
        DWORD flags=0;
        ComPtr<IMFSample> sample;
        good(reader->ReadSample(stream,0,nullptr,&flags,&time,&sample));
        require(!(flags&MF_SOURCE_READERF_ERROR));
        if(stream==MF_SOURCE_READER_FIRST_AUDIO_STREAM)require(!(flags&MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED));
        if(sample||flags&MF_SOURCE_READERF_ENDOFSTREAM)return sample;
    }
    throw E_FAIL;
}
std::vector<int16_t> audio(const wchar_t* path){
    auto reader=openMovie(path);
    constexpr DWORD stream=MF_SOURCE_READER_FIRST_AUDIO_STREAM;
    ComPtr<IMFMediaType> original;
    HRESULT hr=reader->GetNativeMediaType(stream,0,&original);
    if(hr==MF_E_INVALIDSTREAMNUMBER||hr==MF_E_NO_MORE_TYPES)return {};
    good(hr);
    select(reader.Get(),stream,MFMediaType_Audio,MFAudioFormat_PCM);
    ComPtr<IMFMediaType> format;
    good(reader->GetCurrentMediaType(stream,&format));
    const UINT32 rate=MFGetAttributeUINT32(format.Get(),MF_MT_AUDIO_SAMPLES_PER_SECOND,0);
    const UINT32 channels=MFGetAttributeUINT32(format.Get(),MF_MT_AUDIO_NUM_CHANNELS,0);
    require(rate>=8000&&rate<=384000&&channels>=1&&channels<=16&&
        MFGetAttributeUINT32(format.Get(),MF_MT_AUDIO_BITS_PER_SAMPLE,0)==16);
    std::vector<int16_t> mono;
    // Average each output sample's interval, including fractional input frames.
    // Carry across sample buffers so non-integer rate ratios don't drift.
    int64_t weighted=0;UINT32 phase=0;
    ClockTime time=0;
    while(auto sample=next(reader.Get(),stream,time)){
        Buffer data(sample.Get());
        require(data.length%(channels*2)==0);
        auto pcm=reinterpret_cast<const int16_t*>(data.first);
        for(DWORD n=0;n<data.length/2;n+=channels){
            int sum=0;
            for(UINT32 ch=0;ch<channels;ch++)sum+=pcm[n+ch];
            for(UINT32 remain=sampleRate;remain>0;){
                UINT32 used=std::min(remain,rate-phase);
                weighted+=int64_t(sum)*used;
                phase+=used;remain-=used;
                if(phase==rate){
                    require(mono.size()<(maxSeconds+1)*sampleRate);
                    mono.push_back(int16_t(weighted/(int64_t(rate)*channels)));
                    phase=0;weighted=0;
                }
            }
        }
    }
    // AAC may add a short final padding block.
    if(mono.size()>sampleRate*maxSeconds)mono.resize(sampleRate*maxSeconds);
    return mono;
}

void image(IMFSample* sample,UINT32 w,UINT32 h,LONG stride){
    ComPtr<IMFMediaBuffer> data;
    good(sample->ConvertToContiguousBuffer(&data));
    ComPtr<IMF2DBuffer> plane;
    const UINT32 longest=std::max(w,h);
    const UINT32 width=std::max(1u,w*std::min(640u,longest)/longest);
    const UINT32 height=std::max(1u,h*std::min(640u,longest)/longest);
    std::vector<BYTE> scaled(size_t(width)*height*4);
    BYTE* start=nullptr;DWORD bytes=0;
    bool flat=FAILED(data.As(&plane));
    if(flat)good(data->Lock(&start,nullptr,&bytes));
    else good(plane->Lock2D(&start,&stride));
    const int64_t line=stride<0?-int64_t(stride):stride;
    bool valid=line>=w*4&&line<=1024*1024&&(!flat||line*(h-1)+w*4<=bytes);
    if(valid){
        if(flat&&stride<0)start+=line*(h-1);
        for(UINT32 y=0;y<height;y++){
            const BYTE* row=start+int64_t(y*h/height)*stride;
            for(UINT32 x=0;x<width;x++)
                std::memcpy(&scaled[(y*width+x)*4],row+(x*w/width)*4,4);
        }
    }
    if(flat)data->Unlock();else plane->Unlock2D();
    require(valid);
    number(width);number(height);write(scaled.data(),scaled.size());
}
}

// Output consists of a signature, duration in ms, PCM sample count, signed
// 16-bit mono PCM, then (time in ms, width, height, BGRA) and an end marker.
int readReference(const wchar_t* path)
{
    if(_setmode(_fileno(stdout),_O_BINARY)==-1)return 5;
    auto reader=openMovie(path);
    PROPVARIANT length={};
    good(reader->GetPresentationAttribute(MF_SOURCE_READER_MEDIASOURCE,MF_PD_DURATION,&length));
    auto duration=length.vt==VT_UI8?length.uhVal.QuadPart:0;
    PropVariantClear(&length);
    if(duration>maxSeconds*second)return 6;
    require(duration>0);
    constexpr DWORD stream=MF_SOURCE_READER_FIRST_VIDEO_STREAM;
    select(reader.Get(),stream,MFMediaType_Video,MFVideoFormat_RGB32);
    ComPtr<IMFMediaType> format;
    good(reader->GetCurrentMediaType(stream,&format));
    UINT32 w=0,h=0;
    good(MFGetAttributeSize(format.Get(),MF_MT_FRAME_SIZE,&w,&h));
    require(w>0&&h>0&&w<=8192&&h<=8192&&uint64_t(w)*h<=36000000);
    auto pcm=audio(path);
    number(0x3156524F);number(UINT32(duration/10000));number(UINT32(pcm.size()));
    write(pcm.data(),pcm.size()*2);
    int count=std::clamp(int(duration/second)+1,1,16);
    ClockTime last=-1;
    for(int i=0;i<count;i++){
        ClockTime target=ClockTime(duration)*i/count;
        if(i){
            PROPVARIANT pos={};pos.vt=VT_I8;pos.hVal.QuadPart=target;
            good(reader->SetCurrentPosition(GUID_NULL,pos));
        }
        ClockTime time=0;
        while(auto sample=next(reader.Get(),stream,time)){
            if(time<target||time<=last)continue;
            require(time<=maxSeconds*second+second);
            // H.264 decoders can renegotiate a padded surface on the first frame.
            // Re-read its actual layout before indexing it.
            ComPtr<IMFMediaType> current;
            good(reader->GetCurrentMediaType(stream,&current));
            GUID subtype={};good(current->GetGUID(MF_MT_SUBTYPE,&subtype));
            UINT32 cols=0,rows=0;
            good(MFGetAttributeSize(current.Get(),MF_MT_FRAME_SIZE,&cols,&rows));
            require(subtype==MFVideoFormat_RGB32&&cols>=w&&rows>=h);
            LONG stride=LONG(MFGetAttributeUINT32(current.Get(),MF_MT_DEFAULT_STRIDE,UINT32(-LONG(cols*4))));
            number(UINT32(time/10000));image(sample.Get(),w,h,stride);last=time;break;
        }
    }
    require(last>=0);
    number(UINT32_MAX);
    return std::fflush(stdout)?5:0;
}
