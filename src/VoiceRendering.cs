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

internal readonly record struct TakeKey(VoiceAlias? Alias,long Stamp,VocalTake? Generated)
{
    public int Pre=>Generated?.Pre??Max(0,VocalTake.Ms(Alias!.Pre));
    public int Overlap=>Generated?.Overlap??VocalTake.Ms(Alias!.Overlap);
    public static TakeKey From(VoiceAlias a)=>new(a,File.GetLastWriteTimeUtc(a.File).Ticks,null);
}
internal readonly record struct RenderKey(TakeKey Take,VoiceCurve Curve,int Early,bool Joined);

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
    static extern int RenderVoice([In]float[] packed,int sourceCount,int fft,[In]double[] positions,
        [In]double[] hz,int frames,[Out]float[] pcm,int count);

    static readonly VoiceCache<TakeKey,VocalTake> takes=new(144*1024*1024,t=>4*(t.wave.Length+t.packed.Length));
    static readonly VoiceCache<RenderKey,float[]> clips=new(72*1024*1024,t=>4*t.Length);
    static readonly Dictionary<string,VocalTake> demo=[];
    internal static int Ms(double value)=>(int)Round(value*Rate/1000);
    internal readonly int Pre,Overlap;
    readonly int fixedAt,period,fft,frames,tail;
    readonly float[] wave,packed=[];
    internal const int Capacity=Rate*12;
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

    public static float[] Render(RenderKey key)=>clips.Get(key,()=>{
        var take=key.Take.Generated??takes.Get(key.Take,()=>Read(key.Take.Alias!));
        return take.Sing(key);
    });

    internal static int Lead(int pre,int early,bool joined,int count)=>joined?early:Max(early,Min(pre,Min(count/3,Ms(92))));
    float[] Sing(RenderKey key)
    {
        var curve=key.Curve;
        int count=Min(Capacity,key.Early+curve.Duration);
        var output=new float[count];
        // At the beginning of a song there may be no pre-roll available. Reserve
        // a short part of the note for the consonant so it is still audible.
        int lead=Lead(Pre,key.Early,key.Joined,count);
        if(period!=0){
            SingDemo(output,curve,key.Early,lead);
        }else{
            int rows=(int)Ceiling(count/Step)+1;
            double[] source=new double[rows],hz=new double[rows];
            double body=Max(1,count-lead);
            double fixedLength=Max(0,fixedAt-Pre);
            double transition=Min(fixedLength,body*.68);
            double finish=Min(tail,Pre+body*1.42);
            double anchor=Min(finish,Pre+Min(fixedLength,transition*1.45));
            // Trim only the redundant preceding vowel in very short VCV notes.
            double from=key.Joined?Max(0,Min(Overlap*.88,Pre-lead*1.35)):0;
            for(int j=0;j<rows;j++){
                double age=j*Step,t=age-lead;
                double position=t<0?from+(Pre-from)*age/lead:
                    t<transition?Pre+(anchor-Pre)*t/transition:
                    anchor+(finish-anchor)*Clamp((t-transition)/(body-transition),0,1);
                source[j]=position/Step;
                hz[j]=curve.Hertz((age-key.Early)/Rate,key.Joined);
            }
            if(RenderVoice(packed,frames,fft,source,hz,rows,output,count)!=1)
                throw new InvalidDataException("歌声を合成できませんでした。");
        }
        double peak=0,energy=0;
        for(int i=0;i<count;i++){
            double v=output[i]*curve.Level((i-key.Early)/(double)Rate);
            output[i]=(float)v;peak=Max(peak,Abs(v));energy+=v*v;
        }
        double rms=Sqrt(energy/count);
        float gain=(float)Min(.86/Max(.001,peak),Clamp(.17/Max(.001,rms),.63,1.9));
        for(int i=0;i<count;i++)output[i]*=gain;
        return output;
    }
    void SingDemo(float[] output,VoiceCurve curve,int early,int lead)
    {
        int begin=Min(output.Length,lead+fixedAt-Pre);
        int anchor=fixedAt+period;
        double phase=fixedAt%period/(double)period;
        for(int i=0;i<output.Length;i++){
            if(i<begin){output[i]=wave[i<lead?i*Pre/lead:Pre+i-lead];continue;}
            double p=anchor-anchor%period+phase*period;
            int index=(int)p;
            double signal=wave[index]+(wave[index+1]-wave[index])*(p-index);
            double mix=VoiceCurve.Ease((i-begin)/175.0);
            output[i]=(float)(mix>=1?signal:mix*signal+(1-mix)*wave[fixedAt+i-begin]);
            phase+=curve.Hertz((i-early)/(double)Rate,false)/Rate;phase-=Floor(phase);
        }
    }
}
