using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using OtoRoom;
using static ExtendedChecks;

static partial class Studio17Checks
{
    const string Root="checks/Studio017/";
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static void Reset(Studio s,Song next=null)
    {
        typeof(Studio).GetMethod("Reset",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
            .Invoke(s,[next??new Song(),"無題",null,null]);
        s.Workspace.Restore();
    }
    internal static async Task Run(Studio s,Action<string> layout,string[] args)
    {
        Directory.CreateDirectory(Root);
        bool Part(string id)=>args.Length==0||args.Contains(id);
        void View(string name="")=>layout(name==""?"":"Studio017/"+name);
        if(Part("voice"))PressureChecks(s,View);
        if(args.Contains("local"))LocalIntonation();
        if(Part("windows"))WindowChecks(s,View);
        if(args.Contains("layoutfile"))PreviousWorkspace(s,View);
        if(Part("theme"))ThemeChecks(s,View);
        if(Part("words"))Words(s,View);
        if(Part("pitch"))Pitch(s,View);
        if(Part("pitchui"))await PitchWindow(s,View);
        if(Part("regressions"))await RegressionChecks(s,View);
        if(Part("ai"))await AiTests(s,View);
        if(Part("attachments"))await AttachmentTests(s,View);
        if(Part("mp4api"))await VideoApiTests(s,View);
        await Task.Yield();
        View();
    }
    static async Task PitchWindow(Studio s,Action<string> view)
    {
        var song=TestVocal();Reset(s,song);
        var clip=s.Current.Clips.Single();
        s.SelectAudio(clip);s.Workspace.Activate("roll");view("");
        var panel=s.PitchEditor;var graph=panel.Graph;
        Check(graph.IsVisible&&!s.Roll.IsVisible,"recorded vocal appears directly inside piano roll");
        await s.AnalyzePitch();view("PitchBefore");
        var first=clip.Correction.Regions[0];var b=graph.Bounds(first);
        Check(b.Width>50&&b.Y>=25&&b.Bottom<graph.ActualHeight,"detected phrase visible and centered");
        var center=new Point(b.X+b.Width/2,b.Y+b.Height/2);
        graph.Begin(center,System.Windows.Input.MouseButton.Left,System.Windows.Input.ModifierKeys.None);
        graph.Move(center-new Vector(0,19),System.Windows.Input.ModifierKeys.None);
        graph.ReleaseMouseCapture();view("Pitch");
        Check(clip.Correction.Regions[0].Target%100==0&&clip.Correction.Regions[0].Target>first.Center&&clip.Correction.Regions[1].Shift==0,"drag snaps only selected pitch");
        var snapped=graph.Bounds(clip.Correction.Regions[0]);
        var targetPoint=new Point(snapped.X+snapped.Width*.5,snapped.Y+snapped.Height*.5);
        graph.Begin(targetPoint,System.Windows.Input.MouseButton.Left,System.Windows.Input.ModifierKeys.Shift);
        graph.Move(targetPoint-new Vector(0,1),System.Windows.Input.ModifierKeys.Shift);
        graph.ReleaseMouseCapture();view("");
        Check(clip.Correction.Regions[0].Target%100==1,"Shift moves exactly one cent per pixel");
        panel.Nudge(4);
        Check(clip.Correction.Regions[0].Target%100==5,"precise cent nudging");
        graph.SplitAt(85);view("");
        Check(clip.Correction.Regions.Length==3&&graph.Selected.Count==2,"split a recorded pitch at playhead");
        graph.SelectAll();panel.Auto();view("");
        Check(clip.Correction.Regions.All(n=>n.Changed),"apply automatic pitch to all regions");
        s.Undo();view("");
        Check(s.ClipSelection.Correction.Regions[2].Shift==0&&s.PitchEditor.IsVisible,"undo keeps audio selected");
        s.ToggleReverse();view("");
        var mirrored=graph.Bounds(s.ClipSelection.Correction.Regions[0]);
        Check(mirrored.X>b.Right,"reverse also mirrors editor");
        s.SelectAudio(null);view("");
        Check(!graph.IsVisible&&s.Roll.IsVisible,"return to instrument piano roll");
    }
    static void Words(Studio s,Action<string> view)
    {
        var song=new Song{Bpm=120,Bars=4,LyricMemo="[Aメロ]\n非公開のメモ",TempoMap=[new(96,60)]};
        song.Tracks[0].Notes.AddRange([new(){Pitch=60,Tick=0,Length=96,Lyric="あ",PhraseBreak=true},
            new(){Pitch=62,Tick=192,Length=48,Lyric="い"},new(){Pitch=64,Tick=240,Length=48,Lyric="う"}]);
        string words="朝\n言|葉";
        var prefs=new FilmLyrics(Lines:words);
        var script=new FilmScript(song,prefs);
        foreach(var ext in new[]{"lrc","srt","vtt","txt"})LyricFiles.Write(Root+"歌詞."+ext,script,song.LyricMemo);
        string Read(string ext)=>File.ReadAllText(Root+"歌詞."+ext);
        Check(Read("lrc")=="[00:00.00]朝\r\n[00:01.50]言葉\r\n","lyrics match actual frame positions across tempo change");
        Check(Read("srt").Contains("2\r\n00:00:01,500 --> 00:00:02,500\r\n言葉")&&Read("vtt").StartsWith("WEBVTT\r\n\r\n00:00:00.000 --> 00:00:00.500"),"SRT and WebVTT time delimiters");
        Check(Read("txt")=="朝\r\n言葉\r\n","plain text contains only requested captions");
        LyricFiles.Write(Root+"メモ.txt",null,song.LyricMemo);
        Check(File.ReadAllText(Root+"メモ.txt")==song.LyricMemo,"explicit memo only, including headings");
        var box=new LyricsWindow(s,song,prefs,true,true);
        box.Show();view("");box.UpdateLayout();
        try{
            Smoke.Png((FrameworkElement)box.Content,(int)box.ActualWidth,(int)box.ActualHeight,Root+"Lyrics.png");
            Check(box.Script.Lines.Length==2&&box.Words.Text.ReplaceLineEndings("\n")==words,"lyrics export window has preview and original text");
        }finally{box.Close();}
    }
}
