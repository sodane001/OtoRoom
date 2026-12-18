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
        d.Rect("#2E3033",Gutter,0,W-Gutter,Ruler);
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
            if(Scale/Song.Numerator>=9)for(int j=1;j<Song.Numerator;j++)d.Rect("#59606B",x+j*Scale/Song.Numerator,Ruler-4,1,4);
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
                1=>S.GridTicks,2=>Pulse,3=>Bar,4=>Math.Max(1,visible/2),_=>Math.Max(1,visible/8)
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
        for(int measure=Start/Bar;measure*Bar<=Last;measure++)
        {
            int left=measure*Bar;
            if(gap!=Bar && Pulse*Pixels>=7)
                for(int j=1;j<Song.Numerator;j++)
                {
                    int beat=left+j*Pulse;
                    if(beat>=Start&&beat<Last)d.Rect("#3E4248",Math.Round(X(beat)),Ruler,1,height-Ruler);
                }
            for(int tick=left;tick<left+Bar&&tick<=Last;tick+=gap)
            {
                if(tick<Start||tick>left&&tick%Pulse==0)continue;
                d.Rect(tick==left?"#555B60":"#303438",Math.Round(X(tick)),Ruler,1,height-Ruler);
            }
        }
        if(X(Song.Duration)<W)d.Rect("#99101217",X(Song.Duration),Ruler,W-X(Song.Duration),height-Ruler);
    }
}

