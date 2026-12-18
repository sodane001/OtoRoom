using OtoLoom;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.Json;

static class Smoke
{
    static void Assert(bool valid,string msg){if(!valid)throw new Exception(msg);Console.WriteLine("OK   "+msg);}
    static void Png(Visual v,int w,int h,string name)
    {
        var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);target.Render(v);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
        using var f=File.Create(name);encoder.Save(f);
    }
    static void Art()
    {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen())dc.DrawImage(UI.Logo(),new Rect(0,0,512,512));
        Png(v,512,512,"assets/OtoLoom.png");
        int[] sizes=[16,24,32,48,64,128,256];
        using var ico=new BinaryWriter(File.Create("assets/OtoLoom.ico"));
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
            var app=new App();app.InitializeComponent();
            Art();
            var studio=new Studio(true){Width=1440,Height=900,ShowInTaskbar=false,ShowActivated=false,Opacity=0};
            studio.Show();studio.UpdateLayout();
            studio.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            var root=(FrameworkElement)studio.Content;
            studio.Roll.Center();studio.UpdateLayout();
            Png(root,(int)root.ActualWidth,(int)root.ActualHeight,"checks/Studio.png");
            studio.Width=1100;studio.Height=684;studio.UpdateLayout();studio.Roll.Center();studio.UpdateLayout();
            Png(root,(int)root.ActualWidth,(int)root.ActualHeight,"checks/Small.png");
            Assert(studio.Timeline.ActualWidth>400&&studio.Roll.ActualHeight>150,"WPF layout");
            var dock=studio.Workspace;
            dock.Place("roll","mix","中央");studio.UpdateLayout();
            dock.Place("mix","arrange","左");studio.UpdateLayout();dock.Restore();studio.UpdateLayout();
            Assert(studio.Roll.ActualWidth>500,"swap, dock and restore");
            dock.Float("mix");studio.UpdateLayout();Assert(studio.OwnedWindows.Count==1,"floating mixer");dock.Place("mix","track","下");studio.UpdateLayout();Assert(studio.OwnedWindows.Count==0,"reattach");
            var s=studio.Song;
            s.Save("checks/Demo.otoloom");
            Assert(JsonSerializer.Serialize(s)==JsonSerializer.Serialize(Song.Load("checks/Demo.otoloom")),"project roundtrip");
            int total=s.Tracks.Sum(t=>t.Notes.Count);
            MidiIO.Save(s,"checks/Demo.mid");var mid=MidiIO.Read("checks/Demo.mid");
            Assert(mid.Tracks.Count==5&&mid.Bpm==s.Bpm&&mid.Tracks.Sum(t=>t.Notes.Count)==total,"MIDI "+total+" notes");
            var first=studio.Current.Notes[0];studio.Selected.Add(first);studio.DeleteNotes();
            Assert(studio.Song.Tracks.Sum(t=>t.Notes.Count)==total-1,"delete");
            studio.Undo();Assert(studio.Song.Tracks.Sum(t=>t.Notes.Count)==total,"undo");
            studio.Undo(true);Assert(studio.Song.Tracks.Sum(t=>t.Notes.Count)==total-1,"redo");studio.Undo();
            var song=studio.Song;
            studio.Close();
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

