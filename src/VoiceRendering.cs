using System.Runtime.InteropServices;
using static System.Math;
namespace OtoRoom;

// One analysis per recorded alias, one waveform per actual pitch/timing curve.
// A change to volume, pan, effects or selection does not reanalyse the voice.
// Parallel requests for a common syllable share the same pending calculation.
internal sealed class VoiceCache<TKey,TValue>(int limit,Func<TValue,int> weight) where TKey:notnull
{
    sealed class Entry(TKey key,Func<TValue> render)
    {
        internal readonly Lazy<TValue> Value=new(render);
        internal readonly LinkedListNode<TKey> Node=new(key);
        internal int Size;
    }
    readonly LinkedList<TKey> recent=[];
    readonly Dictionary<TKey,Entry> cache=[];
    long size;
    public TValue Get(TKey key,Func<TValue> render)
    {
        Entry entry;
        lock(cache){
            if(!cache.TryGetValue(key,out entry!))cache[key]=entry=new(key,render);
            if(entry.Size!=0){recent.Remove(entry.Node);recent.AddLast(entry.Node);}
        }
        try{
            var result=entry.Value.Value;
            lock(cache)if(entry.Size==0&&cache.GetValueOrDefault(key)==entry){
                entry.Size=Max(256,weight(result));size+=entry.Size;recent.AddLast(entry.Node);
                while(size>limit&&recent.First is {} old){
                    size-=cache[old.Value].Size;cache.Remove(old.Value);recent.RemoveFirst();
                }
            }
            return result;
        }catch{
            lock(cache)if(cache.GetValueOrDefault(key)==entry)cache.Remove(key);
            throw;
        }
    }
}

internal readonly record struct TakeKey(VoiceAlias? Alias,long Stamp,VocalTake? Generated,int InitialLead=-1)
{
    public int Pre=>InitialLead>=0?InitialLead:Generated?.Pre??Max(0,VocalTake.Ms(Alias!.Pre));
    public int Overlap=>InitialLead>=0?Min(Pre,Clamp(Pre*15/100,VocalTake.Ms(3),VocalTake.Ms(12))):Generated?.Overlap??VocalTake.Ms(Alias!.Overlap);
    public TakeKey Analysis=>InitialLead<0?this:this with{InitialLead=-1};
    public static TakeKey From(VoiceAlias a,string lyric)
    {
        long stamp=File.GetLastWriteTimeUtc(a.File).Ticks;
        return a.AlternateVowel?new(a with{AlternateVowel=false},stamp,null,VocalReading.InitialLead(a,lyric)):new(a,stamp,null);
    }
}
internal readonly record struct RenderKey(TakeKey Take,VoiceCurve Curve,int Early,bool Joined,bool Sustain=false,TakeKey? Outgoing=null);

internal sealed partial class VocalTake
{
    const int Rate=Synth.Rate;
    const double Step=Rate*.005;
    const string Native="OtoRoom.Voice.dll";
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    static extern int AnalyzeVoice([In]float[] pcm,int count,[Out]float[] packed,int capacity,int fft);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    static extern int RenderStyledVoice([In]float[] packed,int sourceCount,int fft,[In]double[] positions,
        [In]double[] hz,int frames,[Out]float[] pcm,int count,[In]double[]? air,[In]double[]? tract);

