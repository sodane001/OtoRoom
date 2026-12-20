using OtoRoom;
using static ExtendedChecks;
using static System.Math;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Studio16Checks
{
    static async Task FilmOrder(Studio s,Song song,int scene)
    {
        // The audio renderer, history of the spectrum analyzer and clock must
        // advance once per frame even when workers complete out of order.
        var film=new FilmSettings(scene,2,960,24,song.Visuals);
        var captions=film.Design.Lyrics==null?null:new FilmScript(song,film.Design.Lyrics);
        FilmSurface Stage()=>new(s,song,film,new(),"テスト",0,Synth.Rate,null,0,captions);
        var reference=Stage();
        using var slots=new FilmPainters(3,Stage,4000);
        var spectral=scene==0?null:new SpectrumFrame();
        var expected=new Queue<byte[]>();
        using var bytes=new MemoryStream();
        bool matches=true;
        for(int i=0;i<10;i++){
            var slot=slots[i%3];
            if(i>=3){
                bytes.SetLength(0);
                await slot.WriteTo(bytes,default);
                matches&=expected.Dequeue().AsSpan().SequenceEqual(bytes.GetBuffer().AsSpan(0,(int)bytes.Length));
            }
            if(i>=7)continue;
            int n=((i+1)*Synth.Rate/24-i*Synth.Rate/24)*2;
            float[] block=Enumerable.Range(0,n).Select(k=>(float)(Sin(.03*(i+1)*k)*.062*(i+1))).ToArray();
            if(spectral!=null){
                spectral.Feed(block,n);spectral.Analyze(film.Design,i/24d,1d/24);
            }
            reference.Picture(i,spectral);
            var packet=new byte[reference.Pixels.Length+2*n];
            reference.Pixels.CopyTo(packet,0);
            for(int k=0;k<n;k++)System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(reference.Pixels.Length+k*2),(short)(block[k]*32767));
            expected.Enqueue(packet);
            slot.Paint(i,spectral,block,n);
            Array.Clear(block);
        }
        Check(matches&&expected.Count==0,"parallel frames identical to sequential pixels and PCM including 24fps fractional samples, scene "+scene);
    }
    static async Task VisualChecks(Studio s,Action<string> view)
    {
        var eventNote=new Note{Tick=480,Pitch=72,Length=96,Lyric="あ"};
        var gap=new Note{Tick=380,Pitch=52,Length=24,Lyric="息"};
        var silence=new Note{Tick=410,Pitch=50,Length=24,Lyric="R"};
        var changes=new Song{Tracks=[new(){Items=[new(){Notes=[gap,silence,eventNote],Singer=VoiceLibrary.Demo}]}],
            Numerator=4,Denominator=4,TempoMap=[new(384,155,6,8)],Bars=3};
        var fallingBar=new FallingView(s,changes,new(){ViewBeats=6},0);
        fallingBar.Measure(new Size(960,540));fallingBar.Arrange(new Rect(0,0,960,540));
        double Bottom(double now)
        {
            fallingBar.DrawFrame(now);fallingBar.UpdateLayout();
            return fallingBar.NoteBounds(eventNote)!.Value.Bottom;
        }
        double far=Bottom(288),near=Bottom(384);
        Check(fallingBar.NoteBounds(gap)==null&&fallingBar.NoteBounds(silence)==null&&fallingBar.VisibleNotes==1,"breaths and rests do not illuminate the keyboard");
        Check(Abs((near-far)-(Bottom(432)-near))<.01&&near>far&&Abs(Bottom(383.99)-near)<.1,"smooth keyboard descent across quarter/eighth beat boundary");
        var frame=new SpectrumFrame();
        var design=new VisualStyle();
        for(int i=0;i<SpectrumFrame.Size;i++){
            frame.Audio[2*i]=(float)(.4*Sin(i*2*PI*440/Synth.Rate));
            frame.Audio[2*i+1]=-frame.Audio[2*i];
        }
        frame.Analyze(design,0,.15);
        var high=Array.IndexOf(frame.Values,frame.Values.Max());
        Check(frame.Values.Max()>.81&&Abs(SpectrumFrame.Frequency(high)-440)<28&&frame.Width>.95,"stereo FFT detects even anti-phase melody");
        Array.Clear(frame.Audio);
        for(int i=0;i<60;i++)frame.Analyze(design,i/30d,1d/30);
        Check(frame.Values.Max()<.001&&frame.Level<.001,"visual fade to zero after silence");
        frame.Clear();
        var tune=MelodyExample();
        var plan=Backing.Build(tune,new(0,0,5,4,Arpeggio:true));
        tune.Tracks.AddRange(plan.Parts);
        tune.Mastering=new(Gain:36,Ceiling:-20);
        tune.Markers=[new(0,"イントロ","#65FFCC"),new(384,"Aメロ","#FFE9BB"),new(768,"サビ","#FFFFCA")];
        design=design with{Title="水辺のワルツ",Artist="OtoRoom",Sections=true};
        tune.Visuals=design;
        Reset(s,tune);s.Workspace.Activate("visual");view("");
        var panel=s.VisualTool;
        s.Audio.Playing=true;
        var data=new float[96000];s.Audio.Read(data,0,data.Length);panel.Update(true);
        Check(panel.Art.Sound.Level>.003&&panel.Art.Sound.Values.Max()>.05,"real time analyzer follows master tap");
        panel.Set(design with{Mode=8,Palette=10});
        panel.Update(true);view("Visualizer");
        panel.Set(design);panel.Update(true);
        Check(VisualStyle.Modes.Length==18&&VisualStyle.Palettes.Length==20&&FilmSettings.Scenes.Length==19,"18 visualizer modes and 20 palettes in editor and export");
        var outputs=new HashSet<uint>();
        var scene=new SpectralArt{Width=640,Height=360};
        scene.Measure(new Size(640,360));scene.Arrange(new Rect(0,0,640,360));
        for(int i=0;i<VisualStyle.Modes.Length;i++){
            scene.SetPalette(design with{Mode=i,Palette=i});
            scene.Sound.Feed(data,data.Length);scene.Sound.Analyze(design,1.08,1d/25);
            scene.Picture("作曲テスト","Aメロ",.45,13.2);
            scene.UpdateLayout();
            Smoke.Png(scene,640,360,Root+"Scene"+i+".png");
            var bits=File.ReadAllBytes(Root+"Scene"+i+".png");
            uint hash=0;foreach(byte b in bits)hash=unchecked(hash*37+b);
            outputs.Add(hash);
            Check(bits.Length>9000,"animated composition "+VisualStyle.Modes[i]);
        }
        Check(outputs.Count==VisualStyle.Modes.Length,"all scenes render distinct pictures");
        panel.Set(design with{Mode=4,Palette=1,Sensitivity=200});
        Check(s.Song.Visuals.Mode==4&&s.Song.Visuals.Sensitivity==200,"apply visual settings");
        s.Undo();Check(s.Song.Visuals==design,"undo visual settings");
        s.Audio.Pause();
        s.Song.Save(Root+"Visual.otoroom");Check(Song.Load(Root+"Visual.otoroom").Visuals==design,"project remembers style, caption and scene");
        var dialog=s.ExportSettings();dialog.Show();view("");
        try{
            Press(Named(dialog,"MP4"));dialog.UpdateLayout();
            Check(dialog.Movie?.Scene==2&&dialog.Ready,"visual export available directly in output");
            Press(Named(dialog,"選択ミックス"));Press(Named(dialog,"現在のみ"));dialog.UpdateLayout();
            Check(dialog.Result.Tracks.SequenceEqual(new[]{s.Index})&&dialog.Result.Output==TrackOutput.Selected,"choose video soundtrack track");
            var content=(FrameworkElement)dialog.Content;
            Smoke.Png(content,(int)content.ActualWidth,(int)content.ActualHeight,Root+"ExportFilm.png");
            Press(Named(dialog,"＋ 曲名・映像の詳細"));dialog.UpdateLayout();
            var title=Find<TextBox>(dialog).First(b=>b.ToolTip as string=="曲名を映像に表示");
            title.Text="書き出し専用タイトル";
            Check(dialog.Movie.Design.Title==title.Text&&s.Song.Visuals==design,"caption override is export-only");
            dialog.Preview.Expand(true);dialog.UpdateLayout();
            Check(dialog.Preview.ActualHeight>300,"expand trial while keeping controls");
            Smoke.Png(content,(int)content.ActualWidth,(int)content.ActualHeight,Root+"ExportWide.png");
            dialog.Preview.Expand(false);dialog.SetFilm(0);dialog.UpdateLayout();Check(dialog.Movie.Scene==0,"switch to falling piano");
            var preview=dialog.Preview;
            int n=preview.Piano.VisibleNotes;
            Press(Named(dialog,"すべて"));dialog.UpdateLayout();
            Check(n>0&&preview.Piano.VisibleNotes>n,"falling piano shows only exported tracks");
            Press(Named(dialog,"トラック別"));preview.ChooseStem(0);dialog.UpdateLayout();
            Check(preview.Stem==0&&preview.Piano.VisibleNotes==n,"first individual soundtrack view");
            preview.ChooseStem(1);dialog.UpdateLayout();
            Check(preview.Stem==1&&preview.Piano.VisibleNotes>0,"preview a second exported track");
            var select=dialog.RangeMenu().Items.OfType<MenuItem>().First(m=>(string)m.Header=="小節を指定…");
            select.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,select));dialog.UpdateLayout();
            var fields=Find<TextBox>(dialog).Where(x=>x.IsVisible).ToArray();
            fields.First(x=>x.ToolTip as string=="開始小節").Text="3";
            fields.First(x=>x.ToolTip as string=="終了小節（この小節を含む）").Text="4";
            Check(Abs(preview.Tick-768)<.01&&dialog.Result.End==1344,"preview follows selected bars including meter changes");
            preview.Seek(tune.FrameSpan(768,864));Check(Abs(preview.Tick-864)<.01&&preview.Stem==1,"scrub selected scene by real time");
            dialog.SetFilm(2);dialog.UpdateLayout();
            Check(Abs(preview.Tick-864)<.01&&preview.Stem==1,"changing scene retains relative position and stem");
            int anchor=s.PositionTick;
            var play=preview.Play();
            Check(!dialog.Ready,"avoid simultaneous export and preview setup");
            await play;await Task.Delay(220);
            Check(preview.Playing&&preview.Level>.00001&&preview.Tick>865&&dialog.Ready,"audition actual output audio and animate from seek");
            preview.Stop();Check(!preview.Playing&&Abs(preview.Tick-864)<.01&&s.PositionTick==anchor,"audition restores preview handle and leaves transport intact");
            var sound=dialog.Result;
            var a=await s.TrialMix(sound,0,0,default);var b=await s.TrialMix(sound,1,0,default);
            Check(a.Length==b.Length&&a.Length==preview.Length*2&&!a.SequenceEqual(b),"preview respects real stems, duration and tail");
            var part=await s.TrialMix(sound,0,tune.FrameSpan(768,864),default);
            Check(part.Length<a.Length&&a.AsSpan(a.Length-part.Length).SequenceEqual(part),"preview pre-roll matches real-time master and effects");
            Press(Named(dialog,"解除"));Check(!dialog.Ready&&!preview.Playing&&preview.Piano==null,"empty video selection invalidates preview");
            Press(Named(dialog,"すべて"));
            Press(Named(dialog,"MP3"));Check(dialog.Movie==null&&dialog.Result.Mp3,"back to audio");
        }finally{dialog.Close();}
        var audio=new AudioExportOptions(Start:744,End:900,TailMs:50,UseMastering:false);
        Check(new AudioExportPlan(tune,audio).Mix(0).Mastering==null&&tune.Mastering!=null,"bypass master on export only");
        var first=s.PositionTick;var revision=s.Song.Copy();
        await FilmOrder(s,tune,0);
        await FilmOrder(s,tune,2);
        await FilmOrder(s,tune,16);
        foreach(int id in new[]{9,10,11,18}){
            var film=new FilmSettings(id,id%3,960,24,design with{Palette=id+1});
            string movie=Root+"Scene"+id+"-new.mp4";
            await s.WriteFilm(movie,film,audio with{End=831});
            var info=System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(movie));
            Check(info.Contains("avc1")&&info.Contains("mp4a")&&info.Length>15000,"video with AAC soundtrack for "+FilmSettings.Scenes[id]);
        }
        for(int i=0;i<3;i++){
            string file=Root+"Film"+i+".mp4";
            await s.WriteFilm(file,new(i+1,i,960,i switch{0=>24,1=>30,_=>60},design),audio);
            var bytes=File.ReadAllBytes(file);
            string header=System.Text.Encoding.ASCII.GetString(bytes);
            Check(header.Contains("ftyp")&&header.Contains("avc1")&&header.Contains("mp4a")&&bytes.Length>15000,"MP4 with audio and frames "+FilmSettings.Shapes[i]);
        }
        string piano=Root+"Piano.mp4";
        await s.WriteFilm(piano,new(Size:960,Rate:24),audio with{End=850,Output=TrackOutput.Selected,Tracks=[0]});
        Check(File.Exists(piano)&&new FileInfo(piano).Length>12000,"legacy falling notes with selected audio");
        string folder=AudioExportPlan.AvailableFolder(Root,"動画");
        await s.WriteFilm(folder,new(4,0,960,24,design),audio with{End=811,Output=TrackOutput.Separate,Tracks=[0,1]});
        Check(Directory.GetFiles(folder,"*.mp4").Length==2,"two named video stems delivered together");
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        string retained=Root+"retained.mp4";File.WriteAllText(retained,"test");
        bool stopped=false;
        try{await s.WriteFilm(retained,new(),audio,cts.Token);}catch(OperationCanceledException){stopped=true;}
        Check(stopped&&File.ReadAllText(retained)=="test","cancel video preserves existing file");
        using var mid=new CancellationTokenSource();
        mid.CancelAfter(115);
        var previous=Directory.GetFiles(Root,".otoroom-*.mp4").ToHashSet();
        stopped=false;
        try{await s.WriteFilm(retained,new(5,0,1280,60,design),new(),mid.Token);}catch(OperationCanceledException){stopped=true;}
        Check(stopped&&File.ReadAllText(retained)=="test"&&previous.SetEquals(Directory.GetFiles(Root,".otoroom-*.mp4")),"mid-render cancellation joins workers and discards only temporary output");
        Check(first==s.PositionTick&&s.Song.Mastering==revision.Mastering&&s.Song.Tracks.Count==revision.Tracks.Count,"offline export preserves cursor and project");
        Reset(s);
    }
}
