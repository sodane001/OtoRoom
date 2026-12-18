namespace OtoLoom;
public partial class Studio
{
    public ContextMenu TrackMenu()=>MenuOf(
        ("トラックを追加","Ctrl+T",()=>AddTrack()),("ドラムを追加","",()=>AddTrack(11)),
        ("複製","",()=>AddTrack(0,true)),("名前を変更","F2",Rename),
        ("上へ移動","",Index>0?()=>ShiftTrack(-1):null),("下へ移動","",Index<Song.Tracks.Count-1?()=>ShiftTrack(1):null),
        ("ミュート","M",()=>Toggle(Index,false)),("ソロ","S",()=>Toggle(Index,true)),
        ("トラックを削除","",Song.Tracks.Count>1?RemoveTrack:null));
    public ContextMenu NoteMenu()=>MenuOf(
        ("元に戻す","Ctrl+Z",past.Count>0?()=>Undo():null),("やり直す","Ctrl+Y",future.Count>0?()=>Undo(true):null),("-","",null),
        ("切り取り","Ctrl+X",Selected.Count>0||ClipSelection!=null?()=>CopyNotes(true):null),("コピー","Ctrl+C",Selected.Count>0||ClipSelection!=null?()=>CopyNotes():null),
        ("貼り付け","Ctrl+V",clipboard.Count>0||copiedClip!=null?()=>Paste():null),("複製","Ctrl+D",Selected.Count>0||ClipSelection!=null?()=>Paste(true):null),
        ("音声を分割","Ctrl+B",ClipSelection==null?null:SplitAudio),("削除","Del",Selected.Count>0||ClipSelection!=null?DeleteNotes:null),("すべてのノートを選択","Ctrl+A",All),
        ("グリッドに揃える","Q",Selected.Count>0?Quantize:null),("ベロシティを設定","V",Velocity));
    ContextMenu Files()=>MenuOf(("新規プロジェクト","Ctrl+N",()=>New()),("開く…","Ctrl+O",()=>Browse()),
        ("MP3・WAV を追加…","Ctrl+I",BrowseAudio),("デモ曲を開く","",()=>New(true)),("-","",null),("保存","Ctrl+S",()=>Save()),("名前を付けて保存…","Ctrl+Shift+S",()=>Save(true)),
        ("-","",null),("MIDI を読み込む…","",()=>Browse(true)),("MIDI を書き出す…","",()=>Export(true)),("WAV を書き出す…","Ctrl+E",()=>Export(false)),
        ("-","",null),("終了","Alt+F4",Close));
    ContextMenu WindowsMenu()=>MenuOf(("ウィンドウ一覧","F4",ShowTools),("すべて表示","",Workspace.ShowAll),("レイアウトを初期化","",()=>Workspace.Restore()),
        ("音域を中央に表示","F",Roll.Center),("ズームをリセット","",()=>{Roll.Zoom(0);Timeline.Zoom(0);}));
    ContextMenu Tools()=>MenuOf(("音源を選択…","F3",OpenSounds),("エフェクトを追加…","F5",BrowseEffects),("音声素材","",()=>Workspace.Activate("media")),("-","",null),("コードを挿入…","C",Chord),("ドラムパターンを挿入","",BeatPattern),
        ("1 オクターブ上げる","Shift+↑",()=>MoveNotes(0,12)),("1 オクターブ下げる","Shift+↓",()=>MoveNotes(0,-12)),
        ("ベロシティに揺らぎを加える","",()=>ChangeNotes(n=>n.Velocity=Math.Clamp(n.Velocity+Random.Shared.Next(-8,9),1,127))),
        ("曲の長さを変更…","",SetBars),("テンポを変更…","",ChangeBpm));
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
        var text=Prompt($"{name}    {min} 〜 {max}",value.ToString(),5);
        if(text==null)return null;
        if(int.TryParse(text,out int n)&&n>=min&&n<=max)return n;
        Status($"{min} 〜 {max} の数値を入力してください");return null;
    }
    void Chord()
    {
        if(Current.Sound==11){Status("ドラム以外のトラックを選択してください");return;}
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
    void Help()=>MessageBox.Show(this,
        "Ctrl + N で新規作成。トラックを追加し、プロパティで音色を選びます。\n\n"+
        "ピアノロール\nクリックで入力、右クリックで削除。右端をドラッグして長さを変更。\nShift + ドラッグで範囲選択。下段の棒で強さを変更。\n矢印キーで移動、Q で整列、C でコード挿入。\n\n"+
        "タイムライン\n目盛りで再生位置を移動。4 小節ごとのブロックをドラッグで移動、\nCtrl + ドラッグで複製。M は消音、S はソロ。\n\n"+
        "Space で再生・一時停止、Shift + Space で停止、Home で先頭へ。\nホイールで上下、Shift + ホイールで左右、Ctrl + ホイールで拡大縮小。\nパネル名をドラッグして分割・タブ化、ダブルクリックで分離。\n右上の「ツール」または F4 で表示を管理します。\nF3 で音源、F5 でエフェクト、Ctrl+I で MP3・WAV を追加。","OtoLoom   "+UI.Version+"   ｜   使い方");
    public void Keys(object sender,KeyEventArgs e)
    {
        if(loading!=null||WritingText()||Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)||Mouse.Captured is ContextMenu)return;
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control),shift=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if(e.Key==Key.Space&&!ctrl){e.Handled=true;if(!e.IsRepeat){if(shift)Stop();else PlayPause();}return;}
        if(Mouse.Captured!=null)return;
        Action? cmd=ctrl?e.Key switch{
            Key.B=>SplitAudio,Key.I=>BrowseAudio,Key.N=>()=>New(),Key.O=>()=>Browse(),Key.S=>()=>Save(shift),Key.E=>()=>Export(false),Key.T=>()=>AddTrack(),
            Key.Z=>()=>Undo(shift),Key.Y=>()=>Undo(true),Key.A=>All,Key.C=>()=>CopyNotes(),Key.X=>()=>CopyNotes(true),
            Key.V=>()=>Paste(),Key.D=>()=>Paste(true),_=>null
        }:e.Key switch{
            Key.F3=>OpenSounds,Key.F4=>ShowTools,Key.F5=>BrowseEffects,Key.Home=>()=>Seek(0),Key.End=>()=>Seek(Song.Duration),Key.Delete=>DeleteNotes,Key.Escape=>()=>{Audio.StopPreview();if(FxBrowser.IsVisible)CloseEffectsList();Selected.Clear();SelectAudio(null);},
            Key.Up=>()=>MoveNotes(0,shift?12:1),Key.Down=>()=>MoveNotes(0,shift?-12:-1),Key.Left=>()=>MoveNotes(-GridTicks,0),
            Key.Right=>()=>MoveNotes(GridTicks,0),Key.Q=>Quantize,Key.V=>Velocity,Key.F=>Roll.Center,Key.C=>Chord,
            Key.M=>()=>Toggle(Index,false),Key.S=>()=>Toggle(Index,true),Key.F1=>Help,Key.F2=>Rename,_=>null
        };
        if(cmd!=null){e.Handled=true;if(!e.IsRepeat||e.Key is Key.Up or Key.Down or Key.Left or Key.Right)cmd();}
    }
}


