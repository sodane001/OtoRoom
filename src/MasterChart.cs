using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

// Time on the graph is audible time, including the two-second export tail.
// Convert to score ticks only at the pointer and on marker display.
internal sealed class MasterChart:FrameworkElement
{
    readonly Studio studio;
    MasterTrace? trace;
    MasterReading reading;
    DrawingGroup? artwork;
    const double From=42,Top=34;
    const string Orange="#FDC176",Blue="#83B6FA",Green="#70E0C7";
    double Inside=>ActualWidth-From-13;
    double Depth=>ActualHeight-Top-24;
    int target=-14,hover=-1,playhead=-1;
    internal MasterChart(Studio s)
    {
        studio=s;
        Cursor=Cursors.Cross;Focusable=true;
        Margin=new(6,3,6,6);ClipToBounds=true;
        SizeChanged+=(_,_)=>Rebuild();
        MouseMove+=(_,a)=>{hover=At(a.GetPosition(this).X);InvalidateVisual();};
        MouseLeave+=(_,_)=>{hover=-1;InvalidateVisual();};
        MouseLeftButtonDown+=(_,a)=>{
            int at=At(a.GetPosition(this).X);
            if(at>=0)studio.Seek(Tick(at));
            a.Handled=true;
        };
        ToolTip="横軸は秒、縦軸はレベルです。緑は短い音の強さ、青は 3 秒間の平均、橙はサンプルピークです。クリックして移動できます。";
        System.Windows.Automation.AutomationProperties.SetName(this,"マスター出力の時間変化");
    }
    internal int Tick(int frame)=>Clamp(studio.Song.Clock.FloorTick(frame),0,studio.Song.Duration);
    int At(double x)=>trace==null||Inside<=0?-1:Clamp((int)Round(Clamp((x-From)/Inside,0,1)*trace.Frames),0,trace.Frames);
    void Rebuild(){artwork=null;InvalidateVisual();}
    internal void Set(MasterReading result,int goal)
    {
        if(trace==result.Trace&&target==goal)return;
        trace=result.Trace;target=goal;reading=result;hover=-1;
        playhead=studio.PositionTick;Rebuild();
    }
    internal void UpdatePosition()
    {
        if(playhead==studio.PositionTick)return;
        playhead=studio.PositionTick;InvalidateVisual();
    }
    static string Time(int frame)
    {
        double sec=frame/(double)Synth.Rate;return $"{(int)(sec/60):00}:{sec%60:00.0}";
    }
    double X(int frame)=>From+Inside*Clamp(frame/(double)Max(1,trace!.Frames),0,1);
    double Y(double db)=>Top+Depth*Clamp(-db/48,0,1);
    DrawingGroup MakeGrid()
    {
        var graph=new DrawingGroup();
        using(var d=graph.Open()){
            var points=trace!.Points;int n=points.Length;
            double left=From,width=Inside,h=Depth,bottom=Top+h;
            d.Rect(Field,0,0,ActualWidth,ActualHeight);
            d.Rect("#191D21",left,Top,width,h);
            for(int i=0;i<=8;i++){
                double y=Y(-6*i);
                d.Rect("#30383E",left,y,width,1);
                if(i%2==0||h>=150)d.Txt((-6*i).ToString(),10,y,11,Muted,false,Mono);
            }
            int slots=Max(2,(int)(width/94));
            for(int i=0;i<=slots;i++){
                int time=(int)Round(trace.Frames*(i/(double)slots));double x=X(time);
                d.Rect("#323D45",x,Top,1,h);
                d.Txt(Time(time),Min(ActualWidth-57,x-19),bottom+11,10.5,Muted,false,Mono);
            }
            int cutoff=studio.Song.Frame(studio.Song.Duration);
            if(cutoff<trace.Frames){
                double tail=X(cutoff);d.Rect("#202B3339",tail,Top,From+width-tail,h);
                if(From+width-tail>46)d.Txt("余韻",tail+6,Top+11,10.5,Muted);
            }
            double lastMark=-1000;
            foreach(var m in studio.Song.Markers.OrderBy(x=>x.Tick)){
                double x=X(studio.Song.Frame(m.Tick));
                if(x-lastMark<58||x+30>ActualWidth)continue;
                lastMark=x;d.Rect(Alpha(m.Color,"77"),x,Top,1.1,h);d.Txt(m.Name,x+4,bottom-10,10.5,m.Color,false,null,Min(110,ActualWidth-x-5));
            }
            int count=Clamp((int)Ceiling(width),1,n);var level=new Point[count];
            var average=new Point[count];var peak=new Point[count];
            for(int k=0;k<count;k++){
                int first=(int)((long)k*n/count),until=(int)((long)(k+1)*n/count);
                double max=-120,energy=0,slow=0;
                for(int j=first;j<until;j++){
                    max=Max(max,points[j].Peak);
                    energy+=points[j].Momentary;slow+=points[j].Short;
                }
                double x=left+width*(k+.5)/count;
                level[k]=new(x,Y(energy/(until-first)));
                average[k]=new(x,Y(slow/(until-first)));
                peak[k]=new(x,Y(max));
            }
            void Curve(Point[] data,string color,double thick,bool fill=false){
                var geo=new StreamGeometry();
                using(var draw=geo.Open()){
                    draw.BeginFigure(new(left,data[0].Y),fill,fill);
                    draw.PolyLineTo(data,true,true);
                    draw.LineTo(new(left+width,data[^1].Y),true,false);
                    if(fill){
                        draw.LineTo(new(left+width,bottom),false,false);
                        draw.LineTo(new(left,bottom),false,false);
                    }
                }
                geo.Freeze();
                d.DrawGeometry(fill?B(Alpha(color,"21")):null,new Pen(B(color),thick),geo);
            }
            Curve(level,Green,1.5,true);Curve(average,Blue,1.5);Curve(peak,Orange,1.1);
            double line=Y(target);
            var guide=new Pen(B("#BAABC1C8"),1){DashStyle=DashStyles.Dash};
            ToolsUI.Line(d,guide,left,line,left+width,line);
            d.Rect("#D1232C33",left+width-45,line-8,45,16);
            d.Txt($"目標 {target}",left+width-43,line,10,Ink);
            double tp=X(reading.PeakFrame);
            d.Rect(Alpha(Orange,"99"),tp,Top,1,h);
            d.DrawEllipse(B(Orange),null,new(tp,Y(reading.TruePeak)),3.5,3.5);
            d.Txt("400 ms",8,14,11,Green,true);d.Txt("3 秒",64,14,11,Blue,true);d.Txt("ピーク",103,14,11,Orange,true);
        }
        graph.Freeze();return graph;
    }
    protected override void OnRender(DrawingContext d)
    {
        if(trace==null||trace.Points.Length==0||Inside<80||Depth<32)return;
        d.DrawDrawing(artwork??=MakeGrid());
        int active=studio.Song.Frame(playhead);
        d.Rect(Hot,X(active),Top,1.4,Depth);
        int t=hover>=0?hover:active;
        var point=trace.Points[Min(trace.Points.Length-1,t/MasterTrace.Step)];
        if(hover>=0)d.Rect("#C5E6EAEF",X(t),Top,1,Depth);
        string stats=ActualWidth>=570?
            $"{Time(t)}    {studio.Song.Position(Tick(t))}　   {MasterReading.Text(point.Momentary)} LUFS　・　{MasterReading.Text(point.Short)} LUFS　・　{MasterReading.Text(point.Peak)} dBFS":
            $"{Time(t)}  {MasterReading.Text(point.Momentary)} LUFS";
        d.Txt(stats,160,14,11.5,Ink,false,Mono,ActualWidth-166);
    }
}
