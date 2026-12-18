namespace OtoRoom;

public enum RollTool { Draw,Select,Box,Time,Erase }

public sealed class PianoRoll(Studio s):Board(s)
{
    protected override double Gutter=>T.Drums?127:65;
    protected override double Scale=>Math.Max(118,(W-Gutter)/4)*zoom;
    double zoom=1;
    public int Top=81;
    internal void OpenVocalView(PianoRoll? previous=null)
    {
        if(!Singing||!IsVisible||DisplayNotes.Count==0)return;
        if(previous!=null&&previous!=this&&T.Item.Vocal){
            Start=previous.Start;zoom=previous.zoom;Top=previous.Top;vocalRows=previous.vocalRows;
        }else Center();
        if(DisplayNotes.Count>0){
            int low=DisplayNotes.Min(n=>n.Pitch),high=DisplayNotes.Max(n=>n.Pitch);
            if(high-low<Rows)Top=Math.Clamp(Top,high,Math.Min(127,low+Rows-1));
            else if(!DisplayNotes.Any(n=>n.Tick<Last&&n.End>Start&&n.Pitch<=Top&&n.Pitch>Top-Rows))Center();
        }
        var n=!Mirrored?S.Selected.MinBy(t=>t.Tick):null;
        if(n==null&&!DisplayNotes.Any(t=>t.Tick<Last&&t.End>Start&&t.Pitch<=Top&&t.Pitch>Top-Rows))
            n=DisplayNotes.MinBy(t=>t.Tick);
        if(n!=null)Reveal(n);
        InvalidateVisual();
    }
    bool centerWhenVisible;
    bool Mirrored=>this==S.Roll&&S.SequencerNotes!=null;
    bool Singing=>T.Item.Vocal||Mirrored;
    IReadOnlyList<Note> DisplayNotes=>this==S.Roll?S.SequencerNotes??T.Notes:T.Notes;
    int vocalRows=14;
    double RowH=>Singing?Math.Clamp(Math.Floor((Line-Ruler)/vocalRows),13,22):Math.Clamp(Math.Floor((Line-Ruler)/14),11,15);
    double Line=>H-(H>(Singing?245:200)?56:0);
    internal bool InView(Note n)=>n.Pitch<=Top&&n.Pitch>Top-Rows&&n.Tick<Last&&n.End>Start;
    int Rows=>Math.Max(1,(int)((Line-Ruler)/RowH));
    public bool Ghost;
    public RollTool Tool=RollTool.Draw;
    public static string ToolTitle(RollTool tool)=>tool switch
    {
        RollTool.Draw=>"入力",RollTool.Select=>"選択",RollTool.Box=>"範囲選択",RollTool.Time=>"区間選択",_=>"消去"
    };
    public static string ToolInfo(RollTool tool)=>tool switch
    {
        RollTool.Draw=>"空白をクリックして入力　・　ドラッグで音長を指定",
        RollTool.Select=>"クリックで選択、Ctrl で追加・解除　・　ドラッグで移動、右端で長さを変更",
        RollTool.Box=>"ノートの上からでもドラッグで囲んで選択　・　Ctrl で追加、Alt で除外",
        RollTool.Time=>"横にドラッグして全音域を選択　・　Ctrl で追加、Alt で除外",
        _=>"クリックまたはドラッグで消去　・　1 回のドラッグをまとめて取り消せます"
    };
    public Point Cell(int tick,int pitch)=>new(X(tick),Y(pitch)+RowH/2);
    int Pitch(double y)=>Math.Clamp(Top-(int)Math.Floor((y-Ruler)/RowH),0,127);
    double Y(int pitch)=>Ruler+(Top-pitch)*RowH;
    protected override void Scroll(int steps)=>Top=Math.Clamp(Top+steps*3,Math.Min(127,Rows-1),127);
    protected override void OnRenderSizeChanged(SizeChangedInfo size)
    {
        base.OnRenderSizeChanged(size);
        if(!size.HeightChanged||size.PreviousSize.Height<=0||!IsVisible||!Singing||mode!=""||IsMouseCaptured)return;
        if(DisplayNotes.Count==0)return;
        int low=DisplayNotes.Min(n=>n.Pitch),high=DisplayNotes.Max(n=>n.Pitch);
        if(high-low>=Rows&&S.Selected.Count>0){low=S.Selected.Min(n=>n.Pitch);high=S.Selected.Max(n=>n.Pitch);}
        if(high-low<Rows)Top=Math.Clamp(Top,high,Math.Min(127,low+Rows-1));
    }
    public void Reveal(Note n)
    {
        Follow(n.Tick);
        if(n.Pitch>Top)Top=n.Pitch;
        else if(n.Pitch<=Top-Rows)Top=Math.Min(127,n.Pitch+Rows-1);
        InvalidateVisual();
    }
    public void Center()
    {
        centerWhenVisible=!IsVisible||H<=Ruler;
        if(Singing)vocalRows=DisplayNotes.Count==0?14:Math.Clamp(DisplayNotes.Max(n=>n.Pitch)-DisplayNotes.Min(n=>n.Pitch)+2,14,20);
        int center=DisplayNotes.Count==0?(T.Drums?43:65):(int)Math.Round(DisplayNotes.Average(n=>n.Pitch));
        if(T.Drums&&DisplayNotes.All(n=>n.Pitch>=35))center=Math.Max(center,34+(Rows+1)/2);
        int top=center+Rows/2;
        if(DisplayNotes.Count>0){
            int low=DisplayNotes.Min(n=>n.Pitch),high=DisplayNotes.Max(n=>n.Pitch);
            if(high-low<Rows)top=Math.Clamp(top,high,low+Rows-1);
        }
        Top=Math.Clamp(top,Math.Min(127,Rows-1),127);InvalidateVisual();
    }
    public override void Zoom(int steps){zoom=steps==0?1:Math.Clamp(zoom*Math.Pow(1.25,steps),.5,8);InvalidateVisual();}
    protected override void Paint(DrawingContext d)
    {
        if(centerWhenVisible&&IsVisible&&H>Ruler)Center();
        Scroll(0);
        d.Rect("#2E3033",0,0,Gutter,Ruler);
        d.Txt(T.Drums?"ドラム・打楽器":"音程",14,12,11);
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
                d.Txt(KeyName(p,true),7,y+RowH*.48,Math.Min(11,RowH-1),p is >=35 and <=81?Ink:Muted);
                d.Txt(p.ToString(),Gutter-22,y+RowH*.48,9,Muted);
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
        foreach(var other in (Ghost?Song.Tracks.SelectMany(t=>t.Items):T.Items).Where(m=>m!=T.Item&&m.Drums==T.Drums))
            foreach(var n in other.Notes)if(n.End>=Start&&n.Tick<Last)d.Rect("#444D5B",X(n.Tick),Y(n.Pitch)+2,n.Length*Pixels-1,RowH-4,2);
        var voice=T.Item.Vocal?S.Audio.VoiceOf(T.Item):null;
        foreach(var n in DisplayNotes)
        {
            if(n.Tick>=Last||n.End<Start||n.Pitch>Top||n.Pitch<Top-Rows)continue;
            double x=X(n.Tick)+.5,y=Y(n.Pitch)+1,w=Math.Max(3,n.Length*Pixels-1.5);
            bool sel=S.Selected.Contains(n);
            bool missing=voice?.Missing.Contains(n)==true;
            d.Rect(sel?"#F5FAFF":missing?"#F39B91":Mirrored?S.SequencerColor(n):T.Item.Vocal&&VoiceCurve.Rest(n)?"#929AA5":T.Tint,x,y,w,RowH-2,2.5);
            if(missing)d.Rect("#D33036",x,y+RowH-4,w,2,0);
            d.Rect("#48081120",x,y+RowH-4,w,2,1);
            if(T.Item.Vocal&&w>5&&!VoiceCurve.Rest(n)){
                var detail=voice?.Curves.GetValueOrDefault(n);
                var curve=detail is {Curve.Duration:>0}?detail.Value.Curve:VoiceCurve.Create(T.Item,n,null,null,Song.Frame(n.End)-Song.Frame(n.Tick));
                if(curve.Auto>0||n.Detune!=0||n.Vibrato!=0||n.Slide!=0){
                    double seconds=curve.Duration/(double)Synth.Rate;
                    double pre=detail is {Joined:true}?Math.Min(.055,detail.Value.Early/(double)Synth.Rate):0;
                    var path=new StreamGeometry();
                    using(var context=path.Open()){
                        int segments=Math.Clamp((int)Math.Ceiling(w*.65),6,360);
                        for(int i=0;i<=segments;i++){
                            double t=(seconds+pre)*i/segments-pre;
                            double shift=curve.Cents(t,pre>0);
                            double py=y+RowH*.74-Math.Clamp(shift*.01,-12,12)*RowH;
                            var point=new Point(x+w*t/seconds,py);
                            if(i==0)context.BeginFigure(point,false,false);else context.LineTo(point,true,false);
                        }
                    }
                    d.DrawGeometry(null,new Pen(B("#B5FFB5DA"),2.1),path);
                    d.DrawGeometry(null,new Pen(B("#D59A2255"),1.05),path);
                }
            }
            bool lyrics=Mirrored||T.Item.Vocal&&S.Prefs.ShowLyrics;
            if(lyrics&&w>=8&&w<23){
                string word=n.Lyric??"あ";
                if(word.Length>0)d.Txt(System.Globalization.StringInfo.GetNextTextElement(word),x+1,y+(RowH-2)*.47,Math.Min(12,w-2),Dark,true,max:w-1);
            }else if(w>=20){
                bool named=lyrics&&Singing&&w>=((n.Lyric?.Length??1)<=1?49:66);
                d.Txt(lyrics?n.Lyric??"あ":KeyName(n.Pitch,T.Drums),x+4,y+(RowH-2)*.47,Singing?12:10,Dark,true,max:w-(named?33:6));
                if(named)d.Txt(KeyName(n.Pitch),x+w-27,y+(RowH-2)*.48,10,"#394853",true,max:25);
            }
        }
        if(mode is "box" or "time" && ranged)
        {
            var r=mode=="box"?new Rect(origin,last):new Rect(new Point(origin.X,Ruler),new Point(last.X,Line));
            var pen=new Pen(B(remove?Hot:Accent),1){DashStyle=DashStyles.Dash};
            d.DrawRectangle(B(remove?"#2CFF7174":"#3059DEC2"),pen,r);
            r.Intersect(new Rect(Gutter,Ruler,Math.Max(0,W-Gutter),Math.Max(0,Line-Ruler)));
            if(r.Width>55)d.Txt(S.Selected.Count+" 音",r.Left+5,r.Top+10,11,Ink,true);
        }
        d.Pop();d.Pop();
        if(H>Line)
        {
            d.Rect("#212326",0,Line,W,H-Line);
            d.Rect("#414755",0,Line,W,1);
            d.Rect("#2A2F38",0,Line+1,Gutter-1,H-Line);
            d.Txt("ベロシティ",6,Line+15,10.5,Muted);
            for(int i=Start/Pulse*Pulse;i<=Last;i+=Pulse)if(i>=Start)d.Rect("#303540",X(i),Line+1,1,H-Line);
            foreach(var n in DisplayNotes)if(n.Tick>=Start&&n.Tick<Last)
            {
                double h=(H-Line-9)*n.Velocity/127;
                d.Rect(S.Selected.Contains(n)?Ink:Mirrored?S.SequencerColor(n):T.Tint,X(n.Tick)+1,H-h,5,h,2);
            }
        }
        if(T.Item.Vocal&&S.Audio.PhraseTick is int tick&&tick>=Start&&tick<Last)
            d.Rect(Accent,X(tick),Ruler,1.5,H-Ruler);
    }
    string mode="";
    Point origin,last;
    int anchor,pitch,verticalDelay;
    double rowOffset;
    bool changed,remove,ranged,add;
    Note? hit;
    Dictionary<Note,Note> initial=[];
    HashSet<Note> prior=[];
    Note? Find(Point p,bool projection=false)
    {
        int pitch=Pitch(p.Y),tick=Time(p.X);
        var notes=projection?DisplayNotes:T.Notes;
        for(int i=notes.Count-1;i>=0;i--){
            var n=notes[i];
            if(n.Pitch==pitch&&n.Tick<=tick&&X(n.End)+1>=p.X)return n;
        }
        return null;
    }
    string? LyricHint(Note? n)
    {
        if(!Singing||n==null)return null;
        string lyric=n.Lyric??(Mirrored?"":"あ");
        if(lyric.Length==0)lyric="歌詞なし";
        string source=Mirrored?S.SequencerSource(n):
            S.Audio.VoiceOf(T.Item)?.Missing.Contains(n)==true?"原音なし　・　歌詞または原音を確認してください":T.Item.SingerName;
        return $"{lyric}　　{KeyName(n.Pitch)}\n{Song.Position(n.Tick)}　・　{n.Length} tick　・　ベロシティ {n.Velocity}\n{source}";
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);ToolTip=null;
    }
    void BeginEdit(){if(!changed){S.Checkpoint();changed=true;}}
    protected override void Down(Point p,MouseButtonEventArgs e)
    {
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right))return;
        ToolTip=null;
        if(Mirrored&&e.ClickCount==2&&e.ChangedButton==MouseButton.Left){_=S.ConnectVocaloid7();e.Handled=true;return;}
        if(e.ClickCount==2&&e.ChangedButton==MouseButton.Left&&T.Item.Vocal&&Tool!=RollTool.Erase&&p.X>=Gutter&&p.Y<Line&&Find(p) is {} n){S.EditLyric(n);e.Handled=true;return;}
        if(Press(p,e.ChangedButton,Keyboard.Modifiers))CaptureMouse();
        e.Handled=true;
    }
    public bool Press(Point p,MouseButton button=MouseButton.Left,ModifierKeys modifiers=0)
    {
        if(p.Y<Ruler||p.Y>=H||mode!="")return false;
        S.ItemFocus=false;
        if(Mirrored){
            if(button==MouseButton.Left&&p.X>=Gutter){
                int tick=Time(p.X);
                var note=DisplayNotes.FirstOrDefault(n=>n.Tick<=tick&&tick<n.End&&(p.Y>=Line||n.Pitch==Pitch(p.Y)));
                S.Seek(note?.Tick??tick,this);
                if(note!=null)S.Status($"VOCALOID7　｜　{note.Lyric}　{KeyName(note.Pitch)}　・　{note.Length} tick　｜　ダブルクリックで編集画面へ");
            }
            return false;
        }
        if(S.ClipSelection!=null)S.SelectAudio(null);
        add=modifiers.HasFlag(ModifierKeys.Control);remove=modifiers.HasFlag(ModifierKeys.Alt);
        pitch=Pitch(p.Y);origin=last=p;anchor=Time(p.X);changed=ranged=false;
        if(p.X<Gutter){if(p.Y<Line)S.Preview(pitch);return false;}
        if(p.Y>=Line){mode="velocity";MovePoint(p);return true;}
        hit=Find(p);
        if(hit==null&&button==MouseButton.Left&&modifiers==0&&Tool==RollTool.Select){
            var other=T.Items.FirstOrDefault(m=>m!=T.Item&&(this!=S.VocalRoll||m.Vocal)&&m.Drums==T.Drums&&m.Notes.Any(n=>n.Pitch==pitch&&anchor>=n.Tick&&anchor<n.End));
            if(other!=null){
                int top=Top,start=Start;S.SelectPart(S.Index,T.Items.IndexOf(other),false,false);Top=top;Start=start;
                hit=Find(p);
            }
        }
        if(button==MouseButton.Right)
        {
            if(hit!=null&&(Tool is RollTool.Draw or RollTool.Erase)){S.Selected.Clear();S.Selected.Add(hit);S.DeleteNotes();}
            else
            {
                if(hit!=null&&!S.Selected.Contains(hit)){S.Selected.Clear();S.Selected.Add(hit);S.UpdateSelection();}
                if(hit==null)S.Seek(anchor,this);
                ShowMenu(this,S.NoteMenu(),true);
            }
            return false;
        }
        if(Tool==RollTool.Erase)
        {
            mode="erase";Erase(p,p);return true;
        }
        if(Tool is RollTool.Box or RollTool.Time || modifiers.HasFlag(ModifierKeys.Shift)||hit==null&&(add||Tool==RollTool.Select))
        {
            mode=Tool==RollTool.Time?"time":"box";prior=[..S.Selected];
            rowOffset=p.Y-Y(pitch);verticalDelay=0;
            if(!add&&!remove)S.Selected.Clear();
            if(hit!=null)
            {
                if(remove||add&&prior.Contains(hit))S.Selected.Remove(hit);else S.Selected.Add(hit);
            }
            S.UpdateSelection();InvalidateVisual();return true;
        }
        if(hit!=null)
        {
            if(add && S.Selected.Remove(hit)){S.UpdateSelection();return false;}
            if(!add&&!S.Selected.Contains(hit))S.Selected.Clear();
            S.Selected.Add(hit);S.Preview(hit.Pitch,hit.Velocity);
            mode=p.X>=X(hit.End)-Math.Min(7,hit.Length*Pixels*.33)?"resize":"move";
        }
        else
        {
            if(anchor<0||anchor>=Limit)return false;
            BeginEdit();
            int at=Song.GridAt(anchor,S.GridTicks,true);
            hit=new(){Pitch=pitch,Tick=at,Length=Math.Min(S.LengthTicks,Limit-at),Velocity=S.DefaultVel,Lyric=T.Item.Vocal?"あ":null};
            T.Notes.Add(hit);S.Selected.Clear();S.Selected.Add(hit);S.Preview(pitch);
            mode="draw";
        }
        initial=S.Selected.ToDictionary(n=>n,n=>n.Copy());
        S.UpdateSelection();return true;
    }
    void Erase(Point a,Point b)
    {
        int steps=Math.Max(1,(int)Math.Ceiling((a-b).Length/3));
        bool any=false;
        for(int i=0;i<=steps;i++)
        {
            var p=a+(b-a)*(i/(double)steps);
            if(p.X<Gutter||p.Y<Ruler||p.Y>=Line||Find(p) is not Note n)continue;
            BeginEdit();T.Notes.Remove(n);S.Selected.Remove(n);any=true;
        }
        if(any)S.UpdateSelection();
    }
    protected override void ViewportChanged()
    {
        if(mode is not ("box" or "time"))return;
        origin=new Point(X(anchor),Y(pitch)+rowOffset);
        MovePoint(last);
    }
    public bool CancelSelection()
    {
        if(mode is not ("box" or "time"))return false;
        S.Selected.Clear();S.Selected.UnionWith(prior);
        Release();if(IsMouseCaptured)ReleaseMouseCapture();
        S.Status("範囲選択を取り消しました");return true;
    }
    // Driven by the studio clock during capture, even when the pointer is held still.
    public void ScrollSelection()
    {
        if(!ranged||mode is not ("box" or "time")||W<=Gutter+40||Line<=Ruler+12)return;
        int start=Start,top=Top;
        double dx=last.X>W-16?last.X-(W-16):last.X<Gutter+16?last.X-(Gutter+16):0;
        if(dx!=0)Start=Math.Clamp(Start+Math.Sign(dx)*Math.Max(1,(int)Math.Round(Math.Min(18,Math.Abs(dx))/Pixels)),0,MaxStart);
        if(mode=="box"&&--verticalDelay<=0)
        {
            int dir=last.Y<Ruler+4?1:last.Y>Line-4?-1:0;
            if(dir!=0){Top=Math.Clamp(Top+dir,Math.Min(127,Rows-1),127);verticalDelay=3;}
        }
        if(start!=Start||top!=Top){ManualScroll();ViewportChanged();InvalidateVisual();}
    }
    public void MoveTo(Point p)=>MovePoint(p);
    public void Release(){if(mode!="")Finish();}
    protected override void MovePoint(Point p)
    {
        Point previous=last;last=p;
        if(mode=="")
        {
            var n=Find(p,true);
            var hint=p.Y>=Ruler&&p.Y<Line&&p.X>=Gutter?LyricHint(n):null;
            if((ToolTip as string)!=hint)ToolTip=hint;
            if(Mirrored){
                Cursor=p.X<Gutter?Cursors.Arrow:n!=null?Cursors.Hand:Cursors.SizeWE;
                return;
            }
            Cursor=p.X<Gutter?Cursors.Hand:p.Y>=Line?Cursors.SizeNS:
                Tool==RollTool.Erase?Cursors.No:Tool==RollTool.Time?Cursors.SizeWE:Tool==RollTool.Box?Cursors.Cross:
                n==null?(Tool==RollTool.Select?Cursors.Arrow:Cursors.Cross):p.X>=X(n.End)-Math.Min(7,n.Length*Pixels*.33)?Cursors.SizeWE:Cursors.SizeAll;
            return;
        }
        if(mode=="erase"){Erase(previous,p);return;}
        if(mode=="velocity")
        {
            var n=T.Notes.MinBy(n=>Math.Abs(X(n.Tick)+3-p.X));
            if(n!=null&&Math.Abs(X(n.Tick)+3-p.X)<10)
            {
                BeginEdit();n.Velocity=Math.Clamp((int)((H-p.Y)*127/Math.Max(1,H-Line-9)),1,127);
                S.Selected.Clear();S.Selected.Add(n);if(T.Item.Vocal)S.NotifyVoiceDrag(this);InvalidateVisual();
            }
            return;
        }
        if((origin-p).Length<3&&!changed&&!ranged)return;
        if(mode is "box" or "time")
        {
            ranged=true;
            int edge=Time(Math.Clamp(p.X,Gutter,Math.Max(Gutter,W)));
            int left=Math.Min(anchor,edge),right=Math.Max(anchor,edge);
            if(right==left)right++;
            int row=Pitch(Math.Clamp(p.Y,Ruler,Math.Max(Ruler,Line-1)));
            int low=Math.Min(pitch,row),high=Math.Max(pitch,row);
            S.Selected.Clear();if(add||remove)S.Selected.UnionWith(prior);
            foreach(var n in T.Notes)
            {
                if(n.Tick>=right||n.End<=left||mode=="box"&&(n.Pitch<low||n.Pitch>high))continue;
                if(remove)S.Selected.Remove(n);else S.Selected.Add(n);
            }
            S.UpdateSelection();S.Status(PianoRoll.ToolTitle(mode=="box"?RollTool.Box:RollTool.Time)+"　"+S.Selected.Count+" 音");
            return;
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
        if(T.Item.Vocal)S.NotifyVoiceDrag(this);
        InvalidateVisual();
    }
    protected override void Finish()
    {
        if(mode is "move" or "resize"&&!changed&&!add&&hit!=null&&Tool==RollTool.Select)
        {S.Selected.Clear();S.Selected.Add(hit);}
        mode="";ranged=false;initial.Clear();prior.Clear();hit=null;
        if(changed)S.Commit();else S.UpdateSelection();
        changed=false;
    }
}
