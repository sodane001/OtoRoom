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
    public ContextMenu NoteMenu()
    {
        var menu=MenuOf(
        ("元に戻す",ShortcutText("undo"),past.Count>0?()=>Undo():null),("やり直す",ShortcutText("redo"),future.Count>0?()=>Undo(true):null),("-","",null),
        ("切り取り",ShortcutText("cut"),Selected.Count>0||ItemFocus||ClipSelection!=null?()=>CopyNotes(true):null),("コピー",ShortcutText("copy"),Selected.Count>0||ItemFocus||ClipSelection!=null?()=>CopyNotes():null),
        ("貼り付け",ShortcutText("paste"),clipboard.Count>0||copiedItem!=null||copiedClip!=null?()=>Paste():null),("複製",ShortcutText("duplicate"),Selected.Count>0||ItemFocus||ClipSelection!=null?()=>Paste(true):null),
        ("アイテムを分割",ShortcutText("split"),SplitPart),("削除",ShortcutText("delete"),Selected.Count>0||ItemFocus||ClipSelection!=null?DeleteNotes:null),("すべてのノートを選択",ShortcutText("all"),All),("このアイテムの音符だけを選択","",()=>SelectRollNotes(true)),
        ("グリッドに揃える",ShortcutText("quantize"),Selected.Count>0?Quantize:null),("ベロシティを設定",ShortcutText("velocity"),Velocity));
        if(EditingVocaloid)AddVocaloidNoteMenu(menu);else AddDeliveryMenu(menu);
        return menu;
    }
    ContextMenu Files()=>MenuOf(("プロジェクトを選択・作成…",ShortcutText("new"),ChooseProject),("開く…",ShortcutText("open"),()=>Browse()),
        ("作業フォルダーを開く","",file!=null?ShowWorkFolder:null),("バックアップ","",Work!=null?BackupMenu:null),("-","",null),
        ("専用プラグインを読み込む…",ShortcutText("pluginImport") is {Length:>0} key?key:".otoroomp",BrowsePlugin),
        ("素材を読み込む（MP3・WAV・MIDI）…",ShortcutText("materials"),BrowseMaterials),("歌声シーケンスを読み込む（UST）…",ShortcutText("ustIn"),ImportUst),("MP3・WAV を直接配置…",ShortcutText("import"),BrowseAudio),("VSTエフェクトを読み込む…",ShortcutText("vstImport"),BrowseVst),("VST3フォルダーを読み込む…",ShortcutText("vstFolder"),BrowseVstFolder),("-","",null),("保存",ShortcutText("save"),()=>Save()),("名前を付けて保存…",ShortcutText("saveAs"),()=>Save(true)),
        ("-","",null),("MIDI を素材に追加…",ShortcutText("midiIn"),BrowseMidiMaterials),("MIDI を曲として開く…","",()=>Browse(true)),("MIDI を書き出す…",ShortcutText("midiOut"),ExportMidi),("歌詞ファイルを書き出す…",ShortcutText("lyricOut"),ExportLyrics),("書き出す（WAV・MP3・MP4）…",ShortcutText("export"),ExportAudio),("ピアノロールビューを MP4 に書き出す…",ShortcutText("video"),ExportMovie),("楽曲ビジュアライザーを書き出す…","",()=>ExportVideoSettings(false)),
        ("-","",null),("終了","Alt+F4",Close));
    ContextMenu WindowsMenu()=>MenuOf(("ウィンドウ一覧",ShortcutText("tools"),ShowTools),("すべて表示","",Workspace.ShowAll),("レイアウトを初期化","",()=>Workspace.Restore()),
        ("音域を中央に表示",ShortcutText("center"),Roll.Center),("ズームをリセット","",()=>{Roll.Zoom(0);Timeline.Zoom(0);}));
    void ChangeBpm(){if(Number("テンポ（BPM）",Song.TempoAt(PositionTick),30,300) is int bpm)Tempo(bpm);}
    void BeatPattern()
    {
        if(ClipSelection!=null)SelectAudio(null);
        var measure=Song.MeasureAt(Math.Min(PositionTick,Limit-1));
        int at=measure.Start;
        if(!Current.Drums)
        {
            int drums=Song.Tracks.FindIndex(t=>t.Drums);
            if(drums<0)AddTrack(11);else SelectTrack(drums);
        }
        if(!Current.Drums)return;
        Edit(()=>{
            Selected.Clear();int start=Current.Notes.Count;Song.AddBeat(Current,at,measure.Numerator,measure.Denominator);
            for(int i=Current.Notes.Count-1;i>=start;i--){
                var note=Current.Notes[i];
                if(note.Tick>=measure.End)Current.Notes.RemoveAt(i);
                else note.Length=Math.Min(note.Length,measure.End-note.Tick);
            }
            Selected.UnionWith(Current.Notes.Skip(start));
        });
        Roll.Center();Seek(measure.End);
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
    internal string? Prompt(string name,string value,int max)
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
    void Chord()=>Workspace.Activate("chord");
}
