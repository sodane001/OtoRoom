using System.Text.Json;
namespace OtoRoom;

public sealed class Preferences
{
    public Dictionary<string,string> Bindings {get;set;}=[];
    public int Wheel {get;set;}
    public int NoteTool {get;set;}
    public bool Follow {get;set;}=true;
    public bool Preview {get;set;}=true;
    public bool StartBlank {get;set;}
    public bool Glow {get;set;}=true;
    public bool LightKeys {get;set;}=true;
    public bool ShowNames {get;set;}
    public int ViewBeats {get;set;}=8;
    public int ViewRange {get;set;}
    public int ViewBrightness {get;set;}=75;
    public bool ScoreAutoScroll {get;set;}=true;
    public static string Config=>Path.Combine(Studio.SettingsFolder,"preferences.json");
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Atomic(path,tmp=>File.WriteAllText(tmp,JsonSerializer.Serialize(this)));
    }
    public static Preferences Load(string path)
    {
        if(File.Exists(path))try
        {
            var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
            if(p!=null)
            {
                p.Bindings??=[];
                p.Wheel=Math.Clamp(p.Wheel,0,4);p.NoteTool=Math.Clamp(p.NoteTool,0,4);
                p.ViewBeats=Math.Clamp(p.ViewBeats,2,24);
                p.ViewRange=Math.Clamp(p.ViewRange,0,2);
                p.ViewBrightness=Math.Clamp(p.ViewBrightness,0,100);
                return p;
            }
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){}
        return new();
    }
}

public sealed record Shortcut(string Id,string Title,string Category,string Default,Action Execute,bool Repeat=false);

