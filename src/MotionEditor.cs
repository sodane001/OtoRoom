using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal MotionEditor AutomationEditor {get;private set;}=null!;
    void BuildMotion()
    {
        AutomationEditor=new(this);
        Workspace.AddTool("motion","中間点・移動方法","\uE9D9",AutomationEditor);
        ModelChanged+=AutomationEditor.Refresh;
        PositionChanged+=AutomationEditor.Position;
    }
    internal void OpenMotion(string key="Gain",Effect? effect=null)
    {
        Workspace.Activate("motion");
        AutomationEditor.Select(key,effect);
    }
    internal Button MotionButton(IMotion owner,string key,double width=64)
    {
        bool active=owner.Automation.Active(key)!=null;
        var b=Btn(active?"◆ 中間点":"◇ 中間点",()=>OpenMotion(key,owner as Effect),
            Hint("時間ごとの数値と移動方法を編集","motion"),width,22,active?"#294942":"#343A40");
        b.Foreground=B(active?Accent:Ink);b.Padding=new(1,0,1,0);b.FontSize=11.5;return b;
    }
    internal Button MotionLabel(IMotion owner,string key,string title,bool left=false)
    {
        var lane=owner.Automation?.FirstOrDefault(l=>l.Key==key);
        string color=owner is Effect?"#FFC77D":"#B6AEFF";
        string tip=title+"　｜　"+(lane==null?"中間点と移動方法を編集":$"{lane.Points.Length} 点　・　"+(lane.Enabled?"自動で変化":"中間点はオフ"));
        var box=new DockPanel();
        var mark=box.Put(Label(lane?.Enabled==true?"◆":"◇",11.7,lane==null?Muted:color,true));
        mark.Width=16;mark.TextAlignment=TextAlignment.Center;
        var label=box.Put(Label(title,11.5,lane?.Enabled==true?color:Ink,!left));
        label.TextAlignment=left?TextAlignment.Left:TextAlignment.Center;
        var b=Btn(box,()=>OpenMotion(key,owner as Effect),Hint(tip,"motion"),double.NaN,20,lane?.Enabled==true?Alpha(color,"17"):null);
        b.Tag="motion."+key;b.Padding=new(0);b.HorizontalContentAlignment=left?HorizontalAlignment.Stretch:HorizontalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(b,title+"の中間点");
        return b;
    }
    static string EffectKey(Effect fx,Knob spec)=>ReferenceEquals(fx.Info.A,spec)?"A":ReferenceEquals(fx.Info.B,spec)?"B":"Mix";
    void ItemMotion(IMotion owner)
    {
        var row=properties.Put(new DockPanel{Height=26});
        row.Put(Label("中間点",12,Muted)).Width=63;
        var buttons=row.Put(new UniformGrid{Columns=3});
        foreach(var (key,spec) in Motion.Item){
            var btn=buttons.Put(MotionButton(owner,key,double.NaN),margin:1);
            btn.Content=(owner.Automation.Active(key)!=null?"◆ ":"◇ ")+spec.Name;
        }
    }
}
internal sealed record LaneSource(IMotion Owner,string Title,int Id);
internal sealed record LaneField(string Key,Knob Spec,int Base);

internal sealed partial class MotionEditor:DockPanel
{
    readonly Studio s;
    readonly Button source,field,method,more,prev,next,remove,add;
    readonly TextBlock heading,now,info,detail,units;
    readonly CheckBox enabled,snap,pencil,logarithmic;
    readonly MotionGraph graph;
    internal readonly ValueBox PointTime,Amount,Shape;
    readonly StackPanel controls;
    readonly UIElement tips;
    IMotion? target;
    int group;
    string key="Gain";
    internal MotionPoint? Selected {get;private set;}
    internal LaneField Current {get;private set;}=null!;
    internal Effect? InsertTarget=>target as Effect;
    internal MotionLane? Lane=>target?.Automation?.FirstOrDefault(l=>l.Key==key);
    internal int First=>s.ClipSelection?.Tick??s.Item.From;
    internal int Length=>s.ClipSelection is {} clip?s.Song.ClipSpan(clip):Max(1,s.Item.End-s.Item.From);
    internal bool Available=>s.ClipSelection!=null||s.Item.Listed;
    internal int Step=>snap.IsChecked==true?s.GridTicks:1;
    internal bool Pencil=>pencil.IsChecked==true;
    internal bool Logarithmic=>logarithmic.IsChecked==true;
    internal MotionGraph Graph=>graph;
    internal int Tick=>Clamp(s.PositionTick-First,0,Length);
    internal string Tint=>target is Effect?"#FFC77D":group==-1?"#B6AEFF":Accent;
    internal Studio Studio=>s;
    MotionKind nextMethod=MotionKind.Linear;
    int NextBend=40,NextCount=2;
    (MotionLane Data,int Span,Knob Knob)? memory;
    bool busy;

