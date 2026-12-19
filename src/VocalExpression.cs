using static System.Math;
namespace OtoRoom;

internal readonly partial record struct VoiceCurve
{
    bool Whispering=>Auto>0&&!Breath&&(Morphing?Emotion!.HasAir:VoiceMood.For(Style).Air>0);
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
        if(Morphing)return Cross(seconds,AsLow.Air(seconds),AsHigh.Air(seconds));
        double age=Phrase.Active?Phrase.Age+seconds:seconds;
        double span=Phrase.Active?Phrase.Duration:Length;
        double strength=Auto<=1?.965*Auto:.965+.07*(Auto-1);
        double center=Sin(PI*Clamp(age/span,0,1));
        double colour=VoiceMood.For(Style).Air;
        // An expressive sigh opens out into a sung vowel, then relaxes again.
        if(Style is VoiceStyle.Sad or VoiceStyle.Wistful)colour*=.94-.45*center;
        return Clamp(strength*(1-.045*center)*colour,0,1);
    }

    // Mouth opening is independent of the energy envelope. In particular,
    // a velocity change should not retune the neighbouring sung syllable.
    internal bool HasTract=>Phrased||Tail?.Prior.Phrased==true;
    internal double Resonance(double seconds)
    {
        if(Breath)return 0;
        if(seconds<0&&Tail is {} tail){
            double before=tail.Prior.Resonance(Max(0,seconds+tail.DistanceFrames/Rate));
            return before+(Resonance(0)-before)*Ease(1+seconds/JoinLevelSeconds);
        }
        if(!Phrased)return 0;
        if(Morphing)return Cross(seconds,AsLow.Resonance(seconds),AsHigh.Resonance(seconds));
        double age=Clamp(Phrase.Age+seconds,0,Phrase.Duration),span=Phrase.Duration;
        double x=age/span,open=Ease(age/Min(.118,span*.44));
        double crest=Sin(PI*x),tailOff=Ease((x-.67)/.33);
        double change=Style switch{
            VoiceStyle.Sad=>-.019-.014*tailOff+.011*crest,
            VoiceStyle.Wistful=>-.012+.031*crest-.018*tailOff,
            VoiceStyle.Happy=>.026+.012*open-.015*tailOff,
            VoiceStyle.Angry=>-.033+.015*open+.005*crest,
            VoiceStyle.Emotional=>-.008+.028*crest-.014*tailOff,
            VoiceStyle.Soft=>-.018+.008*crest-.005*tailOff,
            VoiceStyle.Strong=>.017-.008*tailOff,
            VoiceStyle.Whisper=>-.009-.004*tailOff,
            _=>-.003+.009*crest-.008*tailOff
        };
        double release=Phrase.Cadence?.006*tailOff:0;
        return Clamp(Auto*(change+.007*Phrase.Accent+.007*Phrase.Envelope.Pressure(x)+.00012*Phrase.Impulse*crest-release),-.059,.057);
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
