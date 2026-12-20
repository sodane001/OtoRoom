using static System.Math;
namespace OtoRoom;

// A breath is one uninterrupted run of syllables. A vowel may span several
// notes (ー), each with a different pitch. Plan time in sample frames so the
// chart, cache, note preview and offline renderer all use the same gesture.
internal readonly record struct VocalPhrasing(int Offset,int Span,bool Cadence,int Index,
    int Emphasis,int Contour,bool SoftAttack,bool Repeated)
{
    internal VocalGesture Gesture {get;init;}
    internal VocalContour Envelope {get;init;}
    internal bool Rearticulate {get;init;}
    internal bool RepeatedVowel {get;init;}
    internal short Impulse {get;init;}
    internal short Soften {get;init;}
    // Only the entrances and releases of a longer run affect its shape.
    // Distance is bounded so edits at the far end of a long passage do not
    // invalidate every cached syllable.
    internal int Before {get;init;}
    internal int After {get;init;}
    internal bool Flowing=>Before+After>0;
    internal int Lead {get;init;}
    internal bool Active=>Span>0;
    internal double Accent=>Emphasis*.01;
    internal double Age=>Offset/(double)Synth.Rate;
    internal double Duration=>Span/(double)Synth.Rate;
    internal static bool Stop(Note note)=>note.Lyric?.Trim() is "っ" or "ッ";
    internal static bool Tie(Note note)=>note.Lyric?.Trim() is "ー" or "-";
    static bool Resonant(Note note)
    {
        string s=Kana.Hiragana(note.Lyric?.Trim()??"あ");
        return s.Length>0&&"あいうえおんまみむめもなにぬねのわやゆよー-".Contains(s[0]);
    }
    internal static VocalPhrasing[] Plan(MusicItem part,Note[] order,Func<int,int> clock,VocalTiming[]? times=null)
    {
        int Start(int i)=>times==null?clock(order[i].Tick):times[i].Start;
        int End(int i)=>times==null?clock(order[i].End):times[i].End;
        var map=new VocalPhrasing[order.Length];
        var metronome=clock.Target switch{Song song=>song.Clock,TempoClock c=>c,_=>null};
        if((part.VoiceStyle==VoiceStyle.Manual||part.Expression==0)&&!order.Any(n=>n.Delivery!=null))return map;
        for(int first=0;first<order.Length;){
            if(VoiceCurve.Rest(order[first])||Stop(order[first])||VocalBreath.Is(order[first])){first++;continue;}
            int last=first;
            // A punctuation mark can split the expression even when there is
            // no space for a physical breath. Never split across an explicit tie.
            bool pause=false;
            while(last+1<order.Length&&!Stop(order[last+1])&&VoiceCurve.Linked(order[last],order[last+1],clock)){
                pause|=order[last].PhraseBreak;
                if(pause&&!Tie(order[last+1]))break;
                last++;
            }
            bool startsAfterMark=first>0&&map[first-1].Envelope.Resolves&&VoiceCurve.Linked(order[first-1],order[first],clock);
            bool marked=pause||order[last].PhraseBreak;
            bool shape=false;
            for(int i=first+1,count=1;i<=last;i++){
                if(!Tie(order[i])&&++count>=3){shape=true;break;}
            }
            int entry=Start(first),exit=End(last);
            int ordinal=0;string previousVowel="-";
            for(int index=first;index<=last;){
                int finish=index;
                while(finish<last&&Tie(order[finish+1]))finish++;
                var n=order[index];int onset=Start(index);
                int span=Max(1,End(finish)-onset);
                int from=index==first?0:n.Pitch-order[index-1].Pitch;
                int to=finish==last?0:order[finish+1].Pitch-order[finish].Pitch;
                bool repeated=index!=first&&from==0;
                int direction=from==0?Sign(to):Sign(from);
                // Local accents follow a leap or a longer stressed syllable.
                // The next breath never changes a previous phrase's shape.
                double previous=index==first?span:Max(1,onset-Start(index-1));
                int emphasis=(index==first?21:0)+Clamp(from*6,-17,32)
                    +(from>0&&to<0?17:0)+(int)Clamp((span/previous-1)*26,-18,28)
                    +(ordinal%2==0?6:-6)+(repeated?-12:0)
                    +(span<Synth.Rate*.18?-17:0)-(finish==last&&index!=first?8:0);
                bool repeatVowel=index!=first&&n.Lyric is {Length:1} word&&
                    "あいうえおん".Contains(Kana.Hiragana(word),StringComparison.Ordinal)&&
                    Kana.Vowel(word)==previousVowel;
                bool repeatedVowel=repeatVowel&&order[index-1].Lyric is {Length:1} priorLyric&&
                    Kana.Hiragana(priorLyric)==Kana.Hiragana(n.Lyric!);
                previousVowel=Kana.Vowel(n.Lyric??"あ");
                var gesture=VocalGesture.Plan(order,index,finish,span,from,to,index==first,finish==last,ordinal,metronome);
                for(int i=index;i<=finish;i++)
                    map[i]=new(Max(0,Start(i)-onset),span,finish==last,
                        ordinal%11,Clamp(emphasis,-55,80),direction,Resonant(n),repeated){
                            Gesture=gesture,Rearticulate=repeatVowel,RepeatedVowel=repeatedVowel,
                            Before=shape?Clamp(onset-entry,0,Synth.Rate):0,
                            After=shape?Clamp(exit-onset-span,0,Synth.Rate):0
                        };
                index=finish+1;ordinal++;
            }
            VocalContour.Shape(order,map,first,last,startsAfterMark,marked);
            VocalRepetition.Shape(order,map,first,last,metronome);
            first=last+1;
        }
        return map;
    }
}

