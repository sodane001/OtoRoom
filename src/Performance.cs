namespace OtoRoom;

public partial class Studio
{
    public FallingView View {get;private set;}=null!;
    public ScoreSurface Score {get;private set;}=null!;
    void BuildPerformance()
    {
        View=new(this);
        Score=new(this);
        Workspace.AddPanel("view","ピアノロールビュー","\uE8D6",WithTools(View,View.Toolbar),Row());
        var sheet=new DockPanel();sheet.Put(Score.Scroll,Dock.Right);sheet.Put(Score);
        Workspace.AddPanel("score","五線譜","\uE8A5",WithTools(sheet,Score.Toolbar),Row());
    }
    static DockPanel WithTools(FrameworkElement surface,StackPanel tools)
    {
        var area=new DockPanel();
        var row=area.Put(new DockPanel{Height=30,Background=B(Header)},Dock.Top);
        var scroller=new ScrollViewer{Content=tools,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        var left=row.Put(UI.Icon("\uE76B",()=>scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset-136),"左へ",22,11));
        var right=row.Put(UI.Icon("\uE76C",()=>scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset+136),"右へ",22,11),Dock.Right);
        row.Put(scroller);
        void Size()
        {
            left.Visibility=right.Visibility=tools.DesiredSize.Width>row.ActualWidth+.5?Visibility.Visible:Visibility.Collapsed;
            left.IsEnabled=scroller.HorizontalOffset>0;right.IsEnabled=scroller.HorizontalOffset<scroller.ScrollableWidth;
        }
        scroller.ScrollChanged+=(_,_)=>Size();row.SizeChanged+=(_,_)=>Size();
        scroller.PreviewMouseWheel+=(_,e)=>{scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset-e.Delta);e.Handled=true;};
        area.Put(surface);
        return area;
    }
    void RefreshPerformance(){View.Refresh();Score.Refresh();}
    void UpdatePerformance(int tick,bool force=false)
    {
        View.Sync(tick,force);
        Score.Follow(tick,force);
    }
    internal ContextMenu PerformanceTrackMenu()
    {
        var m=new ContextMenu();
        foreach(var (t,i) in Song.Tracks.Select((t,i)=>(t,i)))
        {
            foreach(var (item,j) in t.Items.Select((v,n)=>(v,n)).DistinctBy(x=>x.v.Instrument))
            {
            var row=Row();row.Put(new Border{Width=10,Height=10,Background=B(item.Tint(t))});
            row.Put(Label($"{i+1:00}　{t.Name}",13,Ink),margin:8).MaxWidth=180;
            row.Put(Label(item.Instrument,12,Muted));
            var entry=new MenuItem{Header=row,InputGestureText=i==Index&&item.Instrument==Item.Instrument?"✓":""};
            entry.Click+=(_,_)=>SelectPart(i,j);m.Items.Add(entry);
            }
        }
        return m;
    }
    internal void SetNoteLength(int length,bool apply)
    {
        LengthTicks=Prefs.Length=length;SavePreferences();
        lenBtn.Content=Unit(LengthTicks)+"  ▾";
        if(apply&&Selected.Count>0)ChangeNotes(n=>n.Length=Math.Min(length,Limit-n.Tick));
        Score.SyncSelection();
    }
}

public static class PerformanceTools
{
    public static void TrackLabel(Button button,Studio s,bool stage)
    {
        var t=s.Current;
        var row=Row();
        row.Put(new Border{Width=9,Height=12,Background=B(stage?t.Item.Tint(t):t.Tint)});
        row.Put(Label($"{s.Index+1:00}  {t.Item.Instrument}",12.5),margin:6).MaxWidth=119;
        row.Put(Glyph("\uE70D",10));button.Content=row;
    }
    public static ContextMenu Choices(string[] titles,int current,Action<int> choose)
        =>MenuOf(titles.Select<string,(string,string,Action?)>((label,i)=>(label,i==current?"✓":"",()=>choose(i))).ToArray());
}
