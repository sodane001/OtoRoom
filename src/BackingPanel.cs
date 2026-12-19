using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal BackingPanel BandTool {get;private set;}=null!;
    void BuildBacking()
    {
        BandTool=new(this);
        Workspace.AddTool("backing","伴奏","\uE8D6",BandTool);
        ModelChanged+=BandTool.Sync;
    }
    internal void OpenBacking(bool fromProgression=false)
    {
        Workspace.Activate("backing");
        if(fromProgression&&Song.Progression!=null)BandTool.UseProgression();
    }
}

internal sealed class BackingPanel:DockPanel
{
    readonly Studio s;
    readonly ValueBox first,last,human;
    readonly TextBlock status,detail;
    readonly Button melody,genre,method,preview,place,progression;
    readonly Button[] timbre=new Button[4];
    readonly CheckBox[] parts=new CheckBox[4];
    readonly int[] instruments=[-1,-1,-1,-1];
    readonly CheckBox seventh,half,reference;
    readonly BandDisplay display;
    readonly string[] titles=["コード","ベース","アルペジオ","ドラム"];
    int track=-1,arrange,source,variation;
    Song? bound;
    Track? target;
    internal BandPlan? Plan{get;private set;}
    internal BackingPanel(Studio owner)
    {
        s=owner;Background=B(Bg);
        var top=Toolbar(this);
        top.Put(Label("メロディ",12,Muted),margin:4);
        melody=top.Put(Picker(164,Tracks,"選択したトラックの楽器と歌のノートから旋律を読み取ります。"),margin:1);
        top.Put(Btn("選択中",()=>Choose(s.Index),"現在のトラックを使用",64,25,Edge),margin:3);
        top.Put(Label("小節",11,Muted),margin:4);
        first=top.Put(new ValueBox(1,MaxBars,1,57),margin:2);
        top.Put(Label("〜",12),margin:1);
        last=top.Put(new ValueBox(1,MaxBars,1,57),margin:2);
        first.Edited+=n=>{if(n>last.Value)last.Value=n;Update();};
        last.Edited+=n=>{if(n<first.Value)first.Value=n;Update();};
        top.Put(Btn("全体",()=>Choose(track),"旋律を含む全小節に戻す",48,25,Edge),margin:2);
        top.Put(Divider());
        genre=top.Put(Picker(150,()=>ToolsUI.List(Enumerable.Range(0,BackingOptions.Styles.Length),i=>BackingOptions.Styles[i].Name,
            arrange,SetStyle,i=>BeatSequence.Presets[BackingOptions.Styles[i].Pattern]),"楽器の組み合わせとリズムを選ぶ"),margin:2);
        detail=top.Put(Label("",11,Muted),margin:4);
        var row=Toolbar(this);
        row.Put(Label("コード",12,Muted),margin:6);
        method=row.Put(Picker(164,Methods,"進行の決め方"),margin:1);
        half=row.Put(Check("半小節ごと",false,_=>Update(),"1 小節に 2 つずつ和音をつける"),margin:6);
        seventh=row.Put(Check("四和音",false,_=>Update(),"セブンスを使う"),margin:4);
        row.Put(Btn("別の案",()=>{variation=(variation+1)%32;Update();},"同じ旋律に別の伴奏を付ける",65,24,Edge),margin:4);
        row.Put(Divider());row.Put(Label("演奏の揺れ %",11.5,Muted),margin:2);
        human=row.Put(new ValueBox(0,100,14,57,"強弱とタイミングのばらつき。0 で正確な演奏に戻ります。"),margin:2);human.Edited+=_=>Update();
        progression=row.Put(Btn("進行を編集 ›",EditChords,"結果をコード進行に送ります。以前の進行には Ctrl+Z で戻せます。",105,24,Edge),margin:5);
        row.Put(Btn("調を選ぶ ›",()=>s.Workspace.Activate("scale"),"スケールガイドを開く",85,24,Edge),margin:2);
        var controls=Toolbar(this);
        for(int i=0;i<4;i++){
            int part=i;
            parts[i]=controls.Put(Check(titles[i],i!=2,_=>Update()),margin:5);
            timbre[i]=controls.Put(Picker(143,()=>SoundsFor(part),titles[i]+"の音源を選択"),margin:1);
            if(i!=3)controls.Put(Divider());
        }
        var actions=new DockPanel{Margin=new(7,4,5,4)};
        this.Put(actions,Dock.Bottom);
        var buttons=Row();
        actions.Put(Scroll(buttons,true),Dock.Right);
        reference=buttons.Put(Check("旋律も聴く",true,tip:"試聴時に旋律をピアノで重ねます。元のトラックは変更しません。"),margin:8);
        preview=buttons.Put(Btn("▷ 試聴・停止",Preview,"編成を確認（最大45秒）",104,26,Edge),margin:3);
        place=buttons.Put(Primary("＋ 伴奏を配置",Place,131,"選んだパートごとにトラックを追加。Ctrl+Z でまとめて戻せます。"),margin:2);
        status=actions.Put(Label("",12,Accent,true));
        display=this.Put(new BandDisplay(s){Margin=new(6,3,6,2)});
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();};
        SizeChanged+=(_,_)=>{buttons.MaxWidth=Max(140,ActualWidth-110);};
    }
    string TrackName(int i)=>$"{i+1:00}   {s.Song.Tracks[i].Name}";
    ContextMenu Tracks()
    {
        var list=new ContextMenu();
        for(int i=0;i<s.Song.Tracks.Count;i++){
            int id=i;var notes=Studio.MelodyOf(s.Song.Tracks[i]);
            var m=new MenuItem{Header=TrackName(i),InputGestureText=notes.Length>0?notes.Length+" 音":"旋律なし",IsEnabled=notes.Length>0,IsChecked=i==track};
            m.Click+=(_,_)=>Choose(id);list.Items.Add(m);
        }
        return list;
    }
    string MethodName(int id)=>id switch{1=>s.Song.Guide.Title+" で推定",2=>"作成済みのコード進行",_=>"旋律から調と進行を推定"};
    ContextMenu Methods()
    {
        var menu=ToolsUI.List(new[]{0,1,2},MethodName,source,n=>{source=n;Update();});
        ((MenuItem)menu.Items[2]).IsEnabled=s.Song.Progression is {Length:>0};
        return menu;
    }
    internal void UseProgression(){source=2;Update();}
    internal void SetStyle(int style){arrange=style;variation=0;Update();}
    ContextMenu SoundsFor(int part)
    {
        var list=MenuOf(("スタイルに合わせる","",()=>SetSound(part,-1)),("-","",null));
        ((MenuItem)list.Items[0]).IsChecked=instruments[part]<0;
        foreach(var g in Enumerable.Range(0,Instruments.All.Length).Where(i=>Instruments.All[i].Kit==(part==3))
            .GroupBy(i=>Instruments.All[i].Category).OrderByDescending(group=>group.Key==titles[part])){
            var category=new MenuItem{Header=g.Key};
            foreach(int id in g){
                var entry=new MenuItem{Header=Instruments.All[id].Name,IsChecked=instruments[part]==id};
                entry.Click+=(_,_)=>SetSound(part,id);
                if(part==3)list.Items.Add(entry);else category.Items.Add(entry);
            }
            if(part!=3)list.Items.Add(category);
        }
        return list;
    }
    internal void SetSound(int part,int sound){instruments[part]=sound;Update();}
    internal void Choose(int id)
    {
        bound=s.Song;track=Clamp(id,0,s.Song.Tracks.Count-1);target=bound.Tracks[track];
        var notes=Studio.MelodyOf(target);
        first.MaxValue=last.MaxValue=bound.Bars;
        first.Value=notes.Length==0?1:bound.MeasureAt(notes[0].Tick).Index+1;
        last.Value=notes.Length==0?bound.Bars:bound.MeasureAt(notes.Max(n=>n.End)-1).Index+1;
        Update();
    }
    internal void Sync()
    {
        if(!IsVisible)return;
        var song=s.Song;
        if(song.Progression==null&&source==2)source=0;
        if(song!=bound||target==null||!song.Tracks.Contains(target)){
            int id=Studio.MelodyOf(s.Current).Length>0?s.Index:song.Tracks.FindIndex(t=>Studio.MelodyOf(t).Length>0);
            Choose(Max(0,id));return;
        }
        track=song.Tracks.IndexOf(target);
        first.MaxValue=last.MaxValue=song.Bars;
        first.Value=first.Value;last.Value=last.Value;
        Update();
    }
    internal void Update()
    {
        if(bound!=s.Song||track<0||track>=s.Song.Tracks.Count){Sync();return;}
        Plan=null;var style=BackingOptions.Styles[arrange];
        Name(melody,TrackName(track),Accent);Name(genre,style.Name);Name(method,MethodName(source));
        detail.Text=style.Detail;genre.ToolTip=detail.Text;
        half.IsEnabled=seventh.IsEnabled=source!=2;
        int[] natural=[style.Chords,style.Bass,arrange==9?30:arrange is 3 or 6?7:2,style.DrumKit];
        bool On(int i)=>parts[i].IsChecked==true;
        for(int i=0;i<4;i++){
            timbre[i].IsEnabled=On(i);
            Name(timbre[i],Instruments.All[instruments[i]<0?natural[i]:instruments[i]].Name,instruments[i]<0?Muted:Ink);
        }
        try{
            var options=new BackingOptions(track,first.Value-1,last.Value-1,arrange,source!=0,source==2,half.IsChecked==true,seventh.IsChecked==true,
                On(0),On(1),On(2),On(3),variation,human.Value,instruments[0],instruments[1],instruments[3],instruments[2]);
            var plan=Backing.Build(s.Song,options);
            Plan=plan;
            status.Text=(source==2?"指定進行":plan.Scale.Title)+$"　　 {plan.Blocks.Count} コード　 ・　{plan.Parts.Count} トラック　 ・　案 {variation+1}";
            status.Foreground=B(Accent);
        }catch(Exception ex)when(ex is InvalidDataException or ArgumentException){
            status.Text=ex.Message;status.Foreground=B("#FEC875");
        }
        status.ToolTip=status.Text;
        display.Set(Plan);preview.IsEnabled=place.IsEnabled=Plan!=null;
        progression.IsEnabled=Plan!=null||s.Song.Progression!=null;
    }
    internal void Preview()
    {
        if(Plan is not {} p)return;
        var group=p.Parts.ToList();
        if(reference.IsChecked==true){
            var melody=new Track{Sound=0,Volume=74,Notes=Studio.MelodyOf(s.Song.Tracks[p.Options.Track])
                .Where(n=>n.Tick<p.End&&n.End>p.First)
                .Select(n=>new Note{Pitch=n.Pitch,Tick=Max(p.First,n.Tick),Length=Min(n.End,p.End)-Max(p.First,n.Tick),Velocity=n.Velocity}).ToList()};
            group.Insert(0,melody);
        }
        s.HearBand(group,p.First,p.End);
    }
    void EditChords()
    {
        if(source!=2&&Plan is {} p){
            s.SetProgression(p.Blocks.Select(b=>b.Step));source=2;
        }
        s.Workspace.Activate("progression");
    }
    internal void Place()
    {
        if(Plan is not {} p)return;
        s.Audio.StopPreview();
        if(s.PlaceTracks(p.Parts))s.Status($"伴奏を {p.Parts.Count} トラックに配置しました。ピアノロールで各音を編集できます。");
    }
}

