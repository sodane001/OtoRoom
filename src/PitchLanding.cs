using static System.Math;
namespace OtoRoom;

internal readonly partial record struct VoiceCurve
{
    // A natural bend can move the perceived centre several cents even
    // when the nominal target is exact. Estimate the sustained component
    // after assigning consonant lead, phrasing and the singer's own pitch
    // texture. This value is constant for one note, never a sample-by-sample
    // snap to a grid. Its window vanishes with zero slope at either end.
    double LandingWindow(double t)
    {
        if(t<=VowelStart||t>=Length)return 0;
        double enter=Min(.116,Body*.24),leave=Min(.148,Body*.285);
        return Ease((t-VowelStart)/enter)*Ease((Length-t)/leave);
    }
    internal VoiceCurve Land()
    {
        var v=this with{LandingTrim=0};
        if(!Phrased||Breath||Held||HoldNext||Morphing||Body<.078||
           Slide!=0||Vibrato!=0||Tune.NoScoop||Tune.Pitch!=null||
           Tune.AttackMs.HasValue||Tune.StartPercent.HasValue||Tune.RateTenths.HasValue||
           Tune.Fall.HasValue||Tune.Straight)return v;
        double trust=Style switch{
            VoiceStyle.Natural=>.94,VoiceStyle.Soft=>.88,VoiceStyle.Strong=>.81,
            VoiceStyle.Whisper=>.55,VoiceStyle.Emotional=>.30,_=>.22
        };
        // Reject the deliberate scoop, cadence and the cyclical component
        // of vibrato. Do not move a manual tuning offset or humanisation.
        double sum=0,window=0;
        const int steps=33;
        for(int i=0;i<steps;i++){
            double u=(i+.5)/steps;
            double t=VowelStart+Body*(.14+.66*u);
            double edge=Ease(u/.22)*Ease((1-u)/.24);
            double amount=v.LandingWindow(t);
            double residual=v.Cents(t)-Detune-v.HumanCents(t)-v.Oscillation(t);
            double weight=edge*amount/(1+Pow(residual/20,2));
            sum+=residual*weight;window+=amount*weight;
        }
        double bias=sum/Max(.01,window);
        return v with{LandingTrim=Clamp(bias,-11,11)*trust*Ease((Body-.078)/.095)};
    }
}
