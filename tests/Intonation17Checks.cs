using OtoRoom;
using NAudio.Wave;
using System.IO;
using static ExtendedChecks;
using static System.Math;

static partial class Studio17Checks
{
    static Song VocalSong(VoiceBank bank=null)
    {
        var song=new Song{Bpm=126,Bars=14,Master=93};
        var part=song.Tracks[0].Item;
        part.Singer=bank?.Ref.Id??VoiceLibrary.Demo;
        part.SingerName=bank?.Ref.Name??"テスト";part.ProjectVoice=bank;
        int[] pitches=[57,59,60,65,62,64,60,62, 67,66,64,67,60,59,57,59, 55,60,62,65,69,72,71,67, 60,60,60,62,60,59,60,60];
        int[] lengths=[72,84,96,152,48,57,122,192];
        string lyrics="いきしちにひみりあえうえおあおいさくらのはなびらららららねうたい";
        int tick=72;
        for(int i=0;i<pitches.Length;i++){
            part.Notes.Add(new Note{Tick=tick,Pitch=pitches[i],Length=lengths[i%8],Velocity=88+i%4*4,Lyric=lyrics[i].ToString()});
            tick+=lengths[i%8]+(i%8==7?64:0);
        }
        part.Span=tick;return song;
    }
    static double Energy(float[] data)=>Sqrt(data.Average(x=>(double)x*x));
    static void PressureChecks(Studio s,Action<string> view)
    {
        var song=VocalSong();var item=song.Tracks[0].Item;item.Notes.RemoveRange(8,24);item.Span=item.Notes[^1].End;
        var curves=new VocalLine(item,song.Frame).Curves.Values.Select(c=>c.Curve).ToArray();
        Check(curves.Any(c=>Abs(c.LandingTrim)>.2)&&curves.All(c=>Abs(c.LandingTrim)<=11&&c.Land()==c),"bounded, repeatable vowel centering");
        var lead=curves.MaxBy(c=>Abs(c.LandingTrim));
        var drawn=new NoteTuning{Pitch=new PitchEnvelope([new(0,0),new(325,20),new(660,-8),new(1000,0)])};
        var overrides=new[]{lead with{Style=VoiceStyle.Manual},lead with{Slide=40},lead with{Vibrato=12},
            lead with{Tune=drawn},lead with{Tune=new(){Straight=true}},lead with{Tune=new(){Fall=0}},
            lead with{Tune=new(){AttackMs=32}},lead with{Tune=new(){NoScoop=true}},lead with{Breath=true},
            lead with{HoldNext=true},lead with{Held=true},lead with{Duration=2800,LeadFrames=0}};
        Check(overrides.All(c=>c.Land().LandingTrim==0),"manual pitch, breaths, short and held syllables stay intact");
        var offset=(lead with{Detune=lead.Detune+40}).Land();
        Check(Abs(offset.LandingTrim-lead.LandingTrim)<1e-8,"centering respects detune");
        var baseline=Studio16Checks.Render(song,until:890);
        item.VoicePressure=85;
        var loud=Studio16Checks.Render(song,until:890);
        double gain=20*Log10(Energy(loud)/Energy(baseline));
        Check(gain>2&&gain<13&&loud.Max(x=>Abs(x))<.99,"vocal pressure raises sung energy with headroom "+gain.ToString("F2")+" dB");
        Check(loud.SequenceEqual(Studio16Checks.Render(song,103,until:890)),"pressure independent of callback size");
        item.VoicePressure=0;Check(Studio16Checks.Render(song,until:890).SequenceEqual(baseline),"zero vocal pressure bypass");
        var p=new VocalPressure(100);
        for(int i=0;i<44100;i++){
            double x=1.3*Sin(Tau*349*i/Rate);
            p.Run(x,-x,out double l,out double r);
            if(Abs(l+r)>1e-8||Abs(l)>.971)throw new InvalidDataException("stereo linking or ceiling");
        }
        p.Clear();p.Run(0,0,out var left,out var right);
        Check(left==0&&right==0,"voice pressure is silent at rest");
        static double Boost(double hz)
        {
            var unit=new VocalPressure(85);double xx=0,yy=0;
            for(int i=0;i<Rate;i++){
                double v=.12*Sin(Tau*hz*i/Rate);
                unit.Run(v,v,out double a,out _);xx+=v*v;yy+=a*a;
            }
            return 10*Log10(yy/xx);
        }
        Check(Boost(300)-Boost(9800)>2,"vocal pressure favours vowel energy over sibilance");
        song=TestVocal();var clip=song.Tracks[0].Clips[0];
        baseline=Studio16Checks.Render(song);clip.VoicePressure=100;
        Check(Energy(Studio16Checks.Render(song))>1.25*Energy(baseline),"pressure works on recorded vocals");
        item.VoicePressure=56;
        song.Tracks.Add(new Track{Items=[item]});
        song.Bars=5;
        song.Save(Root+"pressure.otoroom");
        var restored=Song.Load(Root+"pressure.otoroom");
        Check(restored.Tracks[0].Clips[0].VoicePressure==100&&restored.Tracks[1].Item.VoicePressure==56,"pressure round trip on vocal items and clips");
        Reset(s,restored);s.SelectTrack(1);s.Workspace.Activate("track");view("VoiceProperties");
        Check(Find<System.Windows.Controls.TextBlock>(s.Workspace).Any(t=>t.Text=="声の音圧"),"pressure slider in vocal properties");
    }

