using System.IO;
using OtoRoom;
using NAudio.Wave;
using static ExtendedChecks;
using static System.Math;

static partial class Studio17Checks
{
    static double Measure(float[] data,double expected,int start=9600,int count=19845)
    {
        // Estimate the strongest fundamental independently of the detector.
        double Best(double from,double to,double step){
            double high=0,peak=0;
            for(double hz=from;hz<to;hz+=step){
                double w=Tau*hz/Synth.Rate,co=Cos(w),si=Sin(w),a=0,b=0,x=1,y=0;
                for(int j=0;j<count;j++){
                    double v=data[2*(start+j)];
                    a+=v*x;b+=v*y;
                    (x,y)=(x*co-y*si,x*si+y*co);
                }
                if(a*a+b*b>high){high=a*a+b*b;peak=hz;}
            }
            if(high<count*count*.000004)throw new Exception("missing fundamental");
            return peak;
        }
        double rough=Best(expected*.52,expected*1.75,.5);
        return Best(rough-.5,rough+.5,.01);
    }
    const int Rate=Synth.Rate;
    static Song TestVocal(bool mp3=false)
    {
        var song=new Song{Bpm=120,Bars=1,Master=100};
        string wav=Root+"録音.wav";
        using(var writer=new WaveFileWriter(wav,new WaveFormat(Rate,16,2))){
            var rng=new Random(33);
            for(int i=0;i<Rate*2;i++){
                double t=i/(double)Rate,x=t<1?t:t-1;
                double angle=Tau*(t<1?226.7:321.6)*x;
                double value=x<.067?(rng.NextDouble()-.5)*.05:x>.87?0:
                    (.31*Sin(angle)+.081*Sin(2*angle)+.063*Sin(5*angle))*Clamp(Min(x-.067,.87-x)*40,0,1);
                writer.WriteSample((float)value);writer.WriteSample((float)(value*.74));
            }
        }
        var clip=AudioClip.Create(AudioAsset.Read(wav),"ボーカル");
        song.Tracks[0].Clips=[clip];
        if(mp3){
            string path=Root+"録音.mp3";
            Music.Atomic(path,tmp=>AudioFileRenderer.Write(song,tmp,new(Format:AudioEncoding.Mp3,TailMs:0),null,null,_=>{},default));
            song.Tracks[0].Clips=[AudioClip.Create(AudioAsset.Read(path),"圧縮音声")];
        }
        return song;
    }
    static void Pitch(Studio s,Action<string> view)
    {
        float[] Mix(AudioClip c){
            var data=new float[c.Frames*2];c.Source.Mix(c,data,0,0,c.Frames);return data;
        }
        foreach(bool mp3 in new[]{false,true}){
            string format=mp3?"MP3":"WAV";
            var song=TestVocal(mp3);var clip=song.Tracks[0].Clips[0];
            var dry=Mix(clip);
            var before=SingerAnalysis.Detect(clip);
            Console.WriteLine(format+" regions "+string.Join(", ",before?.Regions.Select(n=>$"{n.Start}-{n.End} {n.Center}")??[]));
            Check(before!=null&&before.Regions.Length==2&&Abs(before.Regions[0].Center-5752)<4&&Abs(before.Regions[1].Center-6357)<5,format+" detect both notes independently");
            clip.Correction=before;
            Check(dry.SequenceEqual(Mix(clip)),format+" analysis by itself never modifies playback");
            clip.Correction=before.Edit([],clip,n=>n.Tune(null,100,20));
            float[] changed=Mix(clip);
            double hz=Measure(changed,233.08);
            Check(Abs(hz-233.08)<.6,format+" pitch 226.7 Hz to 233.08 Hz, measured "+hz);
            Check(changed.Take(3600).SequenceEqual(dry.Take(3600))&&changed.Skip(Rate*2-4800).Take(4800).SequenceEqual(dry.Skip(Rate*2-4800).Take(4800)),
                format+" preserve nonperiodic consonant and silence");
            Check(changed.All(x=>float.IsFinite(x)&&Abs(x)<.8f),format+" finite and no impulse");
            foreach(int cents in new[]{-1200,-500,220,700,1200}){
                clip.Correction=before.Edit([0],clip,n=>n with{Shift=cents});
                var moved=Mix(clip);double target=226.7*Pow(2,cents/1200d),actual=Measure(moved,target);
                Check(Abs(actual-target)<1&&moved.Skip(Rate*2).SequenceEqual(dry.Skip(Rate*2)),format+" only selected note "+cents+" cents, measured "+actual);
            }
            clip.Correction=clip.Correction with{Bypass=true};
            Check(dry.SequenceEqual(Mix(clip)),format+" bypass is bit-identical");
            clip.Correction=before.Edit([],clip,n=>n with{Shift=100});
            var pcm=Mix(clip);
            clip.Reverse=true;
            var rev=Mix(clip);
            Check(Enumerable.Range(0,pcm.Length).All(i=>rev[i]==pcm[pcm.Length-2-i/2*2+(i&1)]),format+" corrected reverse preserves stereo channels");
            var cropped=clip.Copy();int half=song.Frame(96);
            cropped.CropFrom(clip,0,half);
            Check(Mix(cropped).SequenceEqual(rev.Take(half*2)),format+" partial reverse export preserves vowel correction");
            var second=clip.Copy();second.CropFrom(clip,half,clip.Frames-half);
            Check(Mix(cropped).Concat(Mix(second)).SequenceEqual(rev),format+" split across corrected vowel stays identical");
            song.Save(Root+format+".otoroom");
            var load=Song.Load(Root+format+".otoroom");
            Check(load.Tracks[0].Clips[0].Reverse&&Mix(load.Tracks[0].Clips[0]).SequenceEqual(rev),format+" correction and reverse round trip");
            clip.Automation=[new("Pitch",[new(0,-300),new(384,300)])];
            var a=Studio16Checks.Render(song,103);
            Check(a.SequenceEqual(Studio16Checks.Render(song,512)),format+" pitch automation, reverse and correction stay sample-aligned");
            clip.Automation=null;clip.Correction=null;
            var full=Mix(clip);
            var plan=new AudioExportPlan(song,new(End:96,TailMs:0));
            Check(Mix(plan.Mix(0).Tracks[0].Clips[0]).SequenceEqual(full.Take(song.Frame(96)*2)),format+" reverse range export retains leading edge");
            Reset(s,song);s.SelectAudio(clip);s.Seek(192);s.SplitAudio();
            var right=s.Current.Clips[1];
            Check(Mix(clip).Concat(Mix(right)).SequenceEqual(full),format+" reverse split contiguous");
            s.Undo();clip=s.Current.Clips[0];s.SelectAudio(clip);
            int prior=clip.In+clip.Frames;
            Check(s.SetAudioLength(clip,Rate)&&clip.In+clip.Frames==prior&&s.SetAudioLength(clip,2*Rate)&&Mix(clip).SequenceEqual(full),format+" reverse resize retains source anchor");
            s.ToggleReverse();
            Check(!clip.Reverse&&Mix(clip).SequenceEqual(dry),format+" reversing twice restores original");
        }
        var f0=Enumerable.Range(0,100).Select(i=>(short)(6400+31*Sin(i*.325))).ToArray();
        Check(SingerAnalysis.Divide(f0,0).Length==1,"vibrato stays one note");
        var scale=new ScaleGuide(0);
        var n0=new PitchRegion(0,[5900,5910,5915,5890,5921],5900);
        Check((n0 with{Center=6146}).Tune(scale,100,0).Target==6200,"scale-aware automatic pitch");
    }
}