internal sealed class BandDisplay:FrameworkElement
{
    readonly Studio s;
    BandPlan? band;
    readonly List<(string Label,string Ink,List<Note> Notes)> lanes=[];
    const double left=106;
    internal BandDisplay(Studio studio)
    {
        s=studio;ClipToBounds=true;
        MouseLeftButtonDown+=(_,e)=>{
            if(Block(e.GetPosition(this)) is {} b)s.Seek(b.Start);
        };
        MouseMove+=(_,e)=>{
            var b=Block(e.GetPosition(this));
            ToolTip=b==null?null:$"{s.Song.Position(b.Start)}    {b.Step.Symbol}    {string.Join("   ",b.Notes.Select(n=>Music.Names[n%12]))}　クリックで移動";
        };
        s.PositionChanged+=_=>{if(IsVisible)InvalidateVisual();};
    }
    ChordBlock? Block(Point p)
    {
        if(band==null||p.X<left||ActualWidth<=left)return null;
        int t=band.First+(int)((p.X-left)/(ActualWidth-left)*(band.End-band.First));
        return band.Blocks.Find(b=>b.Start<=t&&t<b.End);
    }
    internal void Set(BandPlan? plan)
    {
        band=plan;lanes.Clear();
        if(plan!=null){
            lanes.Add(("メロディ",Accent,Studio.MelodyOf(s.Song.Tracks[plan.Options.Track]).Where(n=>n.End>plan.First&&n.Tick<plan.End).ToList()));
            foreach(var part in plan.Parts){
                string name=part.Name.Split(' ')[^1];
                lanes.Add((name,name switch{"コード"=>"#78B7F3","ベース"=>"#DFADFF","アルペジオ"=>"#F5BE65",_=>"#F58E87"},part.Notes));
            }
        }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight,top=31;
        d.Rect(Field,0,0,w,h);
        if(band==null||w<left+2||h<=top){
            if(band==null)d.Txt("音符を入力したトラックを選ぶと、伴奏の候補がここに表示されます。",12,h/2);
            return;
        }
        double row=(h-top)/lanes.Count;
        double X(int t)=>left+(w-left)*(t-band.First)/(band.End-band.First);
        d.Rect(Header,0,0,w,top-1);
        d.Txt("コード進行",9,top/2,12,Ink,true);
        for(int i=0;i<lanes.Count;i++)d.Rect(i%2==0?"#202327":"#26292D",0,top+row*i,w,row-1);
        double prev=0;
        foreach(var block in band.Blocks){
            double x=X(block.Start),length=X(block.End)-x;
            if(x-prev>=32){
                d.Txt(block.Step.Symbol,x+6,top/2,14,Ink,true,max:Max(29,length-6));prev=x;
            }
            d.Rect(Edge,x,0,1,h);
        }
        for(int i=0;i<lanes.Count;i++){
            var (label,color,notes)=lanes[i];double y=top+row*i;
            d.Rect(color,0,y,3,row-1);
            d.Txt(label,10,y+row*.5,12,color,true);
            if(notes.Count==0)continue;
            int lo=notes.Min(n=>n.Pitch),hi=notes.Max(n=>n.Pitch);
            double unit=Max(1,row-10)/(Max(1,hi-lo)+1);
            foreach(var n in notes){
                double x=X(Max(band.First,n.Tick)),nx=X(Min(band.End,n.End));
                d.Rect(color,x,y+row*.5+((hi+lo)*.5-n.Pitch)*unit-1.5,Max(1,nx-x-1),Clamp(unit,1.5,4.5));
            }
        }
        if(s.PositionTick>=band.First&&s.PositionTick<band.End)d.Rect(Hot,X(s.PositionTick),0,1.5,h);
    }
}
