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

// All pitch offsets are in cents. The graph, note audition and rendered
// waveform use the same time base. Manual edits stay in the original notes.
internal readonly record struct VoiceCurve(int Pitch,int Detune,int Slide,int Vibrato,int Previous,
    bool EndsPhrase,int Duration,VoiceStyle Style,int Strength)
{
    const double Rate=Synth.Rate;
    internal static bool Rest(Note n)=>n.Lyric?.Trim() is "R" or "r" or "休";
    internal static bool Linked(Note? a,Note? b)=>a!=null&&b!=null&&!Rest(a)&&!Rest(b)&&b.Tick-a.End is >=0 and <=8;
    internal static VoiceCurve Create(MusicItem item,Note n,Note? prior,Note? next,int duration)
        =>new(n.Pitch,n.Detune,n.Slide,n.Vibrato,Linked(prior,n)?100*(prior!.Pitch-n.Pitch)+prior.Detune:int.MinValue,
            !Linked(n,next),Max(1,duration),item.VoiceStyle,item.Expression??100);
    internal double Auto=>Style==VoiceStyle.Manual?0:Strength*.01;
    internal static double Ease(double t){t=Clamp(t,0,1);return t*t*(3-2*t);}
    internal double Cents(double seconds,bool joined=false)
    {
        double len=Duration/Rate,t=Clamp(seconds,0,len),weight=Auto;
        bool first=Previous==int.MinValue;
        double approach=first?-22:Clamp((Previous-Detune)*.14,-45,45);
        if(!first&&Previous==Detune)approach=-6;
        double color=Style==VoiceStyle.Soft?.77:Style==VoiceStyle.Strong?1.24:1;
        double entry=Slide!=0?Slide:approach*weight*color*Ease(len/.13);
        double fall=EndsPhrase&&len>.24?-12*weight*Ease((t-len+Min(.14,len*.28))/Min(.14,len*.28)):0;
        double speed=Style switch{VoiceStyle.Soft=>4.85,VoiceStyle.Strong=>5.8,_=>5.3};
        double depth=Vibrato!=0?Vibrato:weight*color*(EndsPhrase?23:17)*Ease((len-.3)/.34);
        double on=Vibrato!=0?len*.35:Min(.42,len*.51);
        double u=Max(0,t-on);
        double vib=depth*Ease(u/Min(.1,len*.16))*Sin(Tau*speed*u);
        double drift=weight*(2.8*Sin(15*t)+1.6*Sin(29*t))*Ease(t/.08);
        double pitch=Detune+entry*Exp(-t/(Style==VoiceStyle.Soft?.052:.034))+vib+drift+fall;
        if(seconds<0&&joined&&!first){
            // The initial vowel of a VCV sample belongs to the preceding note.
            // Retune it too, instead of playing its recorded pitch underneath.
            return Previous+(pitch-Previous)*Ease(1+seconds/(.022+weight*.027));
        }
        return pitch;
    }
    internal double Hertz(double seconds,bool joined)=>440*Pow(2,(Pitch-69+Cents(seconds,joined)/100)/12);
    internal double Level(double seconds)
    {
        if(Auto==0)return 1;
        double t=Clamp(seconds/(Duration/Rate),0,1);
        double shape=Style switch{
            VoiceStyle.Soft=>-.12*Exp(-t*12)+.04*Sin(PI*t),
            VoiceStyle.Strong=>.09*Exp(-t*8)+.025,
            _=>.045*Sin(PI*t)
        };
        if(EndsPhrase)shape-=.145*Ease((t-.68)/.32);
        return 1+Auto*shape;
    }
}
