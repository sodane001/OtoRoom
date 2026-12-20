using System.Text.Json.Serialization;
namespace OtoRoom;

// In is always the lower frame number of the source interval [In, In+Frames).
// All commands which move an edge use playback coordinates, including in reverse.
public sealed partial class AudioClip
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Reverse {get;set;}
    internal PitchPlayback? PreparePitch()=>Correction is {Audible:true} c?new(this,c):null;
    internal int Headroom=>Reverse?Source.Frames-In-Frames:In;
    internal int AvailableLength=>Reverse?In+Frames:Source.Frames-In;
    internal int SourceFrame(int local)=>In+(Reverse?Frames-1-local:local);
    internal float Peak(int from,int until)=>Reverse?Source.Peak(In+Frames-until,In+Frames-from):Source.Peak(In+from,In+until);
    internal void CropFrom(AudioClip original,int left,int count)
    {
        In=original.In+(original.Reverse?original.Frames-left-count:left);
        Frames=count;
    }
    internal void SetLength(int count)=>CropFrom(this,0,count);

    // A cut can start halfway through a ramp. Store elapsed frames rather
    // than rounding the remaining duration to milliseconds after each cut.
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    internal int FadeInOffset {get;private set;}
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    internal int FadeOutOffset {get;private set;}
    int AttackFrames=>(int)(FadeIn*44.1);
    int ReleaseFrames=>(int)(FadeOut*44.1);
    internal bool ValidFades=>FadeIn is >=0 and <=10000&&FadeOut is >=0 and <=10000&&
        FadeInOffset>=0&&FadeInOffset<=AttackFrames&&FadeOutOffset>=0&&FadeOutOffset<=ReleaseFrames;
    internal void SetFade(bool incoming,int ms)
    {
        if(incoming){FadeIn=ms;FadeInOffset=0;}
        else{FadeOut=ms;FadeOutOffset=0;}
    }
    internal void SlicePlayback(int start,int count)
    {
        int tail=Frames-start-count;
        if(start<0||count<=0||tail<0)throw new ArgumentOutOfRangeException(nameof(count));
        FadeInOffset+=start;FadeOutOffset+=tail;
        if(FadeInOffset>=AttackFrames)SetFade(true,0);
        if(FadeOutOffset>=ReleaseFrames)SetFade(false,0);
        CropFrom(this,start,count);
    }
    internal float FadedGain(int local,float gain)
    {
        int a=local+FadeInOffset,b=Frames-1-local+FadeOutOffset;
        if(a<AttackFrames)gain*=a/(float)AttackFrames;
        if(b<ReleaseFrames)gain*=b/(float)ReleaseFrames;
        return gain;
    }
}

// Adaptor for the time-varying pitch lane. It sees playback order even
// when looking ahead to attacks or interpolating across decoded pages.
internal sealed class ClipSamples
{
    readonly AudioAsset asset;
    readonly int flip;
    readonly SingerPitch? pitch;
    readonly PitchPlayback? reader;
    readonly (int Key,int L,int R)[]? cache;
    internal ClipSamples(AudioClip clip)
    {
        pitch=clip.Correction;reader=clip.PreparePitch();
        if(reader!=null)cache=new (int,int,int)[8192];
        asset=clip.Source;flip=clip.Reverse?2*clip.In+clip.Frames-1:-1;
    }
    internal bool Matches(AudioClip c)=>pitch==c.Correction&&asset==c.Source&&c.Reverse==(flip>=0);
    internal (int L,int R) Stereo16(int index)
    {
        if(flip>=0)index=flip-index;
        if(reader==null)return asset.Stereo16(index);
        // The sinc filter and transient matcher revisit the same neighbours.
        ref var slot=ref cache![index&8191];
        if(slot.Key!=index+1){
            var pair=reader.Read(index);
            slot=(index+1,pair.L,pair.R);
        }
        return(slot.L,slot.R);
    }
    internal short[]? Contiguous(int first,int count,out int offset)
    {
        if(flip>=0||reader!=null){offset=0;return null;}
        return asset.Contiguous(first,count,out offset);
    }
}

public partial class Studio
{
    internal void ToggleReverse()
    {
        if(ClipSelection is not {} clip)return;
        Edit(()=>clip.Reverse=!clip.Reverse);
        Status(clip.Reverse?"このクリップを逆再生します。":"通常の再生方向に戻しました。");
    }
}
