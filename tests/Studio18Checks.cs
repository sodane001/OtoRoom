using OtoRoom;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static ExtendedChecks;
using static System.Math;
using static Studio16Checks;
using static OtoRoom.Music;

static partial class Studio18Checks
{
    const string Output="checks/Studio018/";
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static void Reset(Studio s,Song next)
    {
        typeof(Studio).GetMethod("Reset",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(s,[next,"無題",null,null]);
        s.Workspace.Restore();
    }
    static void Reject(Action act,string label)
    {
        try{act();throw new Exception("Accepted invalid input: "+label);}
        catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException){Check(true,label);}
    }
    internal static void Run(Studio s,Action<string> layout,string[] args)
    {
        Directory.CreateDirectory(Output);
        void View(string name="")=>layout(name==""?"":"Studio018/"+name);
        bool Part(string id)=>args.Length==0||args.Contains(id);
        if(Part("pressure"))Pressure(s,View);
        if(Part("catalog"))PluginAudioChecks();
        if(Part("packages"))Packages(s,View);
        if(Part("demo"))GlassGardenDemo();
        if(Part("projects"))Projects(s,View);
    }
    static double Rms(float[] data)=>Sqrt(data.Average(v=>(double)v*v));
    internal static void BankPressure(Song vocals)
    {
        Directory.CreateDirectory(Output);
        var item=vocals.Tracks[0].Item;
        item.Effects.Clear();
        (double Energy,double Peak) Export(int value)
        {
            item.VoicePressure=value;
            string file=Output+"CV-"+value+".wav";
            Synth.Export(vocals,file);
            var asset=AudioAsset.Read(file);
            var clip=AudioClip.Create(asset,"CV");
            var audio=new float[asset.Frames*2];
            asset.Mix(clip,audio,0,0,asset.Frames);
            return (Rms(audio),asset.Peak(0,asset.Frames));
        }
        var a=Export(100);var b=Export(150);var c=Export(200);
        Check(a.Energy>0&&a.Energy<b.Energy&&b.Energy<c.Energy&&c.Peak<1,
            $"8-bar Japanese CV WAV, 100 to 150% {20*Log10(b.Energy/a.Energy):+0.00} dB, 100 to 200% {20*Log10(c.Energy/a.Energy):+0.00} dB RMS, peak {c.Peak:0.000}");
    }
    static void Pressure(Studio s,Action<string> view)
    {
        var bank=TestVoice();
        var song=new Song{Bpm=120,Bars=2,Master=100};
        var track=song.Tracks[0];track.Volume=100;
        var item=track.Item;item.Singer=bank.Ref.Id;item.SingerName=bank.Ref.Name;
        for(int i=0;i<7;i++){
            track.Add(i*96,60+i,90,63+8*i);
            track.Notes[^1].Lyric=i==1?"い":i%2==0?"あ":"み";
        }
        float[] Loud(int pressure){item.VoicePressure=pressure;return Render(song);}
        float[] dry=Loud(0),normal=Loud(100),present=Loud(150),max=Loud(200);
        double gain=20*Log10(Rms(max)/Rms(normal));
        Check(Rms(dry)<Rms(normal)&&Rms(normal)<Rms(present)&&Rms(present)<Rms(max)&&gain>2,
            $"UTAU test bank 100 to 200% RMS {gain:+0.00} dB, peak {max.Max(v=>Abs(v)):0.000}");
        Check(max.SequenceEqual(Render(song,117))&&max.All(v=>Abs(v)<=.971),"pressure independent of block size and peaks bounded");
        var processor=new VocalPressure(200);
        for(int i=0;i<100000;i++){
            double x=1.7*Sin(Tau*367*i/Synth.Rate);
            processor.Run(x,-x,out var l,out var r);
            if(!(Abs(l)<.971&&Abs(l+r)<1e-8))throw new Exception("stereo balance or clipping");
        }
        processor.Clear();processor.Run(0,0,out var a,out var b);
        Check(a==0&&b==0,"pressure releases to silence");
        static double Boost(double hz)
        {
            var p=new VocalPressure(200);double input=0,output=0;
            for(int i=0;i<Synth.Rate;i++){
                double v=.06*Sin(Tau*hz*i/Synth.Rate);
                p.Run(v,v,out double processed,out _);input+=v*v;output+=processed*processed;
            }
            return 10*Log10(output/input);
        }
        Check(Boost(280)-Boost(9800)>5,"new pressure range protects sibilants");
        var fx=Effect.Create("vocalbody");fx.A=200;
        Check(fx.Valid()&&fx.Info.A.High==200,"vocal effect supports 200% and automation range");
        fx.A=201;Check(!fx.Valid(),"reject excess vocal compressor intensity");
        item.VoicePressure=201;Reject(()=>song.Save(Output+"invalid.otoroom"),"reject excess UTAU pressure");
        item.VoicePressure=200;
        song.Save(Output+"Voice200.otoroom");
        Check(Render(Song.Load(Output+"Voice200.otoroom")).SequenceEqual(max),"UTAU pressure round trip");
        var second=item.Copy();second.VoicePressure=0;
        var line=VocalLine.Audition([(new VocalLine(item,song.Frame),[item.Notes[0]]),(new VocalLine(second,song.Frame),[second.Notes[^1]])],
            out _,out _,true,[item,second]);
        Check(line.Layers?.Length==2&&line.Layers[1].Item.VoicePressure==0&&line.Layers[0].Item.VoicePressure==200,
            "dry selection preview keeps independent pressure on different items");
        var clip=AudioClip.Create(AudioAsset.Read("tests/fixtures/Stereo24.wav"),"録音");
        clip.VoicePressure=200;song.Tracks[0].Clips.Add(clip);
        song.Save(Output+"Clip200.otoroom");
        Check(Song.Load(Output+"Clip200.otoroom").AllClips.Single().VoicePressure==200,"clip pressure round trip");
        clip.VoicePressure=201;Reject(()=>song.Save(Output+"invalid.otoroom"),"reject excess recorded pressure");
        song.Tracks[0].Clips.Clear();Reset(s,song);
        s.Workspace.Activate("track");s.Workspace.Activate("utau");view("Pressure");
        var menu=new ContextMenu();s.VoicePressureMenu(menu);
        var levels=((MenuItem)menu.Items[0]).Items.OfType<MenuItem>().ToArray();
        var strong=levels.Single(m=>m.InputGestureText=="150 %");
        strong.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,strong));
        Check(s.Item.VoicePressure==150,"apply 150% in UTAU menu");
        s.Undo();Check(s.Item.VoicePressure==200,"undo pressure change");
    }
}
