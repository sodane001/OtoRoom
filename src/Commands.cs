namespace OtoRoom;
public partial class Studio
{
    public ContextMenu TrackMenu()=>MenuOf(
        ("歌声アイテムを追加",ShortcutText("newVoice"),()=>AddSinger()),("トラックを追加",ShortcutText("track"),()=>AddTrack()),("ドラムを追加","",()=>AddTrack(11)),
        ("トラックの色を変更…","",()=>ShowMenu(Timeline,TrackPalette(),true)),("アイテムを追加",ShortcutText("item"),()=>NewPart()),
        ("複製","",()=>AddTrack(0,true)),("名前を変更",ShortcutText("rename"),Rename),
        ("上へ移動","",Index>0?()=>ShiftTrack(-1):null),("下へ移動","",Index<Song.Tracks.Count-1?()=>ShiftTrack(1):null),
        ("ミュート",ShortcutText("mute"),()=>Toggle(Index,false)),("ソロ",ShortcutText("solo"),()=>Toggle(Index,true)),
        ("トラックを削除","",Song.Tracks.Count>1?RemoveTrack:null));
    public ContextMenu NoteMenu()=>MenuOf(
        ("元に戻す",ShortcutText("undo"),past.Count>0?()=>Undo():null),("やり直す",ShortcutText("redo"),future.Count>0?()=>Undo(true):null),("-","",null),
        ("切り取り",ShortcutText("cut"),Selected.Count>0||ItemFocus||ClipSelection!=null?()=>CopyNotes(true):null),("コピー",ShortcutText("copy"),Selected.Count>0||ItemFocus||ClipSelection!=null?()=>CopyNotes():null),
        ("貼り付け",ShortcutText("paste"),clipboard.Count>0||copiedItem!=null||copiedClip!=null?()=>Paste():null),("複製",ShortcutText("duplicate"),Selected.Count>0||ItemFocus||ClipSelection!=null?()=>Paste(true):null),
        ("アイテムを分割",ShortcutText("split"),SplitPart),("削除",ShortcutText("delete"),Selected.Count>0||ItemFocus||ClipSelection!=null?DeleteNotes:null),("すべてのノートを選択",ShortcutText("all"),All),("このアイテムの音符だけを選択","",()=>SelectRollNotes(true)),
        ("グリッドに揃える",ShortcutText("quantize"),Selected.Count>0?Quantize:null),("ベロシティを設定",ShortcutText("velocity"),Velocity));
    ContextMenu Files()=>MenuOf(("プロジェクトを選択・作成…",ShortcutText("new"),ChooseProject),("開く…",ShortcutText("open"),()=>Browse()),
        ("作業フォルダーを開く","",file!=null?ShowWorkFolder:null),("バックアップ","",Work!=null?BackupMenu:null),("-","",null),
        ("素材を読み込む（MP3・WAV・MIDI）…",ShortcutText("materials"),BrowseMaterials),("歌声シーケンスを読み込む（UST）…",ShortcutText("ustIn"),ImportUst),("MP3・WAV を直接配置…",ShortcutText("import"),BrowseAudio),("VSTエフェクトを読み込む…",ShortcutText("vstImport"),BrowseVst),("VST3フォルダーを読み込む…",ShortcutText("vstFolder"),BrowseVstFolder),("-","",null),("保存",ShortcutText("save"),()=>Save()),("名前を付けて保存…",ShortcutText("saveAs"),()=>Save(true)),
        ("-","",null),("MIDI を素材に追加…",ShortcutText("midiIn"),BrowseMidiMaterials),("MIDI を曲として開く…","",()=>Browse(true)),("MIDI を書き出す…",ShortcutText("midiOut"),()=>Export(true)),("WAV を書き出す…",ShortcutText("export"),()=>Export(false)),("ピアノロールビューを MP4 に書き出す…",ShortcutText("video"),ExportMovie),
        ("-","",null),("終了","Alt+F4",Close));
    ContextMenu WindowsMenu()=>MenuOf(("ウィンドウ一覧",ShortcutText("tools"),ShowTools),("すべて表示","",Workspace.ShowAll),("レイアウトを初期化","",()=>Workspace.Restore()),
        ("音域を中央に表示",ShortcutText("center"),Roll.Center),("ズームをリセット","",()=>{Roll.Zoom(0);Timeline.Zoom(0);}));
    void ChangeBpm(){if(Number("テンポ（BPM）",Song.Bpm,30,300) is int bpm)Tempo(bpm);}
    void BeatPattern()
    {
        if(ClipSelection!=null)SelectAudio(null);
        int at=Math.Min(PositionTick/Bar*Bar,Limit-Bar);
        if(!Current.Drums)
        {
            int drums=Song.Tracks.FindIndex(t=>t.Drums);
            if(drums<0)AddTrack(11);else SelectTrack(drums);
        }
        if(!Current.Drums)return;
        Edit(()=>{
            Selected.Clear();int start=Current.Notes.Count;Song.AddBeat(Current,at,Song.Numerator,Song.Denominator);
            Selected.UnionWith(Current.Notes.Skip(start));
        });
        Roll.Center();Seek(at+Bar);
    }
    Window Dialog(string text,FrameworkElement content,int width)
    {
        var window=new Window{Title=text,Owner=this,Icon=Logo(),FontFamily=Face,FontSize=14,
            Width=width,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            Background=B(Bg),Foreground=B(Ink),WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        if(testing){window.Opacity=0;window.ShowActivated=false;}
        var panel=new StackPanel{Margin=new(18)};
        panel.Put(content);
        var actions=panel.Put(Row());actions.HorizontalAlignment=HorizontalAlignment.Right;actions.Margin=new(0,18,0,0);
        actions.Put(Btn("キャンセル",()=>window.DialogResult=false,null,90)).IsCancel=true;
        actions.Put(Btn(Label("決定",13,Dark,true),()=>window.DialogResult=true,null,75,30,Accent),margin:4).IsDefault=true;
        window.Content=panel;return window;
    }
    string? Prompt(string name,string value,int max)
    {
        var input=new TextBox{Text=value,MaxLength=max,Height=32};
        var dlg=Dialog(name,input,330);
        dlg.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};
        return dlg.ShowDialog()==true?input.Text:null;
    }
    int? Number(string name,int value,int min,int max)
    {
        var text=Prompt($"{name}    {min} 〜 {max}",value.ToString(),9);
        if(text==null)return null;
        if(int.TryParse(text,out int n)&&n>=min&&n<=max)return n;
        Status($"{min} 〜 {max} の数値を入力してください");return null;
    }
    void Chord()
    {
        if(ClipSelection!=null)SelectAudio(null);
        if(Current.Drums){Status("ドラム以外のトラックを選択してください");return;}
        string[] types=["メジャー","マイナー","7","maj7","m7","sus4","dim","add9"];
        int[][] keys=[[0,4,7],[0,3,7],[0,4,7,10],[0,4,7,11],[0,3,7,10],[0,5,7],[0,3,6],[0,4,7,14]];
        int root=0,type=0,oct=2,len=0;
        int[] lengths=[Bar,Song.Pulse*2,Song.Pulse,Song.Pulse/2];
        var panel=new StackPanel();
        void Options(string label,string[] values,int pick,Action<int> onPick)
        {
            var row=panel.Put(new DockPanel{Margin=new(0,3,0,3)});row.Put(Label(label)).Width=108;
            Button button=null!;
            button=row.Put(UI.Drop(values[pick]+"  ▾",()=>MenuOf(values.Select<string,(string,string,Action?)>((v,i)=>(v,"",(Action?)(()=>{
                onPick(i);button.Content=v+"  ▾";
            }))).ToArray())));
            button.Background=B(Edge);
        }
        Options("ルート音",Names,root,i=>root=i);Options("種類",types,type,i=>type=i);
        Options("オクターブ",["2","3","4","5"],oct,i=>oct=i);Options("長さ",["1 小節","2 拍","1 拍","1/2 拍"],len,i=>len=i);
        if(Dialog("コードを挿入",panel,330).ShowDialog()!=true)return;
        int at=Song.GridAt(PositionTick,GridTicks);
        if(at+lengths[len]>Limit)return;
        Edit(()=>{
            Selected.Clear();
            foreach(int interval in keys[type])
            {
                Current.Add(at,36+oct*12+root+interval,lengths[len],DefaultVel);
                Selected.Add(Current.Notes[^1]);
            }
        });
        Seek(at+lengths[len]);Roll.Center();
    }
}