public partial class Studio
{
    public Preferences Prefs {get;private set;}=new();
    public readonly List<Shortcut> Shortcuts=[];
    readonly Dictionary<string,Shortcut> byGesture=new(StringComparer.OrdinalIgnoreCase);
    readonly List<(FrameworkElement target,string title,string id)> keyHints=[];
    internal static readonly string[] WheelNames=["標準（表示幅の 1/8）","グリッド単位","1 拍ずつ","1 小節ずつ","半画面ずつ"];
    public void SavePreferences()
    {
        if(testing)return;
        try{Prefs.Save(Preferences.Config);}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Status("設定を保存できません　"+ex.Message);}
    }
    void ConfigureShortcuts()
    {
        if(!testing)Prefs=Preferences.Load(Preferences.Config);
        string section="再生";
        void Add(string id,string label,string key,Action run,bool repeat=false)
            =>Shortcuts.Add(new(id,label,section,key,run,repeat));
        Add("play","再生 / 一時停止","Space",PlayPause);
        Add("stop","停止して先頭へ","Shift+Space",Stop);
        Add("home","先頭へ","Home",()=>Seek(0));
        Add("end","曲末へ","End",()=>Seek(Song.Duration));
        Add("back","前の拍へ","Ctrl+Left",()=>Seek(PositionTick-Song.Pulse),true);
        Add("forward","次の拍へ","Ctrl+Right",()=>Seek(PositionTick+Song.Pulse),true);
        Add("loop","ループ再生","L",()=>{Audio.Loop=!Audio.Loop;Transport();});
        Add("click","メトロノーム","K",()=>{Audio.Click=!Audio.Click;Transport();});
        section="ファイル";
        Add("new","新規プロジェクト","Ctrl+N",()=>New());
        Add("open","開く","Ctrl+O",()=>Browse());
        Add("save","保存","Ctrl+S",()=>Save());
        Add("saveAs","名前を付けて保存","Ctrl+Shift+S",()=>Save(true));
        Add("import","MP3・WAV を追加","Ctrl+I",BrowseAudio);
        Add("vstImport","VSTエフェクトを読み込む","",BrowseVst);
        Add("vstFolder","VST3フォルダーを読み込む","",BrowseVstFolder);
        Add("midiIn","MIDI を読み込む","",()=>Browse(true));
        Add("midiOut","MIDI を書き出す","",()=>Export(true));
        Add("export","WAV を書き出す","Ctrl+E",()=>Export(false));
        section="編集";
        Add("undo","元に戻す","Ctrl+Z",()=>Undo());
        Add("redo","やり直す","Ctrl+Y",()=>Undo(true));
        Add("redo2","やり直す（副キー）","Ctrl+Shift+Z",()=>Undo(true));
        Add("all","全ノートを選択","Ctrl+A",All);
        Add("copy","コピー","Ctrl+C",()=>CopyNotes());
        Add("cut","切り取り","Ctrl+X",()=>CopyNotes(true));
        Add("paste","貼り付け","Ctrl+V",()=>Paste());
        Add("duplicate","複製","Ctrl+D",()=>Paste(true));
        Add("delete","削除","Delete",DeleteNotes);
        Add("split","音声を分割","Ctrl+B",SplitAudio);
        Add("clear","選択・試聴を解除","Escape",ClearEdit);
        Add("up","半音上げる","Up",()=>MoveNotes(0,1),true);
        Add("down","半音下げる","Down",()=>MoveNotes(0,-1),true);
        Add("octaveUp","1 オクターブ上げる","Shift+Up",()=>MoveNotes(0,12),true);
        Add("octaveDown","1 オクターブ下げる","Shift+Down",()=>MoveNotes(0,-12),true);
        Add("left","ノートを左へ","Left",()=>MoveNotes(-GridTicks,0),true);
        Add("right","ノートを右へ","Right",()=>MoveNotes(GridTicks,0),true);
        Add("quantize","グリッドに揃える","Q",Quantize);
        Add("velocity","ベロシティを設定","V",Velocity);
        Add("variation","ベロシティに揺らぎを加える","",()=>ChangeNotes(n=>n.Velocity=Math.Clamp(n.Velocity+Random.Shared.Next(-8,9),1,127)));
        section="作曲";
        Add("track","トラックを追加","Ctrl+T",()=>AddTrack());
        Add("rename","トラック名を変更","F2",Rename);
        Add("mute","ミュート","M",()=>Toggle(Index,false));
        Add("solo","ソロ","S",()=>Toggle(Index,true));
        Add("chord","コードを挿入","C",Chord);
        Add("pattern","ドラムパターンを挿入","",BeatPattern);
        Add("length","曲の長さを変更","",SetBars);
        Add("bpm","テンポを変更","",ChangeBpm);
        section="ピアノロール";
        foreach(RollTool tool in Enum.GetValues<RollTool>())
        {
            var captured=tool;
            Add("roll."+tool,"モード　"+PianoRoll.ToolTitle(tool),"D"+((int)tool+1),()=>{if(!Workspace.IsCurrent("roll"))Workspace.Activate("roll");SetRollTool(captured);});
        }
        section="ウィンドウ";
        Add("vst","VSTエフェクト","",()=>OpenVstPanel());
        Add("help","操作ガイド","F1",Help);
        Add("center","音域を中央に表示","F",Roll.Center);
        Add("sounds","音源を選択","F3",OpenSounds);
        Add("tools","ウィンドウ一覧","F4",ShowTools);
        Add("fx","エフェクトを追加","F5",BrowseEffects);
        Add("actions","操作","F6",()=>Workspace.Activate("actions"));
        Add("view","ビュー","F7",()=>Workspace.Activate("view"));
        Add("score","五線譜","F8",()=>Workspace.Activate("score"));
        Add("settings","設定","F9",()=>Workspace.Activate("settings"));
        foreach(var (id,title) in new[]{("media","音声素材"),("roll","ピアノロール"),("mix","ミキサー"),("props","プロパティ"),("timeline","タイムライン")})
            Add(id,title,"",()=>Workspace.Activate(id switch{"props"=>"track","timeline"=>"arrange",_=>id}));
        Reindex();
    }
    void ClearEdit()
    {
        Audio.StopPreview();if(FxBrowser.IsVisible)CloseEffectsList();Selected.Clear();SelectAudio(null);
    }
    public static string Gesture(Key key,ModifierKeys mod)
    {
        if(key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed ||
            (mod&ModifierKeys.Windows)!=0)return "";
        return ((mod&ModifierKeys.Control)!=0?"Ctrl+":"")+((mod&ModifierKeys.Alt)!=0?"Alt+":"")
            +((mod&ModifierKeys.Shift)!=0?"Shift+":"")+key;
    }
    static bool ValidBinding(string? chord)
    {
        if(chord==null)return false;
        if(chord=="")return true;
        if(chord is "Alt+F4" or "Alt+Tab" or "Alt+Space" or "Ctrl+Escape" or "Ctrl+Alt+Delete")return false;
        var bits=chord.Split('+');
        if(!Enum.TryParse<Key>(bits[^1],out var key)||!Enum.IsDefined(key))return false;
        var mod=(bits.Contains("Ctrl")?ModifierKeys.Control:0)|(bits.Contains("Alt")?ModifierKeys.Alt:0)|(bits.Contains("Shift")?ModifierKeys.Shift:0);
        return chord==Gesture(key,mod);
    }
    public string ShortcutText(string id)
    {
        var command=Shortcuts.First(c=>c.Id==id);
        var key=Prefs.Bindings.GetValueOrDefault(id,command.Default);
        if(key.Length>=2&&key[^2]=='D'&&char.IsAsciiDigit(key[^1])&&(key.Length==2||key[^3]=='+'))key=key[..^2]+key[^1];
        return key.Replace("Left","←").Replace("Right","→").Replace("Up","↑").Replace("Down","↓").Replace("Escape","Esc").Replace("OemComma",",").Replace("OemPeriod",".");
    }
    void Reindex()
    {
        byGesture.Clear();
        // Keep existing user assignments when new default shortcuts are introduced.
        foreach(var item in Shortcuts.OrderByDescending(x=>Prefs.Bindings.ContainsKey(x.Id)))
        {
            string chord=Prefs.Bindings.GetValueOrDefault(item.Id,item.Default);
            if(!ValidBinding(chord)||chord!=""&&!byGesture.TryAdd(chord,item))Prefs.Bindings[item.Id]="";
        }
    }
    public bool AssignShortcut(string id,string gesture,out string why)
    {
        why="";
        if(!ValidBinding(gesture)){why="システムで使用中か、割り当てできないキーです。";return false;}
        if(byGesture.TryGetValue(gesture,out var prior)&&prior.Id!=id)
        {
            why="「"+prior.Title+"」が使用中です。先にその割り当てを解除してください。";return false;
        }
        var item=Shortcuts.Single(c=>c.Id==id);
        if(item.Default==gesture)Prefs.Bindings.Remove(id);
        else Prefs.Bindings[id]=gesture;
        ApplyShortcuts();
        return true;
    }
    void ApplyShortcuts()
    {
        Reindex();SavePreferences();UpdateHints();RefreshKeyList();RefreshOperations();Inspector();EffectRack();
        Status("ショートカットを更新しました");
    }
    void UpdateHints()
    {
        foreach(var (control,caption,id) in keyHints)control.ToolTip=Hint(caption,id);
    }
    public string Hint(string label,string id)
    {
        string text=ShortcutText(id);return text==""?label:label+"   "+text;
    }
    T HintFor<T>(T control,string id) where T:FrameworkElement
    {
        var title=control.ToolTip?.ToString()??"";
        keyHints.Add((control,title,id));control.ToolTip=Hint(title,id);return control;
    }
    void Help()
    {
        string Line(string id)=>Hint(Shortcuts.First(c=>c.Id==id).Title,id);
        string body=string.Join("\n",new[]{"play","stop","settings","actions","view","score","tools","import"}.Select(Line));
        MessageBox.Show(this,body+"\n\nタイムラインは目盛りと空白部分をクリック・ドラッグして再生位置を移動します。\nホイールで横移動、Alt で縦移動、Ctrl でズーム。変更は「設定」から行えます。\n\nピアノロールの上部で入力・選択・範囲・区間・消去を切り替えます。範囲選択では Ctrl で追加、Alt で除外できます。五線譜と音符を共有します。\n\nVST は「ファイル」で読み込み、「ツール」→「VSTエフェクト」から名前を選んで開きます。\n上のタブを中央に重ねてタブ化、端に置いて分割、ダブルクリックで分離します。",
            "OtoRoom  "+UI.Version+"   ｜   操作ガイド");
    }
    public bool RunGesture(Key key,ModifierKeys mods,bool repeated=false)
    {
        if(loading!=null||WritingText()||panelList?.IsOpen==true||Mouse.Captured is System.Windows.Controls.ContextMenu)return false;
        if(key==Key.Escape&&mods==ModifierKeys.None&&Roll.CancelSelection())return true;
        if(!byGesture.TryGetValue(Gesture(key,mods),out var cmd))return false;
        if(Mouse.Captured!=null&&cmd.Id is not ("play" or "stop"))return false;
        if(!repeated||cmd.Repeat)cmd.Execute();
        return true;
    }
    public void Keys(object sender,KeyEventArgs e)
    {
        var k=e.Key==Key.System?e.SystemKey:e.Key;
        if(RunGesture(k,Keyboard.Modifiers,e.IsRepeat))e.Handled=true;
    }
}
