namespace OtoLoom;

public abstract class Board(Studio studio):FrameworkElement
{
    protected Studio S=studio;
    protected Song Song=>S.Song;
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
    public void Follow(int tick)
    {
        if(tick<Start||tick>=Last)Start=Math.Clamp(tick/Bar*Bar,0,MaxStart);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        Start=Math.Clamp(Start,0,MaxStart);
        if(W<1||H<1)return;
        d.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        d.Rect(Field,0,0,W,H);
        Paint(d);
        d.Rect("#252932",Gutter,0,W-Gutter,Ruler);
        d.PushClip(new RectangleGeometry(new Rect(Gutter,0,Math.Max(0,W-Gutter),H)));
        int every=Scale<30?4:Scale<49?2:1;
        for(int i=Start/Bar;i<=Math.Min(Song.Bars,Last/Bar+1);i++)
        {
            double x=X(i*Bar);
            if(i%every==0)
            {
                d.Rect("#63707D",x,Ruler-7,1,7);
                d.Txt((i+1).ToString(),x+6,12,11,"#C4CCDA",true);
            }
            if(Scale>=85)for(int j=1;j<4;j++)d.Rect("#59606B",x+j*Scale/4,Ruler-4,1,4);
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
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        var p=e.GetPosition(this);Keyboard.ClearFocus();
        if(e.ChangedButton==MouseButton.Middle){Panning=true;origin=Start;panAt=p;Cursor=Cursors.ScrollWE;}
        else if(e.ChangedButton==MouseButton.Left && p.Y>=H){bar=true;ScrollBar(p);}
        else if(e.ChangedButton==MouseButton.Left && p.Y<Ruler && p.X>=Gutter){seek=true;S.Seek(Time(p.X),this);}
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
        int n=Math.Sign(e.Delta);
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var p=e.GetPosition(this);int at=Time(p.X);Zoom(n);Start=Math.Clamp(Start+at-Time(p.X),0,MaxStart);
        }
        else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))Start=Math.Clamp(Start-n*Beat*2,0,MaxStart);
        else Scroll(n);
        InvalidateVisual();
    }
    protected virtual void Finish(){}
    protected abstract void Down(Point p,MouseButtonEventArgs e);
    protected virtual void MovePoint(Point p){}
    protected void VerticalLines(DrawingContext d,double height,int gap)
    {
        for(int tick=Start/gap*gap;tick<=Last;tick+=gap)
        {
            if(tick<Start)continue;
            d.Rect(tick%Bar==0?"#464E5C":tick%Beat==0?"#363D49":"#2A2F38",Math.Round(X(tick)),Ruler,1,height-Ruler);
        }
        if(X(Song.Duration)<W)d.Rect("#99101217",X(Song.Duration),Ruler,W-X(Song.Duration),height-Ruler);
    }
}

