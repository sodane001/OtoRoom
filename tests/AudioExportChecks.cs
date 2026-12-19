using OtoRoom;
using System.IO;
using NAudio.Wave;
using static ExtendedChecks;
using static System.Math;
static partial class Studio14Checks
{
    sealed class ProgressSpy(Action<AudioProgress> callback):IProgress<AudioProgress>
    {
        public void Report(AudioProgress item)=>callback(item);
    }
    static void AudioExport()
    {
        string folder=Path.GetFullPath(Folder+"Mixes");Directory.CreateDirectory(folder);
        string FileAt(string n)=>Path.Combine(folder,n);
        var song=new Song{Bpm=120,Bars=2,Master=85};
        var a=song.Tracks[0];a.Name="リード";a.Pan=-100;a.Add(0,60,372);a.Add(384,62,336);
        var b=new Track{Name="伴奏：右 / 2",Pan=100};b.Item.Sound=20;b.Add(96,67,264);b.Add(480,69,240);
        song.Tracks.Add(b);
        string Render(string name,AudioExportOptions opt){
            string path=FileAt(name+opt.Extension);
            var plan=new AudioExportPlan(song,opt);var previous=-1;
            plan.Write(path,null,null,new ProgressSpy(p=>{
                Require(p.Overall>=previous&&p.Overall<=100,"progress");previous=p.Overall;
            }),default);
            Require(previous==100,"final progress");return path;
        }
        float[] Samples(string path){
            using var file=new WaveFileReader(path);
            var input=file.ToSampleProvider();
            var samples=new float[file.SampleCount*file.WaveFormat.Channels];
            int read=0,n;
            while(read<samples.Length&&(n=input.Read(samples,read,samples.Length-read))>0)read+=n;
            Require(read==samples.Length,"full sample count");
            return samples;
        }
        double Peak(float[] data,int channel)=>data.Where((v,i)=>i%2==channel).Max(v=>Abs(v));
        Synth.Export(song,FileAt("legacy.wav"));
        string regular=Render("全体",new());
        Check(File.ReadAllBytes(regular).SequenceEqual(File.ReadAllBytes(FileAt("legacy.wav"))),"legacy 44.1 kHz stereo WAV is bit exact");
        var dry=new AudioExportOptions(TailMs:0);
        var whole=Samples(Render("dry",dry));
        Check(whole.Length==Synth.Rate*8&&Peak(whole,0)>.01&&Peak(whole,1)>.01,"whole mix contains both sides and zero tail");
        var selected=dry with{Output=TrackOutput.Selected,Tracks=[1]};
        var right=Samples(Render("right",selected));
        Check(Peak(right,0)<.0001&&Peak(right,1)>.02,"selected track isolates the correct instrument and pan");
        b.Mute=true;a.Solo=true;
        Check(Samples(Render("solo",dry)).Where((x,i)=>i%2==1).All(v=>v==0),"master mix respects solo and mute");
        Check(Samples(Render("forced",selected)).SequenceEqual(right)&&b.Mute&&a.Solo,"explicit selection can export a muted track without changing playback switches");
        bool rejected=false;try{Render("none",selected with{RespectMix=true});}catch(InvalidDataException){rejected=true;}
        Check(rejected&&!File.Exists(FileAt("none.wav")),"empty audible selection is explained before creating a file");
        a.Solo=b.Mute=false;
        var mix=Samples(Render("both",selected with{Tracks=[1,0,1]}));
        Check(mix.SequenceEqual(whole),"multi-track selection is ordered and deduplicated");
        var section=Samples(Render("2小節目",dry with{Start=384}));
        Check(section.SequenceEqual(whole.Skip(Synth.Rate*4)),"range export preserves preceding voices and FX history");
        var first=Samples(Render("1小節目",dry with{End=384,TailMs=4000}));
        Check(first.Length==Synth.Rate*12&&first.Take(Synth.Rate*4).SequenceEqual(whole.Take(Synth.Rate*4))&&first.TakeLast(4000).All(x=>x==0),"the tail cannot start later notes");
        foreach(var encoding in new[]{AudioEncoding.Wave16,AudioEncoding.Wave24,AudioEncoding.WaveFloat}){
            var opt=dry with{Format=encoding,Start=2,End=376,Channels=1,Rate=48000,Normalize=true};
            string file=Render(encoding.ToString(),opt);
            using var wave=new WaveFileReader(file);var channels=wave.WaveFormat.Channels;
            Check(channels==1&&wave.WaveFormat.BitsPerSample==opt.Bits&&wave.WaveFormat.SampleRate==48000&&wave.SampleCount==opt.Frames(song)
                &&(wave.WaveFormat.Encoding==WaveFormatEncoding.IeeeFloat)==(encoding==AudioEncoding.WaveFloat),encoding+" 48 kHz mono and exact duration");
            float peak=Samples(file).Max(x=>Abs(x));
            Check(Abs(peak-Pow(10,-1/20.0))<.00012,encoding+" normalized to -1 dB ("+peak.ToString("F5")+")");
        }
        foreach(int hz in new[]{44100,48000})foreach(int channels in new[]{1,2}){
            var opt=dry with{Format=AudioEncoding.Mp3,End=180,Rate=hz,Channels=channels,BitRate=channels==2?320:128};
            string file=Render($"MP3-{hz}-{channels}",opt);
            var read=AudioAsset.Read(file);int expected=song.Frame(180);
            Check(read.OriginalRate==hz&&read.Channels==channels&&read.Frames==expected&&read.Peak(0,read.Frames)>.01,
                $"compressed audio can be re-imported at {hz} Hz, {channels} ch");
            var tiny=AudioAsset.Read(Render($"MP3-short-{hz}-{channels}",opt with{End=1,TailMs=0}));
            Check(tiny.Frames==song.Frame(1)&&tiny.Peak(0,tiny.Frames)>0,"single tick MP3 has the intended length and audio");
            byte[] tag=File.ReadAllBytes(file);
            Check(Mp3Timing.Read(tag) is {Skip:>0} timing&&timing.Frames==opt.Frames(song),"MP3 stores exact frame count and delay");
            tag[14]=127;Check(Mp3Timing.Read(tag)==null,"ignore invalid or edited MP3 metadata");
        }
        Check(Mp3Timing.Read(File.ReadAllBytes("tests/fixtures/試験 440Hz.mp3"))==null,"existing external MP3 offsets unchanged");
        foreach(int rate in new[]{44100,48000}){
            var stems=new AudioExportPlan(song,dry with{Output=TrackOutput.Separate,Tracks=[0,1],Format=AudioEncoding.Mp3,BitRate=256,Rate=rate});
            string folderName=AudioExportPlan.AvailableFolder(folder,"ステム MP3 "+rate);
            stems.Write(folderName,null,null,null,default);
            int i=0;
            foreach(var path in Directory.GetFiles(folderName).Order()){
                var source=AudioAsset.Read(path);
                var pcm=new float[source.Frames*2];
                source.Mix(AudioClip.Create(source,"トラック"),pcm,0,0,source.Frames);
                double Correlation(int lag){
                    double a=0,b=0,ab=0;
                    for(int k=64+i;k<Min(pcm.Length,whole.Length)-64;k+=2){
                        double x=whole[k],y=pcm[k+2*lag];a+=x*x;b+=y*y;ab+=x*y;
                    }
                    return ab/Sqrt(a*b);
                }
                var best=Enumerable.Range(-16,33).Select(k=>(Lag:k,Match:Correlation(k))).MaxBy(t=>t.Match);
                Check(pcm.Length==whole.Length&&best.Lag==0&&best.Match>.96&&Peak(pcm,1-i)<.001,
                    $"MP3 stem {rate} Hz track {i+1} returns at offset {best.Lag} frames, r={best.Match:F5}");
                i++;
            }
            Check(i==2,"both MP3 stems decode");
        }
        var split=new AudioExportPlan(song,dry with{Output=TrackOutput.Separate,Tracks=[1,0]});
        string dest=AudioExportPlan.AvailableFolder(folder,"新曲");
        split.Write(dest,null,null,null,default);
        var names=Directory.GetFiles(dest).Order().ToArray();
        Check(names.Length==2&&Path.GetFileName(names[0])=="01 - リード.wav"&&Path.GetFileName(names[1])=="02 - 伴奏：右 _ 2.wav"&&
            Samples(names[1]).SequenceEqual(right)&&Samples(names[0]).Length==right.Length,"stems use safe numbered names, share the same start time and match isolated renders");
        rejected=false;try{split.Write(dest,null,null,null,default);}catch(IOException){rejected=true;}
        Check(rejected&&Directory.GetFiles(dest).Length==2&&AudioExportPlan.AvailableFolder(folder,"新曲")!=dest,"stems never overwrite existing folders");
        using var cancel=new CancellationTokenSource();
        string abandoned=AudioExportPlan.AvailableFolder(folder,"中断");
        var gate=new ProgressSpy(p=>{if(p.File==2&&p.Percent>=16)cancel.Cancel();});
        bool stopped=false;try{split.Write(abandoned,null,null,gate,cancel.Token);}catch(OperationCanceledException){stopped=true;}
        Check(stopped&&!Directory.Exists(abandoned)&&!Directory.EnumerateDirectories(folder,".otoroom-*").Any(),"cancel second stem without publishing a partial set");
        string saved=FileAt("previous.mp3");File.WriteAllText(saved,"keep");
        using var end=new CancellationTokenSource();
        var abort=new AudioExportPlan(song,new(Format:AudioEncoding.Mp3,Normalize:true));
        stopped=false;
        try{abort.Write(saved,null,null,new ProgressSpy(p=>{if(p.Overall>=80)end.Cancel();}),end.Token);}catch(OperationCanceledException){stopped=true;}
        Check(stopped&&File.ReadAllText(saved)=="keep"&&!Directory.EnumerateFiles(folder).Any(p=>p.EndsWith(".pcm")||p.EndsWith(".tmp")),
            "MP3 cancellation releases encoder and scratch files and keeps destination intact");
        File.Delete(saved);
    }
}