public sealed class Arrangement(Studio s):Board(s)
{
    protected override double Gutter=>194;
    protected override bool Empty(Point p)
    {
        int i=first+(int)Math.Floor((p.Y-Ruler)/RowSize);
        if(i<0||i>=Song.Tracks.Count)return true;
        var track=Song.Tracks[i];
        double offset=p.Y-Ruler-(i-first)*RowSize;
        if(Hit(p,i)!=null && offset>=AudioLane(track)+2&&offset<RowSize-3)return false;
        if(offset<2||offset>=(track.Clips.Count>0?RowSize*.51:RowSize)-3)return true;
        return !Clips(track).Any(c=>X(c.from)+2<=p.X&&p.X<X(c.to)-2);
    }
    public int DropTime(double x)=>x<Gutter?S.PositionTick:Math.Clamp(Song.GridAt(Time(x),S.GridTicks),0,Song.Duration);
    AudioClip? held,ghost;
    int destination;
    string operation="";
    bool moved;
    Point down;
    double AudioLane(Track t)=>t.Notes.Count==0?0:RowSize*.51;
    double ClipRight(AudioClip c)=>X(c.Tick+c.Frames/Song.FramesPerTick);
    void PaintClip(DrawingContext d,AudioClip c,Track t,double top,double h,bool selected)
    {
        double x=X(c.Tick),right=ClipRight(c),w=Math.Max(3,right-x);
        if(right<Gutter||x>W||h<4)return;
        double labelHeight=h>=28?14:0;
        d.Rect(Alpha(t.Tint,selected?"74":"48"),x,top,w,h);
        if(labelHeight!=0)
        {
            d.Rect(Alpha(t.Tint,"50"),x,top,w,labelHeight);
            if(w>25)d.Txt(c.Name+"  ·  "+c.Source.Type,x+5,top+7,10.5,Ink,true,max:w-8);
        }
        double amplitude=(h-labelHeight-2)/2,center=top+labelHeight+amplitude+1;
        double fpp=Song.FramesPerTick/Pixels;
        int start=(int)Math.Max(Gutter,x),end=(int)Math.Min(W,right);
        for(int a=start;a<end;a+=2)
        {
            int local=Math.Clamp((int)((a-x)*fpp),0,c.Frames-1);
            int to=Math.Min(c.Frames,local+(int)Math.Ceiling(2*fpp));
            float peak=c.Source.Peak(c.In+local,c.In+to)*c.Gain/100f;
            if(c.FadeIn!=0)peak*=(float)Math.Min(1,local/(c.FadeIn*44.1));
            if(c.FadeOut!=0)peak*=(float)Math.Min(1,(c.Frames-local)/(c.FadeOut*44.1));
            double v=Math.Clamp(Math.Sqrt(peak),.05,1)*amplitude;
            d.Rect(t.Tint,a,center-v,1.45,2*v);
        }
        d.Rect(t.Tint,x,top,2,h);
        if(selected)
        {
            d.DrawRectangle(null,new Pen(B(Ink),1),new Rect(x,top,w,h));
            d.Rect(Ink,x,top+2,3,h-4);d.Rect(Ink,x+w-3,top+2,3,h-4);
        }
    }
    AudioClip? Hit(Point p,int i)
    {
        if(i<0||i>=Song.Tracks.Count||p.X<Gutter||p.Y<Ruler+RowSize*(i-first)+AudioLane(Song.Tracks[i]))return null;
        var clips=Song.Tracks[i].Clips;
        bool Inside(AudioClip c)=>p.X>=X(c.Tick)-.5&&p.X<=Math.Max(X(c.Tick)+3,ClipRight(c))+.5;
        if(S.ClipSelection is AudioClip current&&clips.Contains(current)&&Inside(current))return current;
        return clips.LastOrDefault(Inside);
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
            ghost.Tick=Math.Clamp(held.Tick+delta,0,Limit-Song.Ticks(held.Frames));
        }
        else if(operation=="left")
        {
            int lower=Math.Max(0,held.Tick-(int)Math.Floor(held.In/Song.FramesPerTick));
            int upper=held.Tick+(int)Math.Floor((held.Frames-1)/Song.FramesPerTick);
            ghost.Tick=Math.Clamp(held.Tick+delta,lower,upper);
            int step=Math.Clamp(Song.Frame(ghost.Tick)-Song.Frame(held.Tick),-held.In,held.Frames-1);
            ghost.In=held.In+step;ghost.Frames=held.Frames-step;
        }
        else
        {
            int max=Math.Min(held.Source.Frames-held.In,(int)Math.Floor((Limit-held.Tick)*Song.FramesPerTick));
            ghost.Frames=Math.Clamp(held.Frames+Song.Frame(delta),1,max);
        }
        InvalidateVisual();
        S.Status($"音声　{Song.Position(ghost.Tick)}　{ghost.Seconds:0.00} 秒　｜　Alt でグリッドを無視");
    }
    public double ZoomFactor=1;
    protected override double Scale=>Math.Max(28,(W-Gutter)/Math.Min(8,Song.Bars))*ZoomFactor;
    int first;
    double RowSize=>Math.Clamp((H-Ruler)/Song.Tracks.Count,32,61);
    int VisibleRows=>Math.Max(1,(int)((H-Ruler)/RowSize));
    protected override void Scroll(int steps)=>first=Math.Clamp(first-steps,0,Math.Max(0,Song.Tracks.Count-VisibleRows));
    public void Reveal(){if(S.Index<first)first=S.Index;else if(S.Index>=first+VisibleRows)first=S.Index-VisibleRows+1;InvalidateVisual();}
    public override void Zoom(int steps){ZoomFactor=steps==0?1:Math.Clamp(ZoomFactor*Math.Pow(1.3,steps),.5,96);InvalidateVisual();}
    int Block=>Bar*4;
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
        d.Rect("#2E3033",0,0,Gutter,Ruler);
        d.Txt("トラック",13,12,11);d.Txt($"{Song.Tracks.Count}",74,12,11,Muted,true);
        d.Txt("M",Gutter-51,12,10);d.Txt("S",Gutter-24,12,10);
        for(int i=first;i<Song.Tracks.Count;i++)
        {
            double y=Ruler+h*(i-first);if(y>=H)break;
            d.Rect(i==S.Index?"#242E34":i%2==0?"#242629":"#202224",0,y,W,h-1);
        }
        VerticalLines(d,H,Scale/Song.Numerator>=19?Pulse:Bar);
        for(int i=first;i<Song.Tracks.Count;i++)
        {
            var t=Song.Tracks[i];string color=t.Tint;
            double y=Ruler+h*(i-first);if(y>=H)break;
            bool active=i==S.Index;
            d.Rect(active?"#364145":"#303235",0,y,Gutter-1,h-1);
            d.Rect(color,0,y,3,h-1);
            d.Txt($"{i+1:00}",11,y+h/2,11,color,true,Mono);
            d.Txt(t.Name,34,y+h/2-7,13,Ink,true,max:99);
            d.Txt(t.Clips.Count>0&&t.Notes.Count==0?$"音声  {t.Clips.Count}  •  {t.Clips[0].Source.Type}":Sounds[t.Sound],34,y+h/2+9,10.5,Muted,max:100);
            for(int k=0;k<2;k++)
            {
                bool on=k==0?t.Mute:t.Solo;
                string c=k==0?Hot:"#FFD072";double x=Gutter-58+k*26;
                d.Rect(on?c:"#414447",x,y+h/2-10,22,20,3);
                d.Txt(k==0?"M":"S",x+(k==0?6:8),y+h/2,11,on?Dark:"#CCD3DE",true);
            }
            d.PushClip(new RectangleGeometry(new Rect(Gutter,y,Math.Max(0,W-Gutter),h)));
            if(t.Mute||!t.Solo&&Song.Tracks.Any(p=>p.Solo))d.PushOpacity(.33);
            foreach(var (from,to,notes) in Clips(t))
            {
                double x=X(from)+2,w=X(to)-x-2,top=y+2,ch=(t.Clips.Count>0?h*.51:h)-5;
                bool selected=active&&notes.Any(S.Selected.Contains);
                d.Rect(Alpha(color,selected?"85":"48"),x,top,w,ch,4);
                d.Rect(Alpha(color,"58"),x,top,w,Math.Min(16,ch*.43),3);
                d.Rect(color,x,top,3,ch,2);
                if(w>50&&ch>=22)d.Txt(t.Name+"  "+(from/Block+1).ToString("00"),x+8,top+Math.Min(8,ch*.21),10.5,"#F5F8FC",true,max:w-12);
                int min=notes.Min(n=>n.Pitch),max=notes.Max(n=>n.Pitch);
                foreach(var n in notes)
                {
                    double yy=top+ch-5-(n.Pitch-min)/(double)Math.Max(1,max-min)*(ch-Math.Min(24,ch*.72));
                    double nx=Math.Max(x+4,X(n.Tick)+1);d.Rect(color,nx,yy,Math.Max(1.6,Math.Min(x+w-2,X(n.End)-.5)-nx),2,1);
                }
                if(selected)d.DrawRectangle(null,new Pen(B(color),1),new Rect(x,top,w,ch));
            }
            double offset=AudioLane(t);
            foreach(var c in t.Clips)
            {
                if(c==S.ClipSelection)continue;
                PaintClip(d,c,t,y+offset+2,h-offset-5,false);
            }
            if(active&&S.ClipSelection is AudioClip current&&(held==null||!moved||duplicate))PaintClip(d,current,t,y+offset+2,h-offset-5,true);
            if(ghost!=null&&moved&&i==destination)PaintClip(d,ghost,t,y+offset+2,h-offset-5,true);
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
        if(Hit(p,i) is AudioClip audio)
        {
            S.SelectAudio(audio);
            if(e.ChangedButton==MouseButton.Right){ShowMenu(this,S.ClipMenu(),true);return;}
            down=p;anchor=Time(p.X);held=audio;ghost=audio.Copy();destination=i;moved=false;
            operation=Gesture(p,audio);duplicate=operation=="move"&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            S.Seek(Math.Clamp(anchor,audio.Tick,audio.Tick+Song.Ticks(audio.Frames)),this);
            CaptureMouse();return;
        }
        if(S.ClipSelection!=null)S.SelectAudio(null);
        if(p.X<Gutter)
        {
            if(e.ChangedButton==MouseButton.Right){ShowMenu(this,S.TrackMenu(),true);return;}
            if(p.X>=Gutter-58)S.Toggle(i,p.X>=Gutter-32);
            else if(p.Y-(Ruler+RowSize*(i-first))>RowSize/2)S.OpenSounds();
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
        if(held!=null){DragClip(p);return;}
        if(moving==null)
        {
            int i=first+(int)Math.Floor((p.Y-Ruler)/RowSize);
            Cursor=CanSeekAt(p)?Cursors.IBeam:Hit(p,i) is AudioClip clip?(Gesture(p,clip)=="move"?Cursors.SizeAll:Cursors.SizeWE):p.X<Gutter?Cursors.Hand:Cursors.Arrow;return;
        }
        shift=Math.Clamp(Snap(Time(p.X)-anchor,Bar),-blockStart,Limit-blockEnd);
        Cursor=Cursors.SizeWE;InvalidateVisual();
    }
    protected override void Finish()
    {
        if(held!=null&&ghost!=null&&moved)
        {
            S.Checkpoint();
            if(!duplicate)T.Clips.Remove(held);
            Song.Tracks[destination].Clips.Add(ghost);
            S.Index=destination;S.SelectAudio(ghost);S.Commit();S.Timeline.Reveal();S.Roll.Center();
        }
        held=ghost=null;moved=false;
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
