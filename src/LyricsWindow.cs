using static OtoRoom.ToolsUI;
using static System.Math;
using System.Windows.Threading;
using System.Windows.Shell;
namespace OtoRoom;

// Only the display copy changes in this window. The performance, pronunciation,
// lyrics memo and undo history remain untouched until the parent accepts.
internal sealed class LyricsWindow:Window
{
    readonly Song song;
    readonly Button track;
    readonly Button[] modes=new Button[3];
    readonly TextBlock stats=Label("",11.5,Muted),headline=Label("",12,Muted),hint=Label("",11.5,Muted);
    readonly Button accept;
    readonly TextBlock prompt;
    readonly CaptionStrip preview;
    readonly ListBox entries;
    internal readonly TextBox Words;
    readonly DispatcherTimer update=new(){Interval=TimeSpan.FromMilliseconds(135)};
    readonly ValueBox size;
    int mode,active;
    bool changing;
    readonly bool files;
    internal Func<FilmScript?,bool>? SaveLyrics;
    FilmLyrics preferences;
    internal FilmScript Script{get;private set;}=null!;
    internal FilmLyrics? Result=>mode==0?null:preferences with{Lines=Words.Text.ReplaceLineEndings("\n")};
    internal LyricsWindow(Window owner,Song project,FilmLyrics? previous,bool testing=false,bool files=false)
    {
        Owner=owner;song=project;this.files=files;preferences=previous??new();
        mode=previous==null?0:previous.Follow?2:1;
        string label=files?"歌詞ファイル出力":"歌詞字幕";
        Title=label+"　—　OtoRoom";Icon=Logo();ShowInTaskbar=false;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Min(866,SystemParameters.WorkArea.Width);Height=Min(590,SystemParameters.WorkArea.Height);
        MinWidth=610;MinHeight=448;
        UseLayoutRounding=SnapsToDevicePixels=true;
        FontFamily=Face;FontSize=13;Foreground=B(Ink);Background=B(Bg);
        if(testing){Opacity=0;ShowActivated=false;}
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=34,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        var root=new DockPanel{Background=B(Bg)};
        Content=new Border{Child=root,BorderBrush=B("#585C60"),BorderThickness=new(1)};
        var header=root.Put(new DockPanel{Height=36,Background=B(Field)},Dock.Top);
        header.Put(new Image{Source=Logo(),Width=20,Height=20,Margin=new(13,0,8,0)});
        header.Put(Label(label,14,Ink,true));header.Put(Divider());
        var close=header.Put(UI.Icon("\uE8BB",Close,"閉じる",38,12),Dock.Right);
        WindowChrome.SetIsHitTestVisibleInChrome(close,true);
        header.Put(Label(files?"LRC  /  SRT  /  WebVTT  /  TXT　　曲頭からの時刻で保存":"音符の位置に合わせて動画に歌詞を表示",12,Muted));

        var bottom=root.Put(new DockPanel{Height=49,Background=B("#202224")},Dock.Bottom);
        accept=bottom.Put(Btn(Label(files?"書き出す…":"決定",13,Dark,true),Confirm,null,92,29,Accent),Dock.Right,9);
        bottom.Put(Btn("キャンセル",Close,null,88,29,Edge),Dock.Right).IsCancel=true;
        if(files)bottom.Put(Btn("メモを保存…",()=>{if(SaveLyrics?.Invoke(null)==true)DialogResult=true;},
            "見出しや改行を含め、歌詞メモをそのまま TXT に保存します。",100,29,Edge),Dock.Right,4).IsEnabled=!string.IsNullOrWhiteSpace(song.LyricMemo);
        bottom.Put(stats,margin:10);stats.TextTrimming=TextTrimming.CharacterEllipsis;
        var row=root.Put(new WrapPanel{Margin=new(8,6,5,5),ItemHeight=32},Dock.Top);
        string[] choices=["なし","1 行表示","色送り"];
        for(int i=0;i<3;i++){
            int id=i;
            modes[i]=row.Put(Btn(choices[i],()=>SelectMode(id),id==2?"歌っている音符に合わせ、左から右に色を送ります。":null,
                i==0?54:74,26),margin:1);
        }
        if(files)foreach(var button in modes)button.Visibility=Visibility.Collapsed;
        row.Put(Label("歌詞のトラック",12,Muted),margin:6);
        track=row.Put(Picker(181,TrackMenu,files?"ミュート中の歌詞も含めます。":"音声として出力される歌詞付きトラックを使います。"),margin:2);
        if(files)row.Put(Label("音符の位置に合わせて 1 フレーズずつ保存します",12,Muted),margin:8);
        int visible=row.Children.Count;
        row.Put(Label("文字",12,Muted),margin:5);
        size=row.Put(new ValueBox(60,155,preferences.Size,57,"文字の大きさ　60 ～ 155 %"),margin:2);
        row.Put(Label("%",12,Muted));
        size.Edited+=value=>{preferences=preferences with{Size=value};Draw();};
        row.Put(Check("背景帯",preferences.Plate,x=>{preferences=preferences with{Plate=x};Draw();}),margin:8);

        if(files)foreach(UIElement child in row.Children.Cast<UIElement>().Skip(visible))child.Visibility=Visibility.Collapsed;
        var transport=root.Put(new DockPanel{Background=B("#111920"),Margin=new(9,0,9,0)},Dock.Top);
        var seek=transport.Put(new Fader(0,1000,455,Accent){Height=21,Margin=new(8,1,8,3),
            ToolTip="スライダーで選んだ行の色送りを確認"},Dock.Bottom);
        preview=transport.Put(new CaptionStrip{Height=88});
        seek.Changed=v=>{preview.Phase=v/1000d;preview.InvalidateVisual();};
        var info=root.Put(new DockPanel{Height=29,Margin=new(10,0,9,0)},Dock.Top);
        info.Put(Label("表示例",11.5,Accent,true));
        info.Put(headline,margin:6);
        var guidance=root.Put(ToolsUI.Note("1 行が 1 フレーズです。漢字・空白も使えます。「 | 」で音符ごとの区切りを指定できます。"),Dock.Bottom);
        guidance.Margin=new(11,5,10,8);
        var split=root.Put(new Grid{Margin=new(9,0,9,0)});
        split.ColumnDefinitions.Add(new(){Width=new(38,GridUnitType.Star)});
        split.ColumnDefinitions.Add(new(){Width=new(62,GridUnitType.Star)});
        var left=new DockPanel{Margin=new(0,0,7,0)};
        var right=new DockPanel();Grid.SetColumn(right,1);
        split.Children.Add(left);split.Children.Add(right);
        var leftHead=left.Put(new DockPanel{Height=34},Dock.Top);
        leftHead.Put(Label("フレーズと読み",12.5,Ink,true));leftHead.Put(hint,margin:6);
        entries=left.Put(new ListBox{Foreground=B(Ink),Background=B(Field),FontSize=12.5,Padding=new(1),BorderThickness=new(0),
            ToolTip="行を選ぶと字幕の該当位置へ移動します。"});
        ScrollViewer.SetHorizontalScrollBarVisibility(entries,ScrollBarVisibility.Auto);
        VirtualizingStackPanel.SetIsVirtualizing(entries,true);
        var controls=right.Put(new DockPanel{Height=34},Dock.Top);
        controls.Put(Btn("読みを入れる",()=>Copy(false),"左の読みを全行にコピーします。Ctrl+Z で入力を戻せます。",96,24,Edge),Dock.Right,2);
        var memo=controls.Put(Btn("歌詞メモから",()=>Copy(true),"空行と [Aメロ] などの見出しを除き、歌詞メモを表示欄にコピーします。",96,24,Edge),Dock.Right,2);
        memo.IsEnabled=!string.IsNullOrWhiteSpace(song.LyricMemo);
        controls.Put(Label("表示用の歌詞",12.5,Ink,true));
        var stack=right.Put(new Grid{Background=B(Field)});
        Words=new TextBox{MaxLength=FilmLyrics.MaxText,Text=preferences.Lines,AcceptsReturn=true,AcceptsTab=false,IsUndoEnabled=true,
            TextWrapping=TextWrapping.NoWrap,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalContentAlignment=VerticalAlignment.Top,Padding=new(8,5,8,5),FontSize=14,Foreground=B(Ink),Background=B(Field),
            ToolTip="空の行は音符の読みを使います。入力しても歌声や歌詞メモは変わりません。"};
        TextBlock.SetLineHeight(Words,23);
        stack.Children.Add(Words);
        prompt=ToolsUI.Note("空欄では音符の読みを表示します。\n入力しても歌声や歌詞メモは変わりません。\n\n例　君に届け\n音符ごとに区切る例　君||に|届||け");
        prompt.IsHitTestVisible=false;prompt.VerticalAlignment=VerticalAlignment.Top;prompt.Margin=new(10,9,8,0);stack.Children.Add(prompt);
        entries.SelectionChanged+=(_,_)=>{
            if(changing||entries.SelectedIndex<0)return;
            active=entries.SelectedIndex;
            if(active<Words.LineCount){
                changing=true;int at=Words.GetCharacterIndexFromLineIndex(active);
                if(at>=0)Words.Select(at,Words.GetLineLength(active));
                Words.ScrollToLine(active);changing=false;
            }
            Draw();
        };
        Words.SelectionChanged+=(_,_)=>{
            if(changing||Words.LineCount<=0||Words.Text.Length==0)return;
            int line=Words.GetLineIndexFromCharacterIndex(Words.CaretIndex);
            if(line<0||line>=Script.Lines.Length)return;
            active=line;ShowLine();Draw();
        };
        Words.TextChanged+=(_,_)=>{
            if(changing)return;
            prompt.Visibility=Words.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
            if(mode==0)mode=2;
            update.Stop();update.Start();
        };
        update.Tick+=(_,_)=>RefreshSheet();
        Closed+=(_,_)=>update.Stop();
        RefreshSheet();
    }

