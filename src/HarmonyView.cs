namespace OtoRoom;

internal sealed class HarmonyDiagram:FrameworkElement
{
    internal List<Note> Notes=[];
    internal int Span;
    internal string Tint=Accent;
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        d.Rect(Field,0,0,w,h);
        if(w<12||h<12||Span<=0||Notes.Count==0)return;
        int[] pitches=Notes.Select(n=>n.Pitch).Distinct().OrderDescending().ToArray();
        double row=(h-4)/pitches.Length,gutter=row>=11?32:3;
        for(int j=0;j<pitches.Length;j++){
            if(row>=11)d.Txt(KeyName(pitches[j]),5,2+(j+.5)*row,10,Muted,false,Mono);
            if(j%2==0)d.Rect("#242A30",gutter,2+j*row,w-gutter,row);
        }
        double dx=(w-gutter-3)/Span;
        for(int tick=0;tick<Span;tick+=Beat)d.Rect("#435157",gutter+tick*dx,0,1,h);
        foreach(var n in Notes){
            double width=Math.Max(1,n.Length*dx-1),y=2+(Array.IndexOf(pitches,n.Pitch)+.5)*row;
            double size=Math.Min(9,Math.Max(1,row-1));
            d.Rect(Tint,gutter+n.Tick*dx,y-size*.5,width,size);
        }
    }
}

