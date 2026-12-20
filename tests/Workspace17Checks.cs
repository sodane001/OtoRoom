using OtoRoom;
using System.IO;
using static ExtendedChecks;
using System.Windows;
using System.Windows.Controls;

static partial class Studio17Checks
{
    static void ThemeChecks(Studio s,Action<string> view)
    {
        Reset(s,Song.Demo());var d=s.Workspace;
        s.OpenSettings();view("");
        var visual=s.Song.Visuals;
        var original=s.Current.Tint;
        var sample=new TextBox();
        var mark=UI.B(UI.Accent);
        var image=new SpectralArt{Width=480,Height=270};
        image.SetPalette(new(Color:UI.Accent));
        image.Measure(new Size(480,270));image.Arrange(new Rect(0,0,480,270));
        string Capture(){
            image.InvalidateVisual();image.UpdateLayout();Smoke.Png(image,480,270,Root+"Artwork.png");
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Root+"Artwork.png")));
        }
        string before=Capture();
        for(int id=0;id<AppTheme.Choices.Length;id++){
            s.SetTheme(id);view("Theme"+id);
            var theme=AppTheme.Choices[id];
            Check(mark.Color==UI.Raw(theme.Main).Color&&UI.B(UI.Field).Color==UI.Raw(theme.Input).Color&&
                ((System.Windows.Media.SolidColorBrush)s.Background).Color==UI.Raw(theme.Back).Color,"live dock colour "+theme.Title);
            image.SetPalette(new(Color:UI.Accent));
            Check(s.Song.Visuals==visual&&s.Current.Tint==original&&Capture()==before,"artwork and song untouched "+id);
        }
        s.Prefs.Save(Root+"theme.json");
        Check(Preferences.Load(Root+"theme.json").Theme==AppTheme.Current,"remember theme preference");
        s.SetTheme(0);d.Restore();view("");
    }
    // Explicit opt-in compatibility probe, using a copy of a previous
    // workspace. No project, song folder or application settings are read.
    static void PreviousWorkspace(Studio s,Action<string> view)
    {
        var input=Environment.GetEnvironmentVariable("OTOROOM_TEST_LAYOUT")??throw new ArgumentException("Set OTOROOM_TEST_LAYOUT");
        var old=System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>(File.ReadAllText(input));
        var desk=s.Workspace;
        var migrated=desk.ParseLayout(File.ReadAllText(input));
        bool same=old.Root.Keys().All(k=>migrated.Root.Find(k).Active==old.Root.Find(k).Active&&
            old.Root.Find(k).Tabs.SequenceEqual(migrated.Root.Find(k).Tabs.Where(t=>old.Root.Find(t)!=null))&&
            old.Hidden.Contains(k)==migrated.Hidden.Contains(k));
        Check(same&&migrated.Floating.Count==old.Floating.Count,"old tabs, hidden state, selections and floating groups retained");
        desk.ApplyLayout(migrated);view("");
        s.SaveLayout("移行確認");desk.Restore();s.RecallLayout("移行確認");view("");
        var actual=desk.ParseLayout(desk.CaptureLayout());
        Check(actual.Root.Valid()&&actual.Root.Keys().Count()==desk.All.Count()&&actual.Hidden.Contains("monitor")&&actual.Hidden.Contains("history"),
            "new tools start hidden, previous layout survives recall");
        desk.Restore();
    }
    static void WindowChecks(Studio s,Action<string> view)
    {
        Reset(s,Song.Demo());var d=s.Workspace;
        var menu=s.LayoutMenu();
        Check(menu.Items.OfType<MenuItem>().Any(m=>m.Header?.ToString()=="作曲"),"layout presets in main menu");
        var original=s.Song;
        for(int i=0;i<LayoutPresets.Factory.Length;i++){
            var p=LayoutPresets.Factory[i];s.ApplyPreset(LayoutPresets.Make(d,i),p.Label);
            view("Layout"+i);
            Check(s.Song==original&&s.ActiveRevision==0&&d.All.Count(t=>t.Body.IsVisible)>=4&&
                  d.ParseLayout(d.CaptureLayout()).Root.Valid(),"factory layout "+p.Label);
        }
        d.Activate("history");d.Float("history");view("");
        s.SaveLayout("検証配置");
        var prior=d.CaptureLayout();
        Reset(s,Song.Demo());s.RecallLayout("検証配置");view("");
        Check(d.Floating("history")&&d.IsCurrent("history")&&d.IsCurrent("visual")&&d.IsCurrent("lyrics"),"recall saved dock and floating groups across songs");
        bool rejected=false;
        try{d.ParseLayout("{\"Root\":{\"Tabs\":[\"roll\"],\"Active\":\"roll\"}}");}catch(InvalidDataException){rejected=true;}
        Check(rejected&&d.CaptureLayout()==prior,"invalid preset leaves layout intact");
        d.Float("history");d.Restore();d.Activate("history");view("");
        string start=s.Current.Name;
        s.Edit(()=>s.Current.Name="次","トラック名を変更");
        s.Toggle(0,false);s.Edit(()=>s.Current.Volume=34,"トラック音量を調整");
        Check(s.History().Count()==4&&s.History().ElementAt(2).Description.Contains("ミュート"),"history has named revisions");
        s.GoToHistory(0);view("History");
        Check(s.Current.Name==start&&s.History().Count()==4&&s.ActiveRevision==0,"multi-step undo in one operation");
        s.GoToHistory(3);Check(s.Current.Name=="次"&&s.Current.Volume==34&&s.Current.Mute,"restore entire redo chain");
        s.GoToHistory(1);s.Edit(()=>s.Current.Volume=68);s.Undo(true);
        Check(s.Current.Volume==68&&!s.Current.Mute&&s.History().Select(h=>h.Id).SequenceEqual(new long[]{0,1,4}),"editing an old revision discards only the redo branch");
        Reset(s,Song.Demo());view("");
        Check(s.History().Count()==1&&s.ActiveRevision==0&&!s.Audio.LoadMeter.Enabled,"new project clears history, monitor disabled when hidden");
        var monitor=s.MonitorPanel;d.Activate("monitor");view("");
        Check(s.Audio.LoadMeter.Enabled,"visible monitor instruments actual audio path");
        s.Audio.Playing=true;var buffer=new float[1024];s.Audio.Read(buffer,0,1024);monitor.Poll();
        Check(monitor.Latest.Blocks>=1&&monitor.Latest.Average>0&&monitor.Percent is >=0 and <=100&&monitor.WorkingBytes>0,"real callback cost, CPU and working set");
        s.Audio.LoadMeter.Observe(System.Diagnostics.Stopwatch.Frequency,441);monitor.Poll();
        Check(monitor.Latest.Over==1&&monitor.Latest.Peak>9900,"audio budget overrun counted");
        monitor.Reset();
        for(int i=0;i<60;i++){
            for(int j=0;j<5;j++)s.Audio.Read(buffer,0,1024);
            monitor.Poll();
        }
        view("Monitor");
        s.Audio.Pause();
        d.Toggle("monitor");view("");Check(!s.Audio.LoadMeter.Enabled,"no telemetry when hidden");
    }
}