    internal MotionEditor(Studio studio)
    {
        s=studio;Background=B(Bg);
        var title=this.Put(new DockPanel{Background=B(Header),Height=25},Dock.Top);
        now=title.Put(Label("",11,Muted,false,Mono),Dock.Right,7);
        heading=title.Put(Label("",12,Ink,true),margin:8);
        var row=Toolbar(this);
        source=row.Put(Picker(147,SourceMenu,"アイテム、シンセ、エフェクトを選択"),margin:2);
        field=row.Put(Picker(145,FieldMenu,"変化させる数値を選択"),margin:2);
        enabled=row.Put(Check("有効",true,on=>{if(Lane is {} lane)Store(lane with{Enabled=on},Selected?.Tick,Region!=null);},"オフで元の設定と聴き比べ"),margin:5);
        row.Put(Divider());
        prev=row.Put(UI.Icon("\uE892",()=>Navigate(-1),"前の中間点へ",26,13),margin:2);
        add=row.Put(Primary("＋ 中間点",Insert,82,"再生位置の値を維持して中間点を追加"),margin:1);
        next=row.Put(UI.Icon("\uE893",()=>Navigate(1),"次の中間点へ",26,13),margin:2);
        remove=row.Put(UI.Icon("\uE74D",Delete,"選択した中間点を外す",26,13,Muted),margin:2);
        snap=row.Put(Check("スナップ",true,tip:"ピアノロールのグリッドに合わせて移動。Alt で一時解除"),margin:5);
        pencil=row.Put(Check("ペン入力",false,null,"中間点をなぞって描く。離すまで仮表示し、Esc で中止します。"),margin:4);
        rangeMode=row.Put(Check("範囲選択",false,null,"ドラッグで複数の中間点を選択。通常モードでも空き部分を Shift ＋ ドラッグで選べます。"),margin:3);
        logarithmic=row.Put(Check("対数目盛",true,_=>graph!.ResetAxis(),"低い周波数や短い時間の範囲を拡大。聴こえ方や移動方法は変わりません。"),margin:4);
        more=row.Put(UI.Drop("⋯",Options,"定型カーブ、コピー・貼り付け、全解除"),margin:1);
        more.Padding=new(1);more.Width=29;more.Height=24;
        tips=this.Put(Note(""),Dock.Bottom);
        pencil.Checked+=(_,_)=>{rangeMode.IsChecked=false;ClearRegion();UpdateTips();};
        pencil.Unchecked+=(_,_)=>UpdateTips();
        rangeMode.Checked+=(_,_)=>{pencil.IsChecked=false;UpdateTips();};
        rangeMode.Unchecked+=(_,_)=>{ClearRegion();UpdateTips();};
        UpdateTips();
        controls=Row();controls.Margin=new(4,2,4,2);
        this.Put(Scroll(controls,true),Dock.Bottom);
        info=controls.Put(Label("",11,Muted,true),margin:3);
        controls.Put(Label("位置",11,Muted),margin:3);
        PointTime=controls.Put(new ValueBox(0,1,0,79,"アイテム先頭からの tick 数。四分音符は 96 tick"),margin:2);
        controls.Put(Label("値",11,Muted),margin:3);
        Amount=controls.Put(new ValueBox(0,200,100,73),margin:1);
        units=controls.Put(Label("",11,Accent,true),margin:2);
        controls.Put(Divider());
        controls.Put(Label("移動方法",11,Muted),margin:4);
        method=controls.Put(Picker(112,MethodMenu,"この中間点から次の中間点への変化"),margin:1);
        detail=controls.Put(Label("",11,Muted),margin:3);
        Shape=controls.Put(new ValueBox(-100,100,40,58),margin:1);
        graph=this.Put(new MotionGraph(this){Margin=new(6,2,6,2)});
        PointTime.Edited+=n=>{
            if(busy||Selected==null)return;
            if(Region!=null)MoveRange(n-Selected.Tick,0);else PutPoint(Selected with{Tick=n},Selected.Tick);
        };
        Amount.Edited+=n=>{
            if(busy)return;
            if(Region!=null&&Selected!=null)MoveRange(0,n-Selected.Value);
            else if(Selected==null)PutPoint(NewPoint(Tick,n));else PutPoint(Selected with{Value=n},Selected.Tick);
        };
        Shape.Edited+=n=>{
            if(busy)return;
            if((Selected?.Method??nextMethod)==MotionKind.Curve)NextBend=n;else NextCount=Max(1,n);
            if(Region!=null)AdjustRange(p=>p.Method==nextMethod?p with{Count=NextCount,Bend=NextBend}:p);
            else if(Selected!=null)PutPoint(Selected with{Count=NextCount,Bend=NextBend},Selected.Tick);
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Refresh();};
        SizeChanged+=(_,_)=>{
            title.Visibility=ActualHeight<154?Visibility.Collapsed:Visibility.Visible;
            tips.Visibility=ActualHeight<225?Visibility.Collapsed:Visibility.Visible;
            source.Width=ActualWidth<570?117:147;field.Width=ActualWidth<570?126:145;
        };
    }
    void UpdateTips()
    {
        string note=Region!=null?"選択した点をドラッグで移動　・　数値は先頭の点を基準に調整　・　Ctrl + D で複製　・　Esc で解除":
            RangeMode?"ドラッグで範囲を選択　・　赤線の位置に貼り付け　・　Ctrl + A ですべて選択　・　右クリックで操作":
            Pencil?"なぞって描く　・　Alt で自由に描画　・　Esc で中止　・　1 回のドラッグをまとめて元に戻せます":
            "クリックで追加　・　ドラッグで移動　・　空き部分を Shift ＋ ドラッグで範囲選択　・　右クリックで削除　・　Alt で自由配置";
        ((TextBlock)tips).Text=note;
        tips.SetValue(ToolTipProperty,"ホイールで時間軸を拡大　・　Ctrl ＋ ホイールで縦軸を拡大　・　目盛のダブルクリックで全体を表示");
    }
    IEnumerable<LaneSource> Sources()
    {
        var obj=(IMotion?)s.ClipSelection??s.Item;
        yield return new(obj,"アイテム",0);
        if(s.CanDesign)yield return new(obj,"シンセサイザー",-1);
        if(s.ClipSelection==null&&s.Item.Generator is {} generator)yield return new(generator,generator.Info.Name,-2);
        int i=0;foreach(var fx in s.Chain)yield return new(fx,$"{++i:00}  {fx.Info.Name}",i);
    }
    IEnumerable<LaneField> Fields(IMotion owner,int id)
    {
        if(owner is Effect fx){
            yield return new("Mix",Motion.Mix,fx.Mix);
            if(fx.External==null){
                yield return new("A",fx.Info.A,fx.A);
                if(fx.Info.B!=null)yield return new("B",fx.Info.B,fx.B);
            }else{
                var known=new HashSet<string>();
                if(s.Audio.Plugins.Get(fx) is {} host)foreach(var c in host.Controls){
                    string name="Vst."+c.Id;known.Add(name);
                    yield return new(name,Motion.Vst with{Name=c.Title},(int)Round(10000*Clamp(c.Value,0,1)));
                }
                foreach(var lane in fx.Automation??[])if(lane.Key!="Mix"&&!known.Contains(lane.Key))
                    yield return new(lane.Key,Motion.Vst with{Name="未接続  "+lane.Key},lane.Points[0].Value);
            }
        }else foreach(var (k,spec) in id==-1?Motion.Synth:Motion.Item)
            yield return new(k,spec,Motion.Initial(owner,k));
    }
    ContextMenu SourceMenu()
    {
        var entries=Sources().ToArray();
        var menu=ToolsUI.List(entries,x=>x.Title,entries.FirstOrDefault(x=>x.Id==group)??entries[0],x=>{
            var first=Fields(x.Owner,x.Id).OrderByDescending(f=>x.Owner.Automation.Active(f.Key)!=null).First();
            Select(first.Key,x.Owner as Effect);
        },x=>{
            int count=x.Owner.Automation?.Count(l=>x.Owner is Effect||(x.Id==-1?Motion.Synth:Motion.Item).ContainsKey(l.Key))??0;
            return count>0?$"◆ {count}":"";
        });
        if(s.Chain.Count==0){
            menu.Items.Add(new Separator());
            var b=new MenuItem{Header="エフェクトを追加…"};b.Click+=(_,_)=>s.BrowseEffects();menu.Items.Add(b);
        }
        return menu;
    }
    ContextMenu FieldMenu()
    {
        if(target==null)return new();
        var all=Fields(target,group).ToArray();
        var menu=new ContextMenu();MenuItem? page=null;
        for(int i=0;i<all.Length;i++){
            if(all.Length>45&&i%32==0){page=new MenuItem{Header=$"{i+1} ～ {Min(i+32,all.Length)}"};menu.Items.Add(page);}
            var f=all[i];var lane=target.Automation?.FirstOrDefault(l=>l.Key==f.Key);
            var b=new MenuItem{Header=f.Spec.Name,InputGestureText=lane==null?f.Spec.Display(f.Base):(lane.Enabled?"◆ ":"◇ ")+lane.Points.Length+" 点",IsChecked=f.Key==key};
            b.Click+=(_,_)=>Select(f.Key,target as Effect);(page?.Items??menu.Items).Add(b);
        }
        return menu;
    }
    internal void Select(string nextKey,Effect? fx=null)
    {
        group=fx==null?(Motion.Synth.ContainsKey(nextKey)?-1:0):fx==s.Item.Generator?-2:s.Chain.IndexOf(fx)+1;
        key=nextKey;target=null;Selected=null;Refresh();
    }
    internal void CheckSelection()
    {
        if(!IsVisible)return;
        if(target is Effect fx?!(s.Chain.Contains(fx)||s.ClipSelection==null&&s.Item.Generator==fx):target!=((IMotion?)s.ClipSelection??s.Item))Refresh();
    }
    internal void Refresh()
    {
        if(!IsVisible||busy)return;
        var all=Sources().ToArray();
        var selected=(target is Effect?all.FirstOrDefault(q=>q.Owner==target):null)??all.FirstOrDefault(q=>q.Id==group)??all[0];
        if(target!=selected.Owner){Selected=null;Region=null;graph.ResetView();}
        target=selected.Owner;group=selected.Id;
        var fields=Fields(target,group);
        Current=fields.FirstOrDefault(f=>f.Key==key)??fields.First();key=Current.Key;
        logarithmic.Visibility=MotionAxis.CanLog(Current.Spec)?Visibility.Visible:Visibility.Collapsed;
        var lane=Lane;
        heading.Text=Available?s.Current.Name+"   /   "+s.FxTarget+"    ·    "+s.Song.Position(First)+" 〜 "+s.Song.Position(First+Length):
            "タイムラインでアイテムを選択してください";
        heading.Foreground=B(Available?s.Current.Tint:Muted);heading.ToolTip=heading.Text;
        Name(source,selected.Title);
        Name(field,(lane==null?"":lane.Enabled?"◆ ":"◇ ")+Current.Spec.Name,Tint);
        source.IsEnabled=field.IsEnabled=add.IsEnabled=controls.IsEnabled=more.IsEnabled=Available;
        graph.IsEnabled=Available;
        prev.IsEnabled=next.IsEnabled=enabled.IsEnabled=lane!=null;
        enabled.IsChecked=lane?.Enabled??true;
        var point=lane?.Points.FirstOrDefault(p=>Selected?.Tick==p.Tick)??Closest(Tick);
        if(Region is {} block&&block.End<=Length&&lane?.Points.FirstOrDefault(block.Has) is {} start)
            Show(start,true);
        else Show(point);
        Position(s.PositionTick);s.Timeline.InvalidateVisual();
    }
    MotionPoint? Closest(int tick)=>Lane?.Points.Where(p=>p.Tick>=0&&p.Tick<=Length).MinBy(p=>Abs(p.Tick-tick));
    internal void Show(MotionPoint? pt,bool keepRange=false)
    {
        if(!keepRange)Region=null;
        UpdateTips();
        busy=true;Selected=pt;var spec=Current.Spec;
        var lane=Lane;remove.IsEnabled=pt!=null;
        PointTime.MaxValue=Length;PointTime.Value=pt?.Tick??Tick;PointTime.IsEnabled=pt!=null;
        Amount.Parameter=spec;Amount.MinValue=spec.Low;Amount.MaxValue=spec.High;Amount.Value=pt?.Value??(int)Round(lane?.Value(Tick)??Current.Base);
        Amount.ToolTip=$"{spec.Name}   {spec.Display(spec.Low)} ～ {spec.Display(spec.High)}";
        info.Text=Region is {} part?$"{lane?.Points.Count(part.Has)??0} 点　先頭":pt==null?"未選択":$"◆ {Max(1,(lane?.Index(pt.Tick)??0)+1)}/{lane?.Points.Length??1}";
        units.Text=spec.Unit;
        if(pt!=null){nextMethod=pt.Method;NextBend=pt.Bend;NextCount=pt.Count;}
        Name(method,Motion.Methods[(int)nextMethod],Tint);method.ToolTip=MotionChoices.Hint(nextMethod);
        bool bend=nextMethod==MotionKind.Curve;
        detail.Visibility=Shape.Visibility=bend||nextMethod>=MotionKind.Repeat?Visibility.Visible:Visibility.Collapsed;
        detail.Text=bend?"曲率":nextMethod==MotionKind.Steps?"段数":"回数";
        Shape.MinValue=bend?-100:1;Shape.MaxValue=bend?100:128;Shape.Value=bend?NextBend:NextCount;
        Shape.ToolTip=bend?"負で早め、正で遅めに変化":"1 ～ 128";
        busy=false;graph.InvalidateVisual();
    }
    internal void Position(int tick)
    {
        if(!IsVisible||Current==null)return;
        int at=Clamp(tick-First,0,Length);
        int value=Lane is {Enabled:true} lane?(int)Round(lane.Value(at)):Current.Base;
        now.Text=Available?$"{s.Song.Position(tick)}    {Current.Spec.Display(value)}":"";
        graph.InvalidateVisual();
    }
    internal MotionPoint NewPoint(int at,int value)=>new(at,value,nextMethod,NextBend,NextCount);
    internal MotionLane With(MotionPoint point,int? replace=null)
    {
        var lane=Lane;
        if(lane==null){
            int a=Current.Base;
            lane=new MotionLane(key,[new(0,a,nextMethod,NextBend,NextCount),new(Length,a)]);
        }
        return lane.WithPoint(point,replace);
    }
    internal void Reflect(IMotion owner,string lane,MotionPoint point)
    {
        if(!IsVisible||target!=owner||lane!=key)return;
        Show(point);graph.Reveal(point.Tick);Position(s.PositionTick);
    }
    internal void PickPoint(MotionPoint pt)
    {
        Show(pt);graph.Reveal(pt.Tick);s.Timeline.InvalidateVisual();
    }
    internal void FocusPoint()=>graph.Focus();
    internal void Insert()=>PutPoint(NewPoint(Tick,(int)Round(Lane?.Value(Tick)??Current.Base)));
    internal void PutPoint(MotionPoint point,int? replace=null)
    {
        if(!Available||point.Tick<0||point.Tick>Length)return;
        var lane=With(point,replace);
        if(lane.Points.Length>Motion.MaxPoints){s.Status("中間点が上限に達しました。");return;}
        Store(lane,point.Tick);
    }
    internal void Paint(MotionPen pen)
    {
        var line=pen.Result();
        if(!Available||line.Key!=Current.Key)return;
        if(line.Points.Length>Motion.MaxPoints){s.Status("中間点が上限を超えます。範囲を短くするかスナップをお使いください。");return;}
        Store(line,pen.At);
        s.Status($"ペン入力　｜　{Current.Spec.Name}　・　{line.Points.Length} 点　　Ctrl + Z で描く前に戻ります。");
    }
    void Store(MotionLane? lane,int? at=null,bool keepRange=false)
    {
        if(!keepRange)Region=null;
        var obj=target;if(!Available||obj==null)return;
        if(lane!=null&&Lane==null&&obj.Automation?.Length>=Motion.MaxLanes){s.Status("パラメーターの登録上限です。");return;}
        var next=lane?.Points.FirstOrDefault(p=>p.Tick==at);
        if(lane?.Enabled!=Lane?.Enabled||!(lane?.Points??[]).SequenceEqual(Lane?.Points??[])){
            Selected=next;s.Edit(()=>obj.SetLane(key,lane));
        }
        if(next!=null){Show(next,keepRange);graph.Reveal(next.Tick);}
    }
    internal void Delete()
    {
        if(Lane is not {} lane||Selected==null)return;
        var left=lane.Points.Where(p=>Region is {} r?!r.Has(p):p.Tick!=Selected.Tick).ToArray();
        Store(left.Length==0?null:lane with{Points=left});
    }
    internal void Navigate(int direction)
    {
        var list=Lane?.Points.Where(p=>p.Tick>=0&&p.Tick<=Length).ToArray();
        if(list==null||list.Length==0)return;
        int pos=Array.FindIndex(list,p=>p.Tick==Selected?.Tick);
        var p=list[(pos+direction+list.Length)%list.Length];
        Show(p);graph.Reveal(p.Tick);s.Seek(First+p.Tick);
    }
    internal ContextMenu MethodMenu()=>MotionChoices.Menu(nextMethod,SetMethod);
    internal void SetMethod(MotionKind kind)
    {
        nextMethod=kind;if(kind==MotionKind.Curve&&NextBend==0)NextBend=40;
        if(kind is MotionKind.Random or MotionKind.RandomSmooth&&NextCount<=2)NextCount=8;
        if(Region!=null){AdjustRange(p=>p with{Method=kind,Bend=NextBend,Count=NextCount});return;}
        if(Selected==null){Show(null);return;}
        var pt=Selected;
        if(Lane is {} lane&&lane.Points.Length>1&&pt==lane.Points[^1])pt=lane.Points[^2];
        PutPoint(pt with{Method=kind,Bend=NextBend,Count=NextCount},pt.Tick);
    }
    void Pattern(params int[] values)
    {
        var spec=Current.Spec;
        var pts=values.Select((v,i)=>new MotionPoint((int)Round((double)Length*i/(values.Length-1)),Clamp(v,spec.Low,spec.High),nextMethod,NextBend,NextCount)).DistinctBy(p=>p.Tick).ToArray();
        Store(new(key,pts),0);
    }
    ContextMenu Options()
    {
        var (lo,hi,baseValue)=(Current.Spec.Low,Current.Spec.High,Current.Base);
        return MenuOf(("すべての中間点を選択",s.ShortcutText("all"),Lane==null?null:SelectLane),
            (Region!=null?"選択範囲をコピー":"すべての点をコピー",s.ShortcutText("copy"),Lane==null?null:Copy),
            ("選択を切り取り",s.ShortcutText("cut"),Selected==null?null:CutRange),
            (copiedBand!=null?"赤線の位置に貼り付け":"長さを合わせて貼り付け",s.ShortcutText("paste"),memory==null?null:Paste),
            ("選択を後ろに複製",s.ShortcutText("duplicate"),Selected==null?null:DuplicateRange),
            ("選択した中間点を削除",s.ShortcutText("delete"),Selected==null?null:Delete),
            ("範囲選択を解除","Esc",Region==null?null:ClearRegion),
            ("先頭から上昇","",()=>Pattern(lo,baseValue==lo?hi:baseValue)),
            ("末尾へ下降","",()=>Pattern(baseValue==lo?hi:baseValue,lo)),
            ("山形","",()=>Pattern(lo,hi,lo)),
            ("往復","",()=>Pattern(baseValue,hi,lo,baseValue)),
            ("全体を表示","目盛をダブルクリック",graph.ResetView),
            ("縦軸を元に戻す","Ctrl ＋ ホイールで拡大",graph.ResetAxis),
            ("この数値の中間点を全解除","",Lane==null?null:()=>Store(null)));
    }
    void Copy()
    {
        if(Lane is not {} lane)return;
        memory=(lane,Length,Current.Spec);copiedBand=Region;
        s.Status(Region==null?"中間点をコピーしました。":"選択した範囲をコピーしました。赤線の位置に貼り付けられます。");
    }
    void Paste()
    {
        if(memory is not {} saved)return;
        if(copiedBand is {} block){PasteBand(saved.Data,saved.Knob,block,Tick);return;}
        var k=Current.Spec;
        var points=saved.Data.Points.Select(p=>p with{
            Tick=(int)Clamp(Round((double)p.Tick*Length/saved.Span),-Motion.Limit,Motion.Limit),
            Value=(int)Round(k.Low+(double)(p.Value-saved.Knob.Low)/(saved.Knob.High-saved.Knob.Low)*(k.High-k.Low))
        }).DistinctBy(p=>p.Tick).ToArray();
        Store(new(key,points));
    }
    internal bool KeyCommand(string id)
    {
        if(!graph.IsKeyboardFocused)return false;
        if(graph.IsMouseCaptured||!Available)return id is "copy" or "paste" or "cut" or "duplicate" or "delete" or "all";
        return MotionKey(id);
    }
}
