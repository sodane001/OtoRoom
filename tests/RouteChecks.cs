using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Reflection;
using OtoRoom;

static class RouteChecks
{
    static void Verify(bool condition,string name)
    {
        if(!condition)throw new InvalidOperationException(name);
        Console.WriteLine("OK   "+name);
    }
    static IEnumerable<T> Views<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T view)yield return view;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Views<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
    }
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static void Invoke(MenuItem item)=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,item));
    static ContextMenu Menu(Studio studio,string name)=>(ContextMenu)typeof(Studio).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(studio,null)!;
    public static void Run(Studio studio,FrameworkElement manager)
    {
        var menu=Menu(studio,"ToolbarMenu");
        var direct=menu.Items.OfType<MenuItem>().ToArray();
        Verify(direct.Length==studio.Workspace.All.Count()+2&&direct.Count(i=>i.HasItems)==1&&direct.All(i=>i.Header as string!="ウィンドウ"),"Tools directly lists windows, only VST is nested");
        var hide=direct[0];Invoke(hide);
        Verify(!studio.Workspace.Visible("arrange"),"menu hides the timeline");
        var toolPanel=studio.ToolManager();
        toolPanel.Measure(new Size(300,600));toolPanel.Arrange(new Rect(toolPanel.DesiredSize));
        Press(Views<Button>(toolPanel).First(b=>b.ToolTip as string=="表示する"));
        Verify(studio.Workspace.Visible("arrange"),"right tool list opens a hidden panel");
        Press(Views<Button>(manager).First(b=>b.ToolTip as string=="別ウィンドウに分離"));
        Verify(studio.Workspace.Floating("arrange"),"right tool list detaches a panel");
        studio.Workspace.Float("arrange");
        var meter=Menu(studio,"MeterMenu");
        Invoke(meter.Items.OfType<MenuItem>().First(m=>m.Header as string=="7 / 8"));
        Verify(studio.Song.Numerator==7&&studio.Song.Denominator==8,"meter picker 7/8");
        studio.Undo();
        int n=studio.Current.Effects.Count;
        Invoke(Menu(studio,"PresetMenu").Items.OfType<MenuItem>().Single(i=>i.Header as string=="ボーカルを整える"));
        Verify(studio.Current.Effects.Count==n+3,"FX preset through menu");
        studio.Undo();
        studio.OpenSounds();studio.UpdateLayout();
        var input=Views<TextBox>(studio.SoundBrowser).Single();
        input.Text="和楽器 尺八";studio.UpdateLayout();
        var listen=Views<Button>(studio.SoundBrowser).Single(b=>b.ToolTip as string=="試聴 / 停止　尺八");
        Press(listen);
        Verify(studio.Audio.PreviewSound==33&&studio.Current.Sound==0,"search and preview button");
        Press(Views<Button>(studio.SoundBrowser).Single(b=>b.ToolTip as string=="この音源でアイテムを追加　尺八"));
        Verify(studio.Current.Sound==33&&studio.Song.Tracks.Count==5&&studio.Current.Items.Count>1,"add instrument item to same track");
        studio.Undo();input.Clear();studio.Workspace.Activate("track");studio.UpdateLayout();
        studio.BrowseEffects();studio.UpdateLayout();
        var fx=Views<TextBox>(studio.FxBrowser).Single();
        fx.Text="コーラス";studio.UpdateLayout();
        Press(Views<Button>(studio.FxBrowser).Single(b=>b.ToolTip as string=="追加　コーラス"));
        Verify(studio.Chain.Last().Kind=="chorus"&&!studio.FxBrowser.IsVisible,"add chorus through browser");
        studio.Undo();fx.Clear();studio.Workspace.Restore();studio.UpdateLayout();
    }
    public static void Media(string folder)
    {
        foreach(var path in Directory.GetFiles(folder))
        {
            var source=AudioAsset.Read(path);
            Verify(source.Frames>30000&&source.Peak(100,20000)>.02,Path.GetFileName(path));
        }
    }
}
