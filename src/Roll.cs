namespace OtoLoom;

public sealed class PianoRoll(Studio s):Board(s)
{
    protected override double Gutter=>65;
    protected override double Scale=>Math.Max(118,(W-Gutter)/4)*zoom;
    double zoom=1;
    public int Top=81;
    double RowH=>Math.Clamp(Math.Floor((Line-Ruler)/14),11,15);
    double Line=>H-(H>200?56:0);
    int Rows=>Math.Max(1,(int)((Line-Ruler)/RowH));
    public bool Ghost,Pointer;
    int Pitch(double y)=>Math.Clamp(Top-(int)Math.Floor((y-Ruler)/RowH),0,127);
    double Y(int pitch)=>Ruler+(Top-pitch)*RowH;
    protected override void Scroll(int steps)=>Top=Math.Clamp(Top+steps*3,Math.Min(127,Rows-1),127);
    public void Center()
    {
        int center=T.Notes.Count==0?(T.Drums?41:65):(int)Math.Round(T.Notes.Average(n=>n.Pitch));
        Top=Math.Clamp(center+Rows/2,Math.Min(127,Rows-1),127);InvalidateVisual();
    }
    public override void Zoom(int steps){zoom=steps==0?1:Math.Clamp(zoom*Math.Pow(1.25,steps),.5,8);InvalidateVisual();}
    protected override void Paint(DrawingContext d)
    {
        Scroll(0);
        d.Rect("#2E3033",0,0,Gutter,Ruler);
        d.Txt("音程",14,12,11);
        d.PushClip(new RectangleGeometry(new Rect(0,Ruler,W,Math.Max(0,Line-Ruler))));
        for(int p=Top;p>=Math.Max(0,Top-Rows);p--)
        {
            double y=Y(p);bool black=p%12 is 1 or 3 or 6 or 8 or 10;
            d.Rect(black?"#212326":"#292B2E",0,y,W,RowH);
            d.Rect("#15191F",0,y+RowH-1,W,1);
            if(p%12==0)d.Rect("#444B57",Gutter,y+RowH-1,W,1);
            if(T.Drums)
            {
                d.Rect("#343A44",0,y,Gutter-1,RowH-1);
                d.Txt(KeyName(p,true),9,y+6.5,10.5,Ink);
            }
            else
            {
                d.Rect("#D3D9E1",0,y,Gutter-1,RowH-1);
                if(black)d.Rect("#343A44",0,y,Gutter-19,RowH-1,1);
                if(p%12==0)d.Txt(KeyName(p),Gutter-25,y+6.5,10.5,"#273649",true);
            }
        }
        VerticalLines(d,Line,Pixels*S.GridTicks<6?Pulse:S.GridTicks);
        d.PushClip(new RectangleGeometry(new Rect(Gutter,Ruler,Math.Max(0,W-Gutter),H)));
        if(Ghost)foreach(var t in Song.Tracks.Where(t=>t!=T&&!t.Drums))
            foreach(var n in t.Notes)if(n.End>=Start&&n.Tick<Last)d.Rect("#444D5B",X(n.Tick),Y(n.Pitch)+2,n.Length*Pixels-1,RowH-4,2);
        foreach(var n in T.Notes)
        {
            if(n.Tick>=Last||n.End<Start||n.Pitch>Top||n.Pitch<Top-Rows)continue;
            double x=X(n.Tick)+.5,y=Y(n.Pitch)+1,w=Math.Max(3,n.Length*Pixels-1.5);
            bool sel=S.Selected.Contains(n);
            d.Rect(sel?"#F5FAFF":T.Tint,x,y,w,RowH-2,2.5);
            d.Rect("#48081120",x,y+RowH-4,w,2,1);
            if(w>=33)d.Txt(KeyName(n.Pitch,T.Drums),x+4,y+5.5,10,Dark,true,max:w-6);
        }
        if(mode=="box")d.DrawRectangle(B("#3059DEC2"),new Pen(B(Accent),1),new Rect(origin,last));
        d.Pop();d.Pop();
        if(H>Line)
        {
            d.Rect("#212326",0,Line,W,H-Line);
            d.Rect("#414755",0,Line,W,1);
            d.Rect("#2A2F38",0,Line+1,Gutter-1,H-Line);
            d.Txt("ベロシティ",6,Line+15,10.5,Muted);
            for(int i=Start/Pulse*Pulse;i<=Last;i+=Pulse)if(i>=Start)d.Rect("#303540",X(i),Line+1,1,H-Line);
            foreach(var n in T.Notes)if(n.Tick>=Start&&n.Tick<Last)
            {
                double h=(H-Line-9)*n.Velocity/127;
                d.Rect(S.Selected.Contains(n)?Ink:T.Tint,X(n.Tick)+1,H-h,5,h,2);
            }
        }
    }
    string mode="";
    Point origin,last;
    int anchor,pitch;
    bool changed;
    Note? hit;
    Dictionary<Note,Note> initial=[];
    HashSet<Note> prior=[];
    Note? Find(Point p)=>T.Notes.LastOrDefault(n=>n.Pitch==Pitch(p.Y)&&n.Tick<=Time(p.X)&&X(n.End)+1>=p.X);
    void BeginEdit(){if(!changed){S.Checkpoint();changed=true;}}
    protected override void Down(Point p,MouseButtonEventArgs e)
    {
        if(p.Y<Ruler||p.Y>=H)return;
        if(S.ClipSelection!=null)S.SelectAudio(null);
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        pitch=Pitch(p.Y);origin=last=p;anchor=Time(p.X);changed=false;
        if(p.X<Gutter){if(p.Y<Line)S.Preview(pitch);return;}
        if(p.Y>=Line){mode="velocity";CaptureMouse();MovePoint(p);return;}
        hit=Find(p);
        if(e.ChangedButton==MouseButton.Right)
        {
            if(hit!=null){S.Selected.Clear();S.Selected.Add(hit);S.DeleteNotes();}
            else{S.Seek(anchor,this);ShowMenu(this,S.NoteMenu(),true);}
            return;
        }
        if(hit!=null)
        {
            if(ctrl && S.Selected.Remove(hit)){S.UpdateSelection();return;}
            if(!ctrl&&!S.Selected.Contains(hit))S.Selected.Clear();
            S.Selected.Add(hit);S.Preview(hit.Pitch,hit.Velocity);
            mode=p.X>=X(hit.End)-Math.Min(7,hit.Length*Pixels*.33)?"resize":"move";
        }
        else if(ctrl||Pointer||Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            mode="box";prior=ctrl?[..S.Selected]:[];S.Selected.Clear();S.Selected.UnionWith(prior);
        }
        else
        {
            if(anchor<0||anchor>=Limit)return;
            BeginEdit();
            int at=Song.GridAt(anchor,S.GridTicks,true);
            hit=new(){Pitch=pitch,Tick=at,Length=Math.Min(S.LengthTicks,Limit-at),Velocity=S.DefaultVel};
            T.Notes.Add(hit);S.Selected.Clear();S.Selected.Add(hit);S.Preview(pitch);
            mode="draw";
        }
        initial=S.Selected.ToDictionary(n=>n,n=>n.Copy());
        CaptureMouse();S.UpdateSelection();
    }
    protected override void MovePoint(Point p)
    {
        last=p;
        if(mode=="")
        {
            var n=Find(p);
            Cursor=p.X<Gutter?Cursors.Hand:p.Y>=Line?Cursors.SizeNS:n==null?(Pointer?Cursors.Arrow:Cursors.Cross):p.X>=X(n.End)-Math.Min(7,n.Length*Pixels*.33)?Cursors.SizeWE:Cursors.SizeAll;
            return;
        }
        if(mode=="velocity")
        {
            var n=T.Notes.MinBy(n=>Math.Abs(X(n.Tick)+3-p.X));
            if(n!=null&&Math.Abs(X(n.Tick)+3-p.X)<10)
            {
                BeginEdit();n.Velocity=Math.Clamp((int)((H-p.Y)*127/Math.Max(1,H-Line-9)),1,127);
                S.Selected.Clear();S.Selected.Add(n);InvalidateVisual();
            }
            return;
        }
        if((origin-p).Length<3&&!changed&&mode!="box")return;
        if(mode=="box")
        {
            S.Selected.Clear();S.Selected.UnionWith(prior);
            S.Selected.UnionWith(T.Notes.Where(n=>n.Tick<=Math.Max(anchor,Time(p.X)) && n.End>=Math.Min(anchor,Time(p.X)) &&
                n.Pitch>=Math.Min(pitch,Pitch(p.Y))&&n.Pitch<=Math.Max(pitch,Pitch(p.Y))));
            InvalidateVisual();return;
        }
        if(hit==null||initial.Count==0)return;
        int diff=Snap(Time(p.X)-anchor,S.GridTicks);
        if(mode=="move"&&Bar%S.GridTicks!=0)
        {
            int at=initial[hit].Tick;
            diff=Song.GridAt(at+Time(p.X)-anchor,S.GridTicks)-at;
        }
        int dp=Pitch(p.Y)-pitch;
        if(mode=="draw")
        {
            if(Math.Abs(origin.X-p.X)>4)hit.Length=Math.Clamp(Snap(Time(p.X)-hit.Tick,S.GridTicks),Math.Min(S.GridTicks,Limit-hit.Tick),Limit-hit.Tick);
        }
        else if(mode=="resize")
        {
            BeginEdit();
            foreach(var (n,b) in initial)n.Length=Math.Clamp(b.Length+diff,1,Limit-n.Tick);
        }
        else if(mode=="move")
        {
            BeginEdit();
            diff=Math.Clamp(diff,-initial.Values.Min(n=>n.Tick),Limit-initial.Values.Max(n=>n.End));
            dp=Math.Clamp(dp,-initial.Values.Min(n=>n.Pitch),127-initial.Values.Max(n=>n.Pitch));
            int oldPitch=hit.Pitch;
            foreach(var (n,b) in initial){n.Tick=b.Tick+diff;n.Pitch=b.Pitch+dp;}
            if(oldPitch!=hit.Pitch)S.Preview(hit.Pitch);
        }
        InvalidateVisual();
    }
    protected override void Finish()
    {
        mode="";initial.Clear();prior.Clear();hit=null;
        if(changed)S.Commit();else S.UpdateSelection();
        changed=false;
    }
}
