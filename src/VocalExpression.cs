using static System.Math;
namespace OtoRoom;

internal readonly partial record struct VoiceCurve
{
    bool Whispering=>Style==VoiceStyle.Whisper&&Auto>0&&!Breath;
    internal bool HasAir=>Whispering||Tail?.Prior.Whispering==true;

    // VCV recordings begin with part of the previous vowel. Carry its
    // breath colour until the same transition that carries pitch and gain.
    internal double Air(double seconds)
    {
        if(seconds<0&&Tail is {} tail){
            double before=tail.Prior.Air(Max(0,seconds+tail.DistanceFrames/Rate));
            return before+(Air(0)-before)*Ease(1+seconds/JoinLevelSeconds);
        }
        if(!Whispering)return 0;
        double age=Phrase.Active?Phrase.Age+seconds:seconds;
        double span=Phrase.Active?Phrase.Duration:Length;
        double strength=Auto<=1?.965*Auto:.965+.07*(Auto-1);
        double center=Sin(PI*Clamp(age/span,0,1));
        return Clamp(strength*(1-.045*center),0,1);
    }

    // Work in syllable time. Notes held over a pitch change should share
    // one swell, without a new attack on each length mark.
    double Swell(double age,double span)
    {
        if(Style!=VoiceStyle.Emotional&&Style!=VoiceStyle.Natural&&Style!=VoiceStyle.Whisper)return 0;
        double lead=Phrase.Lead/Rate;
        double voiced=Max(.001,span-lead),t=Max(0,age-lead);
        double weight=Style==VoiceStyle.Emotional?Ease((voiced-.086)/.225):Ease((voiced-.125)/.31);
        double crest=Min(.46,voiced*(Phrase.Cadence?.55:.44));
        double build=Ease(t/crest),relax=Ease((t-crest)/(voiced-crest));
        double wave=build*(1-relax);
        if(Style==VoiceStyle.Whisper)return weight*(.058*wave-.095*relax);
        if(Style==VoiceStyle.Emotional)
            return weight*((.207+.093*Phrase.Accent)*wave-.085*(1-build)-(Phrase.Cadence?.115:.055)*relax);
        return weight*((.038+.022*Phrase.Accent)*wave-.023*(1-build)-.028*relax);
    }
}
