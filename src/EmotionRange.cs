using static System.Math;
namespace OtoRoom;

// Every syllable gets an exact time window on its phrase. Holds, periodic
// waves and random movement must retain their timing through a clipped edge.
public sealed record EmotionRange(double From,double To)
{
    internal bool Valid=>From>=0&&To<=1&&To>From;
    internal double Time(double phase)=>phase<=0?From:phase>=1?To:From+phase*(To-From);
}
public sealed partial class EmotionCurve
{
    internal EmotionCurve Section(double from,double to)
    {
        if(from<=0&&to>=1)return this;
        if(Range is {} window){from=window.Time(from);to=window.Time(to);}
        return new(Low,High,Points,new(from,to));
    }
    internal static EmotionCurve? Joined(Song song,Note[] selected)
    {
        if(selected.Length<2)return null;
        var ordered=selected.Where(VocalHarmony.Melody).ToArray();
        if(ordered.Length<2||ordered[0].Emotion is not {Range:not null} first)return null;
        int begin=song.Frame(ordered.Min(n=>n.Tick)),length=song.Frame(ordered.Max(n=>n.End))-begin;
        if(length<=0)return null;
        foreach(var n in ordered){
            if(n.Emotion is not {Range:{} range} part||part.Low!=first.Low||part.High!=first.High||
                Abs(range.From-(song.Frame(n.Tick)-begin)/(double)length)>1e-10||
                Abs(range.To-(song.Frame(n.End)-begin)/(double)length)>1e-10||
                !part.Points.SequenceEqual(first.Points))return null;
        }
        return new(first.Low,first.High,first.Points);
    }
    // Approximation is needed only for local handles on an isolated note.
    // The engine plays the original until one of these handles is edited.
    IReadOnlyList<MotionPoint>? handles;
    internal IReadOnlyList<MotionPoint> Handles=>Range==null?Points:handles??=LocalHandles();
    IReadOnlyList<MotionPoint> LocalHandles()
    {
        var range=Range!;
        int Value(int x)=>(int)Round(Weight(x*.001)*100);
        var points=new SortedSet<int>{0,1000};
        foreach(var key in Points){
            double local=(key.Tick-range.From*1000)/(range.To-range.From);
            if(local>=1&&local<=999&&points.Count<MaxPoints)points.Add((int)Round(local));
        }
        var values=new int[1001];
        for(int i=0;i<=1000;i++)values[i]=Value(i);
        if(points.Count==2&&values.All(v=>v==values[0]))return Array.AsReadOnly<MotionPoint>([new(0,values[0])]);
        var gaps=new PriorityQueue<(int Left,int At,int Right),double>();
        void Split(int left,int right)
        {
            if(right-left<=1)return;
            double worst=.99;int pivot=-1;
            for(int k=left+1;k<right;k++){
                double error=Abs(values[k]-values[left]-(values[right]-values[left])*(double)(k-left)/(right-left));
                if(error>worst){pivot=k;worst=error;}
            }
            if(pivot>=0)gaps.Enqueue((left,pivot,right),-worst);
        }
        int prev=0;
        foreach(var x in points){Split(prev,x);prev=x;}
        while(points.Count<MaxPoints&&gaps.TryDequeue(out var gap,out _)){
            points.Add(gap.At);
            Split(gap.Left,gap.At);Split(gap.At,gap.Right);
        }
        return Array.AsReadOnly(points.Select(x=>new MotionPoint(x,values[x])).ToArray());
    }
}
