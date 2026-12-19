using static System.Math;
namespace OtoRoom;

// A gesture describes one syllable, even when it is notated across several
// pitches. Make decisions from the nearby melody, the duration in seconds,
// the sung consonant and the musical metre. These are unitless weights, not
// edits to the score or to the recorded voice bank.
internal readonly record struct VocalGesture(short Stress,short Lean,short Roundness,short Tail,short Speed,short Clarity)
{
    internal static VocalGesture Plan(Note[] notes,int begin,int end,int span,int from,int to,
        bool start,bool finish,int position,TempoClock? map)
    {
        var first=notes[begin];var last=notes[end];
        string lyric=Kana.Hiragana(first.Lyric?.Trim()??"あ");
        char consonant=lyric.Length>0?lyric[0]:'あ';
        bool nasal=consonant=='ん',light=nasal||lyric is "を" or "も" or "に" or "の" or "は" or "が" or "と";
        bool sibilant="さしすせそちつふひじず".Contains(consonant);
        bool click="かきくけこたてとぱぴぷぺぽ".Contains(consonant);
        bool tap="らりるれろ".Contains(consonant);
        int pulse=Beat,offset=first.Tick%Whole,metric=0;
        if(map!=null){
            var measure=map.At(first.Tick);
            pulse=measure.Pulse;offset=first.Tick-measure.Start;metric=measure.AccentAt(first.Tick);
        }
        int ticks=last.End-first.Tick;
        bool point=offset==0,beat=offset%pulse==0;
        bool sync=!beat&&ticks>=pulse;
        bool shortWord=span<=Synth.Rate*.275;
        bool rises=from>0&&to<0,falls=from<0&&to>=0;
        int stress=(point?35:metric==2?24:beat?15:sync?21:-12)+(rises?32:falls?-11:0)+(start?10:0)+
            (ticks>pulse?15:0)-(light&&shortWord?27:0)-(nasal?21:0)+(last.PhraseBreak?14:0);
        if(!start&&!finish){
            // Accented syllables relax into shorter neighbours. Don't double
            // the velocity accent a musician has already written.
            int anticipation=notes[end+1].Pitch-last.Pitch;
            if(anticipation>=4&&ticks*2<=pulse)stress-=16;
            if(first.Velocity>notes[begin-1].Velocity+12)stress-=12;
        }
        int lean=Clamp((start?8:from*6)+to*3+(rises?18:falls?-12:0),-70,74);
        int roundness=nasal?76:sibilant?18:click?24:tap?48:light?69:54;
        int ending=(last.PhraseBreak?39:0)+(finish?38:0)+(to<0?11:0)+(nasal?16:0);
        int speed=Clamp(from*2+(beat?5:-4)+(rises?13:0)+(shortWord?19:0)-(finish?13:0)+
            (int)Round(6*Sin(position*1.17)), -32,36);
        int clarity=sibilant?3:click?2:tap?1:nasal?-1:0;
        return new((short)Clamp(stress,-70,90),(short)lean,(short)roundness,(short)ending,(short)speed,(short)clarity);
    }
}

