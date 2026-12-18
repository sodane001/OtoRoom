using static OtoLoom.PerformanceTools;
namespace OtoLoom;

public sealed partial class ScoreSurface:FrameworkElement
{
    readonly Studio s;
    Song Song=>s.Song;
    Track T=>s.Current;
    public readonly StackPanel Toolbar=Row();
    readonly Button track,mode,length,apply,clef,alter,zoom,dot,prev,next,spacing;
    readonly TextBlock page=Label("",11.6,Muted);
    static readonly string[] clefs=["自動","ト音記号","ヘ音記号","大譜表"];
    static readonly string[] accidentals=["♭ フラット","♮ 通常","♯ シャープ"];
    static readonly int[] scales=[70,85,100,120,150,200];
    int clefMode,accidental,zoomIndex=2,first,anchorBar,perRow=1,capacity=1;
    bool input=true,dotted;
    public int FirstBar=>first;
    public int VisibleBars=>Math.Min(Song.Bars-first,capacity);
    public int Length=>s.LengthTicks*(dotted?3:2)/2;
    public bool Grand=>!T.Drums&&clefMode==3;
    int gridChoice;
    public int Grid=>gridChoice>0?gridChoice:s.LengthTicks is 32 or 16?s.LengthTicks:
        Math.Min(s.GridTicks,dotted?s.LengthTicks/2:s.LengthTicks);
    public void Clef(int index)
    {
        clefMode=Math.Clamp(index,0,clefs.Length-1);
        hover=null;Refresh();
    }
    readonly List<StaffBar> measures=[];
    readonly List<(Note note,Point center,double radius)> heads=[];
    Note? drag;
    Point origin;
    Dictionary<Note,Note> original=[];
    bool changed;
    Point? hover;
    (int tick,int pitch,bool flat)? candidate;
    Track? lastTrack;
    Note? lastSelection;
    int selectedTime;
    int wheelCarry;
    public ScoreSurface(Studio studio)
    {
        s=studio;ClipToBounds=true;SnapsToDevicePixels=false;
        track=Toolbar.Put(UI.Drop("",s.PerformanceTrackMenu,"表示・編集するトラック"));
        mode=Toolbar.Put(Btn(Label("音符入力",12.5),()=>{input=!input;SyncSelection();},"オンなら空白に音符を追加、オフなら再生位置を移動"));
        length=Toolbar.Put(UI.Drop("",()=>Choices(Studio.Units.Select(n=>DurationName(n)).ToArray(),Array.IndexOf(Studio.Units,s.LengthTicks),i=>s.SetNoteLength(Studio.Units[i],false)),"新しく入力する音符の長さ"));
        dot=Toolbar.Put(Btn(Label("付点",12.5),()=>{dotted=!dotted;SyncSelection();},"入力する音符の長さを 1.5 倍にする",40));
        alter=Toolbar.Put(UI.Drop("",()=>Choices(accidentals,accidental+1,i=>{accidental=i-1;SyncSelection();}),"入力する音符の臨時記号"));
        apply=Toolbar.Put(Btn("長さを適用",ApplyDuration,"選択した音符に左の音価を適用"));
        clef=Toolbar.Put(UI.Drop("",()=>Choices(clefs,clefMode,Clef),"ト音記号・ヘ音記号・ピアノ用の大譜表"));
        spacing=Toolbar.Put(UI.Drop("",()=>Choices(["自動",..Studio.Units.Select(Studio.Unit)],gridChoice==0?0:Array.IndexOf(Studio.Units,gridChoice)+1,
            i=>{gridChoice=i==0?0:Studio.Units[i-1];SyncSelection();}),"五線譜の入力グリッド"));
        Toolbar.Put(Divider());
        prev=Toolbar.Put(UI.Icon("\uE76B",()=>Turn(-1),"前の段へ",23,12));
        Toolbar.Put(page,margin:4);
        next=Toolbar.Put(UI.Icon("\uE76C",()=>Turn(1),"次の段へ",23,12));
        zoom=Toolbar.Put(UI.Drop("",()=>Choices(scales.Select(n=>n+"%").ToArray(),zoomIndex,i=>{zoomIndex=i;SyncSelection();}),"五線譜の拡大・縮小"));
        IsVisibleChanged+=(_,_)=>{if(IsVisible){hover=null;SyncSelection();}};
    }
    static string DurationName(int n)=>n switch
    {
        384=>"全音符",192=>"2分音符",96=>"4分音符",48=>"8分音符",32=>"8分3連符",
        24=>"16分音符",16=>"16分3連符",12=>"32分音符",_=>n+" tick"
    };
    public void ApplyDuration()
    {
        if(s.Selected.Count==0)return;
        s.Edit(()=>{foreach(var n in s.Selected)n.Length=Math.Min(Length,Song.Limit-n.Tick);});
    }
    public void Refresh()
    {
        if(lastTrack!=T)
        {
            lastTrack=T;first=0;Reveal(s.Selected.Count>0?s.Selected.Min(n=>n.Tick):s.PositionTick);
        }
        TrackLabel(track,s,false);SyncSelection();
    }
    public void SyncSelection()
    {
        Note? selected=s.Selected.Count==1?s.Selected.First():null;
        if(selected!=null&&drag==null&&(selected!=lastSelection||selectedTime!=selected.Tick))
        {
            selectedTime=selected.Tick;Reveal(selected.Tick);
        }
        lastSelection=selected;
        Mark(mode,input);Mark(dot,dotted);
        length.Content=DurationName(s.LengthTicks)+"  ▾";
        apply.IsEnabled=s.Selected.Count>0;
        alter.Content=accidentals[accidental+1].Split(' ')[0]+"  ▾";
        alter.FontSize=16;alter.IsEnabled=clef.IsEnabled=!T.Drums;
        clef.Content=(T.Drums?"打楽器":clefs[clefMode])+"  ▾";
        spacing.Content="グリッド  "+Studio.Unit(Grid)+"  ▾";
        stampDirty=true;
        zoom.Content=scales[zoomIndex]+"%  ▾";InvalidateVisual();
    }
    public void Follow(int tick,bool force)
    {
        if(drag==null&&(force||s.Prefs.ScoreAutoScroll))Reveal(tick);
        if(IsVisible)InvalidateVisual();
    }
    void Reveal(int tick)
    {
        int bar=anchorBar=Math.Clamp(tick/Song.Bar,0,Song.Bars-1);
        if(bar<first||bar>=first+capacity)first=bar/perRow*perRow;
        first=Math.Clamp(first,0,Song.Bars-1);
    }
    public void Turn(int delta)
    {
        anchorBar=first=Math.Clamp(first+delta*perRow,0,(Song.Bars-1)/perRow*perRow);
        hover=null;InvalidateVisual();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        wheelCarry+=e.Delta;int n=wheelCarry/120;wheelCarry%=120;
        if((Keyboard.Modifiers&ModifierKeys.Control)!=0)
        {
            zoomIndex=Math.Clamp(zoomIndex+n,0,scales.Length-1);SyncSelection();
        }
        else Turn(-n);
        e.Handled=true;
    }
    public Point? ScreenPoint(Note note)
    {
        foreach(var h in heads)if(h.note==note)return h.center;
        return null;
    }
    public Point? StaffPoint(int tick,int pitch)
    {
        foreach(var m in measures)if(m.Index==tick/Song.Bar&&m.Accept(pitch))
            return new(m.X(tick),m.Y(Step(pitch,false,m.Drums)));
        return null;
    }
    public Note? NoteAt(Point p)
    {
        double closest=double.PositiveInfinity;Note? found=null;
        foreach(var h in heads)
        {
            double dist=(p-h.center).Length;
            if(dist<=h.radius&&dist<=closest){closest=dist;found=h.note;}
        }
        return found;
    }
    (int tick,int pitch,bool flat)? Locate(Point p,int grid)
    {
        if(p.Y>ActualHeight-Footer)return null;
        foreach(var m in measures)
        {
            if(!m.Bounds.Contains(p))continue;
            int within=Math.Clamp(Snap((int)Math.Round((p.X-m.StartX)/m.Px),grid),0,(m.Bar-1)/grid*grid);
            int step=(int)Math.Round((m.BottomY-p.Y)*2/m.Space)+m.BottomStep;
            int note=m.Drums?FromDrumStep(step):Natural(step)+accidental;
            if(note<0||note>127||!m.Accept(note))return null;
            return (m.Index*m.Bar+within,note,!m.Drums&&accidental<0);
        }
        return null;
    }
    public Note? PlaceNote(int tick,int pitch,bool flat=false)
    {
        if(tick<0||tick>=Song.Limit||pitch is <0 or >127)return null;
        if(s.ClipSelection!=null)s.SelectAudio(null);
        var previous=T.Notes.Find(n=>n.Tick==tick&&n.Pitch==pitch);
        if(previous!=null){Select(previous,false);return previous;}
        var note=new Note{Tick=tick,Pitch=pitch,Length=Math.Min(Length,Song.Limit-tick),Velocity=s.DefaultVel,Flat=flat};
        s.Edit(()=>{T.Notes.Add(note);s.Selected.Clear();s.Selected.Add(note);});
        s.Preview(pitch);s.Roll.Follow(tick);return note;
    }
    void Select(Note note,bool ctrl)
    {
        if(s.ClipSelection!=null)s.SelectAudio(null);
        if(ctrl&&s.Selected.Remove(note)){s.UpdateSelection();return;}
        if(!ctrl&&!s.Selected.Contains(note))s.Selected.Clear();
        s.Selected.Add(note);s.UpdateSelection();s.Preview(note.Pitch,note.Velocity);s.Roll.Follow(note.Tick);
    }
    public void Press(Point p,bool right=false,bool ctrl=false,bool shift=false)
    {
        hover=null;
        var note=NoteAt(p);
        if(note!=null)
        {
            if(right)
            {
                s.Selected.Clear();s.Selected.Add(note);
                if(s.ClipSelection!=null)s.SelectAudio(null);
                s.DeleteNotes();return;
            }
            Select(note,ctrl);
            if(!s.Selected.Contains(note))return;
            drag=note;origin=p;changed=false;original=s.Selected.ToDictionary(n=>n,n=>n.Copy());
            return;
        }
        var at=Locate(p,Grid);
        if(at==null)return;
        if(right||shift||!input)
        {
            s.Selected.Clear();s.UpdateSelection();s.Seek(at.Value.tick);
            return;
        }
        PlaceNote(at.Value.tick,at.Value.pitch,at.Value.flat);
    }
    public void MoveTo(Point p)
    {
        if(drag==null)
        {
            hover=p;Cursor=NoteAt(p)!=null?Cursors.SizeAll:input?Cursors.Cross:Cursors.Arrow;
            InvalidateVisual();return;
        }
        if((p-origin).Length<3&&!changed)return;
        if(!T.Notes.Contains(drag))return;
        var dest=Locate(p,Grid);if(dest==null)return;
        var start=original[drag];
        int delta=Math.Clamp(dest.Value.tick-start.Tick,-original.Values.Min(n=>n.Tick),Song.Limit-original.Values.Max(n=>n.End));
        int pitch=dest.Value.pitch;
        if(Math.Abs(p.Y-origin.Y)<3)pitch=start.Pitch;
        int move=Math.Clamp(pitch-start.Pitch,-original.Values.Min(n=>n.Pitch),127-original.Values.Max(n=>n.Pitch));
        if(Math.Abs(p.X-origin.X)<3)delta=0;
        if(!changed&&delta==0&&move==0)return;
        if(!changed){s.Checkpoint();changed=true;}
        int prevPitch=drag.Pitch;
        foreach(var (n,b) in original){n.Tick=b.Tick+delta;n.Pitch=b.Pitch+move;n.Flat=move==0?b.Flat:dest.Value.flat;}
        if(drag.Pitch!=prevPitch)s.Preview(drag.Pitch);
        s.UpdateSelection();
    }
    public void Finish()
    {
        drag=null;original.Clear();
        if(changed)s.Commit();else s.UpdateSelection();
        changed=false;
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right))return;
        Press(e.GetPosition(this),e.ChangedButton==MouseButton.Right,Keyboard.Modifiers.HasFlag(ModifierKeys.Control),Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if(drag!=null)CaptureMouse();
        e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)=>MoveTo(e.GetPosition(this));
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e){if(drag!=null)Finish();}
    protected override void OnMouseLeave(MouseEventArgs e){hover=null;InvalidateVisual();}
}
