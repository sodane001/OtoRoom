namespace OtoRoom;

public enum RollTool { Draw,Select,Box,Time,Erase }

public sealed partial class PianoRoll(Studio s):Board(s)
{
    protected override double Gutter=>DrumMode?147:this==S.Roll&&(T.Drums||!S.OnlyActivePart&&T.Items.Any(m=>m.Drums))?127:65;
    protected override double Scale=>Math.Max(118,(W-Gutter)/4)*zoom*(DrumMode?2:1);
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
    bool Singing=>T.Item.Vocal||Vocaloid7.IsEditor(T.Item.Generator)||Mirrored;
    IReadOnlyList<Note> DisplayNotes=>this==S.Roll?S.SequencerNotes??T.Notes:T.Notes;
    int vocalRows=14;
    double RowH=>DrumMode?Math.Clamp(Math.Floor((Line-GridTop)/10),18,25):Singing?Math.Clamp(Math.Floor((Line-GridTop)/vocalRows),13,22):Math.Clamp(Math.Floor((Line-GridTop)/14),11,15);
    double Line=>H-(H>(Singing?245:200)?56:0);
    internal bool InView(Note n)=>(DrumMode?DrumRow(n.Pitch)>=0&&DrumRow(n.Pitch)<Rows:n.Pitch<=Top&&n.Pitch>Top-Rows)&&n.Tick<Last&&n.End>Start;
    int Rows=>Math.Max(1,(int)((Line-GridTop)/RowH));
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
    int Pitch(double y)=>DrumMode?DrumKey(y):Math.Clamp(Top-(int)Math.Floor((y-GridTop)/RowH),0,127);
    double Y(int pitch)=>GridTop+(DrumMode?DrumRow(pitch):Top-pitch)*RowH;
    protected override void Scroll(int steps){
        if(DrumMode)drumStart=Math.Clamp(drumStart-steps*3,0,Math.Max(0,128-Rows));
        else Top=Math.Clamp(Top+steps*3,Math.Min(127,Rows-1),127);
    }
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
        if(DrumMode){if(DrumRow(n.Pitch)<0||DrumRow(n.Pitch)>=Rows)drumStart=Math.Clamp(drumIndices[n.Pitch]-Rows/2,0,Math.Max(0,128-Rows));InvalidateVisual();return;}
        if(n.Pitch>Top)Top=n.Pitch;
        else if(n.Pitch<=Top-Rows)Top=Math.Min(127,n.Pitch+Rows-1);
        InvalidateVisual();
    }
    public void Center()
    {
        centerWhenVisible=!IsVisible||H<=GridTop;
        if(DrumMode){CenterDrums();InvalidateVisual();return;}
        var focus=DisplayNotes;
        // Keep the whole track in view when it fits. If the pitch range is
        // very wide, keep the active item readable and reachable first.
        if(!S.OnlyActivePart&&T.Items.Count>1){
            var all=InPaintOrder().SelectMany(NotesFor).ToArray();
            if(focus.Count==0||all.Length>0&&all.Max(n=>n.Pitch)-all.Min(n=>n.Pitch)<(Singing?20:Rows))focus=all;
        }
        if(Singing)vocalRows=focus.Count==0?14:Math.Clamp(focus.Max(n=>n.Pitch)-focus.Min(n=>n.Pitch)+2,14,20);
        if(focus!=DisplayNotes&&DisplayNotes.Count>0&&focus.Max(n=>n.Pitch)-focus.Min(n=>n.Pitch)>=Rows)focus=DisplayNotes;
        int center=focus.Count==0?(T.Drums?43:65):(int)Math.Round(focus.Average(n=>n.Pitch));
        if(T.Drums&&focus.All(n=>n.Pitch>=35))center=Math.Max(center,34+(Rows+1)/2);
        int top=center+Rows/2;
        if(focus.Count>0){
            int low=focus.Min(n=>n.Pitch),high=focus.Max(n=>n.Pitch);
            if(high-low<Rows)top=Math.Clamp(top,high,low+Rows-1);
        }
        Top=Math.Clamp(top,Math.Min(127,Rows-1),127);InvalidateVisual();
    }
    public override void Zoom(int steps){zoom=steps==0?1:Math.Clamp(zoom*Math.Pow(1.25,steps),.5,8);InvalidateVisual();}
    protected override void Paint(DrawingContext d)
    {
        if(centerWhenVisible&&IsVisible&&H>GridTop)Center();
        Scroll(0);
        d.Rect("#2E3033",0,0,Gutter,Ruler);
        DrawStrip(d);
        d.Txt(T.Drums?"ドラム・打楽器":"音程",14,12,11);
        d.PushClip(new RectangleGeometry(new Rect(0,GridTop,W,Math.Max(0,Line-GridTop))));
        if(DrumMode)DrawDrumCells(d);
        else for(int p=Top;p>=Math.Max(0,Top-Rows);p--)
        {
            double y=Y(p);bool black=p%12 is 1 or 3 or 6 or 8 or 10;
            string fill=black?"#212326":"#292B2E";
            int degree=!T.Drums&&Song.Guidance is {Visible:true} guide?guide.Degree(p):-2;
            if(degree!=-2)fill=degree<0?"#1B1D21":degree==0?"#214444":"#2D3638";
            d.Rect(fill,0,y,W,RowH);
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
                if(degree>=0){
                    d.Rect(degree==0?"#288D7C":"#6ECAB9",Gutter-9,y+1,7,RowH-3);
                    d.Txt(NoteLabel(p,T.Item),Gutter-39,y+RowH/2,10.5,black?"#F0F7FA":"#273649",degree==0);
                }else if(p%12==0)d.Txt(NoteLabel(p,T.Item),Gutter-25,y+6.5,10.5,"#273649",true);
            }
        }
        if(!DrumMode)VerticalLines(d,Line,Pixels*S.GridTicks<6?0:S.GridTicks);
        d.PushClip(new RectangleGeometry(new Rect(Gutter,GridTop,Math.Max(0,W-Gutter),H)));
        if(Ghost)foreach(var other in Song.Tracks.Where(t=>t!=T).SelectMany(t=>t.Items).Where(m=>m.Drums==T.Drums))
            foreach(var n in other.Notes)if(n.End>=Start&&n.Tick<Last)d.Rect("#444D5B",X(n.Tick),Y(n.Pitch)+2,n.Length*Pixels-1,RowH-4,2);
        foreach(var m in InPaintOrder())PaintItem(d,m);
        PaintPitch(d);
        if(mode is "box" or "time" && ranged)
        {
            var r=mode=="box"?new Rect(origin,last):new Rect(new Point(origin.X,GridTop),new Point(last.X,Line));
            var pen=new Pen(B(remove?Hot:Accent),1){DashStyle=DashStyles.Dash};
            d.DrawRectangle(B(remove?"#2CFF7174":"#3059DEC2"),pen,r);
            r.Intersect(new Rect(Gutter,GridTop,Math.Max(0,W-Gutter),Math.Max(0,Line-GridTop)));
            if(r.Width>55)d.Txt(S.Selected.Count+" 音",r.Left+5,r.Top+10,11,Ink,true);
        }
        d.Pop();d.Pop();
        if(H>Line)
        {
            d.Rect("#212326",0,Line,W,H-Line);
            d.Rect("#414755",0,Line,W,1);
            d.Rect("#2A2F38",0,Line+1,Gutter-1,H-Line);
            d.Txt("ベロシティ",6,Line+15,10.5,Muted);
            foreach(int i in Song.Beats(Start,Last))if(i>=Start)d.Rect("#303540",X(i),Line+1,1,H-Line);
            foreach(var m in InPaintOrder())PaintVelocities(d,m);
        }
        if(T.Item.Vocal&&S.Audio.PhraseTick is int tick&&tick>=Start&&tick<Last)
            d.Rect(Accent,X(tick),GridTop,1.5,H-GridTop);
    }
    string mode="";
    Point origin,last;
    int anchor,pitch,verticalDelay;
    double rowOffset;
    bool changed,remove,ranged,add;
    Note? hit;
    Dictionary<Note,Note> initial=[];
    HashSet<Note> prior=[];
    string? NoteHint(MusicItem? part,Note? n)
    {
        if(part==null||n==null)return null;
        bool projected=Projection(part)!=null;
        string lyric=part.Vocal||projected||Vocaloid7.IsEditor(part.Generator)?n.Lyric??(projected?"":"あ"):"";
        string source=projected?part==T.Item?S.SequencerSource(n):"VOCALOID7":
            S.Audio.VoiceOf(part)?.Missing.Contains(n)==true?"原音なし　・　歌詞または原音を確認してください":part.Instrument;
        return $"{lyric}　{NoteLabel(n.Pitch,part)}　　{Song.Position(n.Tick)}　・　{n.Length} tick　・　ベロシティ {n.Velocity}\n{T.Items.IndexOf(part)+1:00}　{part.Title}　｜　{source}"+(part.Vocal&&n.Delivery is {} d?"\n選択調声　｜　"+d.Hint:"")+(part.Vocal&&n.Emotion is {} moods?"\n感情カーブ　｜　"+moods.Label:"")+(part.Vocal&&(n.Humanize??part.Humanize) is {} h?"\n揺らぎ　｜　"+h.Hint:"")+(part.Vocal&&n.GeneratedBreath?"\n自動ブレス":"")+(part.Vocal&&n.PhraseBreak?"\nフレーズの区切り":"")+(part.Vocal&&n.LongVowel?"\n長音　｜　つながる前の母音を伸ばします":"");
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);ToolTip=null;if(DrumMode){hoverDrum=hoverStep=-1;InvalidateVisual();}
    }
    void BeginEdit(){if(!changed){S.Checkpoint();changed=true;}}
    protected override void Down(Point p,MouseButtonEventArgs e)
    {
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right))return;
        ToolTip=null;
        if(!Pencil&&e.ClickCount==2&&e.ChangedButton==MouseButton.Left&&p.X>=Gutter&&p.Y>=GridTop&&p.Y<Line){
            var (part,n)=NoteAt(p);
            if(part!=null&&Projection(part)!=null||part==null&&Mirrored){
                if(part!=null&&part!=T.Item)S.FocusRollItem(part,true);
                S.EditProjectedNote(n);e.Handled=true;return;
            }
            if(part!=null&&(part.Vocal||Vocaloid7.IsEditor(part.Generator))&&n!=null&&Tool!=RollTool.Erase){
                if(part!=T.Item)S.FocusRollItem(part,true);
                S.EditLyric(n);e.Handled=true;return;
            }
        }
        if(Press(p,e.ChangedButton,Keyboard.Modifiers))CaptureMouse();
        e.Handled=true;
    }
    public bool Press(Point p,MouseButton button=MouseButton.Left,ModifierKeys modifiers=0)
    {
        if(p.Y<Ruler||p.Y>=H||mode!="")return false;
        if(p.Y<GridTop){
            if(p.X<Gutter)S.RollScope(!S.OnlyActivePart);
            else if(PartAt(Time(p.X),true,modifiers.HasFlag(ModifierKeys.Alt)) is {} part){
                S.FocusRollItem(part,true);
                Center();
                if(button==MouseButton.Right)ShowMenu(this,S.ItemMenu(),true);
            }
            return false;
        }
        S.ItemFocus=false;
        if(S.ClipSelection!=null)S.SelectAudio(null);
        add=modifiers.HasFlag(ModifierKeys.Control);remove=modifiers.HasFlag(ModifierKeys.Alt);
        pitch=Pitch(p.Y);origin=last=p;anchor=Time(p.X);changed=ranged=false;
        dragPart=null;hit=null;
        if(p.X<Gutter){if(p.Y<Line&&!Mirrored)S.Preview(pitch);return false;}
        if(Pencil&&p.Y<Line)return StartStroke(p,button);
        if(DrumMode&&p.Y<Line&&Tool is RollTool.Draw or RollTool.Erase&&modifiers is ModifierKeys.None or ModifierKeys.Shift or ModifierKeys.Control){
            var inFront=PartAt(anchor);
            if(inFront==null||inFront.Drums)return StartDrum(p,button,modifiers);
        }
        if(p.Y<Line)(dragPart,hit)=NoteAt(p,remove&&Tool is RollTool.Draw or RollTool.Select);
        if((dragPart!=null&&Projection(dragPart)!=null)||Mirrored&&hit==null&&p.Y<Line&&PartAt(anchor)==null){
            if(button==MouseButton.Left){
                if(dragPart!=null&&dragPart!=T.Item)S.FocusRollItem(dragPart,true);
                S.Seek(hit?.Tick??anchor,this);
                if(hit!=null)S.Status($"VOCALOID7　｜　{hit.Lyric}　{NoteLabel(hit.Pitch,T.Item)}　・　{hit.Length} tick　｜　ダブルクリックで編集");
            }
            return false;
        }
        if(p.Y>=Line){if(button!=MouseButton.Left)return false;mode="velocity";MovePoint(p);return true;}
        if(button==MouseButton.Right)
        {
            if(dragPart!=null&&dragPart!=T.Item)S.FocusRollItem(dragPart,!S.Selected.Contains(hit!));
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
            if(add && S.Selected.Remove(hit)){FinishOwner(true);S.UpdateSelection();return false;}
            if(!add&&!S.Selected.Contains(hit))S.Selected.Clear();
            S.Selected.Add(hit);S.Preview(hit.Pitch,hit.Velocity,hit);
            mode=p.X>=X(hit.End)-Math.Min(7,hit.Length*Pixels*.33)?"resize":"move";
        }
        else
        {
            if(anchor<0||anchor>=Limit)return false;
            BeginEdit();
            int at=Song.GridAt(anchor,S.GridTicks,true);
            dragPart=PartAt(anchor)??T.Item;
            if(Covers(dragPart,anchor)&&at<dragPart.From)at=dragPart.From;
            if(!dragPart.Drums&&Song.Guidance is {Snap:true} scale)pitch=scale.Nearest(pitch);
            hit=new(){Pitch=pitch,Tick=at,Length=Math.Min(S.LengthTicks,Limit-at),Velocity=S.DefaultVel,Lyric=dragPart.Vocal||Vocaloid7.IsEditor(dragPart.Generator)?"あ":null};
            dragPart.Notes.Add(hit);S.Selected.Clear();S.Selected.Add(hit);S.Preview(pitch,null,hit);
            mode="draw";
        }
        initial=S.Selected.ToDictionary(n=>n,n=>n.Copy());
        S.UpdateSelection();return true;
    }
    // Once erased, the original note still shields the notes below it until button-up.
    readonly List<Note> erased=[];
    void Erase(Point a,Point b)
    {
        int steps=Math.Max(1,(int)Math.Ceiling((a-b).Length/3));
        bool any=false;
        for(int i=0;i<=steps;i++)
        {
            var p=a+(b-a)*(i/(double)steps);
            if(p.X<Gutter||p.Y<GridTop||p.Y>=Line)continue;
            int row=Pitch(p.Y),tick=Time(p.X);
            if(erased.Any(old=>old.Pitch==row&&old.Tick<=tick&&X(old.End)+1>=p.X))continue;
            var (part,n)=NoteAt(p);
            if(part==null||n==null||Projection(part)!=null)continue;
            BeginEdit();dragPart=part;erased.Add(n);part.Notes.Remove(n);S.Selected.Remove(n);any=true;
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
        if(mode=="pitch"){
            EndStroke(true);if(IsMouseCaptured)ReleaseMouseCapture();
            S.Status("ピッチの描画を取り消しました。");return true;
        }
        if(mode is not ("box" or "time"))return false;
        dragPart=null;S.Selected.Clear();S.Selected.UnionWith(prior);
        Release();if(IsMouseCaptured)ReleaseMouseCapture();
        S.Status("範囲選択を取り消しました");return true;
    }
    // Driven by the studio clock during capture, even when the pointer is held still.
    public void ScrollSelection()
    {
        if(!ranged||mode is not ("box" or "time")||W<=Gutter+40||Line<=GridTop+12)return;
        int start=Start,top=Top,firstDrum=drumStart;
        double dx=last.X>W-16?last.X-(W-16):last.X<Gutter+16?last.X-(Gutter+16):0;
        if(dx!=0)Start=Math.Clamp(Start+Math.Sign(dx)*Math.Max(1,(int)Math.Round(Math.Min(18,Math.Abs(dx))/Pixels)),0,MaxStart);
        if(mode=="box"&&--verticalDelay<=0)
        {
            int dir=last.Y<GridTop+4?1:last.Y>Line-4?-1:0;
            if(dir!=0){if(DrumMode)Scroll(dir);else Top=Math.Clamp(Top+dir,Math.Min(127,Rows-1),127);verticalDelay=3;}
        }
        if(start!=Start||top!=Top||firstDrum!=drumStart){ManualScroll();ViewportChanged();InvalidateVisual();}
    }
    public void MoveTo(Point p)=>MovePoint(p);
    public void Release(){if(mode!="")Finish();}
    protected override void MovePoint(Point p)
    {
        Point previous=last;last=p;
        if(mode=="pitch"){DrawStroke(previous,p);return;}
        if(mode==""&&Pencil&&p.Y>=GridTop&&p.Y<Line&&p.X>=Gutter){
            Cursor=Cursors.Pen;ToolTip=null;return;
        }
        if(mode=="")
        {
            if(p.Y>=Ruler&&p.Y<GridTop){
                var row=PartAt(Time(p.X),true);
                ToolTip=p.X<Gutter?"トラック全体 / 選択中のアイテムだけを切り替え":row==null?null:row.Title+"　｜　"+row.Instrument+"　・　クリックで選択、Alt で重なりを切り替え";
                Cursor=Cursors.Hand;return;
            }
            if(DrumMode&&HoverDrum(p))return;
            var (part,n)=NoteAt(p);
            var hint=p.Y>=GridTop&&p.Y<Line&&p.X>=Gutter?NoteHint(part,n):null;
            if((ToolTip as string)!=hint)ToolTip=hint;
            if(part!=null?Projection(part)!=null:Mirrored){
                Cursor=p.X<Gutter?Cursors.Arrow:n!=null?Cursors.Hand:Cursors.SizeWE;
                return;
            }
            Cursor=p.X<Gutter?Cursors.Hand:p.Y>=Line?Cursors.SizeNS:
                Tool==RollTool.Erase?Cursors.No:Tool==RollTool.Time?Cursors.SizeWE:Tool==RollTool.Box?Cursors.Cross:
                n==null?(Tool==RollTool.Select?Cursors.Arrow:Cursors.Cross):p.X>=X(n.End)-Math.Min(7,n.Length*Pixels*.33)?Cursors.SizeWE:Cursors.SizeAll;
            return;
        }
        if(mode=="drum"){StrokeDrum(previous,p);return;}
        if(mode=="erase"){Erase(previous,p);return;}
        if(mode=="velocity")
        {
            var (part,n)=VelocityAt(p);
            if(part!=null&&n!=null)
            {
                BeginEdit();dragPart=part;n.Velocity=Math.Clamp((int)((H-p.Y)*127/Math.Max(1,H-Line-9)),1,127);
                S.Selected.Clear();S.Selected.Add(n);S.NotifyVoiceDrag(this);InvalidateVisual();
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
            int row=Pitch(Math.Clamp(p.Y,GridTop,Math.Max(GridTop,Line-1)));
            int low=Math.Min(pitch,row),high=Math.Max(pitch,row);
            S.Selected.Clear();if(add||remove)S.Selected.UnionWith(prior);
            foreach(var item in EditableItems())foreach(var n in item.Notes)
            {
                bool outside=DrumMode?(DrumRow(n.Pitch)-DrumRow(low))*(DrumRow(n.Pitch)-DrumRow(high))>0:n.Pitch<low||n.Pitch>high;
                if(n.Tick>=right||n.End<=left||mode=="box"&&outside)continue;
                if(remove)S.Selected.Remove(n);else S.Selected.Add(n);
            }
            S.UpdateSelection();S.Status(PianoRoll.ToolTitle(mode=="box"?RollTool.Box:RollTool.Time)+"　"+S.Selected.Count+" 音");
            return;
        }
        if(hit==null||initial.Count==0)return;
        int diff=Snap(Time(p.X)-anchor,S.GridTicks);
        if(mode=="move"&&(Song.Clock.MixedMeter||Bar%S.GridTicks!=0))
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
            if(!T.Drums&&dp!=0&&Song.Guidance is {Snap:true} guide&&dragPart is {Drums:false}){
                int from=initial[hit].Pitch;dp=Math.Clamp(guide.Nearest(from+dp,dp)-from,-initial.Values.Min(n=>n.Pitch),127-initial.Values.Max(n=>n.Pitch));
            }
            int oldPitch=hit.Pitch;
            int rows=DrumMode?DrumRow(Pitch(p.Y))-DrumRow(pitch):0;
            if(DrumMode)rows=Math.Clamp(rows,-initial.Values.Min(n=>drumIndices[n.Pitch]),127-initial.Values.Max(n=>drumIndices[n.Pitch]));
            foreach(var (n,b) in initial){n.Tick=b.Tick+diff;n.Pitch=DrumMode?drumKeys[drumIndices[b.Pitch]+rows]:b.Pitch+dp;}
            if(oldPitch!=hit.Pitch)S.Preview(hit.Pitch,hit.Velocity,hit);
        }
        S.NotifyVoiceDrag(this);
        InvalidateVisual();
    }
    protected override void Finish()
    {
        if(mode=="pitch"){EndStroke(false);return;}
        if(mode is "move" or "resize"&&!changed&&!add&&hit!=null&&Tool==RollTool.Select)
        {S.Selected.Clear();S.Selected.Add(hit);}
        stroked.Clear();bool choose=mode is "drum" or "move" or "resize" or "velocity" or "draw" or "box" or "time";
        mode="";ranged=false;initial.Clear();prior.Clear();erased.Clear();hit=null;
        FinishOwner(choose);
        if(changed)S.Commit();else S.UpdateSelection();
        changed=false;
    }
}
