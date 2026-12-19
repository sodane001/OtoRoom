using static System.Math;
namespace OtoRoom;

public enum VoiceStyle { Natural, Soft, Strong, Manual }

public sealed partial class MusicItem
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public VoiceStyle VoiceStyle {get;set;}
    // Null is the default strength, keeping older projects and instrument items compact.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Expression {get;set;}
}

// A VCV take contains the tail of the preceding vowel. Carry its live pitch
// during pre-utterance, retaining only one adjacent note in the cache key.
internal sealed record VowelTail(VoiceCurve Prior,int DistanceFrames)
{
    internal double Offset(double seconds,int pitch)=>
        100*(Prior.Pitch-pitch)+Prior.Cents(seconds+DistanceFrames/(double)Synth.Rate);
}

// All pitch offsets are in cents. The graph, note audition and rendered
// waveform use the same time base. Manual edits stay in the original notes.
internal readonly record struct VoiceCurve(int Pitch,int Detune,int Slide,int Vibrato,int Previous,
    bool EndsPhrase,int Duration,VoiceStyle Style,int Strength,int Next,NoteTuning Tune,int JoinFrames=0,VowelTail? Tail=null)
{
    const double Rate=Synth.Rate;
    internal static bool Rest(Note n)=>n.Lyric?.Trim() is "R" or "r" or "休";
    internal static bool Linked(Note? a,Note? b,Func<int,int>? clock=null)
    {
        if(a==null||b==null||a.Tick>=b.Tick||Rest(a)||Rest(b))return false;
        int gap=b.Tick-a.End;
        // A small rounding difference in imported legato should not make a
        // second voice. A slow tempo must not join across an audible pause.
        return gap is >=-2 and <=8&&(clock==null||clock(b.Tick)-clock(a.End) is >=-660 and <=2150);
    }
    internal static VoiceCurve Create(MusicItem item,Note n,Note? prior,Note? next,int duration,Func<int,int>? clock=null)
    {
        bool linked=Linked(prior,n,clock),ends=!Linked(n,next,clock);
        return new(n.Pitch,n.Detune,n.Slide,n.Vibrato,linked?100*(prior!.Pitch-n.Pitch)+prior.Detune:int.MinValue,
            ends,Max(1,duration),item.VoiceStyle,item.Expression??100,ends?0:(next!.Pitch-n.Pitch)*100+next.Detune-n.Detune,n.Tune);
    }
    internal VoiceCurve WithNote(Note n)=>this with{Pitch=n.Pitch,Detune=n.Detune,Slide=n.Slide,Vibrato=n.Vibrato,Tune=n.Tune};
    internal double Auto=>Style==VoiceStyle.Manual?0:Strength*.01;
    internal static double Ease(double t){t=Clamp(t,0,1);return t*t*(3-2*t);}
    internal double Length=>Duration/Rate;
    internal double Speed=>Tune.RateTenths*.1??(Style switch{VoiceStyle.Soft=>4.85,VoiceStyle.Strong=>5.8,_=>5.3});
    internal double VibratoOn=>Tune.StartPercent!=null?Length*Tune.StartPercent.Value*.01:
        Vibrato!=0?Length*.35:Min(.49,Length*(EndsPhrase?.52:.59));
    double Color=>Style==VoiceStyle.Soft?.79:Style==VoiceStyle.Strong?1.18:1;
    internal double Depth=>Vibrato!=0?Vibrato:Tune.Straight?0:
        Auto*Color*(EndsPhrase?21:15)*Ease((Length-.34)/.38);
    internal double Scoop{
        get{
            if(Slide!=0)return Slide;
            if(Tune.NoScoop)return 0;
            double interval=Previous==int.MinValue?0:Previous-Detune;
            double distance=Previous==int.MinValue?-19:interval==0?-3:Clamp(interval*.115,-43,43);
            return distance*Auto*Color*Ease(Length/.19);
        }
    }
    internal double Release=>Tune.Fall??(EndsPhrase?-12*Auto*Ease((Length-.14)/.24):
        Clamp(Next*.028,-8,8)*Auto*Ease(Length/.19));
    internal double SlideSeconds=>Tune.AttackMs*.001??Min(Length*.31,Style==VoiceStyle.Soft?.113:Style==VoiceStyle.Strong?.069:.092);
    internal double GlideSeconds{
        get{
            if(Previous==int.MinValue)return 0;
            double room=JoinFrames>0?JoinFrames/Rate:.08;
            double speed=Style==VoiceStyle.Soft?1.13:Style==VoiceStyle.Strong?.83:1;
            return Max(.001,Min(room,Min(.077,Min(Length*.33,(.022+Min(1,Abs(Previous-Detune)/540.0)*.034)*speed))));
        }
    }
    internal double Cents(double seconds,bool joined=false)
    {
        double len=Length,t=Clamp(seconds,0,len),weight=Auto,u=t/len;
        // Automatic attacks settle before the body of the vowel. Explicit
        // scoops keep their own timing, independent of the auto strength.
        double scoop=Scoop;
        if(Slide!=0&&Tune.AttackMs==null)scoop*=Exp(-t/(Style==VoiceStyle.Soft?.052:.034));
        else{
            double k=1-Ease(t/SlideSeconds);
            scoop*=Slide!=0?k:k*k;
        }
        double releaseLength=Min(.145,len*(Tune.Fall.HasValue?.33:.23));
        double fall=Release*Ease((t-len+releaseLength)/releaseLength);
        double depth=Depth,vib=0;
        if(depth>0&&t>VibratoOn){
            double dt=t-VibratoOn,span=len-VibratoOn;
            double attack=Ease(dt/Max(.001,Min(.108,span*.31)));
            double release=Ease((len-t)/Max(.001,Min(.074,span*.22)));
            vib=depth*attack*release*Sin(Tau*Speed*dt);
        }
        // Small, zero-centred vowel movement follows the phrase contour.
        double arc=Previous==int.MinValue?1:Previous>Detune?-1:1;
        double drift=Tune.NoScoop&&Tune.Straight&&Tune.Fall.HasValue?0:weight*Color*Ease(len/.31)*arc*(1.35*Sin(Tau*u)+.5*Sin(Tau*2*u))*Ease(u*7)*Ease((1-u)*7);
        double pitch=Detune+scoop+vib+drift+fall+(Tune.Pitch?.Evaluate(u)??0);
        if(seconds<0&&joined&&Previous!=int.MinValue){
            double incoming=Tail?.Offset(seconds,Pitch)??Previous;
            return incoming+(pitch-incoming)*Ease(1+seconds/GlideSeconds);
        }
        return pitch;
    }
    internal double Hertz(double seconds,bool joined)=>440*Pow(2,(Pitch-69+Cents(seconds,joined)/100)/12);
    internal double Level(double seconds)
    {
        if(Auto==0)return 1;
        double t=Clamp(seconds/Length,0,1);
        double shape=Style switch{
            VoiceStyle.Soft=>-.12*Exp(-t*12)+.04*Sin(PI*t),
            VoiceStyle.Strong=>.09*Exp(-t*8)+.025,
            _=>.045*Sin(PI*t)
        };
        if(EndsPhrase)shape-=.145*Ease((t-.68)/.32);
        return 1+Auto*shape;
    }
}