internal sealed class HarmonyView:DockPanel
{
    readonly Studio s;
    readonly bool arp;
    readonly string tint;
    readonly TextBlock title,where;
    readonly StackPanel body=new(){Margin=new(6,2,6,6)};
    readonly List<Action> sync=[];
    readonly List<Button> roots=[],kinds=[];
    readonly HarmonyDiagram display;
    readonly Button place,preview;
    readonly TextBlock info;
    string name="";
    List<Note> steps=[];
    int duration,length,velocity;
    bool selected,advance=true,separate,snap=true;
    ArpSettings pattern=new();
    ChordSpec chord=>s.ChosenChord;
    int At(int tick)=>snap?s.Song.GridAt(tick,s.GridTicks):tick;
    public HarmonyView(Studio studio,bool arpeggio)
    {
        s=studio;arp=arpeggio;
        tint=arp?"#88C5FF":Accent;
        var top=this.Put(new DockPanel{Height=31,Background=B(Header)},Dock.Top);
        top.Put(Btn(arp?"コード ›":"アルペジオ ›",()=>s.Workspace.Activate(arp?"chord":"arp"),"コードの選択は両方のウィンドウに反映されます",arp?69:95,24,Edge),Dock.Right,4);
        if(!arp)top.Put(Btn("＋ 進行",()=>s.AddDegree(s.ChosenChord),"選択したコードをコード進行の末尾に追加",65,24,Edge),Dock.Right,1);
        title=top.Put(Label("",14,tint,true),margin:7);
        var bottom=this.Put(new DockPanel{Margin=new(5,4,5,5)},Dock.Bottom);
        place=bottom.Put(Btn("＋ 配置",Insert,"ピアノロールにノートを配置",78,28,arp?"#31557A":"#315957"),Dock.Right);
        preview=bottom.Put(Btn("▷ 試聴",()=>s.HearHarmony(steps,duration),"試聴 / 停止　曲は変更しません",62,28,Edge),Dock.Right,4);
        where=bottom.Put(Label("",11.5,Muted,false,Mono),margin:2);
        this.Put(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        display=body.Put(new HarmonyDiagram{Height=67,Tint=tint,Margin=new(0,3,0,0)});
        info=body.Put(Label("",11.5,Muted));info.Margin=new(0,2,0,4);info.TextWrapping=TextWrapping.Wrap;
        if(arp){
            var origin=body.Put(new UniformGrid{Columns=2,Margin=new(0,0,0,3)});
            Toggle(origin,"指定コード",()=>!selected,()=>selected=false);
            Toggle(origin,"選択したノート",()=>selected,()=>selected=true);
            Choice("速さ",()=>ArpSettings.Steps.Select(ArpSettings.Label).ToArray(),()=>Array.IndexOf(ArpSettings.Steps,pattern.Step),
                i=>pattern=pattern with{Step=ArpSettings.Steps[i]});
            Choice("順番",()=>ArpSettings.Directions,()=>pattern.Order,i=>pattern=pattern with{Order=i});
        }
        var pad=body.Put(new UniformGrid{Columns=6,Margin=new(0,3,0,0)});
        for(int i=0;i<12;i++){
            int key=i;
            roots.Add(pad.Put(Btn(Label(Names[i],12,Ink,true),()=>s.SetChord(chord with{Root=key}),"ルートを "+Names[i]+" に変更",double.NaN,25,Edge)));
        }
        var library=body.Put(new UniformGrid{Columns=4,Margin=new(0,3,0,3)});
        for(int i=0;i<12;i++){
            int key=i;
            var value=ChordSpec.Kinds[key];
            kinds.Add(library.Put(Btn(Label(i==0?"M":value.Name,12),()=>s.SetChord(chord with{Type=key,Inversion=0}),value.Label,double.NaN,24,Edge)));
        }
        foreach(var key in roots.Concat(kinds)){key.Padding=new(0);key.Margin=new(1);}
        Choice("種類",()=>ChordSpec.Kinds.Select(c=>(c.Name==""?"M":c.Name)+"   "+c.Label).ToArray(),()=>chord.Type,i=>s.SetChord(chord with{Type=i,Inversion=0}));
        Choice("音域",()=>Enumerable.Range(0,8).Select(i=>Names[chord.Root]+i+" 〜").ToArray(),()=>chord.Octave,i=>s.SetChord(chord with{Octave=i}));
        Choice("転回",()=>Enumerable.Range(0,chord.Keys().Length).Select(i=>i==0?"基本形":"第 "+i+" 転回形").ToArray(),()=>chord.Inversion,i=>s.SetChord(chord with{Inversion=i}));
        Choice("長さ",()=>["1 小節","2 小節","4 小節","4 拍","3 拍","2 拍","1 拍","半拍","入力音長"],()=>length,i=>length=i);
        if(arp){
            Choice("広がり",()=>["1 オクターブ","2 オクターブ","3 オクターブ","4 オクターブ"],()=>pattern.Octaves-1,i=>pattern=pattern with{Octaves=i+1});
            Number("ゲート",5,100," %",()=>pattern.Gate,i=>pattern=pattern with{Gate=i},"次の音までの長さに対して、実際に音を伸ばす割合です。");
            Number("スイング",0,75," %",()=>pattern.Swing,i=>pattern=pattern with{Swing=i},"偶数番目の音を遅らせます。50 % で長短の比率が 2 対 1 になります。");
            Number("強拍の強さ",0,40,"",()=>pattern.AccentStep,i=>pattern=pattern with{AccentStep=i},"4 音ごとの先頭に加えるベロシティ");
        }
        Number("強さ",1,127,"",()=>velocity==0?s.DefaultVel:velocity,i=>velocity=i,"ベロシティ");
        var settings=body.Put(new UniformGrid{Columns=2,Margin=new(0,4,0,2)});
        Toggle(settings,"グリッド",()=>snap,()=>snap=!snap);
        Toggle(settings,"配置後に進む",()=>advance,()=>advance=!advance);
        Choice("配置先",()=>["現在のアイテム","新規アイテム"],()=>separate?1:0,i=>separate=i==1);
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Refresh();};
    }
    void Toggle(Panel row,string caption,Func<bool> on,Action press)
    {
        var key=row.Put(Btn(Label(caption,12),()=>{press();Refresh();},caption,double.NaN,25,Edge),margin:1);
        key.Padding=new(0);
        sync.Add(()=>StyleKey(key,on()));
    }
    void StyleKey(Button b,bool on){Mark(b,on,tint);if(!on)b.Background=B("#373B40");}
    void Choice(string label,Func<string[]> values,Func<int> get,Action<int> set)
    {
        var row=body.Put(new DockPanel{Height=29});row.Put(Label(label,12,Muted)).Width=72;
        var button=row.Put(UI.Drop("",()=>MenuOf(values().Select<string,(string,string,Action?)>((v,i)=>
            (v,i==get()?"✓":"",()=>{set(i);Refresh();})).ToArray()),label+"を選択"));
        button.Height=25;button.Background=B(Field);button.Padding=new(6,0,4,0);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var content=new DockPanel();content.Put(Glyph("\uE70D",10),Dock.Right);var text=content.Put(Label("",12));
        button.Content=content;
        sync.Add(()=>{text.Text=values().ElementAtOrDefault(get())??"";row.Visibility=selected&&label is "種類" or "音域" or "転回"?Visibility.Collapsed:Visibility.Visible;});
    }
    void Number(string name,int low,int high,string unit,Func<int> get,Action<int> set,string tip)
    {
        var row=body.Put(new DockPanel{Height=29,ToolTip=tip});
        row.Put(Label(name,12,Muted)).Width=72;
        void Shift(int delta){set(Math.Clamp(get()+delta,low,high));Refresh();}
        row.Put(Btn("−",()=>Shift(-1),"1 下げる",28,24,Edge));
        row.Put(Btn("＋",()=>Shift(1),"1 上げる",28,24,Edge),Dock.Right);
        var value=row.Put(Btn("",()=>{if(s.HarmonyNumber(name,get(),low,high) is int n){set(n);Refresh();}},"数値を入力",double.NaN,24,Field),margin:2);
        value.PreviewMouseWheel+=(_,e)=>{Shift(Math.Sign(e.Delta));e.Handled=true;};
        sync.Add(()=>value.Content=get()+unit);
    }
    internal void Refresh()
    {
        foreach(var paint in sync)paint();
        for(int i=0;i<12;i++){StyleKey(roots[i],i==chord.Root);StyleKey(kinds[i],i==chord.Type);}
        ((Panel)roots[0].Parent).Visibility=((Panel)kinds[0].Parent).Visibility=selected?Visibility.Collapsed:Visibility.Visible;
        var pitches=selected?s.Selected.Select(n=>n.Pitch).Distinct().Order().ToArray():chord.Keys();
        name=selected?"選択音":chord.Symbol;
        int start=At(s.PositionTick),beat=s.Song.MeasureAt(start).Pulse;
        duration=new[]{s.Song.BarSpan(start,1),s.Song.BarSpan(start,2),s.Song.BarSpan(start,4),beat*4,beat*3,beat*2,beat,beat/2,s.LengthTicks}[length];
        int vel=velocity==0?s.DefaultVel:velocity;
        steps=arp?pattern.Generate(pitches,duration,vel):pitches.Select(k=>new Note{Pitch=k,Velocity=vel,Length=duration}).ToList();
        if(arp)name+="  "+ArpSettings.Label(pattern.Step);
        title.Text=name;
        string keys=string.Join("  ",pitches.Take(10).Select(k=>KeyName(k)))+(pitches.Length>10?" …":"");
        info.Text=steps.Count==0?(selected&&pitches.Length==0?"元にするノートを選択してください。":"最高音が範囲を超えます。音域を下げてください。"):
            keys+"　｜　"+steps.Count+" 音";
        if(!separate&&!s.MelodyItem)info.Text="楽器を選ぶか、配置先を「新規アイテム」にしてください。";
        preview.IsEnabled=steps.Count!=0;
        display.Notes=steps;display.Span=duration;display.InvalidateVisual();
        Position(s.PositionTick);
    }
    internal void Position(int tick)
    {
        int at=At(tick);
        where.Text=s.Song.Position(at);where.ToolTip="配置位置　"+where.Text;
        place.IsEnabled=steps.Count!=0&&(s.MelodyItem||separate)&&at+duration<=s.Song.Limit;
    }
    internal void TransportPreview(bool on)=>preview.Content=on?"□ 停止":"▷ 試聴";
    void Insert()
    {
        Refresh();
        if(s.Audio.PreviewSound==Synth.HarmonyPreview)s.Audio.StopPreview();
        s.InsertHarmony(steps,At(s.PositionTick),duration,arp?name+" アルペジオ":name,advance,separate);
    }
}
public partial class Studio
{
    internal int? HarmonyNumber(string title,int value,int min,int max)=>Number(title,value,min,max);
}
