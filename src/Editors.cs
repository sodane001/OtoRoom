namespace OtoRoom;

public abstract class Board(Studio studio):FrameworkElement
{
    protected Studio S=studio;
    protected Song Song=>S.Song;
    protected int Bar=>Song.Bar;
    protected int Limit=>Song.Limit;
    protected int Pulse=>Song.Pulse;
    protected Track T=>S.Current;
    protected abstract double Gutter {get;}
    protected const int Ruler=25;
    protected double W=>ActualWidth;
    protected double H=>ActualHeight-12;
    protected abstract double Scale {get;}
    protected double Pixels=>Math.Max(.01,Scale/Bar);
    protected double X(double tick)=>Gutter+(tick-Start)*Pixels;
    protected int Time(double x)=>(int)Math.Round((x-Gutter)/Pixels+Start);
    protected int Last=>Math.Min(Song.Duration,Time(W));
    protected int MaxStart=>Math.Max(0,Song.Duration-(int)((W-Gutter)/Pixels));
    public int Start;
    protected bool Panning;
    Point panAt;int origin;
    protected abstract void Paint(DrawingContext d);
    protected abstract void Scroll(int steps);
    public abstract void Zoom(int steps);
    long manualUntil;
    public void ResumeFollow()=>manualUntil=0;
    protected void ManualScroll(){if(S.Audio.Playing)manualUntil=Environment.TickCount64+3000;}
    protected virtual void ViewportChanged(){}
    public void Follow(int tick)
    {
        if(S.Audio.Playing&&(IsMouseCaptured||Panning||bar||Environment.TickCount64<manualUntil)){InvalidateVisual();return;}
        if(tick<Start||tick>=Last)Start=Math.Clamp(Song.MeasureAt(tick).Start,0,MaxStart);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        Start=Math.Clamp(Start,0,MaxStart);
        if(W<1||H<1)return;
        d.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        d.Rect(Field,0,0,W,H);
        Paint(d);
        d.Rect("#2E3033",Gutter,0,W-Gutter,Ruler);
        d.PushClip(new RectangleGeometry(new Rect(Gutter,0,Math.Max(0,W-Gutter),H)));
        int every=Scale<30?4:Scale<49?2:1;
        double lastLabel=Gutter-30;
        for(int i=Song.Clock.BarIndex(Start);i<=Math.Min(Song.Bars,Song.Clock.BarIndex(Last)+1);i++)
        {
            var meter=Song.Clock.Bar(i);double x=X(meter.Start);
            if(i%every==0&&x-lastLabel>=23)
            {
                lastLabel=x;d.Rect("#63707D",x,Ruler-7,1,7);
                d.Txt((i+1).ToString(),x+6,12,11,"#C4CCDA",true);
            }
            if(meter.Pulse*Pixels>=9)for(int at=meter.Start+meter.Pulse;at<meter.End;at+=meter.Pulse)d.Rect("#59606B",X(at),Ruler-4,1,4);
        }
        if(this is Arrangement){
            double labelled=Gutter;
            foreach(var m in Song.Markers){
                if(m.Tick<Start||m.Tick>Last)continue;
                double x=Math.Round(X(m.Tick));
                d.Rect(m.Color,x,0,2,Ruler);
                d.Rect(m.Color,x+1,0,6,4);
                // Keep the bar number readable beside section flags at the downbeat.
                int bar=Song.Clock.BarIndex(m.Tick)/every*every;
                double left=Math.Max(x+4,X(Song.Clock.BarStart(bar))+10+7*(bar+1).ToString().Length);
                double right=Math.Min(W,X(Song.Clock.BarStart(bar+every))-2);
                double flagWidth=Math.Min(Math.Min(128,right-left),9+m.Name.Length*11);
                if(left>=labelled&&flagWidth>=21){
                    d.Rect("#FF1B2328",left,1,flagWidth,15);
                    d.Txt(m.Name,left+3,8.5,10,m.Color,true,max:flagWidth-5);
                    labelled=left+flagWidth+3;
                }
            }
        }
        if(Song.Clock.Variable){
            double last=Gutter-60;
            foreach(var c in Song.Changes){
                if(c.Tick<Start)continue;
                if(c.Tick>Last)break;
                double xx=Math.Round(X(c.Tick));
                d.Rect("#EBB96C",xx,Ruler-6,2,6);
                d.Rect("#EBB96C",xx,Ruler-2,7,2);
                if(this is Arrangement&&xx>=last&&Pixels*Beat>=21&&!Song.Markers.Any(m=>Math.Abs(m.Tick-c.Tick)*Pixels<85)){
                    var m=Song.MeasureAt(c.Tick);
                    string value=(c.Bpm is {} bpm?"♩"+bpm:"")+(c.Numerator!=null?" "+m.Signature:"");
                    double begin=xx+(c.Tick==m.Start?13+6*(m.Index+1).ToString().Length:4);
                    double badge=Math.Min(X(m.End)-begin-2,value.Length*7+8);
                    if(badge>value.Length*5+2){
                        d.Rect("#2A2928",begin,3,badge,15);
                        d.Txt(value,begin+3,10,10,"#FFCD82",true,max:badge-4);
                        last=begin+badge+6;
                    }
                }
            }
        }
        double play=Math.Round(X(S.PositionTick));
        d.Rect(Hot,play,0,1.5,H);
        var head=new StreamGeometry();
        using(var c=head.Open()){c.BeginFigure(new(play-5,0),true,true);c.LineTo(new(play+6,0),true,false);c.LineTo(new(play+6,9),true,false);c.LineTo(new(play+.5,15),true,false);c.LineTo(new(play-5,9),true,false);}
        d.DrawGeometry(B(Hot),null,head);
        d.Pop();
        d.Rect(Base,0,H,W,12);
        double width=Math.Max(0,W-Gutter);
        if(MaxStart>0)
        {
            double thumb=Math.Min(width,Math.Max(32,width*width/(Song.Duration*Pixels)));
            d.Rect("#515866",Gutter+(width-thumb)*Start/MaxStart,H+3,thumb,6,3);
        }
        d.Pop();
    }
    void ScrollBar(Point p)
    {
        Start=Math.Clamp((int)((p.X-Gutter)/Math.Max(1,W-Gutter)*Song.Duration-(W-Gutter)/Pixels/2),0,MaxStart);
        InvalidateVisual();
    }
    bool bar,seek;
    int wheelCarry;
    protected virtual bool Empty(Point p)=>false;
    public bool CanSeekAt(Point p)=>p.X>=Gutter&&p.X<=W&&p.Y>=0&&p.Y<H&&(p.Y<Ruler||Empty(p));
    public bool SeekBlank(Point p)
    {
        if(!CanSeekAt(p))return false;
        S.Seek(Time(p.X),this);return true;
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        var p=e.GetPosition(this);Focusable=true;Focus();
        if(e.ChangedButton==MouseButton.Middle){Panning=true;origin=Start;panAt=p;Cursor=Cursors.ScrollWE;}
        else if(e.ChangedButton==MouseButton.Left && p.Y>=H){bar=true;ScrollBar(p);}
        else if(e.ChangedButton==MouseButton.Left && SeekBlank(p)){seek=true;Cursor=Cursors.SizeWE;}
        else {Down(p,e);return;}
        CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p=e.GetPosition(this);
        if(bar)ScrollBar(p);
        else if(seek)S.Seek(Time(p.X),this);
        else if(Panning){Start=Math.Clamp(origin-(int)((p.X-panAt.X)/Pixels),0,MaxStart);InvalidateVisual();}
        else MovePoint(p);
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if(!IsMouseCaptured)return;
        Panning=bar=seek=false;Cursor=Cursors.Arrow;ReleaseMouseCapture();
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){Panning=bar=seek=false;Finish();}
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        wheelCarry+=e.Delta;
        int steps=wheelCarry/120;wheelCarry%=120;
        if(steps!=0)Wheel(steps,Keyboard.Modifiers,e.GetPosition(this));
        e.Handled=true;
    }
    public void Wheel(int n,ModifierKeys mod,Point p)
    {
        if(n==0)return;
        if(mod==ModifierKeys.Control&&this is PianoRoll roll&&roll.AdjustHit(p,n))return;
        if(mod.HasFlag(ModifierKeys.Control))
        {
            int at=Time(p.X);Zoom(n);Start=Math.Clamp(Start+at-Time(p.X),0,MaxStart);
        }
        else if(mod.HasFlag(ModifierKeys.Alt))Scroll(n);
        else
        {
            int visible=Math.Max(1,(int)((W-Gutter)/Pixels));
            int unit=mod.HasFlag(ModifierKeys.Shift)?Math.Max(1,visible/2):S.Prefs.Wheel switch
            {
                1=>S.GridTicks,2=>Song.MeasureAt(Start).Pulse,3=>Song.MeasureAt(Start).Length,4=>Math.Max(1,visible/2),_=>Math.Max(1,visible/8)
            };
            Start=(int)Math.Clamp((long)Start-(long)n*unit,0,MaxStart);
        }
        ManualScroll();ViewportChanged();InvalidateVisual();
    }
    protected virtual void Finish(){}
    protected abstract void Down(Point p,MouseButtonEventArgs e);
    protected virtual void MovePoint(Point p){}
    protected void VerticalLines(DrawingContext d,double height,int gap)
    {
        for(int measure=Song.Clock.BarIndex(Start);Song.Clock.BarStart(measure)<=Last;measure++)
        {
            var m=Song.Clock.Bar(measure);int left=m.Start;
            if(m.Pulse*Pixels>=(this is Arrangement?19:7))
                for(int beat=left+m.Pulse;beat<m.End;beat+=m.Pulse)
                    if(beat>=Start&&beat<Last)d.Rect("#3E4248",Math.Round(X(beat)),Ruler,1,height-Ruler);
            int step=gap<=0?m.Length:gap;
            for(int tick=left;tick<m.End&&tick<=Last;tick+=step)
            {
                if(tick<Start||tick>left&&(tick-left)%m.Pulse==0)continue;
                d.Rect(tick==left?"#555B60":"#303438",Math.Round(X(tick)),Ruler,1,height-Ruler);
            }
        }
        if(X(Song.Duration)<W)d.Rect("#99101217",X(Song.Duration),Ruler,W-X(Song.Duration),height-Ruler);
    }
}

