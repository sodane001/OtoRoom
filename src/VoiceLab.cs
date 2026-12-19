using System.Windows.Threading;
using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal VoiceLab SingingPanel {get;private set;}=null!;
    void BuildVoiceExpression()
    {
        SingingPanel=new(this);
        Workspace.AddTool("expression","歌唱表現","\uE9D9",SingingPanel,"arrange");
        ModelChanged+=SingingPanel.Refresh;
        PositionChanged+=SingingPanel.Position;
    }
    internal void OpenExpression(DirectionMode mode=DirectionMode.Emotion)
    {
        if(ClipSelection==null&&SelectedVoices().FirstOrDefault() is {} first&&!Item.Notes.Contains(first)&&NoteOwner(first) is {} holder)
            FocusRollItem(holder);
        Workspace.Activate("expression");SingingPanel.ChoosePage(mode);SingingPanel.Refresh();
    }
}

internal sealed partial class VoiceLab:DockPanel
{
    readonly Studio studio;
    static readonly string[] Titles=["感情カーブ","自動ブレス","ハモリ","人間らしさ"];
    readonly Button[] modes=new Button[4];
    readonly FrameworkElement[] editors=new FrameworkElement[4];
    readonly Button target,apply,remove,before,after,stop;
    readonly TextBlock heading=Label("",12,Ink,true),hint=Label("",11.5,Muted);
    readonly DockPanel pages=new(){Background=B(Bg)};
    readonly Grid host=new();
    readonly StackPanel prompt=new(){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(37)};
    internal DirectionMode Mode {get;private set;}
    internal readonly EmotionGraph Graph=new();
    bool whole,configured,dirty;
    MusicItem? part;
    Note[] chosen=[],selection=[];
    CancellationTokenSource? pending;
    bool? hearing;
    bool Whole=>whole||selection.Length==0;
    internal VoiceLab(Studio owner)
    {
        studio=owner;Background=B(Bg);LastChildFill=true;
        var header=this.Put(new DockPanel{Background=B(Header)},Dock.Top);
        var bar=Row();bar.Margin=new(4,3,4,3);
        for(int i=0;i<Titles.Length;i++){
            var mode=(DirectionMode)i;
            modes[i]=bar.Put(Btn(Titles[i],()=>ChoosePage(mode),null,new[]{98,90,66,94}[i],25,Edge),margin:1);
        }
        bar.Put(Divider());
        target=bar.Put(Picker(153,TargetMenu,"選択がなければ現在の歌声アイテム全体が対象です。"));
        bar.Put(Icon("\uE720",()=>studio.Workspace.Activate("utau"),"UTAU エディター",30,14,"#F8B9DB"),margin:2);
        var headerStrip=header.Put(Scroll(bar,true));header.Put(heading,margin:5);
        var footer=this.Put(new DockPanel{Background=B("#232528")},Dock.Bottom);
        var actions=Row();actions.Margin=new(4,3,4,3);
        before=actions.Put(Btn("▷  変更前",()=>_=Listen(false),"変更前の歌声を試聴",84,25,Edge),margin:2);
        after=actions.Put(Btn("▷  変更後",()=>_=Listen(true),"反映せずに試聴　・　最大 36 秒",84,25,"#5C4156"),margin:2);
        stop=actions.Put(Icon("\uE71A",Stop,"試聴を停止",28,13),margin:1);stop.IsEnabled=false;
        apply=actions.Put(Primary("反映する",()=>_=Commit(false),96),margin:2);
        remove=actions.Put(Btn("解除",()=>_=Commit(true),"この機能の設定だけを解除",65,25,Edge),margin:1);
        var footerStrip=footer.Put(Scroll(actions,true));footer.Put(hint,margin:6);
        editors[0]=EmotionPage();editors[1]=BreathPage();editors[2]=HarmonyPage();editors[3]=HumanPage();
        prompt.Put(Label("歌声を選んで表現を付ける",16,"#F6BBD5",true)).HorizontalAlignment=HorizontalAlignment.Center;
        var caption=prompt.Put(ToolsUI.Note("UTAU エディターで歌声を作成し、音符を選択してください。"));
        caption.Margin=new(8,8,8,11);caption.TextAlignment=TextAlignment.Center;
        prompt.Put(Btn("UTAU エディターを開く",()=>studio.Workspace.Activate("utau"),null,191,27,Edge));
        host.Put(pages);host.Put(prompt);this.Put(host);
        timer.Tick+=(_,_)=>{
            int p=studio.Audio.ChorusTick;
            if(p>=0)Position(p);
            else if(pending==null){Stop();Describe();}
        };
        SizeChanged+=(_,_)=>{
            bool small=ActualWidth<770;
            DockPanel.SetDock(hint,small?Dock.Bottom:Dock.Left);
            DockPanel.SetDock(footerStrip,small?Dock.Top:Dock.Left);
            heading.Visibility=ActualWidth<765?Visibility.Collapsed:Visibility.Visible;
            DockPanel.SetDock(headerStrip,ActualWidth<765?Dock.Top:Dock.Left);
            Graph.Height=Clamp(ActualHeight-(small?194:145),83,400);
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Refresh();else Stop();};
        Unloaded+=(_,_)=>Stop();
        configured=true;ChoosePage(DirectionMode.Emotion);
    }
    ContextMenu TargetMenu()
    {
        var menu=new ContextMenu();
        foreach(bool value in new[]{false,true}){
            int count=value?studio.Item.Notes.Count:selection.Length;
            var item=new MenuItem{Header=value?"アイテム全体":"選択した音符",IsChecked=value==Whole,
                InputGestureText=count+" 音",IsEnabled=count>0&&(!value||studio.Item.Vocal)};
            item.Click+=(_,_)=>{whole=value;Sync(true);};menu.Items.Add(item);
        }
        return menu;
    }
    internal void ChoosePage(DirectionMode mode)
    {
        Stop();Mode=mode;
        for(int i=0;i<modes.Length;i++){
            bool on=(int)mode==i;
            modes[i].Foreground=B(on?Accent:Ink);modes[i].Background=B(on?"#254944":Header);
            modes[i].FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;
        }
        pages.Children.Clear();pages.Put(editors[(int)mode]);
        apply.Content=Label(mode==DirectionMode.Harmony?"トラック追加":mode==DirectionMode.Breath?"配置する":"反映する",12,Dark,true);
        remove.Visibility=mode==DirectionMode.Harmony?Visibility.Collapsed:Visibility.Visible;
        remove.Content=mode==DirectionMode.Breath?"自動を消す":"解除";remove.Width=mode==DirectionMode.Breath?82:65;
        if(IsVisible)Sync(false);
    }
    internal void Refresh()
    {
        if(!IsVisible||!configured)return;
        var notes=studio.SelectedVoices();
        bool moved=part!=studio.Item||!notes.SequenceEqual(selection);
        if(moved)whole=false;
        part=studio.Item;selection=notes;
        Sync(moved);
    }
    void Sync(bool moved)
    {
        var notes=studio.VoiceGroups(Whole).SelectMany(g=>g.Notes).OrderBy(n=>n.Tick).ToArray();
        bool valid=notes.Length>0;
        prompt.Visibility=valid?Visibility.Collapsed:Visibility.Visible;pages.Visibility=valid?Visibility.Visible:Visibility.Collapsed;
        before.IsEnabled=after.IsEnabled=apply.IsEnabled=remove.IsEnabled=target.IsEnabled=valid;
        ToolsUI.Name(target,(Whole?"アイテム全体":"選択した音符")+"　"+notes.Length+" 音",Accent);
        if(!valid){chosen=[];heading.Text="";Explain("UTAU の音符を選択してください。");return;}
        if(!chosen.SequenceEqual(notes))moved=true;
        chosen=notes;
        var n=notes.FirstOrDefault(VocalHarmony.Melody)??notes[0];
        heading.Text=(notes.Length==1?$"{n.Lyric??"あ"}　{KeyName(n.Pitch)}　・　":"")+studio.Song.Position(notes[0].Tick)+"  〜  "+studio.Song.Position(notes.Max(t=>t.End));
        heading.ToolTip=studio.Item.Title+"　｜　"+heading.Text;
        var shared=EmotionCurve.Joined(studio.Song,notes);
        if(moved||!dirty){
            Stop();Graph.Cancel();
            var h=n.Humanize??studio.NoteOwner(n)?.Humanize;
            if(shared!=null||n.Emotion!=null||moved)entirePhrase.IsChecked=across=shared!=null;
            Graph.Load(shared??n.Emotion??EmotionCurve.Rise(),0,true);
            SetHuman(h??new());dirty=false;
        }
        if(Mode==DirectionMode.Breath)BreathSummary();
        if(Mode==DirectionMode.Harmony)HarmonySummary();
        Graph.Cue=shared!=null&&across?"フレーズ全体を編集中":
            notes.Length>1&&notes.Any(a=>VocalHarmony.Melody(a)&&!Equals(a.Emotion,n.Emotion))?"先頭の歌い方を表示　・　反映すると範囲内を置換":
            Graph.Shape.Range!=null?"フレーズの一部　・　点を動かすとこの音のカーブに変換":"";
        Describe();Position(studio.PositionTick);
    }
    internal void Position(int tick)
    {
        if(!IsVisible||chosen.Length==0||Mode!=DirectionMode.Emotion)return;
        if(hearing!=null&&studio.Audio.ChorusTick>=0)tick=studio.Audio.ChorusTick;
        var song=studio.Song;int first=chosen[0].Tick,end=chosen[^1].End;
        if(!across){
            var note=chosen.FirstOrDefault(n=>n.Tick<=tick&&n.End>=tick);
            if(note==null){if(Graph.CursorTime!=-1){Graph.CursorTime=-1;Graph.InvalidateVisual();}return;}
            first=note.Tick;end=note.End;
        }
        double u=tick<first||tick>end?-1:song.FrameSpan(first,tick)/(double)Max(1,song.FrameSpan(first,end));
        if(Abs(Graph.CursorTime-u)>.0001){Graph.CursorTime=u;Graph.InvalidateVisual();}
    }
    void Explain(string text,bool warn=false)
    {
        hint.Text=text;hint.ToolTip=text;hint.Foreground=B(warn?"#FFBC82":Muted);
    }
    void Describe()
    {
        if(!configured||chosen.Length==0||pending!=null||hearing!=null)return;
        Explain(Mode switch{
            DirectionMode.Emotion=>chosen.Any(n=>VocalHarmony.Melody(n)&&((n.Delivery?.Style??studio.NoteOwner(n)?.VoiceStyle)==VoiceStyle.Manual||(n.Delivery?.Strength??studio.NoteOwner(n)?.Expression)==0))
                ?"自動調声がオフの音符では、カーブは保存のみです。":dirty?"試聴して「反映する」で確定　・　右クリックで点を削除":"点を追加・ドラッグで移動　・　右クリックで削除　・　Alt で微調整",
            DirectionMode.Breath=>"手で追加したブレスは残します。再配置では自動分だけ入れ替えます。",
            DirectionMode.Harmony=>"「変更後」で主旋律とハモリを一緒に試聴できます。",
            _=>Whole?"反映すると個別の揺らぎを解除し、この歌声全体に適用します。":"解除するとアイテムの揺らぎ設定に戻ります。"
        });
    }
    void EditDraft()
    {
        if(!configured)return;
        Stop();dirty=true;Describe();
    }
    internal VoiceDirection Request(bool clear=false)=>new(Mode,Whole,clear,Graph.Shape,across,HumanSettings(),BreathSettings(),ChorusSettings(),lead);
    internal async Task<string> Commit(bool clear)
    {
        Stop();
        try{
            var text=await studio.ApplyVoice(Request(clear));dirty=false;Refresh();Explain(text);return text;
        }catch(Exception ex){Explain(ex.Message,true);studio.Status(ex.Message);return ex.Message;}
    }
    internal async Task Listen(bool edited)
    {
        if(hearing==edited){Stop();Describe();return;}
        Stop();
        using var wait=pending=new CancellationTokenSource();
        stop.IsEnabled=true;hearing=edited;Explain("歌声を準備中…");
        try{
            var text=await studio.AuditionVoicePlan(Request(),edited,wait.Token);
            if(wait!=pending)return;
            if(studio.Audio.PreviewSound==Synth.ChorusPreview){
                var lit=edited?after:before;lit.Foreground=B(Accent);lit.Content="■  "+(edited?"変更後":"変更前");timer.Start();
            }else Stop();
            Explain(text);
        }catch(OperationCanceledException)when(wait.IsCancellationRequested){}
        catch(Exception ex){if(wait==pending){Stop();Explain(ex.Message,true);}}
        finally{if(wait==pending)pending=null;}
    }
    internal void Stop()
    {
        if(!configured)return;
        timer.Stop();pending?.Cancel();pending=null;
        if(hearing!=null&&studio.Audio.PreviewSound==Synth.ChorusPreview)studio.Audio.StopPreview();
        stop.IsEnabled=false;hearing=null;
        before.Content="▷  変更前";after.Content="▷  変更後";before.Foreground=after.Foreground=B(Ink);
    }
}
