using static OtoRoom.ToolsUI;
using static System.Math;
namespace OtoRoom;

internal sealed class TempoRampPanel:StackPanel
{
    internal sealed class PositionRow:StackPanel
    {
        readonly Song song;
        internal readonly ValueBox Bar,BeatIndex,Sub,Bpm;
        readonly TextBlock meter;
        internal int Tick{
            get{
                var measure=song.Clock.Bar(Bar.Value-1);
                return measure.Start+(BeatIndex.Value-1)*measure.Pulse+Sub.Value;
            }
        }
        internal PositionRow(Song score,string title,int tick,int bpm,Action changed)
        {
            song=score;Orientation=Orientation.Horizontal;Margin=new(0,3,0,2);
            var m=song.MeasureAt(tick);
            int offset=tick-m.Start;
            this.Put(Label(title,12,Accent,true),margin:4).Width=38;
            Bar=this.Put(new ValueBox(1,MaxBars,m.Index+1,63,"小節番号"),margin:2);
            this.Put(Label("小節",11,Muted),margin:3);
            BeatIndex=this.Put(new ValueBox(1,m.Numerator,1+offset/m.Pulse,54,"拍番号"),margin:2);
            this.Put(Label("拍",11,Muted),margin:3);
            Sub=this.Put(new ValueBox(0,m.Pulse-1,offset%m.Pulse,59,"拍の先頭からの位置。四分音符は 96 tick"),margin:2);
            this.Put(Label("tick",11,Muted),margin:3);
            meter=this.Put(Label("",12,"#FFCA79",true),margin:7);meter.Width=57;
            Bpm=this.Put(new ValueBox(30,300,bpm,70),margin:3);
            this.Put(Label("BPM",11,Muted),margin:4);
            void SetLimits(){
                var bar=song.Clock.Bar(Bar.Value-1);
                BeatIndex.MaxValue=(bar.Length-1)/bar.Pulse+1;
                BeatIndex.Value=BeatIndex.Value;
                Sub.MaxValue=Min(bar.Pulse-1,bar.Length-(BeatIndex.Value-1)*bar.Pulse-1);
                Sub.Value=Sub.Value;meter.Text=bar.Signature;
            }
            SetLimits();
            Bar.Edited+=_=>{SetLimits();changed();};
            BeatIndex.Edited+=_=>{SetLimits();changed();};
            Sub.Edited+=_=>changed();Bpm.Edited+=_=>changed();
        }
        internal bool Accept()=>Bar.Accept()&&BeatIndex.Accept()&&Sub.Accept()&&Bpm.Accept();
    }
    readonly Song song;
    internal readonly PositionRow Opening,Ending;
    readonly RampPlot graph;
    readonly TextBlock summary,note;
    readonly Button shape,step;
    readonly StackPanel controls;
    internal readonly CheckBox Clear;
    MotionKind mode;
    int unit;
    internal TempoRamp Request{
        get{
            if(Clear.IsChecked!=true)return new(Opening.Tick,Ending.Tick,Opening.Bpm.Value,Ending.Bpm.Value,mode,unit);
            int restore=song.TempoAt(Max(0,Opening.Tick-1));
            return new(Opening.Tick,Ending.Tick,restore,restore,Clear:true);
        }
    }
    internal TempoRampPanel(Song source,TempoRamp ramp)
    {
        song=source;mode=ramp.Shape;unit=ramp.Unit;
        var header=this.Put(new DockPanel{Margin=new(3,0,4,5)});
        Clear=header.Put(Check("区間内の BPM 変更を解除",false,_=>Refresh(),"この区間内だけ、拍子を残して BPM の変更点をまとめて削除します。"),Dock.Right);
        header.Put(Label("テンポを徐々に変更",16,Ink,true));
        this.Put(Note("開始と終了の BPM を指定します。拍子はそのまま、区間内のテンポを置き換えます。"));
        Opening=this.Put(new PositionRow(song,"開始",ramp.Start,ramp.From,Refresh));
        Ending=this.Put(new PositionRow(song,"終了",ramp.End,ramp.To,Refresh));
        var line=controls=this.Put(Row());line.Margin=new(1,9,1,7);
        line.Put(Label("変化",12,Muted),margin:4);
        shape=line.Put(Picker(138,()=>ToolsUI.List(TempoRamp.Shapes,v=>Motion.Methods[(int)v],mode,k=>{mode=k;Refresh();})),margin:2);
        line.Put(Label("間隔",12,Muted),margin:6);
        step=line.Put(Picker(142,()=>ToolsUI.List(Enumerable.Range(0,TempoRamp.Steps.Length),i=>TempoRamp.Steps[i],unit,i=>{unit=i;Refresh();})),margin:2);
        line.Put(Btn("BPM を反転",()=>{(Opening.Bpm.Value,Ending.Bpm.Value)=(Ending.Bpm.Value,Opening.Bpm.Value);Refresh();},"開始と終了の値を入れ替えます。",94,25,Edge),margin:6);
        graph=this.Put(new RampPlot{Height=145,Margin=new(3,2,3,1)});
        summary=this.Put(Label("",12,Accent,true));summary.Margin=new(4,8,3,2);
        note=this.Put(Note(""));Refresh();
    }
    void Refresh()
    {
        Name(shape,Motion.Methods[(int)mode]);Name(step,TempoRamp.Steps[unit]);
        var r=Request;
        controls.IsEnabled=Opening.Bpm.IsEnabled=Ending.Bpm.IsEnabled=!r.Clear;
        controls.Opacity=Opening.Bpm.Opacity=Ending.Bpm.Opacity=r.Clear?.48:1;
        try{
            var next=r.Build(song);
            graph.Set(song,next,r);
            double Seconds(Song s)=>s.FrameSpan(r.Start,r.End)/(double)Synth.Rate;
            var old=song.Changes.Count(p=>p.Tick>=r.Start&&p.Tick<=r.End&&p.Bpm!=null);
            var add=next.Changes.Count(p=>p.Tick>=r.Start&&p.Tick<=r.End&&p.Bpm!=null);
            string direction=r.Clear?"BPM 変更を解除":r.To>r.From?"だんだん速く":r.To<r.From?"だんだん遅く":"一定のテンポ";
            string tempo=r.Clear?r.From.ToString():$"{r.From} → {r.To}";
            summary.Foreground=B(Accent);summary.Text=$"{direction}　{tempo} BPM　　 区間の長さ　{Seconds(song):0.00} 秒 → {Seconds(next):0.00} 秒";
            note.Text=$"灰色が変更前、緑が変更後です。区間内の BPM 変更点は {old} 個から {add} 個になります。終了時の BPM は次の変更点まで続きます。Ctrl + Z でまとめて戻せます。";
            if(r.Clear)note.Text=$"開始と終了を含む {old} 個の BPM 変更点を削除します。拍子の指定と曲頭の BPM は残し、次の変更点まで {r.From} BPM で演奏します。Ctrl + Z でまとめて戻せます。";
        }catch(InvalidDataException ex){
            graph.Set(null,null,null);summary.Text=ex.Message;summary.Foreground=B(Hot);note.Text="開始・終了の小節や拍を確認してください。";
        }
    }
    internal bool Accept()=>Opening.Accept()&&Ending.Accept()&&Opening.Tick<Ending.Tick;
    sealed class RampPlot:FrameworkElement
    {
        Song? current,after;
        TempoRamp? range;
        public void Set(Song? score,Song? result,TempoRamp? r){current=score;after=result;range=r;InvalidateVisual();}
        protected override void OnRender(DrawingContext d)
        {
            double w=ActualWidth,h=ActualHeight;
            d.Rect(Field,0,0,w,h);if(w<110||h<50||current==null||after==null||range is not {} r)return;
            const int left=42,top=12;
            double right=w-15,bottom=h-24;
            int low=Min(r.From,r.To),high=Max(r.From,r.To);
            void Fit(int bpm){low=Min(low,bpm);high=Max(high,bpm);}
            Fit(current.TempoAt(r.Start));
            foreach(var c in current.Changes)if(c.Tick>r.Start&&c.Tick<=r.End&&c.Bpm!=null)Fit(c.Bpm.Value);
            int space=Max(3,(high-low)/7);low=Max(30,low-space);high=Min(300,high+space);
            double X(int t)=>left+(t-r.Start)*(right-left)/(r.End-r.Start);
            double Y(int bpm)=>top+(high-bpm)*(bottom-top)/(high-low);
            foreach(int bpm in new[]{low,(low+high)/2,high}){
                d.Rect(Edge,left,Y(bpm),right-left,1);d.Txt(bpm.ToString(),6,Y(bpm),11,Muted,false,Mono);
            }
            int start=current.MeasureAt(r.Start).Index+1;
            double last=left;
            for(int i=start;i<MaxBars;i++){
                int tick=current.Clock.BarStart(i);
                if(tick>=r.End)break;
                double x=X(tick);
                if(x<last+16)continue;
                d.Rect("#343C41",x,top,1,bottom-top);last=x;
            }
            void Trace(Song song,string color,double size){
                var pen=new Pen(B(color),size);double x0=left,y0=Y(song.TempoAt(r.Start));
                foreach(var p in song.Changes){
                    if(p.Tick<=r.Start||p.Bpm is not {} tempo)continue;
                    if(p.Tick>r.End)break;
                    double x=X(p.Tick),y=Y(tempo);
                    ToolsUI.Line(d,pen,x0,y0,x,y0);ToolsUI.Line(d,pen,x,y0,x,y);
                    x0=x;y0=y;
                }
                ToolsUI.Line(d,pen,x0,y0,right,y0);
            }
            Trace(current,"#84939C",1.25);Trace(after,Accent,2);
            d.DrawEllipse(B(Accent),null,new(left,Y(r.From)),4,4);
            d.DrawEllipse(B(Accent),null,new(right,Y(r.To)),4,4);
            d.Txt(current.Position(r.Start),left,h-11,11,Ink,false,Mono);
            d.Txt(current.Position(r.End),Max(left,right-92),h-11,11,Ink,false,Mono);
        }
    }
}