internal readonly partial record struct VoiceCurve
{
    // Ease into the beat with nonzero pitch velocity. A pair of ordinary
    // ease-in/out curves would pause on a stair at every written boundary.
    double ReachSlope
    {
        get{
            if(!Phrased||Tail==null||Slide!=0||Tune.NoScoop||Tune.AttackMs.HasValue||CustomPitch||Held)return 0;
            if(Abs(Previous-Detune)<70||Phrase.Gesture.Clarity>=2)return 0;
            return Clamp(1.12*Auto*(.69+.005*Phrase.Gesture.Roundness),0,1.45);
        }
    }
    double JoinShape(double seconds)
    {
        double u=Clamp(1+seconds/GlideSeconds,0,1);
        double slope=ReachSlope;
        if(slope==0||u==0||u==1)return Ease(u);
        double total=Abs(Previous-Detune-Scoop);
        double v=Min(.86,slope*Abs(Scoop)*GlideSeconds/Max(.001,SlideSeconds*total));
        return Ease(u)-v*u*u*(1-u);
    }
    double IncomingShape(double u)
    {
        double k=1-Ease(u),slope=ReachSlope;
        if(slope==0)return k*k;
        double x=Clamp(u,0,1);
        return k-slope*x*(1-x)*(1-x);
    }
    // On accented vowels the onset, the phrase lift and pitch drift can all
    // point up at once. Estimate the centre of the sung vowel and remove most
    // of that bias, leaving the attack, release, vibrato and user edits alone.
    // Compute it once per note, never in the audio sample loop.
    internal VoiceCurve Centered()
    {
        if(!Phrased||Breath||CustomPitch||Slide!=0||Tune.NoScoop||Tune.Fall.HasValue||Tune.AttackMs.HasValue||
            Body<.098||Phrase.Offset>0||HoldNext)return this;
        var shape=this with{Style=VoiceStyle.Natural,Emotion=null,Strength=100};
        const int samples=18;
        double start=Min(.115,Body*.28),stop=Body-Min(.110,Body*.22);
        double total=0;
        for(int i=0;i<samples;i++){
            double t=VowelStart+start+(i+.5)*(stop-start)/samples;
            total+=shape.Inflection(t,t/Length)+shape.GesturePitch(t);
        }
        return this with{CenterOffset=Clamp(total/samples,-17,17)};
    }
    double Intonation(double t,double u)
    {
        double curve=Inflection(t,u)+GesturePitch(t);
        if(CenterOffset==0||!Phrased||CustomPitch||Slide!=0||Tune.NoScoop||Tune.Fall.HasValue||Tune.AttackMs.HasValue)return curve;
        double amount=Ease((t-VowelStart)/Min(.102,.26*Body))*Ease((Length-t)/Min(.129,.29*Body));
        return curve-.86*CenterOffset*amount*Min(1.25,Auto)*Color;
    }
    double GesturePitch(double t)
    {
        if(!Phrased||Breath||CustomPitch||Slide!=0||Tune.NoScoop||Tune.Fall.HasValue||Tune.AttackMs.HasValue)return 0;
        var g=Phrase.Gesture;
        if(g==default)return 0;
        double age=Max(0,Phrase.Age+t-Phrase.Lead/Rate);
        double span=Max(.001,Phrase.Duration-Phrase.Lead/Rate);
        double u=Clamp(age/span,0,1),lift=Ease(age/Min(.126,span*.36));
        double relax=Ease((u-.43)/.57);
        double weight=Min(1.3,Auto)*Color*Ease((span-.084)/.216);
        // Opening impulse, an arch across the vowel and a quieter release.
        double onset=(.082*g.Lean+.053*g.Stress)*lift*(1-Ease((age-Min(.121,span*.36))/.162));
        double arc=(.041*g.Stress+.032*g.Lean)*Sin(PI*u);
        double relaxPitch=-(.119*g.Tail+1.6)*relax;
        double current=0;
        if(!Tune.Straight){
            double x=age*(1+.003*g.Speed);
            double a=Phrase.Index*.83+g.Lean*.031;
            current=(2.7*Sin(Tau*.74*x+a)+1.54*Sin(Tau*1.89*x-a*.74)+.82*Sin(Tau*3.74*x+1.3*a))*
                Ease(age/.095)*Ease((span-age)/.097);
        }
        double pulse=Phrase.Impulse*.01;
        double response=pulse*(8.9*Sin(Tau*u)*Ease(age/.04)*Ease((span-age)/.039));
        return weight*(onset+arc+relaxPitch+current+LinePitch(age,span)+response);
    }
    double GestureLevel(double age,double span)
    {
        var g=Phrase.Gesture;
        if(g==default)return 0;
        double u=Clamp(age/span,0,1),open=Ease(age/Min(.14,span*.36));
        double ease=Ease((u-.52)/.48);
        double crest=.117+.00091*g.Stress;
        double bloom=(Style switch{VoiceStyle.Natural=>1,VoiceStyle.Strong=>.71,VoiceStyle.Emotional=>.37,
            VoiceStyle.Wistful=>.46,VoiceStyle.Angry=>.39,_=>.78})*Ease((span-.145)/.4);
        double swell=crest*open*(1-ease)-.05*(1-open)-.074*ease;
        double articulation=.00165*g.Stress*(.62+.38*open)*(1-.4*ease)-.00197*g.Tail*ease;
        double wave=.022*Sin(Tau*.79*age+Phrase.Index*1.86)*Ease(age/.22)*Ease((span-age)/.16);
        double gain=bloom*swell+articulation+wave;
        if(gain>0&&Style is VoiceStyle.Soft or VoiceStyle.Whisper)gain*=Style==VoiceStyle.Soft?.14:.31;
        return gain;
    }
}
