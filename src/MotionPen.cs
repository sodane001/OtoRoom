using static System.Math;
namespace OtoRoom;

// A stroke is provisional until mouse-up. Drawing back over a phrase
// erases the covered samples, in either direction. It never mutates the
// source, so losing capture or pressing Escape requires no undo.
internal sealed class MotionPen(MotionLane source)
{
    readonly SortedList<int,int> samples=[];
    internal int At{get;private set;}
    internal int Count=>samples.Count;
    internal void Trace(int tick,int value)
    {
        if(samples.Count>0&&tick!=At){
            int last=samples.IndexOfKey(At);
            if(tick<At)while(last>0&&samples.Keys[last-1]>tick)samples.RemoveAt(--last);
            else while(last+1<samples.Count&&samples.Keys[last+1]<tick)samples.RemoveAt(last+1);
        }
        At=tick;samples[tick]=value;
    }
    internal MotionLane Result()
    {
        if(Count==0)return source;
        int first=samples.Keys[0],last=samples.Keys[^1];
        var points=new List<MotionPoint>(source.Points.Length+Count);
        foreach(var p in source.Points){
            if(p.Tick>=first)break;
            points.Add(p);
        }
        int head=points.Count;
        // Keep all turns and the pen position. Coalesce straight runs
        // without an approximation that would blur pitch or a low cutoff.
        for(int i=0;i<Count;i++){
            int tick=samples.Keys[i],value=samples.Values[i];
            if(points.Count-head>=2){
                var a=points[^2];var b=points[^1];
                if(b.Tick!=At&&(long)(b.Value-a.Value)*(tick-b.Tick)==(long)(value-b.Value)*(b.Tick-a.Tick))
                    points.RemoveAt(points.Count-1);
            }
            int end=tick==last?source.Index(tick):-1;
            points.Add(end>=0&&source.Points[end].Tick==tick?source.Points[end] with{Value=value}:new(tick,value));
        }
        foreach(var p in source.Points)if(p.Tick>last)points.Add(p);
        return source with{Points=points.ToArray()};
    }
}

// Log rulers keep the low end of a filter or attack control accessible.
// Only the display changes. Values always use the knob's native units and
// automation between the nodes still follows the chosen motion method.
internal readonly record struct MotionAxis(Knob Spec,bool Logarithmic,double Floor=0,double Span=1)
{
    public bool Log=>Logarithmic&&CanLog(Spec);
    internal static bool CanLog(Knob k)=>k.Low>0&&k.High>=k.Low*10&&k.Unit.Trim() is "Hz" or "ms";
    double Scale(double v)=>Log?System.Math.Log(v/Spec.Low)/System.Math.Log((double)Spec.High/Spec.Low):(v-Spec.Low)/(Spec.High-Spec.Low);
    double Unscale(double x)=>Log?Spec.Low*Pow((double)Spec.High/Spec.Low,x):Spec.Low+(Spec.High-Spec.Low)*x;
    internal double Fraction(double value)=>(Scale(Clamp(value,Spec.Low,Spec.High))-Floor)/Span;
    internal int Value(double t)=>(int)Round(Unscale(Clamp(Floor+Span*t,0,1)));
    internal MotionAxis Zoom(double cursor,double factor)
    {
        var center=Clamp(cursor,0,1);
        double size=Clamp(Span*factor,Min(1,Max(.01,4d/(Spec.High-Spec.Low))),1);
        double floor=Clamp(Floor+center*(Span-size),0,1-size);
        if(Unscale(floor+size)-Unscale(floor)<2)return this;
        return this with{Floor=floor,Span=size};
    }
    internal IEnumerable<int> Marks(int rows)
    {
        if(Log&&Span>.55){
            // Use 1-2-5 decade marks in display units, including sub-Hz dials.
            int low=Value(0),high=Value(1);
            yield return low;
            double lower=low*Spec.Scale,prev=Fraction(low);
            for(double power=Pow(10,System.Math.Floor(Log10(lower)));power<high*Spec.Scale;power*=10){
                foreach(double unit in new[]{1d,2d,5d}){
                    int v=(int)Round(power*unit/Spec.Scale);
                    double u=Fraction(v);
                    if(u-prev<.4/rows||u>1-.4/rows)continue;
                    yield return v;prev=u;
                }
            }
            yield return high;yield break;
        }
        int last=int.MinValue;
        for(int i=0;i<=rows;i++){
            int v=Value(i/(double)rows);
            if(v!=last)yield return v;
            last=v;
        }
    }
}