    static readonly VoiceCache<TakeKey,VocalTake> takes=new(144*1024*1024,t=>4*(t.wave.Length+t.packed.Length));
    static readonly VoiceCache<RenderKey,(float[] Wave,VocalOnset Onset,VowelPath? Trace)> clips=new(72*1024*1024,t=>4*t.Wave.Length);
    static readonly Dictionary<string,VocalTake> demo=[];
    internal static int Ms(double value)=>(int)Round(value*Rate/1000);
    internal readonly int Pre,Overlap;
    readonly int fixedAt,period,fft,frames,tail;
    readonly float[] wave,packed=[];
    readonly VocalOnset onset;
    readonly VocalFeatures? features;
    VocalTake(float[] wave,int fixedTime,int pre,int overlap,int period=0)
    {
        this.wave=wave;this.period=period;
        Pre=Clamp(pre,0,wave.Length-1);Overlap=Clamp(overlap,-Rate,Pre);
        fixedAt=Clamp(fixedTime,Pre,wave.Length-1);
        if(period!=0)return; // The built-in demonstration has a known periodic source.
        fft=1024;
        (packed,frames)=Analyze(wave,fft);
        int low=0,voiced=0;
        for(int i=0;i<frames;i++){
            float f=packed[i*(fft+3)];
            if(f>0){voiced++;if(f<145)low++;}
        }
        if(low>voiced/4){
            fft=2048;
            (packed,frames)=Analyze(wave,fft);
        }
        // Avoid stretching the breath/silence at the end of an otherwise voiced take.
        int end=wave.Length-1;
        if(voiced>=6){
            for(int i=frames-1;i>=1;i--)if(packed[i*(fft+3)]>0&&packed[(i-1)*(fft+3)]>0){
                end=Min(end,(int)(i*Step));break;
            }
        }
        tail=Clamp(end-Min(Ms(45),Max(0,end-fixedAt)/5),fixedAt,wave.Length-1);
        onset=VocalOnset.Measure(packed,fft+3,Pre,fixedAt,tail);
        features=new(packed,frames,fft,Pre,fixedAt,tail);
    }
    static (float[],int) Analyze(float[] pcm,int size)
    {
        var data=new float[(size+3)*(2+(int)Ceiling(Max(pcm.Length,Rate/8)/Step))];
        int count=AnalyzeVoice(pcm,pcm.Length,data,data.Length,size);
        if(count<2)throw new InvalidDataException("歌声の原音を分析できませんでした。");
        return (data,count);
    }
    static VocalTake Read(VoiceAlias alias)
    {
        var asset=AudioAsset.Read(alias.File,default,64L*1024*1024);
        int offset=Max(0,Ms(alias.Offset)),cut=Ms(alias.Cutoff);
        int length=Min(Rate*15,Min(asset.Frames-offset,cut<0?-cut:asset.Frames-cut-offset));
        if(length<200)throw new InvalidDataException("原音の有効範囲が短すぎます。");
        var clip=AudioClip.Create(asset,alias.Alias);clip.In=offset;clip.Frames=length;
        float[] both=new float[length*2],wave=new float[length];
        asset.Mix(clip,both,0,0,length);double total=0;
        for(int n=0;n<length;n++){wave[n]=(both[n*2]+both[n*2+1])*.5f;total+=wave[n];}
        float mean=(float)(total/length),peak=0;
        for(int n=0;n<length;n++)peak=Max(peak,Abs(wave[n]-=mean));
        float gain=.69f/Max(.075f,peak);
        for(int n=0;n<length;n++)wave[n]*=gain;
        return new(wave,Ms(alias.Fixed),Ms(alias.Pre),Ms(alias.Overlap));
    }

    public static (float[] Wave,VocalOnset Onset,VowelPath? Trace) Render(RenderKey key)=>clips.Get(key,()=>{
        var take=key.Take.Generated??takes.Get(key.Take.Analysis,()=>Read(key.Take.Alias!));
        var audio=take.Sing(key,out var trace);
        return (audio,take.onset,trace);
    });

