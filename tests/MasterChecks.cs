using OtoRoom;
using System.IO;
using System.Windows.Controls;
using static System.Math;
using static ExtendedChecks;

static partial class Studio16Checks
{
    static async Task MasterChecks(Studio s,Action<string> view)
    {
        var song=ToneExample();
        song.Tracks[0].Pan=-45;
        var without=Render(song);
        song.Mastering=new MasterTone(false);
        Check(Render(song).SequenceEqual(without),"disabled mastering is bit transparent");
        song.Mastering=MasterTone.Flat with{Width=0,Gain=180,Ceiling=-120};
        var mastered=Render(song);
        float peak=mastered.Max(Abs);
        Check(peak>.25&&peak<.2512&&Enumerable.Range(0,mastered.Length/2).All(i=>mastered[2*i]==mastered[2*i+1]),
            "ceiling holds both channels at -12 dBFS and width zero folds to mono");
        Check(mastered.SequenceEqual(Render(song,157)),"master dynamics independent of buffer size");
        var a=new AudioExportPlan(song,new AudioExportOptions(Output:TrackOutput.Selected,Tracks:[0]));
        Check(mastered.SequenceEqual(Render(a.Mix(0))),"selected output includes identical master settings");
        await Task.Run(()=>a.Write(Root+"Master.wav",null,null,null,default));
        Check(Abs(AudioAsset.Read(Root+"Master.wav").Peak(0,100000)-peak)<.0002,"mastered WAV matches playback peak");
        var scan=new LoudnessScan();
        var sine=Enumerable.Range(0,Synth.Rate*2*4).Select(i=>(float)(.1*Sin(Tau*1000*(i/2)/Synth.Rate))).ToArray();
        scan.Add(sine,sine.Length);
        var reading=scan.Result();
        Console.WriteLine($"Reference stereo -20dB sine {reading}");
        Check(Abs(reading.Loudness+20.0)<.12&&Abs(reading.Rms+23.01)<.02&&Abs(reading.Correlation-1)<1e-7,"gated loudness, RMS and correlation on reference tone");
        Check(Abs(reading.TruePeak+20)<.02&&reading.Range<.01&&reading.Trace?.Points.Length==40,"4x peak, flat envelope and fixed analysis step");
        // A quarter-cycle sampled exactly between crests has a sample peak
        // of -3.01 dBFS but its true maximum is near 0 dBTP.
        float[] between=new float[Synth.Rate*2];
        for(int i=0;i<between.Length/2;i++){
            double g=Min(1,Min(i,between.Length/2-1-i)/330d);
            between[2*i+1]=(float)(g*Sin(PI*(.25+.5*i)));
        }
        var expected=new LoudnessScan();expected.Add(between,between.Length);
        var maximum=expected.Result();
        Check(Abs(maximum.Peak+3.0103)<.004&&Abs(maximum.TruePeak)<.006&&maximum.PeakFrame>321,"inter-sample overshoot in right channel");
        var split=new LoudnessScan();
        for(int pos=0;pos<between.Length;pos+=582){
            var buf=between[pos..Min(pos+582,between.Length)];split.Add(buf,buf.Length);
            if(pos==0)split.Result();
        }
        var chunked=split.Result();
        Check(chunked.PeakFrame==maximum.PeakFrame&&chunked.TruePeak==maximum.TruePeak&&chunked.Trace.Points.SequenceEqual(maximum.Trace.Points),"true peak invariant across chunks and partial reads");
        var silent=new LoudnessScan();silent.Add(new float[412],412);
        var quiet=silent.Result();
        Check(quiet.Silent&&quiet.TruePeak== -120&&quiet.Range==0&&quiet.Trace.Points.Length==1,"short silent mix stays finite");
        var swing=new LoudnessScan();swing.Add(sine,sine.Length);
        var high=sine.Select(x=>x*4).ToArray();swing.Add(high,high.Length);
        Check(swing.Result().Range is >11.8 and <12.2,"loudness range follows soft and loud sections");
        foreach(var (_,preset,_) in MasterPanel.Presets){
            song.Mastering=preset;
            var processed=Render(song,243);
            Check(preset.Valid()&&processed.Max(Abs)<=Pow(10,preset.Ceiling/200d)+.0001&&processed.Max()>.01,"factory mastering preset within ceiling");
        }
        song.Mastering=new MasterTone(Width:126,BassMono:120);
        song.Save(Root+"Master.otoroom");
        Check(Song.Load(Root+"Master.otoroom").Mastering==song.Mastering,"master parameters persist");
        Reset(s,song);
        s.Workspace.Activate("master");view("");
        await s.MasterTool.Scan();
        var match=Named(s.MasterTool,"出力を補正");
        Check(match.IsEnabled,"analyze whole mix and enable matching");
        view("Master");
        Press(Named(s.MasterTool,"音量の推移"));view("MasterHistory");
        Check(s.MasterTool.History.IsVisible&&s.MasterTool.History.ActualHeight>110,"time graph replaces master controls");
        s.Seek(song.Duration);Press(Named(s.MasterTool,"ピークへ"));view("");
        Check(s.PositionTick<song.Duration,"locate loudest transient in mixed output");
        Press(Named(s.MasterTool,"調整に戻る"));view("");
        Check(!s.MasterTool.History.IsVisible,"return to tone controls");
        int current=s.Song.Mastering.Gain;
        Press(match);Check(s.Song.Mastering.Gain!=current&&s.Song.Mastering.Valid()&&!match.IsEnabled,"target loudness applies bounded change and invalidates old reading");
        s.Undo();Check(s.Song.Mastering.Gain==current,"undo loudness match");
        var cts=new CancellationTokenSource();cts.Cancel();
        bool stopped=false;try{await s.AnalyzeMaster(cts.Token);}catch(OperationCanceledException){stopped=true;}
        Check(stopped,"analysis honors cancellation");
        var data=new float[8704];s.Audio.Playing=true;s.Audio.Read(data,230,8192);
        var copy=new float[8192];s.Audio.ReadMonitor(copy);
        Check(copy.SequenceEqual(data.Skip(230).Take(8192)),"meter tap includes stereo output from non-zero buffer offset");
        s.Audio.Pause();s.Audio.ReadMonitor(copy);
        Check(copy.All(x=>x==0),"seek clears last meter samples");
        Reset(s);
    }
}
