using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal ScalePanel ScaleTool {get;private set;}=null!;
    void BuildScale()
    {
        ScaleTool=new(this);
        Workspace.AddTool("scale","スケールガイド","\uE8F1",ScaleTool,"track");
        ModelChanged+=ScaleTool.Sync;
    }
    internal void HearScale(ScaleGuide guide)
    {
        var notes=Enumerable.Range(0,guide.Steps.Length+1).Select((i,j)=>new Note{Tick=j*36,Pitch=guide.Key(i),Length=34,Velocity=87}).ToList();
        HearHarmony(notes,notes.Count*36);
    }
    internal void AddDegree(ChordSpec chord)
    {
        SetChord(chord);
        SetProgression([..Song.Progression??[],ChordStep.From(chord)]);
        Workspace.Activate("progression");Status("コード進行の末尾に "+chord.Symbol+" を追加しました。");
    }
}

internal sealed class ScalePanel:DockPanel
{
    readonly Studio s;
    readonly Button root,mode,align;
    readonly CheckBox visible,snap;
    readonly UniformGrid keys;
    readonly StackPanel chords=new();
    readonly TextBlock title,tip,picked,count;
    ScaleGuide Guide=>s.Song.Guide;
    bool seventh;
    internal ScalePanel(Studio owner)
    {
        s=owner;Background=B(Bg);
        var head=this.Put(new DockPanel{Height=29,Background=B(Header)},Dock.Top);
        head.Put(Btn("▷ 試聴",()=>s.HearScale(Guide),"1 オクターブを試聴 / 停止",62,23,"#305954"),Dock.Right,3);
        title=head.Put(Label("",13,Accent,true),margin:8);
        var row=this.Put(new DockPanel{Margin=new(6,5,6,3)},Dock.Top);
        root=row.Put(Picker(70,()=>ToolsUI.List(Enumerable.Range(0,12),i=>Names[i],Guide.Root,
            i=>s.SetScale(Guide with{Root=i,Visible=true})),"主音"),margin:1);
        mode=row.Put(Picker(double.NaN,()=>ToolsUI.List(Enumerable.Range(0,ScaleGuide.Scales.Length),i=>ScaleGuide.Scales[i].Name,
            Guide.Mode,i=>s.SetScale(Guide with{Mode=i,Visible=true})),"使用する音階"),margin:1);
        var body=new StackPanel{Margin=new(6,1,6,4)};
        var flags=body.Put(new WrapPanel{Margin=new(1,2,1,3)});
        visible=flags.Put(Check("ロールに色を表示",false,on=>s.SetScale(Guide with{Visible=on})),margin:4);
        snap=flags.Put(Check("入力音を補正",false,on=>s.SetScale(Guide with{Snap=on}),
            "新規入力と上下ドラッグを近い構成音に合わせます。既存の音は変更しません。"),margin:4);
        keys=body.Put(new UniformGrid{Columns=12,Rows=1,Height=40});
        tip=body.Put(Note(""));
        var auto=body.Put(new DockPanel{Height=30});
        auto.Put(Btn("調を推定",Estimate,"選択したノート、またはトラック全体から長調・短調を推定",82,24,Edge),Dock.Right,1);
        picked=auto.Put(Label("",11.5,Ink,true),margin:3);
        var move=body.Put(new DockPanel{Height=31});
        align=move.Put(Btn("選択音を合わせる",s.AlignNotes,"選んだ音だけを近い音階の音に変更。Ctrl+Z で戻せます。",130,24,"#315451"),Dock.Right,1);
        count=move.Put(Label("",11,Muted),margin:3);
        var label=body.Put(new DockPanel{Height=27,Background=B(Header),Margin=new(0,5,0,2)});
        label.Put(Check("四和音",false,on=>{seventh=on;Sync();}),Dock.Right,5);
        label.Put(Label("この調で使えるコード",11.5,Ink,true),margin:6);
        body.Put(chords);this.Put(Scroll(body));
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();};
    }
    internal void Estimate()
    {
        var notes=Studio.MelodyOf(s.Current);
        if(s.Selected.Count>0)notes=notes.Where(n=>s.Selected.Contains(n)).ToArray();
        if(notes.Length==0){s.Status("メロディがあるトラックやノートを選択してください。");return;}
        var choice=ScaleGuide.Estimate(s.Song,notes) with{Snap=Guide.Snap};
        s.SetScale(choice);s.Status($"推定　{choice.Title}　｜　{notes.Length} 音からの候補です。必要に応じて主音を変更してください。");
    }
    internal void UpdateSelection()
    {
        if(!IsVisible)return;
        var guide=Guide;var n=s.Selected.Count(q=>!guide.Has(q.Pitch));
        align.IsEnabled=n>0&&!s.Item.Drums;
        count.Text=s.Selected.Count==0?"選択したノートだけ補正":$"選択 {s.Selected.Count} 音　・　音階外 {n} 音";
        picked.Text=$"{s.Index+1:00}　{s.Current.Name}";
    }
    internal void Sync()
    {
        if(!IsVisible)return;
        var guide=Guide;
        visible.IsChecked=guide.Visible;snap.IsChecked=guide.Snap;
        Name(root,Names[guide.Root],Accent);Name(mode,ScaleGuide.Scales[guide.Mode].Name);
        title.Text=guide.Title;tip.Text=ScaleGuide.Scales[guide.Mode].Detail+"　緑は構成音、オレンジの線は音階外のノートです。";
        keys.Children.Clear();chords.Children.Clear();
        for(int j=0;j<12;j++){
            int i=(guide.Root+j)%12;
            var degree=guide.Degree(i);
            var btn=keys.Put(Btn(Names[i],()=>s.HearHarmony([new Note{Pitch=60+guide.Root+(i-guide.Root+12)%12,Length=48}],48),
                degree<0?"音階外":"第 "+(degree+1)+" 音を試聴",double.NaN,36,degree<0?Field:degree==0?Accent:"#315D55"),margin:1);
            btn.Foreground=B(degree==0?Dark:degree<0?Muted:Ink);btn.Padding=new(0);btn.FontSize=11;
        }
        int degrees=guide.Steps.Length;
        for(int i=0;i<degrees;i++){
            var c=guide.Chord(i,seventh);
            var row=chords.Put(new DockPanel{Height=29});
            row.Put(Label((i+1).ToString("00"),11,Muted,false,Mono),margin:3).Width=24;
            row.Put(Btn("＋ 進行",()=>s.AddDegree(c),"進行の末尾にこの和音を追加",62,24,Edge),Dock.Right,1);
            row.Put(UI.Icon("\uE768",()=>s.HearHarmony(c.Keys().Select(p=>new Note{Pitch=p,Length=84}).ToList(),96),"和音を試聴",27,12,Accent),Dock.Right,1);
            row.Put(Btn(c.Symbol,()=>{s.SetChord(c);s.Workspace.Activate("chord");},"コードウィンドウに送る",70,24,Field),margin:1);
            string text=string.Join("  ",c.Keys().Select(p=>Names[p%12]));
            row.Put(Label(text,11,c.Keys().All(guide.Has)?Ink:"#FFD18B"),margin:4).ToolTip=text;
        }
        UpdateSelection();
    }
}
