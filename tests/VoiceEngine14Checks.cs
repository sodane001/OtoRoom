using OtoRoom;
using NAudio.Wave;
using System.IO;
using System.Runtime.InteropServices;
using static System.Math;
using static ExtendedChecks;

static class VoiceEngine14Checks
{
    const int Fs=Synth.Rate;
    [DllImport("OtoRoom.Voice.dll",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    static extern int AnalyzeVoice([In]float[] pcm,int count,[Out]float[] packed,int capacity,int fft);
    static float[] Analyze(float[] pcm)
    {
        var data=new float[1027*212];
        int n=AnalyzeVoice(pcm,pcm.Length,data,data.Length,1024);
        if(n<140||!data.All(float.IsFinite))throw new Exception("invalid analysis");
        return data;
    }
    static void Stability()
    {
        // Source-free regression: a moving spectral balance with a weaker
        // subharmonic. The vowel never becomes silent or unvoiced.
        foreach(int frequency in new[]{220,292,295,340,405}){
            var x=new float[33075];
            for(int i=0;i<x.Length;i++){
                double t=i/(double)Fs,p=.5+.5*Tanh((t-.31)*13),q=Tau*t*frequency;
                x[i]=(float)((.1+.2*p)*Sin(q)+.22*Cos(2*q)+.17*Cos(3*q)+.16*Cos(6*q)+.12*Sin(8*q)+.05*(1-p)*Cos(.42*q));
            }
            var y=Analyze(x);
            var body=Enumerable.Range(16,121).Select(i=>y[i*1027]).ToArray();
            Check(body.Min()>0&&body.Count(f=>Abs(f-frequency)>15)<=1,$"stable fundamental across timbre change at {frequency} Hz ({body.Min():0.0} to {body.Max():0.0})");
        }
        foreach(int harmonic in new[]{2,3,4,5}){
            var rng2=new Random(315+harmonic);
            foreach(int f in new[]{118,156,250,417}){
                var source=new float[Fs*3/4];
                for(int i=0;i<source.Length;i++){
                    double phase=Tau*f*i/Fs;
                    source[i]=(float)(.025*Sin(phase)+.02*Sin((harmonic+1)*phase)+.27*Sin(harmonic*phase)
                        +.04*Sin(2*harmonic*phase)+.018*(rng2.NextDouble()-.5));
                }
                var estimate=Analyze(source);
                var wrong=Enumerable.Range(15,119).Count(i=>Abs(estimate[i*1027]-f)>f*.13);
                if(wrong>2)throw new Exception($"dominant partial {harmonic} / {f} Hz: {wrong} wrong frames");
            }
            Check(true,"weak fundamental under a strong harmonic × "+harmonic);
        }
        var voice=new float[Fs];var rng=new Random(814);
        for(int i=0;i<voice.Length;i++){
            double t=i/(double)Fs;
            voice[i]=t<.32||t>.7?(float)(.4*Sin(Tau*t*245)):t<.54?(float)(.4*(rng.NextDouble()-.5)):0;
        }
        var test=Analyze(voice);
        Check(Enumerable.Range(69,34).All(k=>test[k*1027+514]>.98)&&Enumerable.Range(112,24).All(k=>test[k*1027]==0),
            "pitch repair leaves unvoiced noise and gaps unvoiced");
        Check(Enumerable.Range(28,140).All(k=>test[k*1027] is >=0 and <=1100),"bounded native analysis");
    }
    static void Alignment()
    {
        int length=VocalTake.Ms(28);
        foreach(int hz in new[]{125,220,330,490,770}){
            double minimum=1;
            for(int test=0;test<16;test++){
                float[] a=new float[1500],b=new float[1500];
                double tau=Tau*hz/Fs;
                for(int k=0;k<a.Length;k++){
                    double phi=tau*k,r=phi+Tau*test/16;
                    a[k]=(float)(.33*Sin(phi)+.13*Sin(phi*2));
                    b[k]=(float)(.33*Sin(r)+.13*Sin(r*2));
                }
                var match=VocalJoin.Measure(a,0,b,length,hz);
                if(match.Delay<0||match.Delay>VocalTake.Ms(7))throw new Exception("unbounded phase offset");
                double dry=0,wet=0;
                for(int i=length*2/5;i<length*3/5;i++){
                    double p=(i-match.Delay)/(double)(length-match.Delay);
                    double val=a[i]*VocalJoin.Fade(1-p,match.Compensation)+b[i-match.Delay]*VocalJoin.Fade(p,match.Compensation);
                    dry+=a[i]*a[i];wet+=val*val;
                }
                minimum=Min(minimum,wet/dry);
            }
            Check(minimum>.64,$"phase-safe vowel joins at {hz} Hz ({10*Log10(minimum):0.0} dB)");
        }
        Check(VocalJoin.Measure([],0,[],0,200)==default&&VocalJoin.Measure(new float[1500],0,new float[1500],length,200)==default,
            "no forced alignment on silence and very short overlap");
    }
    static void Expression()
    {
        var song=new Song{Bpm=120,Bars=6};
        var track=song.Tracks[0];track.Item.Singer=VoiceLibrary.Demo;
        foreach(char kana in "あーーああRあっみく"){
            track.Add(track.Notes.Count*96,60,96);
            track.Notes[^1].Lyric=kana.ToString();
        }
        var m=track.Item;var notes=track.Notes.ToArray();
        var line=new VocalLine(m,song.Frame);
        VoiceCurve Curve(int i)=>line.Curves[notes[i]].Curve;
        Check(Curve(0).Phrase.Duration==1.5&&Curve(1).Phrase.Age==.5&&Curve(2).Phrase.Age==1,"prolonged vowels share one gesture");
        Check(Curve(1).Depth>10&&Curve(1).VibratoOn==0&&Abs(Curve(1).Cents(.5)-Curve(2).Cents(0))<.01,"no pitch reset at a tied note");
        Check(Curve(3).Phrase.Rearticulate&&!Curve(1).Phrase.Rearticulate&&Curve(3).Level(0)<Curve(1).Level(0)-.15,"repeated syllables get a new attack, ties keep their energy");
        Check(Curve(4).Phrase.Cadence&&Curve(6).Phrase.Index==0&&Curve(8).Phrase.Index==0,"rests and closures reset the breath");
        Check(Curve(0).Phrase.Flowing&&Curve(0).Phrase==Curve(1).Phrase with{Offset=0}&&
            Curve(4).Phrase.RepeatedVowel&&!Curve(3).Phrase.RepeatedVowel&&!Curve(8).Phrase.Flowing,
            "one breath spans several written syllables without re-articulating held vowels");
        var tail=Curve(4);
        var flat=tail with{Phrase=tail.Phrase with{Before=0,After=0,RepeatedVowel=false}};
        Check(tail.Level(0)<flat.Level(0)-.10&&tail.Cents(.41)<flat.Cents(.41)&&tail.Level(.46)<flat.Level(.46),
            "two written vowels have separate attacks and a gradual pitch and level release");
        var edit=new PitchEnvelope([new(50,18),new(350,-32),new(990,7)]);
        Check((tail with{Tune=new(){Pitch=edit}}).Cents(.41)==(flat with{Tune=new(){Pitch=edit}}).Cents(.41),
            "phrase motion leaves hand-drawn pitch intact");
        Check(Curve(9).ReleaseFrames(550)>550&&Curve(9).Level(.48)<Curve(9).Level(.20),"gentler release at phrase end");
        Check(Enumerable.Range(0,51).All(i=>double.IsFinite(Curve(1).Cents(i*.01))&&Curve(1).Level(i*.01) is >.3 and <1.4),"finite dynamics");
        notes[0].Delivery=VocalDelivery.Strong;notes[1].Delivery=VocalDelivery.Soft;notes[2].Delivery=VocalDelivery.Strong;
        line=new VocalLine(m,song.Frame);
        Check(Curve(1).VibratoOn==0&&Curve(1).Speed<Curve(0).Speed&&Curve(2).Speed==Curve(0).Speed&&
            Curve(1).Depth<Curve(0).Depth,"a direction change on a held vowel keeps the original vibrato onset");
        foreach(var n in notes.Take(3))n.Delivery=null;
        line=new VocalLine(m,song.Frame);
        var original=Curve(1);
        notes[2].Lyric="あ";line=new VocalLine(m,song.Frame);
        Check(Curve(1)!=original&&Curve(1).Phrase.Duration==1,"editing a tie invalidates the previous vowel");
        notes[2].Lyric="ー";
        foreach(var style in new[]{VoiceStyle.Strong,VoiceStyle.Soft,VoiceStyle.Natural}){
            m.VoiceStyle=style;m.Expression=150;
            var n=notes[1];
            n.Vibrato=42;n.Detune=8;n.Slide=-90;n.Tuning=new(){Fall=61,AttackMs=100,StartPercent=60,RateTenths=50};
            line=new VocalLine(m,song.Frame);
            var c=Curve(1);
            Check(c.Scoop==-90&&c.Release==61&&c.Depth==42&&c.Speed==5&&Abs(c.VibratoOn-.30)<1e-9&&c.SlideSeconds==.1,"manual parameters win in "+style);
            n.ClearTuning();
        }
        m.Expression=0;line=new VocalLine(m,song.Frame);
        Check(Enumerable.Range(0,100).All(i=>Curve(1).Cents(.005*i)==0&&Curve(1).Level(.005*i)==1),"zero expression is dry");
        m.Expression=100;m.VoiceStyle=VoiceStyle.Natural;
        var engine=new VocalLine(m,song.Frame);var dry=new float[Fs*6*2];engine.Mix(dry,0,dry.Length/2);
        int frames=529;
        foreach(int start in new[]{15,20800,35211,76782,115200,160200,192931}){
            var slice=new float[frames*2];engine.Seek(start);engine.Mix(slice,start,start+frames);
            if(!slice.SequenceEqual(dry.Skip(start*2).Take(frames*2)))throw new Exception("non-deterministic seek");
        }
        Check(true,"seeks through connected vowels exactly reproduce the original samples");
    }
    static void Articulation()
    {
        var source=new float[1027*121];
        for(int i=0;i<120;i++){
            source[i*1027]=i switch{<9=>310,<16=>303,<24=>293,_=>300};
            source[i*1027+514]=.08f;
        }
        var onset=VocalOnset.Measure(source,1027,0,7000,25000);
        Check(onset.Value(.02)>7&&onset.Value(.10)<-4&&onset.Value(.14)==0,"extract a relative attack, never absolute intonation");
        for(int i=0;i<12;i++)source[i*1027]=600;
        Check(VocalOnset.Measure(source,1027,0,7000,25000).Value(.02)==0,"isolated octave error is not an expressive pitch change");
        var n=new Note{Pitch=60,Lyric="し",Length=96};
        var c=VoiceCurve.Create(new(),n,null,null,Fs) with{Recorded=onset,Phrase=new(0,Fs,true,0,15,1,false,false)};
        Check(c.RecordedCents(.02)>7&&c.RecordedCents(.3)==0,"apply only near the attack");
        Check((c with{Slide=-50}).RecordedCents(.02)==0&&(c with{Held=true}).RecordedCents(.02)==0&&
            (c with{Tune=new(){Pitch=new([new(200,30)])}}).RecordedCents(.02)==0&&
            (c with{Style=VoiceStyle.Manual}).RecordedCents(.02)==0,"respect manual attacks, pitch curves and sustained vowels");
        var dry=new float[Fs/2];
        for(int i=0;i<dry.Length;i++)dry[i]=(float)(.24*Sin(Tau*292*i/Fs));
        var wet=(float[])dry.Clone();
        VocalSibilance.Soften(wet,c);
        Check(wet.SequenceEqual(dry),"full-level pitched vowels remain bit-identical through the sibilance filter");
        for(int i=4900;i<14500;i++)dry[i]+=(float)(.29*Sin(Tau*9160*i/Fs));
        wet=(float[])dry.Clone();
        VocalSibilance.Soften(wet,c with{Style=VoiceStyle.Manual});
        Check(wet.SequenceEqual(dry),"manual voice bypasses automatic sibilance filter");
        VocalSibilance.Soften(wet,c);
        static double Component(float[] data,double freq){
            double sum=0;
            for(int j=6000;j<14000;j++)sum+=data[j]*Sin(Tau*freq*j/Fs);
            return sum/4000;
        }
        Check(Component(wet,9160)<.21&&Component(wet,9160)>.105&&Abs(Component(wet,292)-.24)<.002,
            "reduce strong high-band bursts without ducking the vowel");
    }
    static void ShortRest()
    {
        var song=new Song{Bpm=260};
        var part=song.Tracks[0].Item;part.Singer=VoiceLibrary.Demo;
        var first=new Note{Pitch=60,Tick=20,Length=96,Lyric="あ"};
        var rest=new Note{Pitch=60,Tick=116,Length=4,Lyric="R"};
        var next=new Note{Pitch=61,Tick=120,Length=84,Lyric="し"};
        part.Notes=[first,rest,next];
        var line=new VocalLine(part,song.Frame);
        int from=song.Frame(rest.Tick),to=song.Frame(next.Tick);
        var samples=new float[2*song.Frame(next.End)];line.Mix(samples,0,samples.Length/2);
        Check(line.Curves[next].Early<=(to-from)/4&&samples.Skip(2*from).Take((to-from)*3/2).All(v=>v==0),
            "a fast sung consonant leaves the marked rest quiet");
    }
    static void Sustain()
    {
        var song=new Song{Bpm=120,Bars=27};
        var part=song.Tracks[0].Item;part.Singer=VoiceLibrary.Demo;
        var note=new Note{Lyric="う",Pitch=63,Tick=0,Length=9024};part.Notes.Add(note);
        var line=new VocalLine(part,song.Frame);
        var sound=new float[2*song.Frame(note.Length)];
        line.Mix(sound,0,sound.Length/2);
        double Energy(int pos){
            double e=0;for(int i=pos-441;i<pos+441;i++)e+=sound[2*i]*sound[2*i];
            return e;
        }
        double worst=1;
        for(int i=9*Fs;i<46*Fs;i+=119){
            double middle=Energy(i);
            worst=Min(worst,middle/Sqrt(Energy(i-2500)*Energy(i+2500)));
        }
        Check(worst>.52&&sound.All(float.IsFinite),"phase-aligned sustain stays voiced across the middle loop and its exit");
        foreach(int at in new[]{12*Fs-270,17*Fs,18*Fs+735,25*Fs,29*Fs+4200,31*Fs,46*Fs}){
            var actual=new float[3600];line.Seek(at);line.Mix(actual,at,at+actual.Length/2);
            Check(actual.SequenceEqual(sound.Skip(at*2).Take(actual.Length)),"exact seek into sustained vowel at "+at);
        }
    }
    static void SingleVowels()
    {
        string dir=Path.Combine(Environment.GetEnvironmentVariable("OTOROOM_PROFILE"),"CV-first");
        Directory.CreateDirectory(dir);
        foreach(var (file,bright) in new[]{("one",true),("two",false)}){
            using var w=new WaveFileWriter(Path.Combine(dir,file+".wav"),new WaveFormat(Fs,16,1));
            for(int i=0;i<Fs*3/5;i++){
                double q=Tau*285*i/Fs;
                double value=.20*Sin(q)+(bright?.27:.039)*Sin(2*q)+(bright?.058:.245)*Sin(4*q);
                w.WriteSample((float)(value*Min(1,i/1800.0)));
            }
        }
        File.WriteAllText(Path.Combine(dir,"prefix.map"),"A4\t高_\t強\r\n",Kana.Japanese);
        File.WriteAllText(Path.Combine(dir,"oto.ini"),string.Join("\r\n",new[]{
            "one.wav=あ,0,60,-560,5,4","two.wav=い,0,56,-560,6,6","one.wav=し,0,184,-560,110,-12",
            "two.wav=高_a い強,0,260,-550,165,82","one.wav=高_あ強,0,72,-550,7,3",
            "two.wav=a え,0,290,-550,193,80","one.wav=i さ,0,332,-560,224,72"}),Kana.Japanese);
        using(var w=new WaveFileWriter(Path.Combine(dir,"inhale.wav"),new WaveFormat(Fs,16,1))){
            var r=new Random(173);
            for(int i=0;i<Fs/2;i++)w.WriteSample((float)(.35*(r.NextDouble()-.5)*(.5+.5*Sin(PI*i/(Fs/2)))));
        }
        File.AppendAllText(Path.Combine(dir,"oto.ini"),"\r\ninhale.wav=息1,0,0,-480,0,0",Kana.Japanese);
        var bank=VoiceBank.Open(dir);VoiceLibrary.Register(bank,false);
        Check(bank.Resolve("息",60)?.Alias=="息1"&&bank.Resolve("ブレス",60)?.Alias=="息1"&&bank.Resolve("息3",60)==null,
            "only unnumbered breaths use an available numbered sample");
        Check(VocalLine.Vcv(bank.Resolve("い",69,"a"))&&!VocalLine.Vcv(bank.Resolve("あ",69,"a"))&&
            bank.Resolve("い",69,"a").Alias=="高_a い強","recognize connected takes inside a pitch prefix and suffix");
        var song=new Song{Bpm=134,Bars=6};
        var alone=new MusicItem{Singer=bank.Ref.Id};
        var initial=new Note{Tick=96,Length=96,Pitch=62,Lyric="え"};
        var consonant=new Note{Tick=288,Length=96,Pitch=62,Lyric="さ"};
        alone.Notes=[initial,consonant];
        var separated=new VocalLine(alone,song.Frame);
        var recording=new float[2*song.Frame(consonant.End)];
        separated.Mix(recording,0,recording.Length/2);
        Check(separated.Warning==null&&separated.Curves[initial].Early<=VocalTake.Ms(10)&&
            separated.Curves[consonant].Early==VocalTake.Ms(102)&&recording.Take((song.Frame(96)-VocalTake.Ms(11))*2).All(x=>x==0)&&
            recording.Max(Math.Abs)>.02,"VCV fallback removes an unrelated vowel but retains fricative time");
        initial.Lyric="a え";consonant.Lyric="i さ";
        var explicitTake=new VocalLine(alone,song.Frame);
        Check(explicitTake.Curves[initial].Early==VocalTake.Ms(193)&&explicitTake.Curves[consonant].Early==VocalTake.Ms(224)&&
            !bank.Resolve("え",62,"a").AlternateVowel&&bank.Resolve("え",62,"-").AlternateVowel,
            "VCV connections and explicitly typed aliases retain their recorded pre-roll");
        var item=song.Tracks[0].Item;item.Singer=bank.Ref.Id;
        var a=new Note{Lyric="あ",Tick=0,Length=96,Pitch=61};
        var b=new Note{Lyric="い",Tick=96,Length=96,Pitch=65};
        item.Notes=[a,b];
        int at=song.Frame(b.Tick);
        float[] Play(VocalLine line){
            if(line.Warning!=null)throw new Exception(line.Warning);
            var sound=new float[2*song.Frame(b.End)];
            line.Mix(sound,0,sound.Length/2);
            return sound;
        }
        var line=new VocalLine(item,song.Frame);
        var data=Play(line);
        foreach(var (before,after,can) in new[]{
            ("ろ","う",true),("キョ","ウ",true),("せ","い",true),("と","お",true),("え","え",true),("ナ","ア",true),
            ("う","え",false),("か","う",false),("あ","い",false),("き","み",false),("息","い",false),("っ","う",false),
            ("ん","う",false),("a そ","う",false),("a","あ",false),("R","い",false),("し","し",false)}){
            Note[] written=[new(){Lyric=before,Tick=0,Length=96},new(){Lyric=after,Tick=96,Length=96,LongVowel=true}];
            var effective=VocalReading.Resolve(written,song.Frame);
            if((effective[1].Lyric=="ー")!=can||written[1].Lyric!=after)throw new Exception(before+after+" vowel rule");
            written[0].Length=48;
            if(VocalReading.Resolve(written,song.Frame)[1].Lyric!=after)throw new Exception("vowel across rest");
        }
        Check(true,"long-vowel rules keep other vowels, explicit aliases, consonants and gaps intact");
        a.Lyric="し";b.LongVowel=true;
        var sustained=new VocalLine(item,song.Frame);var sustainedWave=Play(sustained);
        b.LongVowel=false;b.Lyric="ー";
        Check(sustained.Curves[b].Curve.Held&&sustained.Sustained[b]=="い"&&Play(new VocalLine(item,song.Frame)).SequenceEqual(sustainedWave),
            "held spelling uses exactly the waveform of a tie and is indexed by the written note");
        a.Lyric="あ";b.Lyric="い";
        Check(line.Curves[b].Joined&&line.Curves[b].Early>VocalTake.Ms(55)&&
            line.Curves[b].Curve.GlideSeconds>.04,"bridge adjacent single vowels with the outgoing pitch");
        double Level(int start)=>Sqrt(data.Skip(start*2).Take(1234).Average(x=>x*x));
        double minimum=Enumerable.Range(-40,62).Min(j=>Level(at+150*j));
        Check(minimum>.035&&data.All(float.IsFinite)&&data.SequenceEqual(Play(new VocalLine(item,song.Frame))),
            $"CV bridge preserves the sung body and is repeatable (min {minimum:0.000})");
        // When a new vowel borrows the preceding vowel, a velocity edit
        // must not move to the beginning of the borrowed material.
        b.Velocity=35;
        var lowered=Play(new VocalLine(item,song.Frame));
        Check(lowered.Take((at-VocalTake.Ms(93))*2).SequenceEqual(data.Take((at-VocalTake.Ms(93))*2))&&
            lowered.Skip((at+400)*2).Sum(x=>x*x)<data.Skip((at+400)*2).Sum(x=>x*x)*.18,
            "a lower velocity waits for the incoming vowel before reducing the level");
        a.Velocity=120;b.Velocity=40;
        a.Delivery=new(Power:40);b.Delivery=new(Power:120);
        var even=Play(new VocalLine(item,song.Frame));
        double worst=0;
        for(int j=at-VocalTake.Ms(82);j<at-441;j+=100){
            double x=0,y=0;
            for(int k=j;k<j+441;k++){x+=even[2*k]*even[2*k];y+=data[2*k]*data[2*k];}
            worst=Max(worst,Sqrt(x/y)*94/48);
        }
        Check(worst<1.18,$"opposing power and velocity changes avoid a swell ({worst:F2}x)");
        a.Velocity=b.Velocity=94;a.Delivery=b.Delivery=null;
        foreach(var style in new[]{VocalDelivery.Soft,VocalDelivery.Natural,VocalDelivery.Strong,VocalDelivery.Whisper,VocalDelivery.Emotional}){
            b.Delivery=style;
            var wave=Play(new VocalLine(item,song.Frame));
            Check(wave.Take((at-VocalTake.Ms(120))*2).SequenceEqual(data.Take((at-VocalTake.Ms(120))*2)),
                "selection leaves the previous body unchanged in "+style.Style);
        }
        double Energy(VocalDelivery delivery){
            b.Delivery=delivery;var x=Play(new VocalLine(item,song.Frame));
            return x.Skip((at+VocalTake.Ms(70))*2).Take(Fs/2).Average(v=>v*v);
        }
        b.Delivery=VocalDelivery.Whisper;
        var whisper=new VocalLine(item,song.Frame);var wc=whisper.Curves[b].Curve;
        var whispered=Play(whisper);
        Check(wc.Air(-.2)==0&&wc.Air(.1)>.75&&whispered.All(float.IsFinite)&&
            whispered.SequenceEqual(Play(new VocalLine(item,song.Frame))),"whisper starts at the incoming vowel and is repeatable");
        Check((wc with{Strength=0}).Air(.1)==0&&(wc with{Strength=50}).Air(.1)<wc.Air(.1),
            "whisper amount follows local strength");
        a.Delivery=VocalDelivery.Whisper;b.Delivery=VocalDelivery.Natural;
        var resumed=new VocalLine(item,song.Frame).Curves[b].Curve;
        Check(resumed.Air(-.2)>.75&&resumed.Air(0)==0&&resumed.Air(.15)==0,
            "a whispered VCV tail returns to voiced singing by the next beat");
        a.Delivery=null;
        var ec=wc with{Duration=Fs,Style=VoiceStyle.Emotional,Phrase=new(0,Fs,true,0,0,1,false,false),LocalPower=100};
        var nc=ec with{Style=VoiceStyle.Natural};
        Check(ec.Depth>nc.Depth&&ec.Level(.45)>nc.Level(.45)&&ec.Level(.92)<nc.Level(.92)&&!ec.HasAir,
            "emotional long note swells, releases and grows vibrato");
        var quiet=Energy(VocalDelivery.Soft);var normal=Energy(VocalDelivery.Natural);var strong=Energy(VocalDelivery.Strong);
        Check(quiet<normal*.86&&normal<strong*.9,"selected strong and soft directions change the actual sung vowel");
        b.Delivery=VocalDelivery.Straight;
        var manual=new VocalLine(item,song.Frame);
        Check(!manual.Curves[b].Joined&&manual.Curves[b].Early==VocalTake.Ms(6),"manual delivery retains the original CV timing");
        b.Delivery=null;b.Lyric="し";
        Check(!new VocalLine(item,song.Frame).Curves[b].Joined,"do not smooth over a fricative");
        b.Lyric="息1";
        var breathing=new VocalLine(item,song.Frame);var inhale=Play(breathing);
        Check(breathing.Curves[a].Curve.EndsPhrase&&breathing.Curves[b].Curve.Breath&&
            !breathing.Curves[b].Joined&&breathing.Curves[b].Curve.Depth==0&&breathing.Curves[b].Curve.Scoop==0,
            "breath alias ends a phrase without vibrato or legato");
        var dryBreath=inhale.Skip(2*at).ToArray();
        double breathLevel=Sqrt(dryBreath.Average(k=>k*k));
        Check(breathLevel>.005&&breathLevel<.055&&dryBreath.Take(80).Max(Math.Abs)<.001&&
            dryBreath.TakeLast(80).Max(Math.Abs)<.001,"smooth inhalation with no loud edges");
        b.Delivery=VocalDelivery.Soft;
        var gentle=Play(new VocalLine(item,song.Frame));
        Check(gentle.Take(at*2).SequenceEqual(inhale.Take(at*2))&&gentle.Skip(at*2).Average(x=>x*x)<breathLevel*breathLevel*.6,
            "local power controls just the breath");
        b.Delivery=null;
        b.Lyric="い";a.Length=42;
        Check(!new VocalLine(item,song.Frame).Curves[b].Joined,"do not synthesize through a rest");
        song.Bars=30;song.Bpm=120;a.Length=b.Tick;
        b.Length=9024;b.Pitch=60;b.Tuning=new(){
            NoScoop=true,Fall=0,Straight=true,Pitch=new([new(720,0),new(815,450),new(955,450),new(995,0)])
        };
        data=Play(new VocalLine(item,song.Frame));
        double Correlation(double pos,double cents){
            int begin=song.Frame(b.Tick+(int)(pos*b.Length));
            int lag=(int)Round(Fs/440.0*Pow(2,(69-b.Pitch-cents*.01)/12));
            double dot=0,x2=0,y2=0;
            for(int i=begin;i<begin+4096;i++){
                double x=data[2*i],y=data[2*(i+lag)];
                dot+=x*y;x2+=x*x;y2+=y*y;
            }
            return dot/Sqrt(x2*y2);
        }
        Check(Correlation(.15,0)>.91&&Correlation(.87,450)>.91&&Correlation(.87,0)<.73,
            "47-second recorded vowel follows a late pitch edit after a bridged CV and loop");
    }
    static void SparseSelection()
    {
        var song=new Song{Bpm=120,Bars=32};
        var part=song.Tracks[0].Item;part.Singer=VoiceLibrary.Demo;
        Note[] notes=[new(){Pitch=60,Tick=0,Length=96,Lyric="あ"},
            new(){Pitch=65,Tick=768,Length=96,Lyric="い"},new(){Pitch=62,Tick=768,Length=96,Lyric="う"},
            new(){Pitch=63,Tick=1440,Length=96,Lyric="あ"}];
        part.Notes=notes.ToList();
        var line=new VocalLine(part,song.Frame);
        var compact=VocalLine.Audition([(line,notes)],out var first,out var end,true);
        var plain=VocalLine.Audition([(line,notes)],out var begin,out var tail);
        Check(first==begin&&end<Synth.Rate*2.3&&tail==song.Frame(notes[^1].End)&&compact.TimelineFrame(end)==tail,
            "shorten long gaps in audition without changing the song timeline");
        var folded=new float[end*2];compact.Mix(folded,first,end);
        var full=new float[tail*2];plain.Mix(full,begin,tail);
        for(int i=first;i<end;i++){
            int j=compact.TimelineFrame(i);
            if(full[2*j]!=folded[2*i]||full[2*j+1]!=folded[2*i+1])throw new Exception("mapping across skipped intervals");
        }
        Check(true,"short audition preserves every sample, including simultaneous notes");
    }
    static void TiePhase()
    {
        var song=new Song{Bars=7,Bpm=107};
        var part=song.Tracks[0].Item;part.Singer=VoiceLibrary.Demo;
        int tick=0;
        for(int i=0;i<14;i++){
            int len=new[]{144,48,72,96,48,144}[i%6];
            part.Notes.Add(new(){Pitch=63,Tick=tick,Length=len,Lyric=i==0?"あ":"ー",Delivery=i%2==0?VocalDelivery.Strong:VocalDelivery.Soft});
            tick+=len;
        }
        var line=new VocalLine(part,song.Frame);
        for(int i=1;i<part.Notes.Count;i++){
            var a=line.Curves[part.Notes[i-1]].Curve;
            var b=line.Curves[part.Notes[i]].Curve;
            if(a.Cents(a.Length)*b.Cents(0)<-6)throw new Exception("phase reversal in alternating styles");
        }
        Check(true,"vibrato phase stays continuous through thirteen changes of automatic direction");
    }
    static void Dynamics()
    {
        foreach(int length in new[]{0,1,109,110,111,231,22050}){
            float[] x=Enumerable.Repeat(.22f,length).ToArray();
            if(length>0)x[length/2]=-3.5f;
            VocalDynamics.ControlPeaks(x,.86);
            if(x.Any(f=>!float.IsFinite(f)||Abs(f)>.860001))throw new Exception("peak overshoot");
            if(length>1000)Check(x[0]>.219f&&x[^1]>.219f&&x[length/2-1]<.08f,"a short peak does not attenuate the whole word");
        }
        Check(true,"peak control covers short buffers and block boundaries");
    }
    internal static void Run(){Stability();Alignment();Expression();Articulation();ShortRest();Sustain();SingleVowels();Dynamics();TiePhase();SparseSelection();}
}
