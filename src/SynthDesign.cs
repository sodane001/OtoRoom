using static System.Math;
using System.Text.Json.Serialization;
namespace OtoRoom;

public sealed partial class MusicItem
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public SynthTone? Tone {get;set;}
    internal bool ToneMoves=>Automation?.Any(l=>l.Enabled&&Motion.Synth.ContainsKey(l.Key))==true;
    // Use a frozen playhead value for the designer waveform and keyboard.
    // Regular playback follows the complete curves with MotionPatch.
    internal SynthTone? ToneAt(int position)
    {
        if(!ToneMoves)return Tone;
        int tick=Clamp(position-From,0,Max(0,End-From));
        int? Read(string key)=>Automation.Active(key) is {} lane?(int)Round(lane.Value(tick)):null;
        var tone=Tone??SynthTone.Original;
        int? cutoff=Read("Cutoff"),res=Read("Resonance"),rate=Read("Rate"),depth=Read("Depth");
        return tone with{
            Blend=Read("Blend")??tone.Blend,Spread=Read("Spread")??tone.Spread,Drive=Read("Drive")??tone.Drive,
            Octave=Read("Octave")??tone.Octave,Fine=Read("Fine")??tone.Fine,Volume=Read("Volume")??tone.Volume,
            Attack=Read("Attack")??tone.Attack,Decay=Read("Decay")??tone.Decay,
            Sustain=Read("Sustain")??tone.Sustain,Release=Read("Release")??tone.Release,
            Cutoff=cutoff??tone.Cutoff,Resonance=res??tone.Resonance,Rate=rate??tone.Rate,Depth=depth??tone.Depth,
            Filter=tone.Filter==0&&(cutoff??res??rate??depth)!=null?1:tone.Filter
        };
    }
}

// All edit values live on the music item. Factory patches and other items
// sharing the same instrument ID are never modified.
public sealed record SynthTone
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int[]? Harmonics {get;init;}
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] internal PluginCredit? Plugin {get;init;}
    public int Wave {get;init;}=3;
    public int Blend {get;init;}
    public int Spread {get;init;}=8;
    public int Octave {get;init;}
    public int Fine {get;init;}
    public int Filter {get;init;}
    public int Cutoff {get;init;}=3800;
    public int Resonance {get;init;}=12;
    public int Rate {get;init;}=8;
    public int Depth {get;init;}
    public int Drive {get;init;}
    public int Volume {get;init;}
    public int? Attack {get;init;}
    public int? Decay {get;init;}
    public int? Sustain {get;init;}
    public int? Release {get;init;}
    internal static readonly SynthTone Original=new();
    internal bool Valid()=>(Plugin==null||Plugin.Valid())&&
        (Harmonics==null||Harmonics is {Length:>=1 and <=32}&&Harmonics[0]>0&&Harmonics.All(n=>n is >=-100 and <=100))&&
        Wave>=0&&Wave<20&&Blend is >=0 and <=100&&Spread is >=0 and <=48&&Octave is >=-2 and <=2&&
        Fine is >=-100 and <=100&&Filter is >=0 and <=4&&Cutoff is >=30 and <=19000&&Resonance is >=0 and <=100&&
        Rate is >=1 and <=180&&Depth is >=0 and <=100&&Drive is >=0 and <=100&&Volume is >=-24 and <=12&&
        Attack is null or >=1 and <=4000&&Decay is null or >=1 and <=6000&&Sustain is null or >=0 and <=100&&
        Release is null or >=5 and <=4000;
    internal static bool Supports(int id)=>id>=0&&id<Instruments.All.Length&&Instruments.All[id].Role.Length>0;
    internal (double Attack,double Decay,double Sustain,double Release) Envelope(SoundPatch patch)
    {
        (double a,double d,double s,double r)=patch switch{
            AnalogPatch v=>(v.A,v.D,v.S,v.R),FmPatch v=>(v.A,v.D,v.S,v.R),
            WavePatch v=>(v.Attack,v.Decay,v.Sustain,v.Release),GrainPatch v=>(v.Attack,v.Decay,v.Sustain,v.Release),
            _=>(.005,.4,.8,.21)
        };
        return (Attack*.001??a,Decay*.001??d,Sustain*.01??s,Release*.001??r);
    }
}
internal sealed class DesignedPatch:SoundPatch
{
    readonly SoundPatch basis;
    readonly WavePatch? oscillator;
    readonly SynthTone tone;
    readonly double tuning;
    internal static SoundPatch For(MusicItem item)
    {
        var original=Patches.All[item.Sound];
        return item.Tone is {} t&&SynthTone.Supports(item.Sound)&&t!=SynthTone.Original?new DesignedPatch(original,t):original;
    }
    internal DesignedPatch(SoundPatch original,SynthTone t)
    {
        tone=t;basis=original.CopyForTone();
        var (a,d,s,r)=t.Envelope(original);
        switch(basis){
            case AnalogPatch v:(v.A,v.D,v.S,v.R)=(a,d,s,r);break;
            case FmPatch v:(v.A,v.D,v.S,v.R)=(a,d,s,r);v.LimitSpectrum=true;break;
            case WavePatch v:(v.Attack,v.Decay,v.Sustain,v.Release)=(a,d,s,r);break;
            case GrainPatch v:(v.Attack,v.Decay,v.Sustain,v.Release)=(a,d,s,r);break;
        }
        tuning=Pow(2,t.Octave+t.Fine/1200d);
        if(t.Blend>0){
            var shape=(Shape)t.Wave;
            oscillator=new(shape,shape){Spread=t.Spread,Width=t.Spread==0?0:.46,Attack=a,Decay=d,Sustain=s,Release=r,
                Motion=0,Sweep=0,Touch=0,Pulse=(original as WavePatch)?.Pulse,Custom=WaveTables.Custom(t.Harmonics)};
        }
    }
    double Frequency(double hz)=>Clamp(hz*tuning,8,15800);
    public override int Tail(double hz)=>Max(basis.Tail(Frequency(hz)),oscillator?.Tail(Frequency(hz))??0)+4096;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)
        =>Begin(hz,pitch,velocity,hold,seed,level,Max(1,(int)Round(hold*Beat*2d/Dsp.Rate)));
    public override NoteVoice Begin(double hz,int pitch,double velocity,int hold,uint seed,double level,int ticks)
    {
        double f=Frequency(hz),mix=tone.Blend*.01;
        var source=mix==1?null:basis.Begin(f,pitch,velocity,hold,seed,level*basis.Gain*(1-mix),ticks);
        var layer=oscillator?.Begin(f,pitch,velocity,hold,seed,level*mix*1.38,ticks);
        return new ToneVoice(source,layer,tone);
    }
}
sealed class ToneVoice:NoteVoice
{
    readonly NoteVoice? source,layer;
    readonly SynthTone tone;
    readonly double gain,q,drive,trim;
    readonly float[] tmp=new float[1024];
    Svf left,right;
    internal ToneVoice(NoteVoice? source,NoteVoice? layer,SynthTone tone)
    {
        this.source=source;this.layer=layer;this.tone=tone;
        q=.56+5.7*Pow(tone.Resonance*.01,2);
        gain=Pow(10,tone.Volume/20.0);
        drive=1+tone.Drive*.09;trim=1/Sqrt(drive);
    }
    internal override void Schedule(int start){source?.Schedule(start);layer?.Schedule(start);}
    internal override void Sync(TempoClock map,int tick){source?.Sync(map,tick);layer?.Sync(map,tick);}
    double Filter(ref Svf state,double value)=>tone.Filter switch{
        1=>state.Low(value),2=>state.High(value),3=>state.Band(value),4=>state.Notch(value),_=>value
    };
    public override void Render(float[] work,int index,int age,int count)
    {
        while(count>0){
            int n=Min(512,count);
            Array.Clear(tmp,0,n*2);
            if(source is {Done:false})source.Render(tmp,0,age,n);
            if(layer is {Done:false})layer.Render(tmp,0,age,n);
            double peak=0;
            for(int i=0;i<n;i++,index+=2){
                if(tone.Filter!=0&&(i==0||((age+i)&15)==0)){
                    double t=(age+i)&~15;
                    double hz=tone.Cutoff*(tone.Depth==0?1:Pow(2,.032*tone.Depth*Sin(Tau*tone.Rate*.1*t*Dsp.Inv)));
                    left.Set(hz,q);right.Set(hz,q);
                }
                double l=Filter(ref left,tmp[2*i]),r=Filter(ref right,tmp[2*i+1]);
                if(tone.Drive>0){l=Tanh(4*l*drive)*.25*trim;r=Tanh(4*r*drive)*.25*trim;}
                work[index]+=(float)(gain*l);work[index+1]+=(float)(gain*r);
                peak=Max(peak,Max(Abs(l),Abs(r)));
            }
            if(source is not {Done:false}&&layer is not {Done:false}&&peak<1e-7){Done=true;return;}
            count-=n;age+=n;
        }
    }
}