public sealed class Arrangement(Studio s):Board(s)
{
    protected override double Gutter=>194;
    public double ZoomFactor=1;
    protected override double Scale=>Math.Max(28,(W-Gutter)/Math.Min(16,Song.Bars))*ZoomFactor;
    int first;
    double RowSize=>Math.Clamp((H-Ruler)/Song.Tracks.Count,36,61);
    int VisibleRows=>Math.Max(1,(int)((H-Ruler)/RowSize));
    protected override void Scroll(int steps)=>first=Math.Clamp(first-steps,0,Math.Max(0,Song.Tracks.Count-VisibleRows));
    public void Reveal(){if(S.Index<first)first=S.Index;else if(S.Index>=first+VisibleRows)first=S.Index-VisibleRows+1;InvalidateVisual();}
    public override void Zoom(int steps){ZoomFactor=steps==0?1:Math.Clamp(ZoomFactor*Math.Pow(1.3,steps),.5,8);InvalidateVisual();}
    const int Block=Bar*4;
    IEnumerable<(int from,int to,List<Note> notes)> Clips(Track t)
    {
        foreach(var g in t.Notes.Where(n=>n.Tick/Block*Block<=Last && n.Tick+Block+n.Length>Start).GroupBy(n=>n.Tick/Block))
        {
            int from=g.Min(n=>n.Tick)/Bar*Bar;
            int to=(g.Max(n=>n.End)+Bar-1)/Bar*Bar;
            yield return(from,to,g.ToList());
        }
    }
    protected override void Paint(DrawingContext d)
    {
        Scroll(0);
        double h=RowSize;
        d.Rect("#252932",0,0,Gutter,Ruler);
        d.Txt("トラック",13,12,11);d.Txt($"{Song.Tracks.Count}",74,12,11,Muted,true);
        d.Txt("M",Gutter-51,12,10);d.Txt("S",Gutter-24,12,10);
        for(int i=first;i<Song.Tracks.Count;i++)
        {
            double y=Ruler+h*(i-first);if(y>=H)break;
            d.Rect(i==S.Index?"#242E34":i%2==0?"#1E222A":"#1A1E25",0,y,W,h-1);
        }
        VerticalLines(d,H,Scale>=120?Beat:Bar);
        for(int i=first;i<Song.Tracks.Count;i++)
        {
            var t=Song.Tracks[i];string color=t.Tint;
            double y=Ruler+h*(i-first);if(y>=H)break;
            bool active=i==S.Index;
            d.Rect(active?"#303841":"#272B33",0,y,Gutter-1,h-1);
            d.Rect(color,0,y,3,h-1);
            d.Txt($"{i+1:00}",11,y+h/2,11,color,true,Mono);
            d.Txt(t.Name,34,y+h/2-7,13,Ink,true,max:99);
            d.Txt(Sounds[t.Sound],34,y+h/2+9,10.5,Muted,max:100);
            for(int k=0;k<2;k++)
            {
                bool on=k==0?t.Mute:t.Solo;
                string c=k==0?Hot:"#FFD072";double x=Gutter-58+k*26;
                d.Rect(on?c:"#383E48",x,y+h/2-10,22,20,3);
                d.Txt(k==0?"M":"S",x+(k==0?6:8),y+h/2,11,on?Dark:"#CCD3DE",true);
            }
            d.PushClip(new RectangleGeometry(new Rect(Gutter,y,Math.Max(0,W-Gutter),h)));
            if(t.Mute||!t.Solo&&Song.Tracks.Any(p=>p.Solo))d.PushOpacity(.33);
            foreach(var (from,to,notes) in Clips(t))
            {
                double x=X(from)+2,w=X(to)-x-2,top=y+3,ch=h-7;
                bool selected=active&&notes.Any(S.Selected.Contains);
                d.Rect(Alpha(color,selected?"85":"48"),x,top,w,ch,4);
                d.Rect(Alpha(color,"58"),x,top,w,Math.Min(16,ch*.43),3);
                d.Rect(color,x,top,3,ch,2);
                if(w>50)d.Txt(t.Name+"  "+(from/Block+1).ToString("00"),x+8,top+Math.Min(8,ch*.21),10.5,"#F5F8FC",true,max:w-12);
                int min=notes.Min(n=>n.Pitch),max=notes.Max(n=>n.Pitch);
                foreach(var n in notes)
                {
                    double yy=top+ch-5-(n.Pitch-min)/(double)Math.Max(1,max-min)*(ch-Math.Min(24,ch*.72));
                    double nx=Math.Max(x+4,X(n.Tick)+1);d.Rect(color,nx,yy,Math.Max(1.6,Math.Min(x+w-2,X(n.End)-.5)-nx),2,1);
                }
                if(selected)d.DrawRoundedRectangle(null,new Pen(B(color),1),new Rect(x,top,w,ch),4,4);
            }
            if(t.Mute||!t.Solo&&Song.Tracks.Any(p=>p.Solo))d.Pop();
            if(shift!=0&&active)d.Rect(Alpha(color,"68"),X(blockStart+shift),y+2,(blockEnd-blockStart)*Pixels,h-4,4);
            d.Pop();
        }
        if(VisibleRows<Song.Tracks.Count)d.Rect("#99ADB6C4",W-5,Ruler+(H-Ruler)*first/Song.Tracks.Count,4,(H-Ruler)*VisibleRows/Song.Tracks.Count,2);
    }
    int blockStart,blockEnd,shift,anchor;
    bool duplicate;
    List<Note>? moving;
    protected override void Down(Point p,MouseButtonEventArgs e)
    {
        int i=first+(int)Math.Floor((p.Y-Ruler)/RowSize);
        if(i<0||i>=Song.Tracks.Count||p.Y<Ruler)return;
        if(i!=S.Index)S.SelectTrack(i);
        if(p.X<Gutter)
        {
            if(e.ChangedButton==MouseButton.Right){ShowMenu(this,S.TrackMenu(),true);return;}
            if(p.X>=Gutter-58)S.Toggle(i,p.X>=Gutter-32);
            else if(e.ClickCount==2)S.Rename();
            return;
        }
        int tick=Math.Clamp(Time(p.X),0,Song.Duration-1);
        var clip=Clips(T).FirstOrDefault(c=>c.from<=tick&&tick<c.to);
        S.Selected.Clear();
        if(clip.notes!=null)S.Selected.UnionWith(clip.notes);
        S.Seek(tick/Bar*Bar,this);S.Roll.Start=tick/Bar*Bar;S.UpdateSelection();
        if(e.ChangedButton==MouseButton.Right){ShowMenu(this,S.NoteMenu(),true);return;}
        if(clip.notes!=null)
        {
            anchor=tick;moving=clip.notes;blockStart=clip.from;blockEnd=clip.to;shift=0;
            duplicate=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);CaptureMouse();
        }
    }
    protected override void MovePoint(Point p)
    {
        if(moving==null){Cursor=p.X<Gutter?Cursors.Hand:Cursors.Arrow;return;}
        shift=Math.Clamp(Snap(Time(p.X)-anchor,Bar),-blockStart,Limit-blockEnd);
        Cursor=Cursors.SizeWE;InvalidateVisual();
    }
    protected override void Finish()
    {
        if(moving!=null&&shift!=0)
        {
            S.Checkpoint();S.Selected.Clear();
            foreach(var n in moving)
            {
                var nn=duplicate?n.Copy():n;if(duplicate)T.Notes.Add(nn);
                nn.Tick+=shift;S.Selected.Add(nn);
            }
            S.Roll.Start=blockStart+shift;S.Commit();
        }
        moving=null;shift=0;InvalidateVisual();
    }
}

