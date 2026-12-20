using static System.Math;
namespace OtoRoom;

public enum VoiceStyle { Natural, Soft, Strong, Manual, Whisper, Emotional, Sad, Happy, Wistful, Angry }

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

internal sealed record VocalPitchMotion(MotionLane Curve,TempoClock Map,int From,int Frame)
{
    internal static VocalPitchMotion? For(MusicItem m,Note note,Func<int,int>? clock)
    {
        if(m.Automation.Active("Pitch") is not {} lane)return null;
        var map=clock?.Target switch{Song s=>s.Clock,TempoClock c=>c,_=>null};
        return map==null?null:new(lane,map,m.From,map.Frame(note.Tick));
    }
    internal double Cents(double seconds)=>Curve.Value(Map.Tick(Frame+seconds*Synth.Rate)-From);
}

// All pitch offsets are in cents. The graph, note audition and rendered
// waveform use the same time base. Manual edits stay in the original notes.
internal readonly partial record struct VoiceCurve(int Pitch,int Detune,int Slide,int Vibrato,int Previous,
    bool EndsPhrase,int Duration,VoiceStyle Style,int Strength,int Next,NoteTuning Tune,int JoinFrames=0,VowelTail? Tail=null)
{
    const double Rate=Synth.Rate;
    // One-neighbour context is part of the value key used by the render cache.
    // A change to the surrounding rhythm must invalidate an otherwise equal note.
    internal VocalPitchMotion? PitchMotion {get;init;}
    internal EmotionCurve? Emotion {get;init;}
    double? CycleRate {get;init;}
    double? CycleDelay {get;init;}
    double CenterOffset {get;init;}
    internal int TimingShift {get;init;}
    internal int Wander {get;init;}
    internal int WanderSeed {get;init;}
    internal double LandingTrim {get;private init;}
    VibratoLink? VibratoAnchor {get;init;}
    internal int? LocalPower {get;init;}
    internal VocalPhrasing Phrase {get;init;}
    internal VocalOnset Recorded {get;init;}
    internal VowelPath? Vowel {get;init;}
    internal int FromFrames {get;init;}
    internal int ToFrames {get;init;}
    internal int LeadFrames {get;init;}
    internal bool Held {get;init;}
    internal bool HoldNext {get;init;}
    internal bool OpenVowel {get;init;}
    internal bool Stops {get;init;}
    internal bool Breath {get;init;}
    static bool Prolong(Note? n)=>n?.Lyric?.Trim() is "ー" or "-";
    static bool IsVowel(Note n)=>Kana.Hiragana(n.Lyric?.Trim()??"あ") is "あ" or "い" or "う" or "え" or "お" or "ぁ" or "ぃ" or "ぅ" or "ぇ" or "ぉ" or "ん" or "ー" or "-";
    internal static bool Rest(Note n)=>n.Lyric?.Trim() is "R" or "r" or "休";
    internal static bool Linked(Note? a,Note? b,Func<int,int>? clock=null,bool includeBreaths=false)
    {
        if(a==null||b==null||a.Tick>=b.Tick||Rest(a)||Rest(b)||!includeBreaths&&(VocalBreath.Is(a)||VocalBreath.Is(b)))return false;
        int gap=b.Tick-a.End;
        // A small rounding difference in imported legato should not make a
        // second voice. A slow tempo must not join across an audible pause.
        return gap is >=-2 and <=8&&(clock==null||clock(b.Tick)-clock(a.End) is >=-660 and <=2150);
    }
    internal static VoiceCurve Create(MusicItem item,Note n,Note? prior,Note? next,int duration,Func<int,int>? clock=null)
    {
        bool linked=Linked(prior,n,clock),ends=!Linked(n,next,clock);
        int Frames(Note adjacent)=>Max(1,clock==null?(int)Min(int.MaxValue,Round((double)duration*adjacent.Length/Max(1,n.Length))):clock(adjacent.End)-clock(adjacent.Tick));
        return new(n.Pitch,n.Detune,n.Slide,n.Vibrato,linked?100*(prior!.Pitch-n.Pitch)+prior.Detune:int.MinValue,
            ends,Max(1,duration),n.Delivery?.Style??item.VoiceStyle,n.Delivery?.Strength??item.Expression??100,ends?0:(next!.Pitch-n.Pitch)*100+next.Detune-n.Detune,n.Tune){
            Emotion=n.Emotion,PitchMotion=VocalPitchMotion.For(item,n,clock),LocalPower=n.Delivery?.Power,FromFrames=linked?Frames(prior!):0,ToFrames=ends?0:Frames(next!),
            Held=linked&&Prolong(n),HoldNext=!ends&&Prolong(next),OpenVowel=IsVowel(n),
            Breath=VocalBreath.Is(n),Stops=!ends&&next!.Lyric?.Trim() is "っ" or "ッ"
        };
    }
    internal VoiceCurve WithNote(Note n)=>this with{Pitch=n.Pitch,Detune=n.Detune,Slide=n.Slide,Vibrato=n.Vibrato,Tune=n.Tune};
    internal double Auto=>Style==VoiceStyle.Manual?0:Strength*.01;
    internal static double Ease(double t){t=Clamp(t,0,1);return t*t*(3-2*t);}
    internal double Length=>Duration/Rate;
    double VowelStart=>LeadFrames/Rate;
    double Body=>Max(.001,Length-VowelStart);
    double TimeWeight(int frames)=>frames<=0?1:.49+.51*Ease((frames/Rate-.07)/.23);
    internal double Speed=>Tune.RateTenths*.1??CycleRate??(Morphing?Emotion!.Rate:VoiceMood.For(Style).Rate);
    double Color=>VoiceMood.For(Style).Shape;
    internal double Scoop{
        get{
            if(Slide!=0)return Slide;
            if(Morphing)return Cross(0,AsLow.Scoop,AsHigh.Scoop);
            if(Breath)return 0;
            if(Tune.NoScoop)return 0;
            double interval=Previous==int.MinValue?0:Previous-Detune;
            // Preserve the pitch centre of quick passing notes. A sustained
            // vowel is already headed for the next pitch before the beat.
            double distance=Previous==int.MinValue?-19:Abs(interval)<12?Held?0:OpenVowel?-1:-3:Clamp(interval*.115,-43,43);
            double legato=Held?.17:OpenVowel&&Previous!=int.MinValue?.76:1;
            if(Phrased){
                if(Previous==int.MinValue)distance=VoiceMood.For(Style).Launch;
                else if(Abs(interval)<25&&!Held)distance=Phrase.Rearticulate?-19:Phrase.Repeated?-12:-3;
                else if(!Held)distance=Clamp(interval*.157,-63,52);
                legato*=(1+.16*Phrase.Accent)*(Phrase.Rearticulate?1.15:1);
                if(Previous==int.MinValue)legato*=1.055+.00164*Phrase.Gesture.Stress;
                else if(Phrase.Gesture.Clarity>=2)legato*=.86;
                else if(!Held)legato*=1.025+.0028*Phrase.Gesture.Roundness;
            }
            if(Phrased&&!Held&&Phrase.Impulse!=0)legato*=1+.0029*Phrase.Impulse;
            return distance*Auto*Color*Ease(Body/.235)*TimeWeight(FromFrames)*legato;
        }
    }
    internal double Release=>Tune.Fall??(Morphing?Cross(Length,AsLow.Release,AsHigh.Release):Breath?0:EndsPhrase||Stops?(Stops?-4:Phrased?-(17+13*Ease(Body/.56))*VoiceMood.For(Style).Drop:-12)*Auto*Ease((Body-.14)/.24):
        Clamp(Next*(HoldNext?.043:.028),-11,11)*Auto*Ease(Body/.215)*TimeWeight(ToFrames));
    internal double SlideSeconds=>Tune.AttackMs*.001??Min(Body*(Held?.19:.285),Morphing?Cross(0,AsLow.SlideSeconds,AsHigh.SlideSeconds):VoiceMood.For(Style).Attack);
    internal double GlideSeconds{
        get{
            if(Previous==int.MinValue)return 0;
            double room=JoinFrames>0?JoinFrames/Rate:.08;
            if(Morphing)return Cross(0,AsLow.GlideSeconds,AsHigh.GlideSeconds);
            double speed=VoiceMood.For(Style).Glide;
            double glide=(.022+Min(1,Abs(Previous-Detune)/540.0)*.034)*speed;
            double limit=Min(room,Min(.077,Length*.33));
            if(Auto>0&&Slide==0){
                // Reserve part of the transition for the preceding vowel. Never
                // let a long destination note consume a short source syllable.
                if(FromFrames>0)limit=Min(limit,FromFrames/Rate*.31);
                glide*=Held?1.4:OpenVowel?1.16:.92;
                if(Phrased&&JoinFrames>0){
                    double reach=Min(1,Abs(Previous-Detune)/595.0);
                    double relaxed=Held?1.24:OpenVowel?1.09:Phrase.SoftAttack?1:.86;
                    double available=Min(room,Min(FromFrames/Rate*.38,Length*.39));
                    limit=Min(.146,available);
                    glide=(.062+.068*reach)*speed*relaxed*(1-.003*Phrase.Gesture.Speed);
                    if(Phrase.Gesture.Clarity>=2)glide*=.87;
                }
            }
            return Max(.001,Min(limit,glide));
        }
    }
    internal double Cents(double seconds,bool joined=false)
    {
        if(Morphing)return Cross(seconds,AsLow.Cents(seconds,joined),AsHigh.Cents(seconds,joined));
        double len=Length,t=Clamp(seconds,0,len),u=t/len;
        // Automatic attacks settle before the body of the vowel. Explicit
        // scoops keep their own timing, independent of the auto strength.
        double scoop=Scoop;
        if(Slide!=0&&Tune.AttackMs==null)scoop*=Exp(-t/(Style==VoiceStyle.Soft?.052:.034));
        else{
            double age=Slide==0&&!Tune.AttackMs.HasValue?t-VowelStart:t;
            double k=1-Ease(age/SlideSeconds);
            scoop*=Slide!=0?k:IncomingShape(age/SlideSeconds);
        }
        double releaseLength=Min(.145,len*(Tune.Fall.HasValue?.33:.23));
        double fall=Release*Ease((t-len+releaseLength)/releaseLength);
        double vib=Oscillation(Held&&Continuous?Min(seconds,len):t);
        double pitch=Detune+scoop+vib+Intonation(t,u)+Intent(t)+HumanCents(t)+TextureCents(t)+RecordedCents(t)+fall+(Tune.Pitch?.Evaluate(u)??0);
        if(LandingTrim!=0)pitch-=LandingTrim*LandingWindow(t);
        if(seconds<0&&joined&&Previous!=int.MinValue){
            double incoming=Tail?.Offset(seconds,Pitch)??Previous;
            return incoming+(pitch-incoming)*JoinShape(seconds);
        }
        return pitch;
    }
    internal double TotalCents(double seconds,bool joined=false)=>Cents(seconds,joined)+(PitchMotion?.Cents(seconds)??0);
    internal double Hertz(double seconds,bool joined)=>440*Pow(2,(Pitch-69+TotalCents(seconds,joined)/100)/12);
    internal double Level(double seconds)=>ShapedLevel(seconds);
}
