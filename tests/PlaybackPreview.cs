using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OtoRoom;

// Optional release preview. Uses the real WPF surfaces and a deterministic
// audio clock so it can also run without a monitor or a playback device.
static class PlaybackPreview
{
    public static void Render(Studio s)
    {
        const int rate=30;
        var dock=s.Workspace;
        foreach(var path in new[]{"build/native/RoomTrim.vst3","build/native/RoomDrive.dll"})
            foreach(var entry in VstSession.Scan(path))s.Audio.Plugins.Catalog.Add(entry);
        var trim=s.Audio.Plugins.Catalog.Items.Single(p=>p.Name=="Room Trim");
        s.Current.Effects.Add(trim.Make());s.Commit();
        var active=s.Audio.Plugins.Get(s.Current.Effects.Last());
        if(active==null||active.Native||!active.Healthy)throw new InvalidOperationException("Example VST did not load.");
        dock.Activate("view");dock.Activate("score");
        s.Prefs.ViewBeats=6;s.Prefs.ViewBrightness=100;
        s.View.Refresh();s.Seek(0);
        s.Status("再生中　｜　ビュー  F7　・　五線譜  F8");
        s.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        s.UpdateLayout();
        var root=(FrameworkElement)s.Content;
        int width=(int)root.ActualWidth&~1,height=(int)root.ActualHeight&~1;
        int samples=s.Song.Frame(s.Song.Duration)+Synth.Rate*2;
        int total=(int)Math.Ceiling((double)samples*rate/Synth.Rate);
        string wav="checks/Demo.wav",destination="dist/OtoRoom-"+UI.Version+"-Demo.mp4";
        Synth.Export(s.Song,wav,catalog:s.Audio.Plugins.Catalog.Copy());
        Directory.CreateDirectory("dist");
        var options=new ProcessStartInfo("ffmpeg"){CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true};
        string[] args=["-v","error","-y","-f","rawvideo","-pix_fmt","bgra","-s:v",$"{width}x{height}","-framerate",rate.ToString(),"-i","pipe:0","-i",wav,
            "-map","0:v","-map","1:a","-c:v","libx264","-preset","veryfast","-crf","16","-pix_fmt","yuv420p",
            "-c:a","aac","-b:a","192k","-metadata","title=OtoRoom "+UI.Version+" | 星のしずく","-movflags","+faststart","-shortest",destination];
        foreach(var arg in args)options.ArgumentList.Add(arg);
        using var ffmpeg=Process.Start(options);
        var render=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        byte[] pixels=new byte[width*height*4];
        float[] audio=new float[2*Synth.Rate/rate];
        s.Audio.Playing=true;
        int lastTick=0;
        var upcoming=s.Current.Notes.Single(n=>n.Tick==Music.Beat);
        double firstY=0;
        using(var pipe=ffmpeg.StandardInput.BaseStream)
        {
            for(int i=0;i<total;i++)
            {
                if(i>0)s.Audio.Read(audio,0,audio.Length);
                if(i==5*rate){
                    dock.Activate("actions");dock.Activate("arrange");dock.Activate("roll");
                    s.Roll.Start=2*s.Song.Bar;s.Roll.Top=80;s.SetRollTool(RollTool.Box);
                    s.Status("範囲選択　｜　ノートを囲んでまとめて選択");
                    root.UpdateLayout();
                }
                if(i==6*rate)s.Roll.Press(s.Roll.Cell(2*s.Song.Bar+8,78));
                if(i>=6*rate&&i<=8*rate){
                    int tick=2*s.Song.Bar+8+(int)((i-6*rate)/(double)(2*rate)*(2*s.Song.Bar-16));
                    int pitch=78-(int)(12*(i-6*rate)/(double)(2*rate));
                    s.Roll.MoveTo(s.Roll.Cell(tick,pitch));
                }
                if(i==8*rate+1){s.Roll.Release();s.Status("範囲選択　｜　Ctrl で追加　・　Alt で除外");}
                if(i==10*rate){
                    s.SetRollTool(RollTool.Time);s.Roll.Press(s.Roll.Cell(4*s.Song.Bar+8,74));
                }
                if(i>=10*rate&&i<=11*rate)
                    s.Roll.MoveTo(s.Roll.Cell(4*s.Song.Bar+10+(i-10*rate)*(s.Song.Bar-15)/rate,74));
                if(i==11*rate+1){s.Roll.Release();s.Status("区間選択　｜　ドラッグした時間にかかる全音域を選択");}
                if(i==13*rate){
                    s.Selected.Clear();s.UpdateSelection();s.SetRollTool(RollTool.Draw);
                    dock.Activate("vst");
                    s.Status("ツール → VSTエフェクト　｜　登録したエフェクトを選択");
                }
                if(i==16*rate){
                    s.UseVst(trim).GetAwaiter().GetResult();dock.Activate("view");
                    s.Status("Room Trim　｜　パラメーターから操作パネルを自動生成");
                }
                if(i==22*rate){
                    dock.Activate("track");dock.Activate("fx");dock.Activate("score");
                    s.Status("再生中　｜　ビュー  F7　・　五線譜  F8");
                }
                s.RefreshPlayback(true);
                root.UpdateLayout();
                render.Clear();render.Render(root);
                if(i==0)firstY=s.View.NoteBounds(upcoming).Value.Bottom;
                if(i==10&&s.View.NoteBounds(upcoming).Value.Bottom<=firstY+1)throw new InvalidOperationException("The roll did not descend.");
                if(s.PositionTick<lastTick)throw new InvalidOperationException("Clock moved backward.");
                lastTick=s.PositionTick;
                render.CopyPixels(pixels,width*4,0);
                pipe.Write(pixels);
                if(i%300==0)Console.WriteLine($"frame {i} / {total}");
            }
        }
        ffmpeg.WaitForExit();
        if(ffmpeg.ExitCode!=0||lastTick!=s.Song.Duration)throw new InvalidOperationException("Preview render failed");
        Console.WriteLine($"OK   {destination} ({width} x {height} @ {rate} FPS, {total} frames)");
    }
}
