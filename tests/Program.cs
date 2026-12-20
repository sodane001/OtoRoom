using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

static class Smoke
{
    static void Assert(bool valid,string msg){if(!valid)throw new Exception(msg);Console.WriteLine("OK   "+msg);}
    public static void Png(Visual v,int w,int h,string name)
    {
        var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);target.Render(v);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
        using var f=File.Create(name);encoder.Save(f);
    }
    static void Art()
    {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen())dc.DrawImage(UI.Logo(),new Rect(0,0,512,512));
        Png(v,512,512,"assets/OtoRoom.png");
        int[] sizes=[16,24,32,48,64,128,256];
        using var ico=new BinaryWriter(File.Create("assets/OtoRoom.ico"));
        ico.Write((short)0);ico.Write((short)1);ico.Write((short)sizes.Length);
        int offset=6+sizes.Length*16;
        var images=new List<byte[]>();
        foreach(var size in sizes)
        {
            using(var dc=v.RenderOpen())dc.DrawImage(UI.Logo(),new Rect(0,0,size,size));
            var target=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);target.Render(v);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
            using var buf=new MemoryStream();encoder.Save(buf);images.Add(buf.ToArray());
            ico.Write((byte)size);ico.Write((byte)size);ico.Write((short)0);ico.Write((short)1);ico.Write((short)32);ico.Write((int)buf.Length);ico.Write(offset);
            offset+=(int)buf.Length;
        }
        foreach(var b in images)ico.Write(b);
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Directory.CreateDirectory("checks");
            Environment.SetEnvironmentVariable("OTOROOM_PROFILE",Path.GetFullPath((args.Contains("mcp")||args.Contains("utau")||args.Contains("voice8")||args.Contains("project9")||args.Contains("roll11")||args.Contains("tune11")||args.Contains("synth12")||args.Contains("studio13")||args.Contains("studio14")||args.Contains("studio16")||args.Contains("studio17")||args.Contains("studio18"))?"checks/UtauTest-"+Guid.NewGuid().ToString("N"):"checks/TestProfile"));
            if(args.FirstOrDefault()=="plugin-catalog"){PluginCatalog.Write();return 0;}
            if(args.FirstOrDefault()=="dockPeer")return VocaloidDockChecks.Peer(args[1]);
            if(args.Contains("bank")){
                var bank=VoiceBank.Open(args[1]);VoiceLibrary.Register(bank,false);
                var work=Song.VoiceDemo();work.Tracks.RemoveRange(1,4);
                var voice=work.Tracks[0].Item;voice.Singer=bank.Ref.Id;voice.SingerName=bank.Ref.Name;
                Assert(voice.Notes.All(n=>bank.Resolve(n.Lyric,n.Pitch)!=null),"voice library resolves every lyric");
                using var eng=new Synth();eng.SetSong(work);
                Assert(eng.VoiceWarning==null,eng.VoiceWarning??"real CV voice samples loaded");
                Synth.Export(work,"checks/VoiceBank.wav");
                Assert(AudioAsset.Read("checks/VoiceBank.wav").Peak(0,44100*8)>.01,"CV voice WAV output");
                if(args.Contains("pressure"))Studio18Checks.BankPressure(work);
                return 0;
            }
            if(args.Contains("sing")){
                var example=Song.VoiceDemo();
                Synth.Export(example,"checks/ひかりのつぶ.wav");
                example.Tracks.RemoveRange(1,4);
                Synth.Export(example,"checks/歌声ソロ.wav");Console.WriteLine("OK   voice demo and vocal stem");return 0;
            }
            if(args.Contains("synth")){ExtendedChecks.Instrument(args[1]);return 0;}
            if(args.Contains("sdk")){VstChecks.Sdk(args[1]);return 0;}
            if(args.Contains("vst")){VstChecks.Core();return 0;}
            if(args.Contains("media")){RouteChecks.Media("checks/formats");return 0;}
            if(!args.Contains("studio22")&&!args.Contains("studio18")&&!args.Contains("studio17")&&!args.Contains("studio16")&&!args.Contains("studio14")&&!args.Contains("studio13")&&!args.Contains("synth12")&&!args.Contains("roll11")&&!args.Contains("tune11")&&!args.Contains("project9")&&!args.Contains("voice8")&&!args.Contains("dock")&&!args.Contains("utau")&&!args.Contains("vocaloid7")&&!args.Contains("ui")&&!args.Contains("preview")&&!args.Contains("video")&&!args.Contains("extended")&&!args.Contains("mcp")){VstChecks.Core();CoreChecks.Run(args);}
            if(args.Contains("core"))return 0;
            var app=new App();app.InitializeComponent();
            Art();
            var studio=new Studio(true){Width=1440,Height=900,ShowInTaskbar=false,ShowActivated=false,Opacity=0};
            studio.Show();studio.UpdateLayout();
            studio.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            if(args.Contains("video")){
                studio.Prefs.VideoWidth=int.Parse(args[1]);studio.Prefs.VideoRate=int.Parse(args[2]);
                if(args.Contains("short")){studio.Song.Bars=1;studio.Song.Tracks.ForEach(t=>{t.Items.RemoveRange(1,t.Items.Count-1);t.Notes.RemoveAll(n=>n.Tick>=384);t.Item.Span=384;});}
                var task=studio.WriteMovie(args[3]);
                while(!task.IsCompleted)studio.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                task.GetAwaiter().GetResult();Assert(new FileInfo(args[3]).Length>25000,"MP4 encoded");studio.Close();return 0;
            }
            if(args.Contains("preview")){PlaybackPreview.Render(studio,args.Contains("voice"));studio.Close();return 0;}
            var root=(FrameworkElement)studio.Content;
            studio.Roll.Center();studio.UpdateLayout();
            Png(root,(int)root.ActualWidth,(int)root.ActualHeight,"checks/Studio.png");
            studio.Width=1100;studio.Height=684;studio.UpdateLayout();studio.Roll.Center();studio.UpdateLayout();
            Png(root,(int)root.ActualWidth,(int)root.ActualHeight,"checks/Small.png");
            Assert(studio.Timeline.ActualWidth>400&&studio.Roll.ActualHeight>150,"WPF layout");
            var dock=studio.Workspace;
            studio.Width=1440;studio.Height=900;
            void Layout(string file="")
            {
                studio.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                studio.UpdateLayout();
                if(file!="")Png(root,(int)root.ActualWidth,(int)root.ActualHeight,"checks/"+file+".png");
            }
            void KeyPress(UIElement target,Key key)
            {
                var ev=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(target),Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
                target.RaiseEvent(ev);Assert(ev.Handled,"key "+key);
            }
            Layout();
            if(args.Contains("dock")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                VocaloidDockChecks.Run(studio,Layout);studio.Close();return 0;
            }
            if(args.Contains("studio18")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                Studio18Checks.Run(studio,Layout,args.Skip(1).ToArray());studio.Close();return 0;
            }
            if(args.Contains("studio17")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(Studio17Checks.Run(studio,Layout,args.Skip(1).ToArray()));studio.Close();return 0;
            }
            if(args.Contains("studio22")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(Studio16Checks.Studio22(studio,Layout));studio.Close();return 0;
            }
            if(args.Contains("studio16")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(Studio16Checks.Run(studio,Layout,args.Skip(1).ToArray()));studio.Close();return 0;
            }
            if(args.Contains("studio14")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(Studio14Checks.Run(studio,Layout));studio.Close();return 0;
            }
            if(args.Contains("studio13")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(Studio13Checks.Run(studio,Layout));studio.Close();return 0;
            }
            if(args.Contains("synth12")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                SynthChecks.Run(studio,Layout);studio.Close();return 0;
            }
            if(args.Contains("tune11")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                VoiceTuningChecks.Run(studio,Layout,KeyPress);studio.Close();return 0;
            }
            if(args.Contains("roll11")){
                RollTrackChecks.Run(studio,Layout);studio.Close();return 0;
            }
            if(args.Contains("project9")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(ProjectChecks.Run(studio,Layout));studio.Close();return 0;
            }
            if(args.Contains("voice8")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                VoiceQualityChecks.Run(studio,Layout,KeyPress);studio.Close();return 0;
            }
            if(args.Contains("utau")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                UtauChecks.Run(studio,Layout,KeyPress);studio.Close();return 0;
            }
            if(args.Contains("vocaloid7")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                VocaloidChecks.Run(studio,Layout,args.Contains("scan"));studio.Close();return 0;
            }
            if(args.Contains("mcp")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Pump(McpChecks.Run(studio,Layout,args.ElementAtOrDefault(1)));studio.Close();return 0;
            }
            if(args.Contains("extended")){
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
                ExtendedChecks.Run(studio,Layout);studio.Close();return 0;
            }
            VstChecks.UI(studio,Layout);
            RollChecks.Run(studio,Layout,KeyPress);
            KeyPress(studio.Roll,Key.Space);Assert(studio.Audio.Playing,"main Space starts playback");
            KeyPress(studio.Timeline,Key.Space);Assert(!studio.Audio.Playing,"Space pauses");
            studio.OpenSounds();studio.BrowseEffects();Layout("Libraries");
            Assert(studio.SoundBrowser.IsVisible&&studio.FxBrowser.IsVisible,"independent browser panels");
            Assert(studio.SoundBrowser.Matching("ピアノ").Count()>2&&studio.FxBrowser.Matching("空間").Count()>=5,"search by tags");
            studio.Favorite("i.0");studio.Library.Labels["i.0"]="テスト用";studio.SoundBrowser.Refresh();
            Assert(studio.SoundBrowser.Matching("テスト用").Single().Index==0,"custom tags");
            studio.PreviewPhrase(33);Assert(studio.Audio.PreviewSound==33&&studio.Current.Sound==0,"audition without changing track");
            studio.PreviewPhrase(33);Assert(!studio.Audio.Audible,"stop audition");
            studio.ApplySound(33,false);Assert(studio.Current.Sound==33,"apply patch");studio.Undo();
            studio.InsertEffect(5);studio.MoveEffect(2,0);
            Assert(studio.Current.Effects[0].Kind=="low","effect add and reorder");
            studio.Undo();studio.Undo();
            dock.Activate("track");dock.Activate("fx");Layout();
            var menu=studio.ToolManager();
            menu.Measure(new Size(300,700));menu.Arrange(new Rect(0,0,menu.DesiredSize.Width,menu.DesiredSize.Height));
            Png(menu,(int)menu.ActualWidth,(int)menu.ActualHeight,"checks/WindowTools.png");
            RouteChecks.Run(studio,menu);
            PerformanceChecks.Run(studio,Layout);
            InteractionChecks.Run(studio,Layout,Png);
            studio.SetMeter(6,8);
            Assert(studio.Song.Bar==288&&studio.Song.RequiredBars<=studio.Song.Bars,"6/8 application meter");
            studio.Undo();
            dock.Place("track","fx","中央");Layout("Tabs");
            Assert(dock.Grouped("track","fx")&&dock.IsCurrent("track"),"center creates tabs");
            dock.Place("track","track","上");Layout();Assert(!dock.Grouped("track","fx"),"split active tab out of its own group");dock.Place("track","fx","中央");
            dock.Toggle("track");Layout();Assert(!dock.Visible("track"),"hide tab");
            dock.Toggle("track");Layout();Assert(dock.IsCurrent("track")&&dock.Grouped("track","fx"),"reopen in same place");
            dock.Float("sounds");Layout();KeyPress(studio.SoundBrowser,Key.Space);Assert(studio.Audio.Playing,"floating Space");
            KeyPress(studio.SoundBrowser,Key.Space);Assert(!studio.Audio.Playing,"floating pause");
            dock.Place("media","sounds","中央");
            Assert(dock.Floating("media")&&dock.Grouped("sounds","media"),"stack floating tabs");
            dock.Toggle("roll");dock.Save("checks/Workspace.json");dock.Restore();dock.Restore(true,"checks/Workspace.json");Layout();
            Assert(!dock.Visible("roll")&&dock.Floating("sounds")&&dock.IsCurrent("media")&&dock.Grouped("track","fx"),"save and restore workspace");
            dock.Restore();Layout();
            foreach(string id in dock.All.Select(t=>t.Id).Where(dock.Visible).ToArray())dock.Toggle(id);
            Layout();Assert(!dock.All.Any(t=>dock.Visible(t.Id)),"all tools hidden");dock.ShowAll();Layout();
            Assert(dock.All.All(t=>dock.Visible(t.Id))&&studio.Timeline.IsVisible&&studio.Roll.IsVisible,"show all tools");
            dock.Place("roll","mix","中央");studio.UpdateLayout();
            dock.Place("mix","arrange","左");studio.UpdateLayout();dock.Restore();studio.UpdateLayout();
            Assert(studio.Roll.ActualWidth>500,"side dock and restore");
            dock.Float("mix");studio.UpdateLayout();Assert(studio.OwnedWindows.Count==1,"floating mixer");dock.Place("mix","track","下");studio.UpdateLayout();Assert(studio.OwnedWindows.Count==0,"reattach");
            var s=studio.Song;
            s.Save("checks/Demo.otoroom");
            Assert(JsonSerializer.Serialize(s)==JsonSerializer.Serialize(Song.Load("checks/Demo.otoroom")),"project roundtrip");
            int total=s.Tracks.Sum(t=>t.AllNotes.Count());
            MidiIO.Save(s,"checks/Demo.mid");var mid=MidiIO.Read("checks/Demo.mid");
            Assert(mid.Tracks.Count==5&&mid.Bpm==s.Bpm&&mid.Tracks.Sum(t=>t.AllNotes.Count())==total,"MIDI "+total+" notes");
            var first=studio.Current.Notes[0];studio.Selected.Add(first);studio.DeleteNotes();
            Assert(studio.Song.Tracks.Sum(t=>t.AllNotes.Count())==total-1,"delete");
            studio.Undo();Assert(studio.Song.Tracks.Sum(t=>t.AllNotes.Count())==total,"undo");
            studio.Undo(true);Assert(studio.Song.Tracks.Sum(t=>t.AllNotes.Count())==total-1,"redo");studio.Undo();
            var song=studio.Song;
            dock.Restore();Layout();
            var sample=AudioAsset.Read("tests/fixtures/試験 440Hz.mp3");
            var a=AudioClip.Create(sample,"サイン波",96);
            studio.AddClips([a]);
            studio.Timeline.Zoom(8);Layout("AudioClip");
            Assert(studio.ClipSelection==a&&studio.Current.Clips.Count==1,"audio track and selection");
            InteractionChecks.Audio(studio,a);
            studio.InsertEffect(0);
            Assert(studio.Chain.Count==1&&studio.Current.Effects.Count==0,"selected clip rack");
            studio.SelectAudio(null);studio.InsertEffect(1);Assert(studio.Chain.Single().Kind=="hall","separate music item");
            studio.SelectAudio(a);Assert(studio.Chain.Single().Kind=="room","return to clip rack");
            studio.Seek(155);studio.SplitAudio();
            Assert(studio.Current.Clips.Count==2&&studio.Current.Clips.Sum(c=>c.Frames)==a.Source.Frames,"sample-preserving split");
            studio.Undo();Assert(studio.Current.Clips.Count==1&&studio.ClipSelection!=null&&studio.Chain.Single().Kind=="room","undo split");
            studio.Undo();studio.Undo();Assert(studio.ClipSelection.Effects.Count==0,"undo effect");
            studio.SelectAudio(studio.Current.Clips[0]);studio.DeleteNotes();
            Assert(studio.Current.Clips.Count==0,"delete clip");
            studio.Undo();studio.Song.Save("checks/UIAudio.otoroom");
            dock.Float("fx");Layout();studio.Close();
            if(args.Contains("ui"))return 0;
            using var audio=new Synth();audio.SetSong(song);audio.Playing=true;
            var data=new float[44100];audio.Read(data,0,data.Length);
            Assert(audio.Tick>70&&data.Max()>0.05f,"playback renderer");
            audio.Seek(song.Duration-1);audio.Loop=true;audio.Read(data,0,data.Length);
            Assert(audio.Tick<100,"loop");
            foreach(var t in song.Tracks)t.Mute=true;audio.SetSong(song);audio.Seek(0);audio.Read(data,0,data.Length);
            Assert(data.All(f=>f==0),"mute");
            foreach(var t in song.Tracks)t.Mute=false;
            audio.SetSong(song);
            Synth.Export(song,"checks/Demo.wav");
            Assert(new FileInfo("checks/Demo.wav").Length>5000000,"WAV render");
            if(args.Contains("device"))
            {
                audio.Gain=0;audio.Seek(0);audio.Play();
                Thread.Sleep(380);Assert(audio.Tick>20,"audio device at zero gain");audio.Pause();
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
