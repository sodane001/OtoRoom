using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NAudio.Wave;
using OtoRoom;
using static ExtendedChecks;

static class UtauChecks
{
    static string At(string file)=>Path.Combine(Studio.SettingsFolder,file);
    static string Fixtures()
    {
        var folder=At("音源素材/小さな声");
        var unit=Path.Combine(folder,"単独音");Directory.CreateDirectory(unit);
        File.WriteAllText(Path.Combine(folder,"character.txt"),"name=こもれび（テスト用単独音・連続音）\r\n",Kana.Japanese);
        File.WriteAllText(Path.Combine(folder,"prefix.map"),"A4\t\t強\r\n",Kana.Japanese);
        File.WriteAllText(Path.Combine(folder,"readme.txt"),"読み込みテスト");
        File.WriteAllText(Path.Combine(unit,"oto.ini"),"うた.wav=あ,5,59,-360,37,10\r\nうた.wav=- あ強,18,30,8,25,6\r\nうた.wav=a い,9,56,8,29,12\r\n",Kana.Japanese);
        using(var wave=new WaveFileWriter(Path.Combine(unit,"うた.wav"),new WaveFormat(44100,16,1))){
            for(int i=0;i<24500;i++)wave.WriteSample((float)(.55*Math.Sin(Math.Tau*240*i/44100)));
        }
        File.WriteAllText(Path.Combine(folder,"install.exe"),"this harmless text file must be ignored");
        return folder;
    }
    static string Archive(string dir,string file,Encoding encoding,string invalid=null)
    {
        string path=At(file);using var stream=File.Create(path);
        using var zip=new ZipArchive(stream,ZipArchiveMode.Create,false,encoding);
        foreach(var f in Directory.EnumerateFiles(dir,"*",SearchOption.AllDirectories)){
            var entry="配布用/小さな声/"+Path.GetRelativePath(dir,f).Replace('\\','/');
            zip.CreateEntryFromFile(f,entry);
        }
        if(invalid!=null)zip.CreateEntry(invalid);
        return path;
    }
    sealed class Interrupt(CancellationTokenSource token):IProgress<(int,int)>
    {
        public void Report((int,int) step)=>token.Cancel();
    }
    static void Fails(Action load,string label)
    {
        int n=VoiceLibrary.All.Length;bool failed=false;
        try{load();}catch(Exception ex)when(ex is IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException){failed=true;}
        Check(failed&&VoiceLibrary.All.Length==n&&!Directory.EnumerateDirectories(VoiceStorage.Root,".import-*").Any(),label);
    }
    static void Screenshot(SavedVoices window,string name)
    {
        window.UpdateLayout();window.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        var root=(FrameworkElement)window.Content;
        Smoke.Png(root,(int)root.ActualWidth+32,(int)root.ActualHeight+27,"checks/"+name+".png");
    }
    static VoiceRef SoundChecks(Studio s)
    {
        var folder=Fixtures();string old=At("singers.json");
        var prior=VoiceBank.Open(folder);
        File.WriteAllText(old,System.Text.Json.JsonSerializer.Serialize(new[]{new{prior.Ref.Id,prior.Ref.Name,prior.Ref.Folder}}));
        VoiceLibrary.Reload();
        Check(!VoiceLibrary.All.Last().Stored&&VoiceLibrary.Get(prior.Ref.Id)!=null,"legacy voice registration works");
        string zip=Archive(folder,"小さな声.zip",Kana.Japanese);
        string uar=Archive(folder,"音源.uar",Encoding.UTF8);
        var initial=s.Item;
        var win=s.VoiceWindow();win.Show();win.UpdateLayout();
        var import=win.ImportAsync(Path.Combine(folder,"単独音","oto.ini"));Pump(import);
        var v=import.Result;
        if(v==null)throw new Exception("Import dialog failed: "+string.Join(" / ",Find<TextBlock>(win).Select(t=>t.Text)));
        Check(win.SelectedId==v.Id&&v.Stored&&v.Id==prior.Ref.Id&&v.Waves==1&&v.AliasCount>=4&&VoiceLibrary.All.Length==1,"copy from nested oto.ini retains legacy ID and detects character.txt");
        Check(s.Item==initial&&!s.Item.Vocal&&s.Item.Notes.Count==0,"save vocal without changing the open score");
        Check(File.Exists(Path.Combine(v.Folder,"readme.txt"))&&!File.Exists(Path.Combine(v.Folder,"install.exe")),"copy instructions and voice data, ignore programs");
        Check(VoiceStorage.Import(Path.Combine(folder,"character.txt")).Ref.Id==v.Id,"select character.txt");
        Check(VoiceStorage.Import(folder).Ref.Digest==v.Digest,"import folder");
        Check(VoiceStorage.Import(zip).Ref.Digest==v.Digest,"CP932 ZIP with Japanese paths");
        Check(VoiceStorage.Import(uar).Ref.Digest==v.Digest,"UTF-8 ZIP-format UAR");
        Check(Directory.GetDirectories(VoiceStorage.Root).Length==1&&VoiceLibrary.All.Length==1,"one saved copy across all import forms");
        var one=win.ImportAsync(Path.Combine(folder,"単独音","うた.wav"));Pump(one);
        Check(one.Result?.Waves==1&&VoiceLibrary.Get(one.Result.Id)?.Resolve("あ",63)!=null&&VoiceLibrary.Get(one.Result.Id)?.Resolve("うた",63)!=null,"single WAV uses both あ and the base name");
        win.Select(v.Id);win.SetPreferred();
        Check(VoiceLibrary.Default.Id==v.Id,"preferred voice set in list");
        win.Audition();
        var preview=new float[44100];s.Audio.Read(preview,0,preview.Length);
        Check(s.Audio.PreviewSound==-4&&preview.Max()>.01&&s.Item==initial&&!s.Audio.Playing,"saved voice phrase audible without editing the song");
        win.Audition();Check(s.Audio.PreviewSound==-1,"stop preview");
        Screenshot(win,"UtauLibrary");
        var filter=Find<TextBox>(win).Single();
        filter.Text="こもれび";Check(Find<Button>(win).Count(b=>b.Tag is string)==1&&win.SelectedId==v.Id,"filter the list of saved singers");
        filter.Text="存在しない";Check(win.SelectedId=="","empty search result clears selection");
        filter.Clear();win.Close();
        var other=Path.Combine(folder,"単独音","oto.ini");File.AppendAllText(other,"うた.wav=か,0,35,0,45,8\r\n",Kana.Japanese);
        var distinct=VoiceStorage.Import(folder);
        Check(distinct.Ref.Name!=v.Name&&distinct.Ref.Id!=v.Id&&VoiceLibrary.Get(v.Id).Resolve("か",60)==null&&distinct.Resolve("か",60)!=null,"two editions of the same singer do not overwrite each other");
        foreach(var bad in new[]{"../escape.wav","C:/invalid.wav","/absolute.wav","配布用/小さな声/nul.txt","配布用/小さな声/単独音/うた.WAV","alternate.wav:stream"}){
            string unsafeZip=Archive(folder,"無効.zip",Encoding.UTF8,bad);
            Fails(()=>VoiceStorage.Import(unsafeZip),"invalid archive path or duplicate rejected: "+bad);
        }
        Check(!File.Exists(Path.Combine(VoiceStorage.Root,"escape.wav")),"no file escapes the temporary folder");
        string broken=At("破損.wav");File.WriteAllText(broken,"broken wave data");
        Fails(()=>VoiceStorage.Import(broken),"broken WAV rejected");
        File.WriteAllText(At("未対応.uar"),"not a zip");
        Fails(()=>VoiceStorage.Import(At("未対応.uar")),"non-ZIP UAR returns an error");
        using var cts=new CancellationTokenSource();
        Fails(()=>VoiceStorage.Import(uar,false,cts.Token,new Interrupt(cts)),"cancelled import leaves no staging directory");
        string stored=File.ReadAllText(old);File.WriteAllText(old,"{damaged}");
        bool rejected=false;
        try{VoiceLibrary.Prefer(VoiceLibrary.Demo);}catch(System.Text.Json.JsonException){rejected=true;}
        Check(rejected&&File.ReadAllText(old)=="{damaged}"&&VoiceLibrary.Default.Id==v.Id,"invalid catalogue is never silently overwritten");
        int folders=Directory.GetDirectories(VoiceStorage.Root).Length;
        string extra=At("別の音.wav");File.Copy(Path.Combine(folder,"単独音","うた.wav"),extra);
        try{VoiceStorage.Import(extra);throw new Exception("broken catalogue accepted");}catch(System.Text.Json.JsonException){}
        Check(Directory.GetDirectories(VoiceStorage.Root).Length==folders,"unsaved copies rolled back on catalogue failure");
        File.WriteAllText(old,stored);
        var oldWave=Path.Combine(v.Folder,"単独音","うた.wav");
        File.Move(oldWave,Path.Combine(v.Folder,"移動した原音.wav"));
        var repaired=VoiceStorage.Import(zip);
        Check(repaired.Ref.Id==v.Id&&repaired.Ref.Folder!=v.Folder&&File.Exists(repaired.Resolve("あ",60).File)&&
              File.Exists(Path.Combine(v.Folder,"移動した原音.wav"))&&repaired.Ref.Preferred,"re-import restores a missing sample and keeps the user's edits");
        v=repaired.Ref;
        Check(VoiceStorage.Import(uar).Ref.Folder==v.Folder,"no extra copy after repair");
        Directory.Move(folder,At("音源素材/移動後"));
        File.Move(uar,At("移動後.uar"));File.Move(zip,At("移動後.zip"));
        VoiceLibrary.Reload();var bank=VoiceLibrary.Get(v.Id);
        Check(VoiceLibrary.Default.Id==v.Id&&bank.Ref.Id==v.Id&&bank.Resolve("あ",69).Alias=="- あ強"&&bank.Resolve("い",63,"a").Alias=="a い","reopen after moving original files and restart catalogue");
        return v;
    }
    public static void Run(Studio s,Action<string> layout,Action<UIElement,Key> press)
    {
        s.New();s.Workspace.Activate("utau");layout("UtauStart");
        var r=s.VocalRoll;var panel=s.Workspace.All.Single(p=>p.Id=="utau").Body;
        void Mode(RollTool tool){
            var button=Find<Button>(panel).Single(b=>b.Tag is RollTool value&&value==tool);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(button.IsVisible&&r.Tool==tool&&s.Roll.Tool==tool&&s.Prefs.NoteTool==(int)tool&&s.Workspace.IsCurrent("utau"),"direct UTAU mode "+tool);
        }
        void Click(int at,int pitch,ModifierKeys key=0){r.Press(r.Cell(at,pitch),MouseButton.Left,key);r.Release();}
        void Drag(int at,int a,int to,int b,ModifierKeys key=0){
            Check(r.Press(r.Cell(at,a),MouseButton.Left,key),"start drag "+r.Tool);
            r.MoveTo(r.Cell(to,b));r.Release();
        }
        Check(Find<Button>(panel).Count(b=>b.IsVisible&&b.Tag is RollTool)==5,"all five mode buttons available on the UTAU welcome screen");
        press(s,Key.D3);Check(r.Tool==RollTool.Box&&s.Workspace.IsCurrent("utau"),"shortcut stays in UTAU without an active singer");
        var voice=SoundChecks(s);layout("UtauSaved");
        s.Dispatcher.BeginInvoke(()=>{var picker=s.OwnedWindows.OfType<SavedVoices>().Single();picker.Select(voice.Id);picker.Choose(true);},DispatcherPriority.ApplicationIdle);
        s.OpenVoices();layout("");
        Check(s.Item.Singer==voice.Id&&r.Tool==RollTool.Box&&r.IsVisible,"add a saved voice to timeline without resetting the mode");
        r.Top=73;s.Seek(0);
        var ghost=Find<Button>(panel).Single(b=>b.ToolTip as string=="他のトラックを透かして表示");
        ghost.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(r.Ghost&&s.Roll.Ghost&&s.Prefs.ShowGhost,"ghost notes enabled in both editors");
        ghost.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Mode(RollTool.Draw);
        Click(6,67);Click(102,64);Click(198,66);Drag(294,64,384,64);
        Check(s.Item.Notes.Count==4&&s.Item.Notes.All(n=>n.Lyric=="あ")&&s.Item.Notes.Last().Length==96,"draw vocal notes including drag length");
        Mode(RollTool.Select);Click(13,67);Click(109,64,ModifierKeys.Control);
        Check(s.Selected.Count==2,"Ctrl adds an existing vocal note");
        Click(109,64,ModifierKeys.Control);Check(s.Selected.Count==1,"Ctrl removes a vocal note");
        Click(8,69);Check(s.Selected.Count==0&&s.Item.Notes.Count==4,"selection on empty space creates no note");
        Mode(RollTool.Box);Drag(205,66,4,63);
        Check(s.Selected.Count==2&&s.Selected.All(n=>n.Pitch<67),"rectangle from a note across pitches");
        Drag(5,68,60,67,ModifierKeys.Control);Check(s.Selected.Count==3,"add a range");
        Drag(110,64,115,64,ModifierKeys.Alt);Check(s.Selected.Count==2&&s.Selected.All(n=>n.Pitch!=64),"subtract a range");
        r.Press(r.Cell(2,69));r.MoveTo(r.Cell(364,62));layout("UtauSelection");press(r,Key.Escape);
        Check(s.Selected.Count==2,"Escape restores the UTAU selection");
        Mode(RollTool.Time);Drag(150,70,7,70);
        Check(s.Selected.Count==2&&s.Selected.All(n=>n.Tick<190),"interval selection includes every pitch");
        Check(s.AssignLyrics("あい")==2&&s.Item.Notes[1].Lyric=="い"&&s.Audio.VoiceWarning==null,"lyrics applied only to the selected interval");
        Mode(RollTool.Select);Drag(10,67,34,68);
        Check(s.Item.Notes[0].Pitch==68&&s.Item.Notes[1].Tick==120&&s.Item.Notes[1].Lyric=="い","drag a group while keeping its lyrics");
        s.Undo();layout("");r.Top=73;
        Drag(46,67,70,67);Check(s.Item.Notes[0].Length==72,"resize by the right edge");
        s.Undo();layout("");r.Top=73;
        Mode(RollTool.Erase);Drag(100,64,310,64);Check(s.Item.Notes.Count==2,"drag eraser crosses multiple notes");
        s.Undo();layout("");r.Top=73;
        Check(s.Item.Notes.Count==4&&s.Item.Notes[1].Lyric=="い","one undo restores erased notes and lyrics");
        foreach(var t in Enum.GetValues<RollTool>()){
            press(r,Key.D1+(int)t);Check(s.Roll.Tool==t&&r.Tool==t&&s.Workspace.IsCurrent("utau"),"both editors follow shortcut for "+t);
        }
        Check(s.AssignShortcut("roll.Box","F11",out _),"custom UTAU mode shortcut");
        press(r,Key.F11);Check(r.Tool==RollTool.Box&&s.Roll.Tool==RollTool.Box,"custom shortcut applied");
        s.Workspace.Place("utau","roll","上");s.Workspace.Activate("roll");layout("");
        var roll=s.Workspace.All.Single(p=>p.Id=="roll").Body;
        var grid=Find<Button>(panel).Single(b=>b.ToolTip as string=="グリッド");
        var length=Find<Button>(panel).Single(b=>b.ToolTip as string=="音長");
        s.Selected.Clear();s.SetNoteLength(96,false);
        Check(length.Content.ToString().Contains("1/4")&&grid.Content.ToString().Contains("1/16")&&Find<Button>(roll).Single(b=>b.ToolTip as string=="音長").Content.ToString()==length.Content.ToString(),"grid and note length labels agree in both windows");
        Mode(RollTool.Select);r.Center();s.Roll.Center();layout("");Click(100,64);layout("UtauShared");
        Check(s.Selected.Single().Lyric=="い"&&Find<TextBox>(panel).Any(t=>t.Text=="い")&&Find<TextBox>(roll).Any(t=>t.Text=="い"),"both editors display selected lyric");
        foreach(var root in new[]{panel,roll})
            Check(Find<Button>(root).Count(b=>b.Tag is RollTool&&b.Background!=System.Windows.Media.Brushes.Transparent)==1,"one active mode in each editor");
        s.Workspace.Restore();s.Workspace.Activate("utau");s.Width=960;s.Height=620;layout("UtauSmall");
        Check(s.VocalRoll.ActualHeight>85&&Find<Button>(panel).Count(b=>b.Tag is RollTool&&b.IsVisible)==5,"usable modes and note grid in small layout");
        s.Width=1440;s.Height=900;layout("");
        s.Song.Save(At("voice.otoroom"));VoiceLibrary.Reload();var copy=Song.Load(At("voice.otoroom"));
        var file=At("voice.wav");Synth.Export(copy,file);
        Check(copy.Tracks[0].Item.Singer==voice.Id&&AudioAsset.Read(file).Peak(0,44100*2)>.01,"saved song renders with the local voice copy");
        string original=Studio.SettingsFolder;
        string backup=At("複製先");
        foreach(var f in Directory.EnumerateFiles(VoiceStorage.Root,"*",SearchOption.AllDirectories)){
            var dest=Path.Combine(backup,Path.GetRelativePath(original,f));Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(f,dest);
        }
        File.Copy(At("singers.json"),Path.Combine(backup,"singers.json"));
        try{
            Environment.SetEnvironmentVariable("OTOROOM_PROFILE",backup);VoiceLibrary.Reload();
            var moved=VoiceLibrary.Get(voice.Id);
            Check(VoiceLibrary.Default.Id==voice.Id&&moved.Resolve("あ",63).File.StartsWith(backup+Path.DirectorySeparatorChar),"backup restores inside a new application profile");
        }finally{Environment.SetEnvironmentVariable("OTOROOM_PROFILE",original);VoiceLibrary.Reload();}
        File.WriteAllText("checks/UtauTestProfile.txt",original);
        var item=s.Item;var lyrics=item.Notes.Select(n=>n.Lyric).ToArray();
        var alternate=VoiceLibrary.All.First(v=>v.Id!=voice.Id);
        s.Dispatcher.BeginInvoke(()=>{var picker=s.OwnedWindows.OfType<SavedVoices>().Single();picker.Select(alternate.Id);picker.Choose(false);},DispatcherPriority.ApplicationIdle);
        s.OpenVoices();Check(s.Item==item&&s.Item.Singer==alternate.Id&&s.Item.Notes.Select(n=>n.Lyric).SequenceEqual(lyrics),"change current singer and retain all notes");
        s.Undo();Check(s.Item.Singer==voice.Id,"undo the singer switch");
        s.AddSinger();Check(s.Item.Singer==voice.Id,"new voice uses preferred singer after changing another item");
    }
}