public sealed partial class Arrangement(Studio s):Board(s)
{
    protected override double Gutter=>194;
    protected override bool Empty(Point p)
    {
        int i=first+(int)Math.Floor((p.Y-Ruler)/RowSize);
        if(i<0||i>=Song.Tracks.Count)return true;
        var track=Song.Tracks[i];
        double offset=p.Y-Ruler-(i-first)*RowSize;
        if(offset>=AudioLane(track)&&Hit(p,i)!=null)return false;
        return HitPart(p,i)==null;
    }
    public int DropTime(double x)=>x<Gutter?S.PositionTick:Math.Clamp(Song.GridAt(Time(x),S.GridTicks),0,Song.Duration);
    AudioClip? held,ghost;
    int destination;
    string operation="";
    bool moved;
    Point down;
    double AudioLane(Track t)=>!t.Items.Any(m=>m.Listed)?0:RowSize*.51;
    public int TrackAt(double y)=>Math.Clamp(first+(int)Math.Floor((y-Ruler)/RowSize),0,Song.Tracks.Count-1);
    public int? CursorTrack(Point p)=>p.Y>=Ruler&&p.Y<H&&p.X>=Gutter&&p.X<W?TrackAt(p.Y):null;
    void ShowMotion(DrawingContext d,int at,int length,double y,double height,IMotion item)
    {
        if(height<9||length<=1)return;
        var tool=S.AutomationEditor;
        var lane=DisplayLane(item).Lane;
        if(lane==null)return;
        double previous=Gutter-4;
        int chosen=-1;
        double top=y+height-4;
        for(int i=0;i<lane.Points.Length;i++){
            var point=lane.Points[i];
            if(point.Tick<0||point.Tick>length||point.Tick+at<Start||point.Tick+at>Last)continue;
            int time=point==handle&&handleLane==lane?handleTick:point.Tick;
            double x=X(time+at);
            if(point==handle&&handleLane==lane||tool is {IsVisible:true}&&lane==tool.Lane&&point==tool.Selected){
                chosen=time;continue;
            }
            if(x<previous+4)continue;
            bool close=i>0&&(time-lane.Points[i-1].Tick)*Pixels<14||i+1<lane.Points.Length&&(lane.Points[i+1].Tick-time)*Pixels<14;
            bool picked=tool is {IsVisible:true}&&lane==tool.Lane&&tool.Region?.Has(point)==true;
            if(!close)d.Rect(picked?Ink:"#D4F7CB7D",x-.5,y,1,height);
            double r=close?1.9:2.6;
            d.PushTransform(new RotateTransform(45,x,top));
            d.DrawRectangle(B(picked?Ink:"#FFCC76"),new Pen(B("#273133"),.8),new(x-r,top-r,2*r,2*r));d.Pop();
            previous=x;
        }
        if(chosen>=0){
            double x=X(chosen+at);
            d.Rect(Ink,x-.5,y,1,height);
            d.Rect("#48FFFFFF",x-6,top-5,12,9);
            d.PushTransform(new RotateTransform(45,x,top));
            d.DrawRectangle(B(Ink),new Pen(B("#273133"),.8),new(x-2.9,top-2.9,5.8,5.8));d.Pop();
        }
    }
    double ClipRight(AudioClip c)=>X(Song.Clock.Tick((double)Song.Frame(c.Tick)+c.Frames));
    void PaintClip(DrawingContext d,AudioClip c,Track t,double top,double h,bool selected)
    {
        double x=X(c.Tick),right=ClipRight(c),w=Math.Max(3,right-x);
        if(right<Gutter||x>W||h<4)return;
        double labelHeight=h>=28?14:0;
        d.Rect(Alpha(t.Tint,selected?"74":"48"),x,top,w,h);
        if(labelHeight!=0)
        {
            d.Rect(Alpha(t.Tint,"50"),x,top,w,labelHeight);
            if(w>25)d.Txt((c.Reverse?"◀  ":"")+c.Name+"  ·  "+c.Source.Type,x+5,top+7,10.5,Ink,true,max:w-8);
        }
        double amplitude=(h-labelHeight-2)/2,center=top+labelHeight+amplitude+1;
        double offset=Song.Clock.Sample(c.Tick);
        int start=(int)Math.Max(Gutter,x),end=(int)Math.Min(W,right);
        for(int a=start;a<end;a+=2)
        {
            int local=Math.Clamp((int)(Song.Clock.Sample(c.Tick+(a-x)/Pixels)-offset),0,c.Frames-1);
            int to=Math.Clamp((int)Math.Ceiling(Song.Clock.Sample(c.Tick+(a+2-x)/Pixels)-offset),local+1,c.Frames);
            float peak=c.Peak(local,to)*(float)(c.Automation.Active("Gain")?.Value((a-x)/Pixels)??c.Gain)/100f;
            if(c.FadeIn!=0)peak*=(float)Math.Min(1,local/(c.FadeIn*44.1));
            if(c.FadeOut!=0)peak*=(float)Math.Min(1,(c.Frames-local)/(c.FadeOut*44.1));
            double v=Math.Clamp(Math.Sqrt(peak),.05,1)*amplitude;
            d.Rect(t.Tint,a,center-v,1.45,2*v);
        }
        d.Rect(t.Tint,x,top,2,h);
        if(selected)
        {
            if(c==S.ClipSelection)ShowMotion(d,c.Tick,Song.ClipSpan(c),top,h,c);
            d.DrawRectangle(null,new Pen(B(Ink),1),new Rect(x,top,w,h));
            d.Rect(Ink,x,top+2,3,h-4);d.Rect(Ink,x+w-3,top+2,3,h-4);
        }
    }
    IEnumerable<(AudioClip clip,double top,double height)> ClipRegions(Track t,int row)
    {
        if(t.Clips.Count==0)yield break;
        var ends=new List<int>();
        var rows=new List<(AudioClip clip,int lane)>();
        foreach(var c in t.Clips.OrderBy(c=>c.Tick)){
            int end=Song.ClipEnd(c),lane=ends.FindIndex(e=>e<=c.Tick);
            if(lane<0){lane=ends.Count;ends.Add(end);}else ends[lane]=end;
            if(c.Tick<=Last&&end>=Start)rows.Add((c,lane));
        }
        double offset=AudioLane(t),step=(RowSize-offset)/ends.Count;
        double y=Ruler+RowSize*(row-first)+offset;
        double pad=step>=13?2:Math.Max(0,(step-4)*.25);
        foreach(var (c,lane) in rows)yield return (c,y+lane*step+pad,Math.Max(4,step-pad*2-1));
    }
    AudioClip? Hit(Point p,int i)
    {
        if(i<0||i>=Song.Tracks.Count||p.X<Gutter||p.Y<Ruler+RowSize*(i-first)+AudioLane(Song.Tracks[i]))return null;
        foreach(var (clip,top,height) in ClipRegions(Song.Tracks[i],i))
            if(p.Y>=top&&p.Y<=top+height&&p.X>=X(clip.Tick)-.5&&p.X<=Math.Max(X(clip.Tick)+3,ClipRight(clip))+.5)return clip;
        return null;
    }
    string Gesture(Point p,AudioClip c)
    {
        double handle=Math.Min(6,(ClipRight(c)-X(c.Tick))*.23);
        return p.X<X(c.Tick)+handle?"left":p.X>ClipRight(c)-handle?"right":"move";
    }
    void DragClip(Point p)
    {
        if(held==null||ghost==null||(!moved&&(p-down).Length<4))return;
        moved=true;
        int delta=Time(p.X)-anchor;
        if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))delta=Snap(delta,S.GridTicks);
        if(operation=="move")
        {
            destination=Math.Clamp(first+(int)Math.Floor((p.Y-Ruler)/RowSize),0,Song.Tracks.Count-1);
            ghost.Tick=Math.Clamp(held.Tick+delta,0,Song.Clock.LastStart(Limit,held.Frames));
        }
        else if(operation=="left")
        {
            int lower=Math.Max(0,Song.Clock.AtOrAfter(Song.Frame(held.Tick)-held.Headroom));
            int upper=Song.Clock.FloorTick(Song.Frame(held.Tick)+held.Frames-1);
            ghost.Tick=Math.Clamp(held.Tick+delta,lower,upper);
            int step=Math.Clamp(Song.Frame(ghost.Tick)-Song.Frame(held.Tick),-held.Headroom,held.Frames-1);
            ghost.CropFrom(held,step,held.Frames-step);
        }
        else
        {
            int max=Math.Min(held.AvailableLength,Song.FrameSpan(held.Tick,Limit));
            double tail=Song.Clock.Tick((double)Song.Frame(held.Tick)+held.Frames);
            ghost.CropFrom(held,0,Math.Clamp((int)Math.Round(Song.Clock.Sample(tail+delta)-Song.Frame(held.Tick)),1,max));
        }
        InvalidateVisual();
        S.Status($"音声　{Song.Position(ghost.Tick)}　{ghost.Seconds:0.00} 秒　｜　Alt でグリッドを無視");
    }
    public double ZoomFactor=1;
    protected override double Scale=>Math.Max(28,(W-Gutter)/Math.Min(8,Song.Bars))*ZoomFactor;
    int first;
    public double RowSize=>S.Prefs.RowHeight==0?Math.Clamp((H-Ruler)/Song.Tracks.Count,32,61):S.Prefs.RowHeight;
    int VisibleRows=>Math.Max(1,(int)((H-Ruler)/RowSize));
    protected override void Scroll(int steps)=>first=Math.Clamp(first-steps,0,Math.Max(0,Song.Tracks.Count-VisibleRows));
    public void Reveal(){if(S.Index<first)first=S.Index;else if(S.Index>=first+VisibleRows)first=S.Index-VisibleRows+1;InvalidateVisual();}
    public override void Zoom(int steps){ZoomFactor=steps==0?1:Math.Clamp(ZoomFactor*Math.Pow(1.3,steps),.5,96);InvalidateVisual();}
    IEnumerable<(MusicItem part,Rect bounds)> Regions(Track track,int row)
    {
        var lanes=new List<int>();
        var placed=new List<(MusicItem part,int lane,int from,int to)>();
        foreach(var part in track.Items.Where(m=>m.Listed).OrderBy(m=>m.From)){
            int start=part.From,end=Math.Max(start+1,part.End);
            int lane=lanes.FindIndex(until=>until<=start);
            if(lane<0){lane=lanes.Count;lanes.Add(end);}else lanes[lane]=end;
            if(start<=Last&&end>=Start)placed.Add((part,lane,start,end));
        }
        double size=(track.Clips.Count>0?RowSize*.51:RowSize)/Math.Max(1,lanes.Count);
        foreach(var (part,lane,from,to) in placed){
            double left=X(from)+1,top=Ruler+(row-first)*RowSize+size*lane+1;
            yield return (part,new Rect(left,top,Math.Max(3,X(to)-left-1),Math.Max(2,size-3)));
        }
    }
    MusicItem? HitPart(Point p,int i)
    {
        if(i<first||i>=Song.Tracks.Count||p.X<Gutter)return null;
        return Regions(Song.Tracks[i],i).LastOrDefault(x=>x.bounds.Contains(p)).part;
    }
    protected override void Paint(DrawingContext d)
    {
        Scroll(0);
        double h=RowSize;
        d.Rect("#2E3033",0,0,Gutter,Ruler);
        d.Txt("トラック",13,12,11);d.Txt($"{Song.Tracks.Count}",74,12,11,Muted,true);
        d.Txt("M",Gutter-51,12,10);d.Txt("S",Gutter-24,12,10);
        for(int i=first;i<Song.Tracks.Count;i++)
        {
            double y=Ruler+h*(i-first);if(y>=H)break;
            d.Rect(i==S.Index?"#242E34":i%2==0?"#242629":"#202224",0,y,W,h-1);
        }
        VerticalLines(d,H,0);
        for(int i=first;i<Song.Tracks.Count;i++)
        {
            var t=Song.Tracks[i];string color=t.Tint;
            double y=Ruler+h*(i-first);if(y>=H)break;
            bool active=i==S.Index;
            d.Rect(active?"#364145":"#303235",0,y,Gutter-1,h-1);
            d.Rect(color,0,y,3,h-1);
            d.Txt($"{i+1:00}",11,y+h/2,11,color,true,Mono);
            d.Txt(t.Name,34,y+h/2-7,13,Ink,true,max:99);
            d.Txt(t.Clips.Count>0&&!t.Items.Any(m=>m.Listed)?$"音声  {t.Clips.Count}  •  {t.Clips[0].Source.Type}":t.Items.Count>1?$"{t.Items.Count} アイテム  ·  {t.Item.Instrument}":t.Item.Instrument,34,y+h/2+9,10.5,Muted,max:100);
            for(int k=0;k<2;k++)
            {
                bool on=k==0?t.Mute:t.Solo;
                string c=k==0?Hot:"#FFD072";double x=Gutter-58+k*26;
                d.Rect(on?c:"#414447",x,y+h/2-10,22,20,3);
                d.Txt(k==0?"M":"S",x+(k==0?6:8),y+h/2,11,on?Dark:"#CCD3DE",true);
            }
            d.PushClip(new RectangleGeometry(new Rect(Gutter,y,Math.Max(0,W-Gutter),h)));
            if(t.Mute||!t.Solo&&Song.Tracks.Any(p=>p.Solo))d.PushOpacity(.33);
            foreach(var (part,rect) in Regions(t,i))
            {
                double x=rect.X,w=rect.Width,top=rect.Y,ch=rect.Height;
                bool selected=active&&part==t.Item&&S.ClipSelection==null;
                string hue=part.Vocal?"#EAA7CE":part.Generator!=null?"#A99FFF":part.ViewColor>=0?StageColors[part.ViewColor]:color;
                if(part.Mute)d.PushOpacity(.35);
                d.Rect(Alpha(hue,selected?"68":"42"),x,top,w,ch);
                d.Rect(Alpha(hue,"55"),x,top,w,Math.Min(16,ch*.43));
                d.Rect(hue,x,top,3,ch);
                string title=part.Name==""||part.Name==part.Instrument?part.Instrument:part.Name+" · "+part.Instrument;
                if(w>34&&ch>=19)d.Txt(title,x+6,top+8,10.7,Ink,true,max:w-11);
                IReadOnlyList<Note> notes=selected?S.SequencerNotes??part.Notes:part.Notes;
                if(notes.Count>0&&ch>11){
                    int min=notes.Min(n=>n.Pitch),max=notes.Max(n=>n.Pitch);
                    foreach(var n in notes)
                    {
                        double yy=top+ch-4-(n.Pitch-min)/(double)Math.Max(1,max-min)*(ch-Math.Min(22,ch*.72));
                        double nx=Math.Max(x+3,X(n.Tick)+.5);d.Rect(hue,nx,yy,Math.Max(1.6,Math.Min(x+w-1,X(n.End)-.25)-nx),1.8);
                    }
                }
                if(selected){
                    ShowMotion(d,part.From,part.End-part.From,top,ch,part);
                    d.DrawRectangle(null,new Pen(B(S.ItemFocus?Ink:hue),1),rect);
                    if(w>12&&ch>6){
                        double grip=Math.Min(17,ch*.55);
                        foreach(double xx in new[]{x+1,x+w-4}){
                            d.Rect("#980B1316",xx,top+(ch-grip)/2-1,3,grip+2);
                            d.Rect(Ink,xx+1,top+(ch-grip)/2,1.5,grip);
                        }
                    }
                }
                if(part.Mute)d.Pop();
            }
            double offset=AudioLane(t);
            foreach(var (c,clipTop,height) in ClipRegions(t,i))
            {
                if(c==held&&moved&&!duplicate)continue;
                if(c.Mute)d.PushOpacity(.34);
                PaintClip(d,c,t,clipTop,height,c==S.ClipSelection);
                if(c.Mute)d.Pop();
            }
            if(ghost!=null&&moved&&i==destination)PaintClip(d,ghost,t,y+offset+2,h-offset-5,true);
            if(t.Mute||!t.Solo&&Song.Tracks.Any(p=>p.Solo))d.Pop();
            if(moving!=null&&(shift!=0||destination!=S.Index)&&i==destination){
                if(edge==0)d.Rect(Alpha(color,"86"),X(blockStart+shift),y+2,(blockEnd-blockStart)*Pixels,h-4);
                else{
                    var r=Regions(t,i).FirstOrDefault(row=>row.part==moving).bounds;
                    double left=X(DragStart),right=X(DragEnd);
                    d.Rect("#AE1D373C",left,r.Y,Math.Max(1,right-left),r.Height);
                    d.DrawRectangle(null,new Pen(B(Accent),1),new Rect(left,r.Y,Math.Max(1,right-left),r.Height));
                    d.Rect(Ink,edge<0?left:right-2,r.Y,2,r.Height);
                    if(right-left>44)d.Txt($"{DragEnd-DragStart} tick",left+5,r.Y+r.Height/2,11,Ink,true,max:right-left-10);
                }
            }
            d.Pop();
        }
        if(VisibleRows<Song.Tracks.Count)d.Rect("#99ADB6C4",W-5,Ruler+(H-Ruler)*first/Song.Tracks.Count,4,(H-Ruler)*VisibleRows/Song.Tracks.Count,2);
    }
    int blockStart,blockEnd,shift,anchor;
    bool duplicate;
    MusicItem? moving;
    int edge;
    internal int DragStart=>blockStart+(edge<=0?shift:0);
    internal int DragEnd=>blockEnd+(edge>=0?shift:0);
    internal Rect ItemRect(MusicItem part,int row)=>Regions(Song.Tracks[row],row).First(x=>x.part==part).bounds;
    internal int ItemEdge(Point p,MusicItem part,int row)
    {
        var rect=ItemRect(part,row);
        double handle=Math.Min(7,rect.Width*.245);
        return p.X<rect.Left+handle?-1:p.X>rect.Right-handle?1:0;
    }
    internal void StartPartDrag(Point p,MusicItem part,int row,ModifierKeys modifiers)
    {
        anchor=Time(p.X);moving=part;blockStart=part.From;blockEnd=part.End;shift=0;destination=row;
        down=p;duplicate=modifiers.HasFlag(ModifierKeys.Control);
        edge=duplicate?0:ItemEdge(p,part,row);
        if(edge==0)S.Seek(Math.Clamp(anchor,0,Song.Duration-1),this);
        else S.Status("アイテムの端をドラッグして長さを変更　｜　Alt でグリッドを無視　・　Esc で中止");
    }
    internal void DragPart(Point p,ModifierKeys modifiers)
    {
        if(moving==null)return;
        int distance=Time(p.X)-anchor;
        bool free=modifiers.HasFlag(ModifierKeys.Alt);
        if(edge==0){
            destination=TrackAt(p.Y);
            shift=Math.Clamp(free?distance:Snap(distance,S.GridTicks),-blockStart,Limit-blockEnd);
            Cursor=Cursors.SizeAll;
        }else{
            int original=edge<0?blockStart:blockEnd;
            int next=Math.Clamp(original+distance,0,Limit);
            if(!free)next=Song.GridAt(next,S.GridTicks);
            int position=edge<0?Math.Clamp(next,0,blockEnd-1):Math.Clamp(next,blockStart+1,Limit);
            shift=Math.Abs(p.X-down.X)<2?0:position-original;
            Cursor=Cursors.SizeWE;
            S.Status($"アイテム　｜　{Song.Position(DragStart)} ～ {Song.Position(DragEnd)}　　{DragEnd-DragStart} tick　（{Song.BarCount(DragStart,DragEnd):0.##} 小節）　｜　Alt で微調整");
        }
        InvalidateVisual();
    }
    internal void EndPartDrag(bool apply)
    {
        var part=moving;moving=null;
        if(apply&&part!=null&&part==S.Item&&(shift!=0||destination!=S.Index)){
            if(edge!=0)S.ResizeItem(part,DragStart,DragEnd);
            else S.MovePart(destination,blockStart+shift,duplicate);
        }
        edge=shift=0;Cursor=Cursors.Arrow;InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.Key==Key.Escape&&handle!=null){
            EndMotionDrag(false);ReleaseMouseCapture();e.Handled=true;return;
        }
        if(e.Key==Key.Escape&&(moving!=null||held!=null)){
            EndPartDrag(false);held=ghost=null;moved=false;
            ReleaseMouseCapture();S.Status("アイテムの変更を中止しました。");e.Handled=true;return;
        }
        base.OnKeyDown(e);
    }
    protected override void Down(Point p,MouseButtonEventArgs e)
    {
        int i=first+(int)Math.Floor((p.Y-Ruler)/RowSize);
        if(i<0||i>=Song.Tracks.Count||p.Y<Ruler)return;
        if(i==S.Index&&BeginMotionDrag(p,e.ChangedButton==MouseButton.Right)){
            if(handle!=null)CaptureMouse();
            e.Handled=true;return;
        }
        if(i!=S.Index)S.SelectTrack(i);
        if(Hit(p,i) is AudioClip audio)
        {
            S.SelectAudio(audio);
            if(e.ChangedButton==MouseButton.Right){ShowMenu(this,AtMotion(S.ClipMenu(),p),true);return;}
            down=p;anchor=Time(p.X);held=audio;ghost=audio.Copy();destination=i;moved=false;
            operation=Gesture(p,audio);duplicate=operation=="move"&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            S.Seek(Math.Clamp(anchor,audio.Tick,Song.ClipEnd(audio)),this);
            CaptureMouse();return;
        }
        if(S.ClipSelection!=null)S.SelectAudio(null);
        if(p.X<Gutter)
        {
            if(e.ChangedButton==MouseButton.Right){ShowMenu(this,S.TrackMenu(),true);return;}
            if(p.X>=Gutter-58)S.Toggle(i,p.X>=Gutter-32);
            else if(p.X<30)S.ChooseTrackColor();
            else if(p.Y-(Ruler+RowSize*(i-first))>RowSize/2)S.OpenSounds();
            else if(e.ClickCount==2)S.Rename();
            return;
        }
        int tick=Math.Clamp(Time(p.X),0,Song.Duration-1);
        var part=HitPart(p,i);
        if(part==null){
            if(e.ChangedButton==MouseButton.Right)
                ShowMenu(this,MenuOf(("ここに楽器アイテムを追加","",()=>S.NewPart(position:Song.GridAt(tick,S.GridTicks))),("ここに歌声アイテムを追加","",()=>S.AddSinger(at:Song.GridAt(tick,S.GridTicks)))),true);
            return;
        }
        S.SelectPart(i,T.Items.IndexOf(part),reveal:false);
        if(e.ChangedButton==MouseButton.Right){ShowMenu(this,AtMotion(S.ItemMenu(),p),true);return;}
        if(e.ClickCount==2){S.Workspace.Activate(part.Vocal?"utau":"roll");return;}
        StartPartDrag(p,part,i,Keyboard.Modifiers);CaptureMouse();
    }
    protected override void MovePoint(Point p)
    {
        if(handle!=null){DragMotion(p,Keyboard.Modifiers);return;}
        if(held!=null){DragClip(p);return;}
        if(moving==null)
        {
            int i=first+(int)Math.Floor((p.Y-Ruler)/RowSize);
            Cursor=i==S.Index&&HitMotion(p).Point!=null?Cursors.SizeWE:CanSeekAt(p)?Cursors.IBeam:p.X<Gutter?Cursors.Hand:
                Hit(p,i) is AudioClip clip?(Gesture(p,clip)=="move"?Cursors.SizeAll:Cursors.SizeWE):
                HitPart(p,i) is {} part?(ItemEdge(p,part,i)==0?Cursors.SizeAll:Cursors.SizeWE):Cursors.Arrow;return;
        }
        DragPart(p,Keyboard.Modifiers);
    }
    protected override void Finish()
    {
        if(handle!=null){EndMotionDrag(true);return;}
        if(held!=null&&ghost!=null&&moved)
        {
            S.Checkpoint();
            if(operation=="left")ghost.TrimMotion(held.Tick-ghost.Tick);
            if(!duplicate)T.Clips.Remove(held);
            Song.Tracks[destination].Clips.Add(ghost);
            S.Index=destination;S.SelectAudio(ghost);S.Commit();S.Timeline.Reveal();S.Roll.Center();
        }
        held=ghost=null;moved=false;
        EndPartDrag(true);
    }
}