public sealed partial class Synth
{
    MusicItem? designTarget;
    internal void ListenDesign(MusicItem part,Track track,int ticks,int tempo,bool live)
    {
        TryNotes(track,ticks,tempo,DesignPreview,live);
        lock(gate)designTarget=part;
    }
    internal void UpdateTone(MusicItem part)
    {
        var patch=MotionPatch.Create(part,timebase);
        lock(gate){
            foreach(var track in tracks)if(track.Owner==part)track.Retune(patch);
            if(previewSound==DesignPreview&&designTarget==part)
                preview?.Retune(DesignedPatch.For(new MusicItem{Sound=part.Sound,Tone=part.ToneAt((int)Round(timebase.Tick(frame)))}));
        }
    }
    // Short, equal-time crossfade on sustained notes. Only the changed item's
    // oscillator is restarted; the transport, insert rack and other items keep running.
    sealed class VoiceBlend(NoteVoice prior,NoteVoice current):NoteVoice
    {
        const int Fade=320;
        readonly float[] previous=new float[Fade*2],next=new float[Fade*2];
        internal NoteVoice Current=>current;
        internal bool Complete=>progress==Fade;
        int progress;
        public override void Render(float[] work,int index,int age,int count)
        {
            int n=Min(Fade-progress,count);
            if(n>0){
                if(!prior.Done)prior.Render(previous,2*progress,age,n);
                if(!current.Done)current.Render(next,2*progress,age,n);
                for(int i=0;i<2*n;i++){
                    int j=progress*2+i;
                    work[index+i]+=previous[j]+(next[j]-previous[j])*(j/2+1)/(float)Fade;
                }
                progress+=n;
            }
            if(n<count&&!current.Done)current.Render(work,index+n*2,age+n,count-n);
            Done=progress==Fade&&current.Done;
        }
    }
}
