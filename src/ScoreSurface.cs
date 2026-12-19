using System.Windows.Controls.Primitives;
using static OtoRoom.PerformanceTools;
namespace OtoRoom;

// Read-only projection. A staff corresponds to a track + instrument, never just
// to the active item. It owns no editable notes and never checkpoints the song.
public sealed partial class ScoreSurface:FrameworkElement
{
    readonly Studio s;
    Song Song=>s.Song;
    sealed record Staff(int Index,Track Layer,string Name,bool Drums,Note[] Notes,bool Audio=false);
    Staff T=null!;
    readonly List<Staff> staves=[];
    public int StaffCount=>staves.Count;
    public string[] StaffNames=>staves.Select(t=>t.Name).ToArray();
    readonly List<StaffBar> measures=[];
    readonly List<(Note note,Point center,double radius)> heads=[];
    public readonly StackPanel Toolbar=Row();
    public readonly ScrollBar Scroll=new(){Orientation=Orientation.Vertical,Minimum=0,SmallChange=44,Width=14,Focusable=false};
    readonly Button clef,zoom,prev,next,follow;
    readonly TextBlock page=Label("",11.6,Muted);
    static readonly string[] clefs=["自動","ト音記号","ヘ音記号","大譜表"];
    static readonly int[] scales=[60,70,85,100,120,150,200];
    int clefMode,zoomIndex=2,first,anchorBar,capacity=1,wheelCarry;
    int revealStaff=-1;
    bool scrolling;
    public int FirstBar=>first;
    public int VisibleBars=>Math.Min(Song.Bars-first,capacity);
    public bool Grand=>clefMode==3;
    bool GrandStaff=>Grand&&!T.Drums&&!T.Audio;
    public void Clef(int index)
    {
        clefMode=Math.Clamp(index,0,3);SyncSelection();
    }
    public void Scale(int index){zoomIndex=Math.Clamp(index,0,scales.Length-1);SyncSelection();}
    public ScoreSurface(Studio studio)
    {
        s=studio;ClipToBounds=true;Focusable=true;Cursor=Cursors.Arrow;
        Toolbar.Put(Label("全パート・閲覧専用",12,Accent,true),margin:9);
        prev=Toolbar.Put(Icon("\uE76B",()=>Turn(-1),"前のページ",26,13));
        Toolbar.Put(page,margin:4);
        next=Toolbar.Put(Icon("\uE76C",()=>Turn(1),"次のページ",26,13));
        Toolbar.Put(Divider());
        clef=Toolbar.Put(UI.Drop("",()=>Choices(clefs,clefMode,Clef),"音部記号"));
        zoom=Toolbar.Put(UI.Drop("",()=>Choices(scales.Select(n=>n+"%").ToArray(),zoomIndex,Scale),"拡大率"));
        follow=Toolbar.Put(Btn("追従",()=>{s.Prefs.ScoreAutoScroll=!s.Prefs.ScoreAutoScroll;s.SavePreferences();SyncSelection();},"再生位置を追従"));
        Scroll.ValueChanged+=(_,_)=>{if(!scrolling){revealStaff=-1;stampDirty=true;InvalidateVisual();}};
    }
    public void Refresh()
    {
        staves.Clear();
        foreach(var (t,i) in Song.Tracks.Select((t,i)=>(t,i)))
        {
            foreach(var group in t.Items.Where(p=>p.Listed||t.Clips.Count==0&&t.Items.Count==1)
                .GroupBy(p=>(p.Instrument,p.Drums,p.Singer,id:p.Generator?.External?.Id)))
            {
                staves.Add(new(i,t,group.Key.Instrument,group.Key.Drums,group.SelectMany(m=>m.Notes).OrderBy(n=>n.Tick).ToArray()));
            }
            if(t.Clips.Count>0)staves.Add(new(i,t,"音声素材",false,[],true));
        }
        SyncSelection();
    }
    Note? lastSelected;
    public void SyncSelection()
    {
        clef.Content=clefs[clefMode]+" ▾";zoom.Content=scales[zoomIndex]+"% ▾";Mark(follow,s.Prefs.ScoreAutoScroll);
        var n=s.Selected.MinBy(x=>x.Tick);
        if(n!=null&&(!s.Audio.Playing||lastSelected!=n)){
            Reveal(n.Tick);revealStaff=staves.FindIndex(r=>r.Notes.Contains(n));
        }
        lastSelected=n;stampDirty=true;InvalidateVisual();
    }
    public void Follow(int tick,bool force)
    {
        if(force||s.Prefs.ScoreAutoScroll)Reveal(tick);
        if(IsVisible)InvalidateVisual();
    }
    void Reveal(int tick)
    {
        int bar=anchorBar=Math.Clamp(Song.Clock.BarIndex(tick),0,Song.Bars-1);
        if(bar<first||bar>=first+capacity)first=bar/capacity*capacity;
        first=Math.Clamp(first,0,Song.Bars-1);
    }
    public void Turn(int delta)
    {
        anchorBar=first=Math.Clamp(first+delta*capacity,0,(Song.Bars-1)/capacity*capacity);
        InvalidateVisual();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        wheelCarry+=e.Delta;int n=wheelCarry/120;wheelCarry%=120;
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))Scale(zoomIndex+n);
        else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)||Scroll.Maximum<=0)Turn(-n);
        else Scroll.Value=Math.Clamp(Scroll.Value-n*73,0,Scroll.Maximum);
        e.Handled=true;
    }
    public Point? ScreenPoint(Note note)
    {
        foreach(var h in heads)if(h.note==note)return h.center;
        return null;
    }
    public Point? StaffPoint(int tick,int pitch)
    {
        foreach(var m in measures)if(m.Index==Song.Clock.BarIndex(tick)&&m.Accept(pitch))
            return new(m.X(tick),m.Y(Step(pitch,false,m.Drums)));
        return null;
    }
    public Note? NoteAt(Point p)=>heads.FirstOrDefault(h=>(p-h.center).Length<=h.radius).note;
    public void SeekAt(Point p)
    {
        if(p.Y>ActualHeight-Footer)return;
        foreach(var m in measures)
        {
            if(!m.Bounds.Contains(p))continue;
            int tick=m.Start+Math.Clamp((int)Math.Round((p.X-m.StartX)/m.Px),0,m.Bar-1);
            s.Seek(tick);return;
        }
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        if(e.ChangedButton==MouseButton.Left)SeekAt(e.GetPosition(this));
        e.Handled=true;
    }
}
