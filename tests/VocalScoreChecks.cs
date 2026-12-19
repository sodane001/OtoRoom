using OtoRoom;
using System.IO;
using System.Text.Json;
using static ExtendedChecks;
using static System.Math;
using static OtoRoom.Music;

static partial class Studio16Checks
{
    static Song VoiceExample16(int count=10,int pitch=62)
    {
        var song=new Song{Bpm=120,Bars=12,Tracks=[new Track{Name="うた",Volume=90}]};
        var p=song.Tracks[0].Item;
        p.Name="きみのうた";p.Singer=VoiceLibrary.Demo;p.SingerName=VoiceLibrary.DemoName;p.Span=song.Duration;
        int tick=24,index=0;
        string[] lyrics=["き","み","の","う","た"];
        int[] tune=[0,2,4,7,5];
        for(int i=0;i<count;i++){
            p.Notes.Add(new(){Tick=tick,Length=index==4?192:48,Pitch=pitch+tune[index],Lyric=lyrics[index]});
            tick+=index==4?288:48;index=(index+1)%5;
        }
        return song;
    }
    static void PlaybackPreparation()
    {
        var song=VoiceExample16(3,57);
        var track=song.Tracks[0];var item=track.Item;
        using var engine=new Synth();
        VocalLine Ready(){engine.SetSong(song);return engine.VoiceOf(item)??throw new Exception("missing singer");}
        var line=Ready();
        track.Volume=53;track.Pan=32;item.Gain=74;item.Pan=-30;
        item.Automation=[new("Gain",[new(0,0),new(72,80)])];
        Check(Ready()==line,"mixer and gain curve reuse unchanged singing");
        var output=new float[44100];var again=new float[output.Length];
        engine.Playing=true;engine.Read(output,0,output.Length);
        engine.Pause();engine.Seek(0);engine.Playing=true;Ready();engine.Read(again,0,again.Length);
        Check(again.SequenceEqual(output)&&again.Max()>.01,"identical audio after prepared singer is rewound");
        engine.Pause();
        void Change(Action edit,string reason)
        {
            edit();var next=Ready();
            Check(next!=line&&Ready()==next,"refresh prepared voice on "+reason);line=next;
        }
        var n=item.Notes[1];
        Change(()=>n.Pitch++,"melody");
        Change(()=>n.Lyric="あ","lyric");
        Change(()=>n.PhraseBreak=true,"manual phrase break");
        Change(()=>n.Emotion=new(VoiceStyle.Sad,VoiceStyle.Happy,[new(0,0),new(1000,100)]),"emotion");
        Change(()=>n.Humanize=new(11,7,94),"human timing");
        Change(()=>item.Expression=83,"intensity");
        Change(()=>item.VoiceStyle=VoiceStyle.Strong,"delivery");
        Change(()=>n.Tuning=new(){Fall=18},"manual edit");
        Change(()=>item.Automation=[new("Pitch",[new(0,-170),new(111,10)])],"pitch lane");
        Change(()=>item.Automation[0].Points[1]=new(111,30),"in-place pitch point edit");
        Change(()=>song.TempoMap=[new(48,131)],"tempo");
        Change(()=>item.Notes[1]=n.Copy(),"new note with identical values");
        Check(line.Curves.ContainsKey(item.Notes[1])&&!line.Curves.ContainsKey(n),"the ruler references the current notes");
        var bank=TestVoice();
        item.Singer=bank.Ref.Id;item.ProjectVoice=bank;item.Notes=[new(){Tick=0,Length=170,Pitch=57,Lyric="あ"}];
        line=Ready();
        Check(line.Warning==null&&Ready()==line,"reuse local recorded voice");
        var wave=bank.Resolve("あ",57).File;
        Change(()=>File.SetLastWriteTimeUtc(wave,File.GetLastWriteTimeUtc(wave).AddSeconds(-30)),"a replaced source recording");
        bool canceled=false;
        try{engine.SetSong(song,new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}
        Check(canceled,"reuse still honours cancellation");
        SungWhisper(bank);
    }
    // A synthetic two-harmonic take isolates the breath model from the
    // source. Measure one-period correlation in the middle of the vowel.
    static void SungWhisper(VoiceBank bank)
    {
        var song=new Song{Bpm=120,Bars=2};
        foreach(int pitch in new[]{52,62,69,76}){
            var m=new MusicItem{Tick=0,Span=192,Singer=bank.Ref.Id,ProjectVoice=bank};
            var n=new Note{Tick=0,Length=192,Pitch=pitch,Lyric="あ",Velocity=90,
                Tuning=new(){NoScoop=true,Fall=0,Straight=true}};
            m.Notes=[n];
            int lag=(int)Round(Synth.Rate/(440*Pow(2,(pitch-69)/12.0)));
            double Period(VocalDelivery direction){
                n.Delivery=direction;
                var line=new VocalLine(m,song.Frame);
                if(line.Warning!=null)throw new InvalidDataException(line.Warning);
                float[] wave=new float[Synth.Rate*2];line.Mix(wave,0,Synth.Rate);
                double x=0,y=0,z=0;
                for(int i=Synth.Rate/5;i<Synth.Rate*4/5;i++){
                    double a=wave[i*2],b=wave[(i+lag)*2];
                    x+=a*a;y+=b*b;z+=a*b;
                }
                return z/Sqrt(x*y);
            }
            double sung=Period(VocalDelivery.Natural),sad=Period(VocalDelivery.Sad);
            double wistful=Period(VocalDelivery.Wistful),whisper=Period(VocalDelivery.Whisper);
            Check(sung>.96&&sad>.90&&wistful>.90&&whisper>.58&&whisper<Min(sad,wistful)-.05,
                $"vowel keeps its melody and distinct aspiration across registers at MIDI {pitch}");
        }
    }
    static void VocalScore()
    {
        PlaybackPreparation();
        RepeatedVowels();
        var contour=VoiceExample16(5);
        var cp=contour.Tracks[0].Item;
        var phrase=cp.Notes.ToArray();
        var continuous=VocalPhrasing.Plan(cp,phrase,contour.Frame);
        Check(continuous[3].Envelope.Center>continuous[1].Envelope.Center&&
            continuous[3].Envelope.Entrance==continuous[2].Envelope.Exit&&continuous[3].Envelope.Exit==continuous[4].Envelope.Entrance,
            "a continuous breath swells towards the melodic summit");
        phrase[1].PhraseBreak=true;
        var marked=VocalPhrasing.Plan(cp,phrase,contour.Frame);
        Check(marked[1].Cadence&&marked[1].Envelope.Resolves&&marked[2].Envelope.Leads&&marked[2].Index==0&&
            VoiceCurve.Linked(phrase[1],phrase[2],contour.Frame)&&!continuous[1].Cadence,"punctuation resets expression without a forced gap");
        phrase[2].Lyric="ー";
        var prolonged=VocalPhrasing.Plan(cp,phrase,contour.Frame);
        Check(prolonged[2].Age>0&&prolonged[2].Envelope==prolonged[1].Envelope&&prolonged[3].Envelope.Leads,"a tie carries the inflection before a phrase restart");
        var song=VoiceExample16();var m=song.Tracks[0].Item;
        var n=m.Notes[4];n.Length=245;
        VoiceCurve Tone()=>new VocalLine(m,song.Frame).Curves[n].Curve;
        var baseline=Tone();
        var styles=VocalDelivery.Expressive;
        var energies=new HashSet<double>();var signatures=new HashSet<string>();
        foreach(var d in styles){
            n.Delivery=d;
            var c=Tone();
            var states=Enumerable.Range(0,71).Select(i=>i*c.Length/70).Select(t=>(c.TotalCents(t),c.Air(t),c.Level(t),c.Brightness(c.Level(t),t))).ToArray();
            Check(states.All(v=>double.IsFinite(v.Item1)&&v.Item2 is >=0 and <=1&&v.Item3 is >0 and <2&&double.IsFinite(v.Item4))&&
                energies.Add(Round(states.Average(s=>s.Item3),5))&&signatures.Add(string.Join("/",states.Select(s=>s.Item1.ToString("F1")))),
                "independent pitched expression and volume "+d.Label);
        }
        n.Delivery=null;
        var points=new MotionPoint[]{new(0,0,MotionKind.Ease),new(1000,100)};
        n.Emotion=new(VoiceStyle.Whisper,VoiceStyle.Strong,points);
        points[0]=new(0,88);
        var v=Tone();
        Check(v.Morphing&&v.HasAir&&v.Air(0)>.9&&v.Air(v.Length)<.000001&&v.Air(v.Length*.8)<.13&&v.Level(0)<v.Level(.72)*.68,
            "one note gradually turns a whisper into a projected voice");
        Check(n.Emotion.Weight(0)==0&&Abs(n.Emotion.Weight(.5)-.5)<.00001&&n.Emotion.Weight(1)==1&&
            n.Emotion.Equals(EmotionCurve.Rise())&&m.Copy().Notes[4].Emotion==n.Emotion,"curve is immutable, comparable and copy safe");
        for(int i=0;i<=100;i++){
            double t=v.Length*i*.01;
            if(!double.IsFinite(v.Cents(t))||Abs(v.Cents(t)-v.Cents(t+.00001))>.2)throw new Exception("discontinuous expressive pitch");
        }
        Check(true,"smooth transition keeps a common vibrato phase");
        n.Tuning=new(){StartPercent=41,RateTenths=58,AttackMs=107,Fall=43};n.Vibrato=29;n.Slide=-73;
        var tuned=Tone();
        Check(tuned.Speed==5.8||Abs(tuned.Speed-5.8)<.0001,"vibrato rate follows the hand-tuned note");
        Check(tuned.Scoop==-73&&tuned.Depth==29&&tuned.Release==43&&Abs(tuned.SlideSeconds-.107)<1e-7,"all explicit controls override both style endpoints");
        n.ClearTuning();n.Delivery=VocalDelivery.Straight;
        Check(!Tone().Morphing&&Tone().Cents(.52)==0&&Tone().Air(.52)==0,"automatic morph sleeps while manual-only is selected");
        n.Delivery=null;
        foreach(var kind in Enum.GetValues<MotionKind>()){
            var c=new EmotionCurve(VoiceStyle.Happy,VoiceStyle.Sad,[new(50,77,kind,58,3),new(400,0),new(1000,82)]);
            if(Enumerable.Range(0,1001).Any(i=>c.Weight(i*.001) is <0 or >1))throw new Exception("out-of-bounds blend");
        }
        Check(true,"all fourteen motion shapes work inside one sung note");
        foreach(var kind in Enum.GetValues<MotionKind>()){
            var c=new EmotionCurve(VoiceStyle.Sad,VoiceStyle.Happy,[new(0,0,kind,37,101),new(914,100),new(1000,34)]);
            var phrasePart=VoiceDirection.Section(c,.13,.94);
            var roundTrip=JsonSerializer.Deserialize<EmotionCurve>(JsonSerializer.Serialize(phrasePart));
            if(!phrasePart.Equals(roundTrip)||roundTrip.Handles.Count is <1 or >128)throw new Exception("edit isolated gesture "+kind);
            for(int i=0;i<=2003;i++){
                double u=i/2003d;
                if(Abs(roundTrip.Weight(u)-c.Weight(.13+(.94-.13)*u))>1e-8)throw new Exception("inexact phrase "+kind);
            }
        }
        Check(true,"fast oscillations, jumps and all fourteen shapes retain their exact sample positions across notes");
        int invalidExcerpts=0;
        foreach(var r in new EmotionRange[]{new(-1,.3),new(.6,.6),new(.5,1.2),new(double.NaN,.4)})
            try{_=new EmotionCurve(VoiceStyle.Happy,VoiceStyle.Sad,[new(0,37)],r);}catch(InvalidDataException){invalidExcerpts++;}
        Check(invalidExcerpts==4,"reject invalid emotional time spans");
        int rejects=0;
        foreach(var make in new Func<EmotionCurve>[]{
            ()=>new(VoiceStyle.Sad,VoiceStyle.Sad,[new(5,12)]),()=>new(VoiceStyle.Manual,VoiceStyle.Happy,[new(0,98)]),
            ()=>new(VoiceStyle.Angry,VoiceStyle.Soft,[new(0,101)]),()=>new(VoiceStyle.Sad,VoiceStyle.Soft,[new(500,1),new(50,90)]),
            ()=>new(VoiceStyle.Sad,VoiceStyle.Soft,[new(500,1),new(500,90)]),()=>new(VoiceStyle.Sad,VoiceStyle.Happy,[new(1001,1)]),
            ()=>new(VoiceStyle.Sad,VoiceStyle.Happy,[])})
            try{make();}catch(InvalidDataException){rejects++;}
        Check(rejects==7,"invalid, flat and unordered emotion curves rejected");
        m.Humanize=new(29,17,194);n.Humanize=new(0,0);
        song.TempoMap=[new(155,180),new(270,94,5,8),new(725,194,3,4)];m.Span=song.Duration;
        var times=VocalTiming.Plan(m,[..m.Notes],song.Frame);
        Check(times[4].Shift==0&&times[4].Pitch==0&&times.Any(t=>t.Shift!=0)&&
            times.All(t=>Abs(t.Shift)<=VocalTake.Ms(29)&&t.Span>0),"bounded human timing and per-note opt out across tempo changes");
        Check(Enumerable.Range(1,4).All(i=>times[i].Start==times[i-1].End),"legato boundaries remain shared after timing variation");
        Check(times.SequenceEqual(VocalTiming.Plan(m,[..m.Notes],song.Frame)),"timing is stable on successive renders");
        var moving=m.Copy();moving.Humanize=m.Humanize with{Seed=195};
        Check(!times.SequenceEqual(VocalTiming.Plan(moving,[..moving.Notes],song.Frame)),"human pattern seed provides an alternate take");
        var oldLine=new VocalLine(m,song.Frame);
        var test=m.Notes[3];var human=oldLine.Curves[test].Curve;
        var aligned=human with{Wander=0};
        double diff=Enumerable.Range(1,70).Max(i=>Abs(human.Cents(i*human.Length/70)-aligned.Cents(i*aligned.Length/70)));
        Check(diff>.3&&diff<=17.0001,"intonation fluctuation stays inside the specified cents");
        var manual=new NoteTuning{Pitch=new([new(140,44),new(700,-83)])};
        Check((human with{Tune=manual}).Cents(.12)==(aligned with{Tune=manual}).Cents(.12),"hand drawn pitch retains its contour");
        int[] grid=m.Notes.SelectMany(q=>new[]{q.Tick,q.Length,q.Pitch}).ToArray();
        var output=Render(song,613,0,1000);
        Check(Enumerable.Range(0,2000).Any(i=>Abs(output[i+song.Frame(35)*2])>.001)&&output.SequenceEqual(Render(song,161,0,1000)),
            "listen and export agree for seeded performances at different block sizes");
        Check(m.Notes.SelectMany(q=>new[]{q.Tick,q.Length,q.Pitch}).SequenceEqual(grid),"human timing never rewrites the score");
        m.Notes[1].Delivery=VocalDelivery.Angry;m.Notes[5].Delivery=VocalDelivery.Wistful;
        n.PhraseBreak=true;
        string file=Root+"VoiceExpression";
        song.Save(file+".otoroom");
        var copy=Song.Load(file+".otoroom");
        Ust.Save(file+".ust",m,song.Bpm);
        var ust=Ust.Load(file+".ust",new(VoiceLibrary.Demo,VoiceLibrary.DemoName,""),out _);
        bool Preserved(MusicItem item)=>item.Humanize==m.Humanize&&item.Notes.Select(q=>(q.Delivery,q.Emotion,q.Humanize,q.PhraseBreak)).SequenceEqual(m.Notes.Select(q=>(q.Delivery,q.Emotion,q.Humanize,q.PhraseBreak)));
        Check(Preserved(copy.Tracks[0].Item)&&Preserved(ust)&&Render(song,257,0,1000).SequenceEqual(Render(copy,772,0,1000)),
            "new directions, punctuation, curves and variation round trip through project and UST");
        Check(!new VocalHumanize(58,10,22).Valid()&&!new VocalHumanize(5,-1,12).Valid()&&!new VocalHumanize(20,8,100000).Valid(),"out-of-range human voice values rejected");
        BreathTests();
        HarmonyTests();
        LongExpression();
    }
    static void LongExpression()
    {
        var s=VoiceExample16(1,57);s.Bars=24;s.Bpm=120;
        var m=s.Tracks[0].Item;var n=m.Notes.Single();
        m.Span=n.Length=s.Duration;n.Lyric="あ";n.Tick=0;n.Emotion=EmotionCurve.Rise();
        m.Automation=[new("Pitch",[new(0,0),new(19*192,0),new(22*192,1200),new(26*192,1200),new(29*192,0)])];
        var live=new VocalLine(m,s.Frame);
        var c=live.Curves[n].Curve;
        Check(VocalTake.RenderLength(s.Frame(s.Duration),c)==s.Frame(s.Duration)&&
            VocalTake.RenderLength(800*Synth.Rate,c)==VocalTake.Capacity,"protect long control envelopes and bound pathological durations");
        double Energy(int second,double hz){
            int at=second*Synth.Rate;
            int length=Synth.Rate/10;
            var data=new float[2*length];
            live.Seek(at);live.Mix(data,at,at+length);
            double a=0,b=0;
            for(int j=0;j<length;j++){
                double u=Tau*hz*j/Synth.Rate;a+=Cos(u)*data[2*j];b+=Sin(u)*data[2*j];
            }
            return a*a+b*b;
        }
        Check(Energy(24,440)>4*Energy(24,220)&&Energy(15,220)>1,"hear a pitch rise in the middle of a 48 second sung note");
    }

    static void BreathTests()
    {
        var song=VoiceExample16(20);var m=song.Tracks[0].Item;
        var six=new Measure(0,42,330,6,8);
        Check(new[]{42,90,138,186,234,282,284}.Select(six.AccentAt).SequenceEqual([3,1,1,2,1,1,0]),
            "compound pulse for vocal timing respects the previous meter boundary");
        var odd=new Measure(0,0,336,7,8);
        Check(new[]{0,48,96,144,192,240,288}.Select(odd.AccentAt).SequenceEqual([3,1,2,1,2,1,1]),
            "odd meter accents avoid a flat four-beat interpretation");
        var before=m.Copy();var plan=BreathPlan.Make(m,song,new(Distance:0));
        Check(plan.Added.Count==3&&plan.Synthetic==3&&plan.Shortened==0&&m.Notes.Count==20,"plan inhalations in real gaps without mutating source");
        plan.Apply(m);
        Check(plan.Added.All(a=>a.GeneratedBreath&&a.Length>0&&!before.Notes.Any(b=>a.Tick<b.End&&a.End>b.Tick)),"new breaths are ordinary editable notes in free space");
        var voices=new VocalLine(m,song.Frame);
        var b=m.Notes.First(t=>t.GeneratedBreath);
        var v=voices.Curves[b];
        int first=song.Frame(b.Tick),last=song.Frame(b.End);
        var pcm=new float[2*last];voices.Mix(pcm,0,last);
        Check(v.Early==0&&v.Curve.Breath&&v.Curve.Depth==0&&v.Curve.Scoop==0&&Rms(pcm,first,last) is >.002 and <.05,
            "unvoiced fallback audible within the reserved interval");
        var again=BreathPlan.Make(m,song,new(Distance:0));again.Apply(m);
        Check(again.Removed==3&&m.Notes.Count==23,"reapplying does not stack duplicate breaths");
        m.Notes.First(t=>t.GeneratedBreath).AutoBreath=false;
        var clear=BreathPlan.Make(m,song,new(),clear:true);clear.Apply(m);
        Check(m.Notes.Count==21&&m.Notes.Count(OtoRoom.VocalBreath.Is)==1&&clear.Removed==2,"removal protects manual breaths");
        m=before.Copy();
        var chosen=m.Notes.Take(7).ToHashSet();
        plan=BreathPlan.Make(m,song,new(Distance:0),chosen);
        Check(plan.Added.Count==1&&plan.Added[0].End<m.Notes[5].Tick,"breath placement restricted to selected phrases");
        var fixedAir=BreathPlan.Make(m,song,new(Distance:0,Adaptive:false));
        Check(fixedAir.Added.All(n=>n.Velocity==91&&n.Delivery.Power==60)&&fixedAir.Added[0].Length>plan.Added[0].Length&&plan.Added[0].Velocity<91,
             "keep direct breath settings and adapt light intakes to short phrases");
        var quiet=m.Copy();quiet.Notes[5].Delivery=VocalDelivery.Whisper;
        var airy=BreathPlan.Make(quiet,song,new(Distance:0));
        Check(airy.Added[0].Velocity<airy.Added[1].Velocity,"lighter intake in front of a whisper");
        var many=m.Copy();
        var edges=many.Notes.Take(6).Concat(many.Notes.Skip(14)).ToHashSet();
        var local=BreathPlan.Make(many,song,new(Distance:0),edges);
        Check(local.Added.Count==2&&local.Added.All(n=>n.Tick<many.Notes[5].Tick||n.Tick>=many.Notes[14].End),
             "Ctrl-selected separated groups leave the middle phrase untouched");
        local.Apply(many);var redo=BreathPlan.Make(many,song,new(Distance:0),edges);redo.Apply(many);
        Check(redo.Removed==2&&many.Notes.Count==22,"reapply to note pairs without explicitly selecting their generated breaths");
        var marks=new HashSet<int>();
        var split=Kana.SingingWords("きみ、[a か] の\nうた。",null,64,marks);
        Check(split.SequenceEqual(new[]{"き","み","a か","の","う","た"})&&marks.SetEquals([1,3,5]),"punctuation and line breaks survive Japanese mora parsing");
        m.Notes[4].PhraseBreak=true;
        m.Notes[4].Length=288;
        plan=BreathPlan.Make(m,song,new(MarksOnly:true));
        Check(plan.Added.Count==0&&plan.Skipped==1,"no syllable is silently shortened to fit a breath");
        plan=BreathPlan.Make(m,song,new(Shorten:true,MarksOnly:true));plan.Apply(m);
        Check(m.Notes[4].Length<288&&m.Notes[5].GeneratedBreath&&plan.Shortened==1,"optional pause at a comma");
        string file=Root+"Breath.ust";
        Ust.Save(file,m,song.Bpm);
        var loaded=Ust.Load(file,new(VoiceLibrary.Demo,VoiceLibrary.DemoName,""),out _);
        BreathPlan.Make(loaded,song,new(),clear:true).Apply(loaded);
        Check(loaded.Notes.Count==20&&loaded.Notes[4].Length==288,"clear automatically reserved space after UST round trip");
        m.Notes[4].Length=31;
        BreathPlan.Make(m,song,new(),clear:true).Apply(m);
        Check(m.Notes[4].Length==31,"clearing generated breaths leaves manually resized notes alone");
        m=before.Copy();m.Notes.Insert(5,new(){Lyric="R",Tick=m.Notes[4].End,Length=96,Pitch=60});
        plan=BreathPlan.Make(m,song,new(MarksOnly:true));plan.Apply(m);
        Check(m.Notes[5].Lyric=="R"&&m.Notes[5].Length<96&&m.Notes[5].End<=m.Notes[6].Tick&&m.Notes[6].GeneratedBreath,"allocate only the tail of an explicit rest");
        BreathPlan.Make(m,song,new(),clear:true).Apply(m);
        Check(m.Notes[5].Length==96&&m.Notes[5].Lyric=="R","restore explicit rest duration");
    }
    static void HarmonyTests()
    {
        var song=VoiceExample16(20);var item=song.Tracks[0].Item;
        song.Guidance=new(2);
        song.Progression=Progressions.Template(2,song.Guide);
        foreach(int i in Enumerable.Range(0,ChorusOptions.Patterns.Length)){
            var made=VocalHarmony.Make(song,[(item,[..item.Notes])],new(Pattern:i,FollowChords:true));
            Check(made.Tracks.Length==ChorusOptions.Patterns[i].Intervals.Length&&made.Tracks.All(t=>t.Item.Valid(song.Limit)&&
                t.Item!=item&&t.Item.Notes[1]!=item.Notes[1]&&t.Item.Notes.Select(n=>n.Lyric).SequenceEqual(item.Notes.Select(n=>n.Lyric))&&
                t.Item.Notes.All(n=>song.Guide.Has(n.Pitch))&&t.Item.Singer==item.Singer),
                "valid independent harmony lines "+ChorusOptions.Patterns[i].Name);
        }
        var pair=VocalHarmony.Make(song,[(item,[..item.Notes.Take(6)])],new(2,Smooth:false));
        Check(pair.Tracks[0].Pan==-pair.Tracks[1].Pan&&pair.Tracks[0].Notes[0].Pitch==66&&pair.Tracks[1].Notes[0].Pitch==59&&pair.Tracks.All(t=>t.Notes.Count==6),
            "exact upper and lower diatonic thirds from a selection");
        item.Notes[1].Lyric="ー";
        var slice=VocalHarmony.Make(song,[(item,[item.Notes[1]])],new(1));
        Check(slice.Tracks[0].Notes[0].Lyric=="い","start a harmony on a held vowel");
        var both=VocalHarmony.Make(song,[(item,[..item.Notes])],new(11));
        Check(both.Tracks[0].Item.Humanize.Seed!=both.Tracks[1].Item.Humanize.Seed&&
            !Render(new(){Tracks=[both.Tracks[0]]},409,0,360).SequenceEqual(Render(new(){Tracks=[both.Tracks[1]]},409,0,360)),
            "different timing and pitch patterns for doubles");
    }
}