    // Optional, local-only quality check. No voice samples are part of this repository.
    static void LocalIntonation()
    {
        string folder=Environment.GetEnvironmentVariable("OTOROOM_TEST_BANK");
        if(string.IsNullOrWhiteSpace(folder))throw new ArgumentException("Set OTOROOM_TEST_BANK to a local UTAU bank");
        var bank=VoiceBank.Open(folder);
        foreach(int tempo in new[]{92,158}){
            var song=VocalSong(bank);song.Bpm=tempo;
            var item=song.Tracks[0].Item;
            var line=new VocalLine(item,song.Frame);
            Check(string.IsNullOrEmpty(line.Warning)&&line.Curves.Count==item.Notes.Count,"all real-bank notes resolved");
            var pcm=new float[2*song.Frame(item.End)];
            line.Mix(pcm,0,pcm.Length/2);
            string path=Root+"Local"+tempo+".wav";
            using(var file=new WaveFileWriter(path,new WaveFormat(Rate,16,1)))
                for(int f=0;f<pcm.Length;f+=2)file.WriteSample(pcm[f]);
            var clip=AudioClip.Create(AudioAsset.Read(path),"local");
            var read=SingerAnalysis.Detect(clip);
            var data=read.Regions.SelectMany(n=>n.Trace.Select((c,i)=>(At:n.Start+441*i+220,Cents:c))).ToArray();
            var results=new List<string>();var errors=new List<double>();
            foreach(var n in item.Notes){
                var start=song.Frame(n.Tick);var length=song.Frame(n.End)-start;
                var centers=data.Where(p=>p.At>=start+length*.24&&p.At<=start+length*.67).Select(p=>p.Cents-100.0*n.Pitch).ToArray();
                var curve=line.Curves[n].Curve;
                var expected=Enumerable.Range(0,64).Average(i=>curve.Cents((.24+.43*i/63)*curve.Length));
                double error=centers.Length>0?centers.Average():double.NaN;
                results.Add($"{n.Tick}\t{n.Pitch}\t{n.Lyric}\t{expected:F2}\t{error:F2}\t{centers.Length}\t{curve.LeadFrames}");
                if(centers.Length>=4)errors.Add(Abs(error));
            }
            File.WriteAllLines(Root+"Local"+tempo+".tsv",results);
            Console.WriteLine($"Recording at {tempo}: voiced={errors.Count} MAE={errors.Average():F3} cents median={errors.Order().ElementAt(errors.Count/2):F3} p90={errors.Order().ElementAt(errors.Count*9/10):F3} max={errors.Max():F3} peak={pcm.Max(v=>Abs(v)):F3}");
            Check(errors.Count>=28&&errors.Order().ElementAt(errors.Count/2)<18&&pcm.All(float.IsFinite),"pitch centers and samples within expected range");

            // Reuse the rendered take as a vocal clip. Verify pitch through
            // a real file round trip, including fast syllables and rests.
            var take=new Song{Bpm=tempo,Bars=song.Bars,Master=100};
            take.Tracks[0].Clips=[clip];
            int shift=tempo==92?200:-100;
            clip.Correction=read.Edit([],clip,n=>n with{Shift=shift});
            string moved=Root+"Local"+tempo+(tempo==92?"-up.wav":"-down.mp3");
            AudioFileRenderer.Write(take,moved,new(Format:tempo==92?AudioEncoding.Wave16:AudioEncoding.Mp3,TailMs:0),null,null,_=>{},default);
            var decoded=AudioClip.Create(AudioAsset.Read(moved),"shifted");
            var analysis=SingerAnalysis.Detect(decoded);
            var stream=analysis.Regions.SelectMany(n=>n.Trace.Select((v,i)=>(At:n.Start+441*i+220,Offset:(int)v-shift))).ToArray();
            errors.Clear();
            foreach(var n in item.Notes){
                int start=song.Frame(n.Tick),length=song.Frame(n.End)-start;
                var estimates=stream.Where(p=>p.At>=start+.32*length&&p.At<start+.68*length)
                    .Select(p=>p.Offset-100*n.Pitch).Order().ToArray();
                if(estimates.Length>=4)errors.Add(Abs(estimates[estimates.Length/2]));
            }
            double middle=errors.Order().ElementAt(errors.Count/2);
            double p90=errors.Order().ElementAt(errors.Count*9/10);
            Console.WriteLine($"Rendered clip {shift} cents: voiced={errors.Count}, median={middle:F2}, p90={p90:F2}");
            Check(errors.Count>=28&&middle<15&&p90<45,"recorded pitch follows edits after decoding");
        }
    }
}
