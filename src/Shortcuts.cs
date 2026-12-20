using System.Text.Json;
namespace OtoRoom;

public sealed class Preferences
{
    public int Theme {get;set;}
    public Dictionary<string,string> Bindings {get;set;}=[];
    public int Wheel {get;set;}
    public int ItemBars {get;set;}=4;
    public int RowHeight {get;set;}
    public int Grid {get;set;}=24;
    public int Length {get;set;}=48;
    public int Velocity {get;set;}=94;
    public int VideoWidth {get;set;}=1280;
    public int VideoRate {get;set;}=30;
    public bool ShowGhost {get;set;}
    public bool ShowLyrics {get;set;}=true;
    public bool AutoPanel {get;set;}=true;
    public int NoteTool {get;set;}
    public bool Follow {get;set;}=true;
    public bool Preview {get;set;}=true;
    public int BackupMinutes {get;set;}=2;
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
                if(!AppTheme.Valid(p.Theme))p.Theme=0;
                if(p.BackupMinutes is not (0 or 1 or 2 or 5 or 10 or 15))p.BackupMinutes=2;
                p.ItemBars=Math.Clamp(p.ItemBars,1,16);p.Velocity=Math.Clamp(p.Velocity,1,127);
                if(p.RowHeight is <32 or >144)p.RowHeight=0;
                if(p.VideoWidth is not (960 or 1280 or 1920))p.VideoWidth=1280;
                if(p.VideoRate is not (24 or 30 or 60))p.VideoRate=30;
                if(!Studio.Units.Contains(p.Grid))p.Grid=24;
                if(!Studio.Units.Contains(p.Length))p.Length=48;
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
        if(testing||applyingAiOptions)return;
        try{GlobalPreferences().Save(Preferences.Config);}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Status("設定を保存できません　"+ex.Message);}
    }
    void ConfigureShortcuts()
    {
        if(!testing)Prefs=Preferences.Load(Preferences.Config);
        AppTheme.Apply(Prefs.Theme);
        string section="再生";
        void Add(string id,string label,string key,Action run,bool repeat=false)
            =>Shortcuts.Add(new(id,label,section,key,run,repeat));
        Add("play","再生 / 一時停止","Space",PlayPause);
        Add("stop","停止して先頭へ","Shift+Space",Stop);
        Add("home","先頭へ","Home",()=>Seek(0));
        Add("end","曲末へ","End",()=>Seek(Song.Duration));
        Add("back","前の拍へ","Ctrl+Left",()=>Seek(PositionTick-Song.MeasureAt(Math.Max(0,PositionTick-1)).Pulse),true);
        Add("forward","次の拍へ","Ctrl+Right",()=>Seek(PositionTick+Song.MeasureAt(PositionTick).Pulse),true);
        Add("loop","ループ再生","L",ToggleLoop);
        Add("click","メトロノーム","K",ToggleClick);
        section="ファイル";
        Add("new","プロジェクトを選択・作成","Ctrl+N",ChooseProject);
        Add("open","開く","Ctrl+O",()=>Browse());
        Add("save","保存","Ctrl+S",()=>Save());
        Add("saveAs","名前を付けて保存","Ctrl+Shift+S",()=>Save(true));
        Add("materials","音声・MIDI を素材に追加","Ctrl+Shift+I",BrowseMaterials);
        Add("import","MP3・WAV を追加","Ctrl+I",BrowseAudio);
        Add("vstImport","VSTエフェクトを読み込む","",BrowseVst);
        Add("vstFolder","VST3フォルダーを読み込む","",BrowseVstFolder);
        Add("midiIn","MIDI を素材に追加","",BrowseMidiMaterials);
        Add("lyricOut","歌詞ファイルを書き出す","",ExportLyrics);
        Add("midiOut","MIDI を書き出す","",ExportMidi);
        Add("video","ピアノロールビューを MP4 に書き出す","Ctrl+Shift+E",ExportMovie);
        Add("export","書き出し（WAV・MP3・MP4）","Ctrl+E",ExportAudio);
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
        Add("split","アイテムを分割","Ctrl+B",SplitPart);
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
        Add("newVoice","歌声アイテムを追加","Ctrl+Shift+U",()=>AddSinger());
        Add("voiceRegister","UTAU 音源を読み込んで保存","",RegisterVoice);
        Add("voiceList","UTAU 保存済み音源を開く","",()=>OpenVoices());
        Add("delivery","UTAU 選択した音符の調声","Ctrl+Shift+F10",OpenDeliveryMenu);
        Add("voiceSolo","歌声だけを試聴・停止","Ctrl+Space",PlayVoiceSelection);
        Add("voiceCompare","手動調声を外して比較試聴","Ctrl+Shift+Space",CompareVoiceSelection);
        Add("previousLyric","UTAU 前の歌詞へ","",()=>{if(Item.Vocal)NavigateLyric(-1);});
        Add("nextLyric","UTAU 次の歌詞へ","",()=>{if(Item.Vocal)NavigateLyric(1);});
        Add("ustIn","UST を読み込む","",ImportUst);
        Add("ustOut","UST を書き出す","",ExportUst);
        Add("item","楽器アイテムを追加","Ctrl+Shift+T",()=>NewPart());
        Add("track","トラックを追加","Ctrl+T",()=>AddTrack());
        Add("rename","トラック名を変更","F2",Rename);
        Add("mute","ミュート","M",()=>Toggle(Index,false));
        Add("solo","ソロ","S",()=>Toggle(Index,true));
        Add("chord","コード","C",Chord);
        Add("arp","アルペジオ","Shift+C",()=>Workspace.Activate("arp"));
        Add("addStamp","再生位置にタイムスタンプを追加","Ctrl+M",QuickMarker);
        Add("lyricBatch","UTAU 歌詞を一括変更","Ctrl+Shift+L",OpenBatchLyrics);
        Add("beat","ビート","B",()=>Workspace.Activate("beat"));
        Add("pattern","ドラムパターンを挿入","",BeatPattern);
        Add("itemLength","アイテムの長さを変更","Alt+L",SetItemLength);
        Add("length","曲の長さを変更","",SetBars);
        Add("bpm","テンポを変更","",ChangeBpm);
        section="ピアノロール";
        foreach(RollTool tool in Enum.GetValues<RollTool>())
        {
            var captured=tool;
            Add("roll."+tool,"モード　"+PianoRoll.ToolTitle(tool),"D"+((int)tool+1),()=>{if(!Workspace.IsCurrent("roll")&&!Workspace.IsCurrent("utau"))Workspace.Activate("roll");SetRollTool(captured);});
        }
        section="ウィンドウ";
        Add("vocaloid7","VOCALOID7 Editor に接続・表示","",StartVocaloid7);
        Add("vocaloid7Guide","VOCALOID7 接続ガイド","",()=>Vocaloid7Guide());
        Add("vocaloid7Lyrics","メロディに歌詞を流し込む","",VocaloidLyrics);
        Add("vocaloid7Midi","VOCALOID7 用に歌詞付き MIDI を保存","",VocaloidMelody);
        Add("vocalGuide","ボーカロイド接続ガイド","",VocaloidGuide);
        Add("vocaloid","VOCALOID7 Editor ウィンドウ","",()=>Workspace.Activate("vocaloid"));
        Add("visual","楽曲ビジュアライザー","",()=>Workspace.Activate("visual"));
        Add("record","録音","",()=>Workspace.Activate("record"));
        Add("backing","伴奏","",()=>OpenBacking());
        Add("progression","コード進行","Ctrl+Shift+C",()=>Workspace.Activate("progression"));
        Add("scale","スケールガイド","",()=>Workspace.Activate("scale"));
        Add("master","マスタリング","",()=>Workspace.Activate("master"));
        Add("presets","マイプリセット","",()=>Workspace.Activate("presets"));
        Add("motion","中間点・移動方法","Shift+A",()=>Workspace.Activate("motion"));
        Add("tempo","テンポマップ","Shift+T",()=>Workspace.Activate("tempo"));
        Add("synth","シンセサイザー","Shift+F3",()=>Workspace.Activate("synth"));
        Add("lyrics","歌詞メモ","Ctrl+L",()=>Workspace.Activate("lyrics"));
        Add("stamps","タイムスタンプ","Shift+F6",()=>Workspace.Activate("stamps"));
        Add("mcp","AI連携","Shift+F10",()=>Workspace.Activate("mcp"));
        Add("utau","UTAU エディター","F10",()=>Workspace.Activate("utau"));
        Add("tune","UTAU 手動調声","Ctrl+F10",OpenTuner);
        Add("expression","UTAU 歌唱表現","Ctrl+U",()=>OpenExpression());
        Add("vst","VSTエフェクト","",()=>OpenVstPanel());
        Add("plugins","専用プラグイン","",()=>Workspace.Activate("plugins"));
        Add("pluginImport","専用プラグインを読み込む","",BrowsePlugin);
        Add("help","操作ガイド","F1",Help);
        Add("history","操作履歴","",()=>Workspace.Activate("history"));
        Add("monitor","パフォーマンスモニター","",()=>Workspace.Activate("monitor"));
        Add("clipPitch","ボーカルのピッチ補正","",OpenPitch);
        Add("clipReverse","音声クリップの逆再生","",ToggleReverse);
        Add("center","音域を中央に表示","F",()=>{Roll.Center();if(Item.Vocal)VocalRoll.Center();});
        Add("sounds","音源を選択","F3",OpenSounds);
        Add("tools","ウィンドウ一覧","F4",ShowTools);
        Add("fxpanel","エフェクトパネル","Shift+F5",()=>Workspace.Activate("fxpanel"));
        Add("fx","エフェクトを追加","F5",BrowseEffects);
        Add("actions","制作","F6",()=>Workspace.Activate("actions"));
        Add("view","ピアノロールビュー","F7",()=>Workspace.Activate("view"));
        Add("score","五線譜","F8",()=>Workspace.Activate("score"));
        Add("settings","設定","F9",()=>Workspace.Activate("settings"));
        foreach(var (id,title) in new[]{("media","音声素材"),("roll","ピアノロール"),("mix","ミキサー"),("props","プロパティ"),("timeline","タイムライン")})
            Add(id,title,"",()=>Workspace.Activate(id switch{"props"=>"track","timeline"=>"arrange",_=>id}));
        Reindex();
    }
    void ClearEdit()
    {
        ItemFocus=false;Audio.StopPreview();if(FxBrowser.IsVisible)CloseEffectsList();Selected.Clear();SelectAudio(null);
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
    void Help()=>new OperationGuide(this,testing).ShowDialog();
    public bool RunGesture(Key key,ModifierKeys mods,bool repeated=false)
    {
        if(loading!=null||vocaloidView.EditorFocused||WritingText()||panelList?.IsOpen==true||Mouse.Captured is System.Windows.Controls.ContextMenu)return false;
        if(Keyboard.FocusedElement is Dial&&key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home)return false;
        if(key==Key.Escape&&PitchEditor?.Graph.IsMouseCaptured==true){PitchEditor.Graph.Cancel();return true;}
        if(key==Key.Escape&&AutomationEditor?.Graph.IsKeyboardFocused==true)return false;
        if(key==Key.Escape&&mods==ModifierKeys.None&&(SingingPanel?.Graph.Cancel()==true||Tuner?.CancelGesture()==true||Roll.CancelSelection()||VocalRoll.CancelSelection()))return true;
        if(!byGesture.TryGetValue(Gesture(key,mods),out var cmd))return false;
        if(PitchEditor?.Graph.Command(cmd.Id)==true)return true;
        if(AutomationEditor?.KeyCommand(cmd.Id)==true)return true;
        if(Roll.IsKeyboardFocusWithin&&SequencerNotes!=null&&(cmd.Id=="copy"||cmd.Id=="all"&&!Roll.EditableItems().Any()))return true;
        if((Score.IsKeyboardFocusWithin||Roll.IsKeyboardFocusWithin&&SequencerNotes!=null)&&cmd.Id is "cut" or "paste" or "delete" or "split" or "duplicate" or "up" or "down" or "left" or "right" or "octaveUp" or "octaveDown" or "velocity" or "quantize" or "variation" or "chord" or "pattern")return true;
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