    internal static int Lead(int pre,int early,bool joined,int count)=>joined?early:Max(early,Min(pre,Min(count/3,Ms(92))));
    float[] Sing(RenderKey key,out VowelPath? trace)
    {
        trace=null;
        var curve=key.Curve with{Recorded=onset};
        int total=key.Early+curve.Duration,count=RenderLength(total,curve),extra=total-count;
        var output=new float[count];
        if(curve.Breath&&period<=0){
            Inhale(output,curve);
            return output;
        }
        // At the beginning of a song there may be no pre-roll available. Reserve
        // a short part of the note for the consonant so it is still audible.
        int lead=Lead(Min(key.Take.Pre,Pre),key.Early,key.Joined,count);
        if(period!=0){
            SingDemo(output,curve,key.Early,lead);
        }else{
            int rows=(int)Ceiling(count/Step)+1;
            double[] source=new double[rows],hz=new double[rows];
            var air=curve.HasAir?new double[rows]:null;
            var tract=curve.HasTract?new double[rows]:null;
            double body=Max(1,total-lead);
            double fixedLength=Max(0,fixedAt-Pre);
            double transition=Min(fixedLength,body*.68);
            double finish=Min(tail,Pre+body*1.42);
            double anchor=Min(finish,Pre+Min(fixedLength,transition*1.45));
            // Trim only the redundant preceding vowel in very short VCV notes.
            // Preserve the full recording for pitch analysis. Only the playback
            // position is advanced for an otherwise unmatched VCV.
            double from=key.Take.InitialLead>=0?Max(0,Pre-key.Take.Pre):
                key.Joined?Max(0,Min(Overlap*.88,Pre-lead*1.35)):0;
            double heldFrom=Min(fixedAt,Max(Pre,tail-Ms(35)));
            bool held=key.Sustain||key.Take.InitialLead>=0&&curve.OpenVowel;
            var path=new VowelPath(features!,lead,held?heldFrom:anchor,transition,held?tail:finish,body,Pre,held,key.Early,total);
            if(features!.Reliable&&curve.Auto>0&&!held){trace=path;curve=curve with{Vowel=path};}
            if(trace!=null||onset!=default)curve=curve.Land();
            for(int j=0;j<rows;j++){
                double age=Age(j*Step,extra),t=age-lead;
                // Length marks use just the stable voiced body of the take.
                source[j]=!held&&t<0?features.Consonant(age/lead,from,Pre,lead,curve.Auto)/Step:path.Frame(age);
                double time=(age-key.Early)/Rate;
                hz[j]=curve.Hertz(time,key.Joined);
                if(air!=null)air[j]=curve.Air(time);
                if(tract!=null)tract[j]=curve.Resonance(time);
            }
            if(!(key.Outgoing is {} previous&&Bridge(previous,source,hz,output,key.Early,air,tract))&&
                !Synthesize(packed,frames,source,hz,output,air,tract))
                throw new InvalidDataException("歌声を合成できませんでした。");
        }
        // Normalize the source before expression. Otherwise an intentionally
        // softer syllable would be turned back up by the RMS compensation.
        double peak=0,energy=0;
        double level=curve.Level(-key.Early/(double)Rate),low=0,shade=curve.Brightness(level,-key.Early/(double)Rate);
        for(int first=0;first<count;first+=110){
            int end=Min(count,first+110);
            double time=(Age(end,extra)-key.Early)/Rate;
            double next=curve.Level(time),slope=(next-level)/(end-first);
            double color=curve.Brightness(next,time),delta=(color-shade)/(end-first);
            for(int i=first;i<end;i++){
                double v=output[i];energy+=v*v;
                // An effort-dependent high shelf gently softens the release.
                low+=.238*(v-low);
                v+=(v-low)*(shade+delta*(i-first));
                v*=level+slope*(i-first);output[i]=(float)v;peak=Max(peak,Abs(v));
            }
            level=next;shade=color;
        }
        double rms=Sqrt(energy/count);
        bool expressive=period==0&&(curve.Auto>0||curve.LocalPower!=null);
        float gain=(float)Clamp(.17/Max(.001,rms),.63,1.9);
        if(!expressive)gain=(float)Min(.86/Max(.001,peak),gain);
        for(int i=0;i<count;i++)output[i]*=gain;
        if(period==0)VocalSibilance.Soften(output,curve);
        double ceiling=.86*Max(1,(curve.LocalPower??100)*.01);
        if(expressive&&peak*gain>ceiling*.95)VocalDynamics.ControlPeaks(output,ceiling);
        return output;
    }
    void SingDemo(float[] output,VoiceCurve curve,int early,int lead)
    {
        int begin=Min(output.Length,lead+fixedAt-Pre);
        int anchor=fixedAt+period;
        double phase=fixedAt%period/(double)period;
        double increment=0,slope=0;int next=begin;
        double RateAt(int frame)=>curve.Hertz((Age(frame,curve.Duration+early-output.Length)-early)/Rate,false)/Rate;
        for(int i=0;i<output.Length;i++){
            if(i<begin){output[i]=wave[i<lead?i*Pre/lead:Pre+i-lead];continue;}
            double p=anchor-anchor%period+phase*period;
            int index=(int)p;
            double signal=wave[index]+(wave[index+1]-wave[index])*(p-index);
            double mix=VoiceCurve.Ease((i-begin)/175.0);
            output[i]=(float)(mix>=1?signal:mix*signal+(1-mix)*wave[fixedAt+i-begin]);
            if(i==next){
                next=Min(output.Length,i+16);
                increment=RateAt(i);slope=(RateAt(next)-increment)/(next-i);
            }
            phase+=increment;increment+=slope;phase-=Floor(phase);
        }
    }
}