internal readonly partial record struct VoiceCurve
{
    readonly record struct VibratoLink(double Onset,double Cycles,double PriorRate);
    internal VoiceCurve ContinueVibrato(VoiceCurve previous)
    {
        if(!Held||!Continuous||!previous.Continuous||Phrase.Offset<=0)return this;
        // A direction change can speed up or deepen a held vibrato. Integrate
        // its cycles up to the edit instead of re-timing the entire syllable.
        double onset=previous.Onset;
        double shift=(previous.VibratoAnchor?.Cycles??0)+(previous.Speed-Speed)*Max(0,GestureAge-onset);
        return this with{VibratoAnchor=new(onset,shift%1,previous.Speed)};
    }
    bool Phrased=>Phrase.Active&&Auto>0;
    bool Continuous=>Phrased&&Vibrato==0&&!Tune.Straight&&!Tune.StartPercent.HasValue&&!Tune.RateTenths.HasValue;
    bool CustomPitch=>Tune.Pitch!=null||Tune.NoScoop&&Tune.Straight&&Tune.Fall.HasValue;
    double GestureAge=>Continuous?Phrase.Age:0;
    double GestureSpan=>Continuous?Phrase.Duration:Length;
    // Anchor the onset and speed to the entire held vowel. A new syllable
    // restarts the cycle, a new pitch on the same syllable does not.
    double Onset{
        get{
            if(Tune.StartPercent.HasValue)return Length*Tune.StartPercent.Value*.01;
            if(Vibrato!=0)return Length*.35;
            if(!Continuous)return VowelStart+Min(.49,Body*(Held?.40:EndsPhrase?.52:.59));
            if(VibratoAnchor is {} held)return held.Onset;
            double lead=Phrase.Lead/(double)Synth.Rate;
            double delay=CycleDelay??(Morphing?Emotion!.Delay:VoiceMood.For(Style).Delay);
            delay*=1-.0032*Phrase.Gesture.Speed;
            return lead+Min(delay,Max(.001,Phrase.Duration-lead)*(Phrase.Cadence?.47:.56));
        }
    }
    internal double VibratoOn=>Clamp(Onset-GestureAge,0,Length);
    internal double Depth{
        get{
            if(Vibrato!=0)return Vibrato;
            if(Morphing)return Cross(Length*.72,AsLow.Depth,AsHigh.Depth);
            if(Tune.Straight||Auto==0||Breath)return 0;
            double body=Continuous?GestureSpan-Phrase.Lead/(double)Synth.Rate:Body;
            double amount=Continuous?(Phrase.Cadence?23:18)*(1+.2*Phrase.Accent):
                EndsPhrase?21:Held?17:15;
            double growth=Style==VoiceStyle.Emotional?Ease((body-.26)/.34):Ease((body-.34)/.38);
            return Auto*Color*amount*growth*
                (Tune.StartPercent.HasValue?1:Ease((GestureSpan-Onset)*Speed/1.26));
        }
    }
    double Oscillation(double seconds)
    {
        double depth=Depth;
        if(Tune.LeadingDepth.HasValue||Tune.FollowingDepth.HasValue){
            double a=Tune.LeadingDepth??50,b=Tune.FollowingDepth??50;
            depth*=.02*(a+(b-a)*Ease((seconds/Length-.28)/.44));
        }
        if(depth<=0)return 0;
        double dt=GestureAge+seconds-Onset,span=GestureSpan-Onset;
        if(dt<=0||dt>=span)return 0;
        double attack=Ease(dt/Max(.001,Min(Continuous?.19:.108,span*.31)));
        double release=Ease((span-dt)/Max(.001,Min(Continuous?.118:.074,span*.22)));
        double angle=Tau*Speed*dt;
        if(Continuous){
            if(VibratoAnchor is {} anchor)
                angle+=Tau*(anchor.Cycles+(anchor.PriorRate-Speed)*Min(seconds,0));
            // Integrate the change in rate. Modulating frequency by multiplying
            // it by elapsed time would accelerate out of control on long notes.
            angle+=.16*Sin(Tau*.71*dt+Phrase.Index*.6)-.59*(1-Exp(-dt/.24));
            // Grow the vibrato after a sustained vowel has settled. Keep
            // explicit vibrato controls independent of this automatic curve.
            if(Style==VoiceStyle.Emotional)depth*=.70+.44*Ease(dt/Min(.46,span*.62));
            else if(Style==VoiceStyle.Natural)depth*=.83+.17*Ease(dt/Min(.36,span*.53));
            depth*=.91+.085*Sin(Tau*.83*dt+.8)+.055*Sin(Tau*1.27*dt+.31*Phrase.Index);
        }
        return depth*attack*release*Sin(angle);
    }
    // Opening and relaxing the same breath across syllables gives quick
    // runs a contour without adding another vibrato to each short vowel.
    double BreathShape(double age,bool pitch)
    {
        if(!Phrase.Flowing)return 0;
        double start=Phrase.Before/Rate+age,rest=Phrase.After/Rate+Phrase.Duration-age;
        double length=Max(.001,start+rest);
        double amount=Ease((length-.28)/.48);
        if(pitch){
            double lift=Ease(start/.28)*(1-Ease((start-.32)/.61));
            double settle=1-Ease(rest/.62);
            return amount*(4.2*lift-5.3*settle);
        }
        double rise=Style==VoiceStyle.Soft?.48:Style==VoiceStyle.Strong?.23:.36;
        double opening=1-Ease(start/Min(rise,length*.36));
        double ending=1-Ease(rest/Min(.62,length*.46));
        return amount*(.045-.139*opening-.163*ending);
    }
    double Inflection(double t,double u)
    {
        if(Auto==0||CustomPitch||Breath)return 0;
        double arc=Previous==int.MinValue?1:Previous>Detune?-1:1;
        if(!Phrased)return Auto*Color*Ease(Body/.36)*arc*(Held?.42:1)*(1.35*Sin(Tau*u)+.5*Sin(Tau*2*u))*Ease(u*7)*Ease((1-u)*7);
        double age=Max(0,t-VowelStart),duration=Max(.001,Body);
        double s=age/duration;
        double scale=Auto*Color*Ease((duration-.115)/.27);
        double trend=Phrase.Contour==0?arc:Phrase.Contour;
        double sustain=Phrase.Age+t;
        double drift=(2.2*Sin(Tau*.89*sustain)+1.35*Sin(Tau*1.64*sustain+.47*Phrase.Index))
            *Ease(sustain/.14)*Ease((Phrase.Duration-sustain)/.13);
        // A short overshoot follows a pitched onset, not a fresh attack on a tie.
        double arch=Slide!=0||Tune.NoScoop||Held?0:
            trend*(5.6+2*Phrase.Accent)*Ease(age/Min(.115,duration*.3))*(1-Ease((age-.095)/.19));
        double contour=Slide!=0||Tune.NoScoop||Tune.Fall.HasValue?0:
            Min(1.2,Auto)*BreathShape(sustain,true);
        double lift=0;
        if(Style==VoiceStyle.Emotional&&Slide==0&&!Tune.NoScoop&&!Tune.Fall.HasValue){
            double phase=Clamp(sustain/Phrase.Duration,0,1);
            lift=(10+3*Phrase.Accent)*Sin(PI*phase)*Ease((Phrase.Duration-.17)/.34);
            if(Phrase.Cadence)lift-=13*Ease((phase-.72)/.28);
        }
        return scale*(drift+arch*Ease((1-s)*5)+lift)+contour;
    }
    // Keep the outgoing vowel at the written velocity until the new
    // articulation. Very short notes never borrow more than their pre-roll.
    internal double JoinLevelSeconds=>Phrased&&JoinFrames>0?
        Min(JoinFrames/Rate,Clamp(GlideSeconds,OpenVowel?.055:.066,OpenVowel?.084:.092)):Max(.012,GlideSeconds);
    internal double ShapedLevel(double seconds)
    {
        double power=(LocalPower??100)*.01;
        if(seconds<0&&Tail is {} tail){
            double a=tail.Prior.ShapedLevel(seconds+tail.DistanceFrames/(double)Synth.Rate);
            return a+(ShapedLevel(0)-a)*Ease(1+seconds/JoinLevelSeconds);
        }
        if(Morphing)return Cross(seconds,AsLow.ShapedLevel(seconds),AsHigh.ShapedLevel(seconds));
        if(Tune.StartPower.HasValue||Tune.EndPower.HasValue){
            double at=seconds/Length;
            power*=1+.01*((Tune.StartPower??50)-50)*(1-Ease(at/.40))
                +.01*((Tune.EndPower??50)-50)*Ease((at-.55)/.45);
        }
        if(!Phrased)return power;
        double t=Clamp(seconds,0,Length),age=Phrase.Age+t;
        double body=Max(.001,Phrase.Duration),u=age/body;
        var mood=VoiceMood.For(Style);
        double attack=mood.Rise,stress=mood.Stress,opening=mood.Opening;
        double accent=Phrase.Accent;
        double shape=accent*stress+opening*(1-Ease(age/Min(body*.32,attack)))+BreathShape(age,false);
        if(Phrase.Rearticulate)
            shape-=.26*(1-.01*Phrase.Soften)*Ease(body/.19)*(1-Ease(age/Min(body*.30,.064)));
        if(Phrase.RepeatedVowel)
            shape-=(Style==VoiceStyle.Strong?.31:Style==VoiceStyle.Soft?.12:.21)*(1-.01*Phrase.Soften)*Ease(body/.136)*(1-Ease(age/Min(body*.17,.036)));
        shape+=Swell(age,body)+ExpressionVolume(age,body)+GestureLevel(age,body)+LineLevel(u)+RepeatedLevel(u);
        shape+=(.051+accent*.078)*Sin(PI*Clamp(u,0,1));
        shape+=.015*Sin(Tau*1.29*age+.25*Phrase.Index)*Ease(age/.19);
        if(Phrase.Cadence)shape-=(.12+.14*Ease(body/.56))*Ease((u-.64)/.36);
        else shape-=(Phrase.Repeated?.092:.045)*Ease((u-.79)/.21);
        if(Stops)shape-=.14*Ease((t/Length-.67)/.33);
        return power*Clamp(1+Auto*shape,.38,1.34);
    }
    internal double Brightness(double effort,double seconds=0)
    {
        if(!Phrased)return 0;
        if(seconds<0&&Tail is {} tail){
            double before=tail.Prior.ShapedLevel(seconds+tail.DistanceFrames/Rate);
            double color=tail.Prior.Brightness(before,seconds+tail.DistanceFrames/(double)Synth.Rate);
            return color+(Brightness(ShapedLevel(0))-color)*Ease(1+seconds/JoinLevelSeconds);
        }
        if(Morphing)return Cross(seconds,AsLow.Brightness(effort,seconds),AsHigh.Brightness(effort,seconds));
        double shade=VoiceMood.For(Style).Shade;
        return Clamp(shade*Auto+1.05*(effort-1),-.42,.068);
    }
    internal int ReleaseFrames(int baseline)
    {
        if(!Phrased||!EndsPhrase)return baseline;
        if(Morphing)return (int)Round(Cross(Length,AsLow.ReleaseFrames(baseline),AsHigh.ReleaseFrames(baseline)));
        double time=VoiceMood.For(Style).Tail;
        return Max(baseline,(int)Round(Synth.Rate*Min(time,Body*.225)*Ease(Auto)));
    }
}