    string TrackName(int n)=>n<0?"自動で選択":$"{n+1:00}　{song.Tracks[n].Name}";
    internal ContextMenu TrackMenu()=>List(Enumerable.Range(0,song.Tracks.Count)
        .Where(i=>FilmScript.HasWords(song.Tracks[i])).Prepend(-1),TrackName,preferences.Track,i=>{
            preferences=preferences.Choose(song,i);active=0;if(mode==0)mode=2;RefreshSheet();
        });
    void Copy(bool fromMemo)
    {
        IEnumerable<string> lines=Script.Lines.Select(l=>l.Reading);
        if(fromMemo)lines=song.LyricMemo.ReplaceLineEndings("\n").Split('\n').Select(s=>s.Trim()).Where(
            s=>s.Length>0&&!(s.StartsWith('[')&&s.EndsWith(']'))&&!(s.StartsWith('【')&&s.EndsWith('】')));
        string text=string.Join("\r\n",lines);
        if(text.Length>FilmLyrics.MaxText){stats.Text="表示する歌詞は 64,000 文字以内にしてください。";return;}
        Words.SelectAll();Words.SelectedText=text;Words.CaretIndex=0;Words.ScrollToHome();
        if(mode==0)mode=2;
        active=0;RefreshSheet();Words.Focus();
    }
    void Confirm()
    {
        RefreshSheet();
        if(!accept.IsEnabled)return;
        if(files&&SaveLyrics?.Invoke(Script)!=true)return;
        DialogResult=true;
    }
    internal void SelectMode(int id){mode=id;RefreshSheet();}
    internal void RefreshSheet()
    {
        update.Stop();
        changing=true;
        preferences=preferences with{Follow=mode==2};
        Script=new FilmScript(song,preferences with{Lines=Words.Text},all:true);
        for(int i=0;i<3;i++){
            modes[i].Background=B(i==mode?"#285147":Header);
            modes[i].Foreground=B(i==mode?Accent:Ink);
        }
        Name(track,preferences.Track<0?TrackName(-1):Script.Track>=0?TrackName(Script.Track):"該当トラックなし");
        prompt.Visibility=Words.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
        hint.Text=Script.Lines.Length+" 行";
        entries.ItemsSource=Script.Lines.Select((line,i)=>$"{i+1:00}　{TimeSpan.FromSeconds(line.Begin/(double)Synth.Rate):mm\\:ss\\.f}　{line.Reading}").ToArray();
        int written=Words.Text.Length==0?0:Words.Text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Length;
        int n=Script.Lines.Length;
        accept.IsEnabled=files?n>0&&written<=n:mode==0||n>0;
        stats.Text=mode==0?"動画に歌詞を表示しません。":n==0?"UTAU や MIDI の歌詞付き音符が必要です。":
            written>n?$"表示行が {written-n} 行多いため、末尾は表示されません。":
            written>0&&written<n?$"表示用 {written} 行　・　残りの {n-written} 行は音符の読みを使います。":
            $"字幕 {n} 行　｜　"+TrackName(Script.Track);
        if(files&&written>n&&n>0)stats.Text=$"表示用の歌詞を {n} 行に収めてください。";
        if(files&&n==0)stats.Text="時刻を付けるには歌詞付き音符が必要です。";
        stats.ToolTip=stats.Text;stats.Foreground=B(mode!=0&&(n==0||written>n)?"#FFBC82":Muted);
        active=Clamp(active,0,Max(n-1,0));changing=false;
        ShowLine();Draw();
    }
    void ShowLine(){
        changing=true;
        if(active<entries.Items.Count){entries.SelectedIndex=active;entries.ScrollIntoView(entries.SelectedItem);}
        changing=false;
    }
    void Draw()
    {
        preview.Settings=Result;
        preview.Line=active<Script.Lines.Length?Script.Lines[active]:null;
        headline.Text=mode==0?"字幕なし":preview.Line is {} l?$"{active+1:00}　{song.Position(l.Tick)}　・　{l.Text}":"歌詞のあるトラックを選んでください。";
        preview.InvalidateVisual();
    }
    sealed class CaptionStrip:FrameworkElement
    {
        internal ScreenLine? Line;
        internal FilmLyrics? Settings;
        internal double Phase=.455;
        protected override void OnRender(DrawingContext d)
        {
            double w=ActualWidth,h=ActualHeight;
            d.DrawRectangle(new LinearGradientBrush(B("#0A1625").Color,B("#274654").Color,0),null,new Rect(0,0,w,h));
            if(Line==null||Settings==null){
                d.Txt(Settings==null?"字幕なし":"音符がありません",14,h*.5,14,Muted);return;
            }
            int at=Line.Begin+(int)((Line.End-Line.Begin)*Phase);
            LyricInk.Draw(d,Settings,new(Line.Text,Line.Fraction(at)),w,w*.5625,h*.5,B(Accent));
        }
    }
}
