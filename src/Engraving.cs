namespace OtoRoom;

public sealed partial class ScoreSurface
{
    readonly record struct Value(int Ticks,int Shape,bool Dot=false,bool Triplet=false);
    static readonly Value[] values=[
        new(576,0,true),new(384,0),new(288,1,true),new(192,1),new(144,2,true),new(96,2),
        new(72,3,true),new(64,2,false,true),new(48,3),new(36,4,true),new(32,3,false,true),
        new(24,4),new(18,5,true),new(16,4,false,true),new(12,5),new(6,6)];
    static Value Closest(int ticks)=>values.MinBy(v=>Math.Abs(ticks-v.Ticks));
    static void Ledger(DrawingContext d,StaffBar m,int step,double x)
    {
        for(int k=m.BottomStep-2;k>=step;k-=2)d.Rect(Print,x-m.Space*.94,m.Y(k)-.55,m.Space*1.88,1.1);
        for(int k=m.BottomStep+10;k<=step;k+=2)d.Rect(Print,x-m.Space*.94,m.Y(k)-.55,m.Space*1.88,1.1);
    }
    static void Rest(DrawingContext d,StaffBar m,int start,int length,bool complete=false)
    {
        double sp=m.Space;
        if(complete){Draw(d,0xE4E3,m.Bounds.Left+m.Bounds.Width*.5,m.Mid-sp,sp);return;}
        if(length<10)return;
        int used=0;
        for(int i=0;i<6&&length-used>=10;i++)
        {
            Value v=values.First(v=>!v.Triplet&&v.Ticks<=length-used+3);
            double x=m.X(start+used);
            Draw(d,0xE4E3+v.Shape,x,m.Mid-(v.Shape==0?sp:0),sp,Quiet);
            if(v.Dot)d.DrawEllipse(B(Quiet),null,new(x+sp,m.Mid-sp*.5),sp*.15,sp*.15);
            used+=v.Ticks;
        }
    }
    record Chord(int Tick,Note[] Notes,Value Value,double X,double High,double Low)
    {
        public int Flags=>Math.Max(0,Value.Shape-2);
        public double StemX,StemStart,StemEnd;
        public bool Up;
        public string Ink=Print;
    }
    void PaintMeasure(DrawingContext d,StaffBar m)
    {
        double sp=m.Space;
        int begin=m.Start,end=begin+m.Bar;
        var groups=T.Notes.Where(n=>n.Tick<end&&n.End>begin&&m.Accept(n.Pitch))
            .GroupBy(n=>Math.Max(n.Tick,begin)).OrderBy(g=>g.Key);
        var events=new List<Chord>();int until=begin;
        foreach(var group in groups)
        {
            int tick=group.Key;
            var notes=group.OrderBy(n=>Step(n,m.Drums)).ToArray();
            int duration=notes.Max(n=>Math.Min(end,n.End))-tick;
            var value=Closest(duration);
            if(tick>until)Rest(d,m,until,tick-until);
            until=Math.Max(until,tick+Math.Max(duration,value.Ticks));
            double high=m.Y(Step(notes[^1],m.Drums)),low=m.Y(Step(notes[0],m.Drums));
            events.Add(new(tick,notes,value,m.X(tick),high,low));
        }
        if(events.Count==0){Rest(d,m,begin,m.Bar,true);return;}
        if(until<end)Rest(d,m,until,end-until);
        var meter=Song.MeasureAt(begin);
        int beat=meter.Denominator==8&&meter.Numerator>=6&&meter.Numerator%3==0?meter.Pulse*3:Math.Max(meter.Pulse,Beat);
        var alterations=new Dictionary<int,int>();
        for(int i=0;i<events.Count;)
        {
            int stop=i+1;
            if(events[i].Flags>0)
                while(stop<events.Count&&events[stop].Flags>0&&(events[stop].Tick-begin)/beat==(events[i].Tick-begin)/beat&&
                    events[stop].Tick<=events[stop-1].Tick+events[stop-1].Value.Ticks+4)stop++;
            var run=events.GetRange(i,stop-i);
            bool joined=run.Count>=2;
            bool up=run.Average(c=>(c.High+c.Low)*.5)>m.Mid+.01;
            foreach(var c in run)
            {
                c.Up=up;
                c.StemX=c.X+(up?1:-1)*sp*.54;
                c.StemStart=up?c.Low:c.High;
                c.StemEnd=up?Math.Min(m.Mid,c.High-(3.35+.5*Math.Max(0,c.Flags-2))*sp):Math.Max(m.Mid,c.Low+(3.35+.5*Math.Max(0,c.Flags-2))*sp);
                if(c.Notes.All(n=>s.Selected.Contains(n)))c.Ink=Blue;
                Heads(d,m,c,alterations);
            }
            if(joined)Beam(d,run,sp);
            foreach(var c in run)
            {
                if(c.Value.Shape==0)continue;
                d.Rect(c.Ink,c.StemX-sp*.06,Math.Min(c.StemStart,c.StemEnd),sp*.12,Math.Abs(c.StemStart-c.StemEnd));
                if(!joined&&c.Flags>0)Draw(d,0xE240+(c.Flags-1)*2+(up?0:1),c.StemX-sp*.06,c.StemEnd,sp,c.Ink,false);
            }
            if(run.Any(g=>g.Value.Triplet))
                d.Txt("3",(run[0].X+run[^1].X)*.5-3,up?run.Min(c=>c.StemEnd)-.9*sp:run.Max(c=>c.StemEnd)+.9*sp,sp*1.17,Print,true);
            i=stop;
        }
    }
    void Heads(DrawingContext d,StaffBar m,Chord c,Dictionary<int,int> edits)
    {
        double sp=m.Space;
        int last=int.MinValue;bool shift=false;int lastAcc=int.MinValue;
        foreach(var n in c.Notes)
        {
            int step=Step(n,m.Drums),alteration=n.Pitch-Natural(step);
            shift=step-1==last&&!shift;last=step;
            double y=m.Y(step),x=c.X+(shift?(c.Up?1:-1)*1.08*sp:0);
            var v=Closest(Math.Min(n.End,m.Start+m.Bar)-c.Tick);
            string ink=s.Selected.Contains(n)?Blue:Print;
            if(!m.Drums&&edits.GetValueOrDefault(step)!=alteration)
            {
                int code=alteration switch{1=>0xE262,-1=>0xE260,_=>0xE261};
                double offset=lastAcc!=int.MinValue&&step-lastAcc<5?2.17:1.15;
                Draw(d,code,Math.Min(x,c.X)-offset*sp,y,sp,ink);
                edits[step]=alteration;
                lastAcc=offset>2?int.MinValue:step;
            }
            Ledger(d,m,step,x);
            int shape=m.Drums&&n.Pitch is 42 or 46 or 49 or 51?0xE0A9:v.Shape switch{0=>0xE0A2,1=>0xE0A3,_=>0xE0A4};
            if(ink==Blue)d.DrawEllipse(B("#221863D8"),null,new(x,y),sp*1.08,sp*.87);
            Draw(d,shape,x,y,sp,ink);
            heads.Add((n,new Point(x,y),Math.Max(4,sp*.68)));
            if(v.Dot)d.DrawEllipse(B(ink),null,new(x+sp*.97,y-((step-m.BottomStep)%2==0?sp*.5:0)),sp*.16,sp*.16);
            double dir=c.Up?1:-1;
            if(n.End>m.Start+m.Bar)Tie(d,x+sp*.58,m.Bounds.Right-.22*sp,y+dir*.55*sp,sp*dir,ink);
            if(n.Tick<c.Tick)Tie(d,m.Bounds.Left+.13*sp,x-sp*.51,y+dir*.55*sp,sp*dir,ink);
        }
    }
    static void Tie(DrawingContext d,double x,double right,double y,double height,string ink)
    {
        if(right-x<4)return;
        var arc=new StreamGeometry();
        using(var ctx=arc.Open())
        {
            var middle=(x+right)/2;
            ctx.BeginFigure(new(x,y),true,true);
            ctx.QuadraticBezierTo(new(middle,y+height*1.21),new(right,y),true,false);
            ctx.QuadraticBezierTo(new(middle,y+height*.81),new(x,y),true,false);
        }
        arc.Freeze();d.DrawGeometry(B(ink),null,arc);
    }
    static void Beam(DrawingContext d,List<Chord> group,double sp)
    {
        var a=group[0];var b=group[^1];double width=b.StemX-a.StemX;
        if(width<=0)return;
        double slope=Math.Clamp((b.StemEnd-a.StemEnd)*.35,-sp,sp)/width;
        double Line(Chord c)=>c.StemEnd-(c.StemX-a.StemX)*slope;
        double start=a.Up?group.Min(Line):group.Max(Line);
        foreach(var c in group)c.StemEnd=start+(c.StemX-a.StemX)*slope;
        string color=group.All(c=>c.Ink==Blue)?Blue:Print;
        for(int i=0;i<group.Count;i++)
        {
            var c=group[i];
            for(int k=0;k<c.Flags;k++)
            {
                double dx;
                if(i+1<group.Count&&group[i+1].Flags>k)dx=group[i+1].StemX-c.StemX;
                else if(i>0&&group[i-1].Flags>k)continue;
                else dx=(i==0?1:-1)*sp*.84;
                double x=c.StemX,y=c.StemEnd+(a.Up?1:-1)*k*.75*sp,thick=(a.Up?1:-1)*sp*.47;
                var beam=new StreamGeometry();
                using(var ctx=beam.Open())
                {
                    ctx.BeginFigure(new(x,y),true,true);
                    ctx.LineTo(new(x+dx,y+slope*dx),true,false);
                    ctx.LineTo(new(x+dx,y+slope*dx+thick),true,false);
                    ctx.LineTo(new(x,y+thick),true,false);
                }
                beam.Freeze();d.DrawGeometry(B(color),null,beam);
            }
        }
    }
}
