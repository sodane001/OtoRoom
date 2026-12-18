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
    public static void Render(Studio s,bool singing=false)
    {
        const int rate=30;
        var dock=s.Workspace;
        foreach(var path in new[]{"build/native/RoomTrim.vst3","build/native/RoomDrive.dll"})
            foreach(var entry in VstSession.Scan(path))s.Audio.Plugins.Catalog.Add(entry);
        var trim=s.Audio.Plugins.Catalog.Items.Single(p=>p.Name=="Room Trim");
        if(singing)s.OpenVoiceDemo();
        var part=singing?s.Item:s.Current.Items[1];
        if(!singing)part.Effects.Add(Effect.Create("peak",80));
        part.Effects.Add(trim.Make());s.Commit();
        var active=s.Audio.Plugins.Get(part.Effects.Last());
        if(active==null||active.Native||!active.Healthy)throw new InvalidOperationException("Example VST did not load.");
        dock.Activate("view");dock.Activate(singing?"utau":"score");
        if(singing)s.ChooseEffect(s.Chain.First());
        s.Prefs.ViewBeats=6;s.Prefs.ViewBrightness=100;
        s.View.Refresh();s.Seek(0);
        s.Status("再生中　｜　ピアノロールビュー  F7　・　五線譜  F8");
        s.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        s.UpdateLayout();
        var root=(FrameworkElement)s.Content;
        int width=(int)root.ActualWidth&~1,height=(int)root.ActualHeight&~1;
        int samples=s.Song.Frame(s.Song.Duration)+Synth.Rate*2;
        int total=(int)Math.Ceiling((double)samples*rate/Synth.Rate);
        string wav="checks/Demo.wav",destination="dist/OtoRoom-"+UI.Version+(singing?"-Voice.mp4":"-Demo.mp4");
        Synth.Export(s.Song,wav,catalog:s.Audio.Plugins.Catalog.Copy());
        Directory.CreateDirectory("dist");
        var options=new ProcessStartInfo("ffmpeg"){CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true};
        string[] args=["-v","error","-y","-f","rawvideo","-pix_fmt","bgra","-s:v",$"{width}x{height}","-framerate",rate.ToString(),"-i","pipe:0","-i",wav,
            "-map","0:v","-map","1:a","-c:v","libx264","-preset","veryfast","-crf","16","-pix_fmt","yuv420p",
            "-c:a","aac","-b:a","192k","-metadata","title=OtoRoom "+UI.Version+(singing?" | ひかりのつぶ":" | 星のしずく"),"-movflags","+faststart","-shortest",destination];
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
                if(singing){
                    if(i==0){s.VocalRoll.Center();s.Status("内蔵デモ音源「そよかぜ」　｜　UTAU エディターとピアノロールは同じ歌声アイテムを編集できます。");}
                    if(i==5*rate){dock.Activate("arrange");dock.Activate("roll");s.Roll.Center();s.Status("歌詞・ビブラート・しゃくりの編集　｜　音源ごとに歌詞を割り当て");}
                    if(i==9*rate){dock.Activate("score");dock.Activate("track");s.Score.Scale(1);s.Status("五線譜　｜　全トラックを楽器別に表示");}
                    if(i==13*rate){dock.Activate("view");dock.Activate("utau");s.VocalRoll.Center();s.Status("ピアノロールビュー　｜　音声付き MP4 を書き出し");}
                }else {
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
                if(i==9*rate){s.SelectPart(0,1,false,false);s.Roll.Start=4*s.Song.Bar;s.Roll.Top=80;}
                if(i==10*rate){
                    s.SetRollTool(RollTool.Time);s.Roll.Press(s.Roll.Cell(4*s.Song.Bar+8,74));
                }
                if(i>=10*rate&&i<=11*rate)
                    s.Roll.MoveTo(s.Roll.Cell(4*s.Song.Bar+10+(i-10*rate)*(s.Song.Bar-15)/rate,74));
                if(i==11*rate+1){s.Roll.Release();s.Status("区間選択　｜　ドラッグした時間にかかる全音域を選択");}
                if(i==13*rate){
                    s.Selected.Clear();s.UpdateSelection();s.SetRollTool(RollTool.Draw);
                    s.ChooseEffect(s.Item.Effects.First(f=>f.Kind=="peak"));dock.Activate("fx");
                    s.Status("エフェクトパネル　｜　アイテム別の EQ をノブとグラフで調整");
                }
                if(i==17*rate){
                    s.UseVst(trim).GetAwaiter().GetResult();dock.Activate("view");
                    s.Status("Room Trim　｜　パラメーターから操作パネルを自動生成");
                }
                if(i==21*rate){
                    s.SelectPart(4,2,false,false);dock.Activate("track");dock.Activate("fx");dock.Activate("arrange");dock.Activate("roll");
                    s.Roll.Start=8*s.Song.Bar;s.Roll.Center();
                    s.Status("ドラムキット　｜　ハイハットやタムを楽器名で編集");
                }
                if(i==25*rate){
                    dock.Activate("mix");dock.Activate("actions");
                    s.Status("ミキサー　｜　中央のスライダーでパンを調整");
                }
                if(i==29*rate){
                    s.SelectPart(0,3,false,false);dock.Activate("track");dock.Activate("fx");
                    dock.Activate("view");dock.Activate("score");s.Score.Scale(1);
                    s.Status("再生中　｜　ピアノロールビュー  F7　・　五線譜  F8");
                }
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
