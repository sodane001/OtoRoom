using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed class ProgressionPanel:DockPanel
{
    readonly Studio s;
    readonly Button template,root,type,inversion,duration,style,listen,place,change,remove,back,ahead;
    readonly ValueBox octave,velocity,gate;
    readonly CheckBox smooth,seventh,create;
    readonly TextBlock keyText,status;
    readonly StackPanel cards=Row();
    readonly ScrollViewer strip;
    readonly HarmonyDiagram notes;
    readonly List<Button> pads=[];
    static readonly int[] durations=[0,-1,1,2,3,4,5,6,7,8,12,16,24,32];
    internal int Index {get;private set;}=-1;
    internal int PlayingStyle {get;private set;}
    internal ChordStep Current {get;private set;}=new(0,0);
    ChordStep[] Steps=>s.Song.Progression??[];
    internal int At=>s.Song.GridAt(s.PositionTick,s.GridTicks);
    internal ProgressionPanel(Studio owner)
    {
        s=owner;Background=B(Bg);
        var top=Toolbar(this);
        keyText=top.Put(Label("",12,Accent,true),margin:5);
        top.Put(Btn("調を選ぶ",()=>s.Workspace.Activate("scale"),"スケールガイドでキーを選択",72,24,Edge),margin:2);
        template=top.Put(Picker(142,Templates,"進行のひな形で一覧を置き換えます。Ctrl+Z で元に戻せます。"),margin:3);
        Name(template,"進行のひな形");
        seventh=top.Put(Check("四和音",false,tip:"ひな形を選ぶときにセブンスを使います。"),margin:4);
        top.Put(Divider());
        top.Put(Btn("♭",()=>Transpose(-1),"全コードを半音下げる",29,24,Edge),margin:1);
        top.Put(Btn("♯",()=>Transpose(1),"全コードを半音上げる",29,24,Edge),margin:1);
        top.Put(Btn("コードから追加",()=>Add(ChordStep.From(s.ChosenChord)),"コードウィンドウの選択を末尾に追加",115,24,Edge),margin:4);
        top.Put(Btn("すべて外す",()=>{Index=-1;s.SetProgression([]);},"進行一覧を空にします。配置済みノートは残ります。",85,24,Edge),margin:2);
        top.Put(Btn("伴奏へ ›",()=>s.OpenBacking(true),"この進行を使って伴奏を作成",70,24,"#395059"),margin:2);
        strip=this.Put(Scroll(cards,true),Dock.Top);strip.Margin=new(6,2,6,3);strip.Height=87;
        strip.PreviewMouseWheel+=(_,e)=>{strip.ScrollToHorizontalOffset(strip.HorizontalOffset-Sign(e.Delta)*126);e.Handled=true;};
        var edit=Toolbar(this);
        root=edit.Put(Picker(66,()=>ToolsUI.List(Enumerable.Range(0,12),n=>Names[n],Current.Root,n=>Set(Current with{Root=n}))),margin:2);
        type=edit.Put(Picker(140,()=>ToolsUI.List(Enumerable.Range(0,ChordSpec.Kinds.Length),n=>Kind(n),Current.Type,
            n=>Set(Current with{Type=n,Inversion=0}))),margin:2);
        edit.Put(Label("oct",11,Muted),margin:3);
        octave=edit.Put(new ValueBox(0,7,3,43,"オクターブ"),margin:2);octave.Edited+=n=>Set(Current with{Octave=n});
        inversion=edit.Put(Picker(92,()=>ToolsUI.List(Enumerable.Range(0,Current.Chord.Keys().Length),Inv,Current.Inversion,
            n=>Set(Current with{Inversion=n}))),margin:2);
        duration=edit.Put(Picker(91,()=>ToolsUI.List(durations,n=>(Current with{Beats=n}).Length,Current.Beats,
            n=>Set(Current with{Beats=n}))),margin:2);
        edit.Put(Primary("＋ 追加",()=>Add(Current),74,"一覧の末尾に追加"),margin:3);
        change=edit.Put(Btn("置換",Replace,"選択したコードだけを置き換え",53,25,Edge),margin:1);
        back=edit.Put(UI.Icon("\uE72B",()=>Move(-1),"一つ前へ",28,13),margin:1);
        ahead=edit.Put(UI.Icon("\uE72A",()=>Move(1),"一つ後ろへ",28,13),margin:1);
        remove=edit.Put(UI.Icon("\uE74D",Delete,"一覧から外す",28,13),margin:1);
        edit.Put(Btn("▷ 和音",()=>Hear(Current),"編集欄の和音を試聴",70,25,Edge),margin:2);
        var actions=Row();actions.Margin=new(4,2,4,4);
        this.Put(Scroll(actions,true),Dock.Bottom);
        style=actions.Put(Picker(126,()=>ToolsUI.List(Enumerable.Range(0,Progressions.Styles.Length),n=>Progressions.Styles[n],PlayingStyle,
            n=>{PlayingStyle=n;RefreshNotes();})),margin:2);
        smooth=actions.Put(Check("転回を自動調整",true,_=>RefreshNotes(),"直前の和音から近い位置に並べます。指定済みの転回形は維持します。"),margin:5);
        actions.Put(Label("強さ",11,Muted),margin:3);
        velocity=actions.Put(new ValueBox(1,127,84,52),margin:1);
        actions.Put(Label("音長 %",11,Muted),margin:3);
        gate=actions.Put(new ValueBox(5,100,92,52),margin:1);gate.Edited+=_=>RefreshNotes();
        create=actions.Put(Check("新規トラック",true,tip:"オフのときは同じトラックに新規アイテムを作ります。"),margin:6);
        listen=actions.Put(Btn("▷ 進行を試聴",Preview,"再生位置からのテンポで聴く / 停止",108,26,Edge),margin:3);
        place=actions.Put(Primary("＋ 進行を配置",Place,120,"赤線の位置から編集可能なノートを生成"),margin:2);
        status=this.Put(Label("",11.5,Muted),Dock.Bottom,6);status.Height=23;
        notes=this.Put(new HarmonyDiagram{Tint=Accent,Margin=new(6,2,6,2)});
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();};
        SizeChanged+=(_,_)=>{strip.Height=ActualHeight<303?77:87;status.Visibility=ActualHeight<264?Visibility.Collapsed:Visibility.Visible;};
    }
    static string Kind(int i)=>i==0?"メジャー":ChordSpec.Kinds[i].Name+"  "+ChordSpec.Kinds[i].Label;
    static string Inv(int i)=>i==0?"基本形":"第 "+i+" 転回";
    ContextMenu Templates()=>ToolsUI.List(Enumerable.Range(0,Progressions.Templates.Length),i=>Progressions.Templates[i].Name,-1,LoadTemplate);
    internal void LoadTemplate(int index)
    {
        Index=0;
        s.SetProgression(Progressions.Template(index,s.Song.Guide,seventh.IsChecked==true));Sync();
    }
    internal void Select(int index)
    {
        if(index<0||index>=Steps.Length)return;
        Index=index;Set(Steps[index]);
        for(int i=0;i<pads.Count;i++)Mark(pads[i],i==index);
        if(index<pads.Count)pads[index].BringIntoView();
    }
    internal void Set(ChordStep value)
    {
        if(value.Valid()){Current=value;s.SetChord(value.Chord);}else s.Status("音域が高すぎます。低いオクターブを選んでください。");
        octave.Value=Current.Octave;
        Name(root,Names[Current.Root],Accent);Name(type,Kind(Current.Type));
        Name(inversion,Inv(Current.Inversion));Name(duration,Current.Length);
    }
    internal void Add(ChordStep chord)
    {
        Index=Steps.Length;s.SetProgression([..Steps,chord]);Select(Index);
        s.Dispatcher.BeginInvoke(()=>strip.ScrollToRightEnd());
    }
    internal void Replace()
    {
        if(Index<0||Index>=Steps.Length)return;
        var items=Steps.ToArray();items[Index]=Current;s.SetProgression(items);
    }
    void Delete()
    {
        var list=Steps.ToList();if(Index<0||Index>=list.Count)return;
        list.RemoveAt(Index);Index=Min(list.Count-1,Index);s.SetProgression(list);
    }
    internal void Move(int delta)
    {
        int to=Index+delta;
        if(Index<0||Index>=Steps.Length||to<0||to>=Steps.Length)return;
        var array=Steps.ToArray();(array[Index],array[to])=(array[to],array[Index]);Index=to;s.SetProgression(array);Select(to);
    }
    internal void Transpose(int delta)=>s.SetProgression(Steps.Select(c=>c.Transpose(delta)));
    void Hear(ChordStep c)=>s.HearHarmony(c.Chord.Keys().Select(p=>new Note{Pitch=p,Length=96}).ToList(),96);
    internal void Sync()
    {
        if(!IsVisible)return;
        keyText.Text=s.Song.Guide.Title;
        var steps=Steps;int count=steps.Length;
        cards.Children.Clear();pads.Clear();
        Index=count==0?-1:Clamp(Index,0,count-1);
        if(count==0){
            var text=cards.Put(Note("「進行のひな形」を選ぶか、下の編集欄でコードを作って「＋ 追加」を押します。"));
            text.VerticalAlignment=VerticalAlignment.Center;
        }
        for(int i=0;i<count;i++){
            int index=i;var c=steps[i];bool active=i==Index;
            var body=new DockPanel{Margin=new(6,1,6,1)};
            var labels=body.Put(new DockPanel(),Dock.Top);
            labels.Put(Label((i+1).ToString("00"),10.5,Muted,true,Mono),Dock.Left).Margin=new(0,0,8,0);
            labels.Put(Label(c.Length,10.5,Muted),Dock.Right);
            body.Put(Label(c.Symbol,17,active?Accent:Ink,true),Dock.Top).Height=24;
            var caption=body.Put(Label(string.Join("  ",c.Chord.Keys().Select(n=>Names[n%12])),10.5,Muted));
            var card=cards.Put(Btn(body,()=>Select(index),"編集欄に取り込む　・　ダブルクリックで試聴",117,62,Edge),margin:2);
            card.Padding=new(0);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            card.MouseDoubleClick+=(_,e)=>{Hear(c);e.Handled=true;};
            pads.Add(card);
        }
        cards.Put(Btn("＋",()=>Add(Current),"編集欄のコードを末尾に追加",37,58,Edge),margin:2);
        remove.IsEnabled=change.IsEnabled=count>0;
        back.IsEnabled=Index>0;ahead.IsEnabled=Index>=0&&Index<count-1;
        if(count!=0)Select(Index);else Set(Current);
        RefreshNotes();
    }
    int shown=-1;
    internal void UpdatePosition(int tick)
    {
        if(!IsVisible||s.Audio.Playing||shown==At)return;
        RefreshNotes();
    }
    void RefreshNotes()
    {
        int at=shown=At;
        Name(style,Progressions.Styles[PlayingStyle]);
        var blocks=Progressions.Layout(s.Song,Steps,at,smooth.IsChecked==true);
        int span=blocks.Count==0?0:blocks[^1].End-at;
        bool ready=blocks.Count>0&&blocks.Count==Steps.Length;
        place.IsEnabled=listen.IsEnabled=ready;
        notes.Notes=Progressions.Play(s.Song,blocks,PlayingStyle,velocity.Value,gate.Value);
        foreach(var n in notes.Notes)n.Tick-=at;
        notes.Span=span;notes.InvalidateVisual();
        status.Text=Steps.Length==0?"作成した進行はプロジェクトに保存されます。":ready?
            $"配置位置　{s.Song.Position(at)}  〜  {s.Song.Position(at+span)}　　 {blocks.Count} コード　 ・　{notes.Notes.Count} 音　　編集したコードは「置換」で反映します。":
            "この位置では曲の長さの上限を超えます。開始位置を前に移動してください。";
    }
    internal void Preview()
    {
        int at=At;var blocks=Progressions.Layout(s.Song,Steps,at,smooth.IsChecked==true);
        if(blocks.Count!=Steps.Length||blocks.Count==0)return;
        bool use=s.MelodyItem&&s.Item.Generator==null;
        var t=new Track{Sound=use?s.Item.Sound:0,Notes=Progressions.Play(s.Song,blocks,PlayingStyle,velocity.Value,gate.Value)};
        if(use)t.Item.Tone=s.Item.Tone;
        s.HearBand([t],at,blocks[^1].End);
    }
    void Place()=>s.PlaceProgression(At,smooth.IsChecked==true,PlayingStyle,create.IsChecked==true,velocity.Value,gate.Value);
}
