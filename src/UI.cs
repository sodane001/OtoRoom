global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Controls.Primitives;
global using System.Windows.Input;
global using System.Windows.Media;
global using static OtoRoom.UI;
global using Button=System.Windows.Controls.Button;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Reflection;
namespace OtoRoom;

public partial class App:Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args is ["--check-plugin",var input]){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            Shutdown(PluginInstaller.Check(input));return;
        }
        if(e.Args.Length==1&&e.Args[0]=="--mcp"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            int code=Task.Run(McpTransport.Stdio).GetAwaiter().GetResult();Shutdown(code);return;
        }
        if(MainWindow!=null)return;
        AppTheme.Apply(Preferences.Load(Preferences.Config).Theme);
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        if(Tutorial.Run(e.Args)){Shutdown();return;}
        ProjectPicker? start=null;
        string? path=e.Args.Length>0?e.Args[0]:null;
        if(path!=null&&Directory.Exists(path))path=ProjectFolder.Find(path);
        RoomPlugin? imported=null;
        if(path!=null&&RoomPlugin.IsFile(path)){
            imported=PluginInstaller.Confirm(null,path,out var notified);
            if(imported==null||notified){Shutdown();return;}
            path=null;
        }
        if(path==null||!File.Exists(path)){
            start=new ProjectPicker();
            if(imported!=null)start.PluginAdded(imported);
            if(start.ShowDialog()!=true){Shutdown();return;}
        }
        var window=new Studio();
        MainWindow=window;ShutdownMode=ShutdownMode.OnMainWindowClose;window.Show();
        if(start!=null)window.StartProject(start);else window.Open(path!);
        if(start?.ImportedPlugin!=null)window.Workspace.Activate("plugins");
    }
}
public static class UI
{
    public static readonly string Version=typeof(UI).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    public const string Bg="#282A2D", Base="#151617",Header="#343639",Field="#1D1F21",Edge="#414346",Ink="#F0F0F0",Muted="#B9BEC3",Accent="#61DDCA",Dark="#112824",Hot="#FF7174";
    public static readonly FontFamily Face=new("Segoe UI, Yu Gothic UI"),Icons=new("Segoe Fluent Icons, Segoe MDL2 Assets"),Mono=new("Consolas");
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,SolidColorBrush> brushes=new();
    public static SolidColorBrush B(string hex)=>AppTheme.Brush(hex);
    internal static SolidColorBrush Raw(string hex)
    {
        if(!brushes.TryGetValue(hex,out var b)){b=new((Color)ColorConverter.ConvertFromString(hex));b.Freeze();brushes[hex]=b;}
        return b;
    }
    public static string Alpha(string hex,string a)=>"#"+a+hex[1..];
    public static TextBlock Label(string s,double size=13,string color=Ink,bool bold=false,FontFamily? font=null)=>new(){
        Text=s,Foreground=B(color),FontSize=size,FontFamily=font??Face,VerticalAlignment=VerticalAlignment.Center,
        FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
    public static TextBlock Glyph(string code,double size=15,string color=Muted)=>Label(code,size,color,false,Icons);
    public static T Put<T>(this Panel panel,T child,Dock dock=Dock.Left,double margin=0) where T:FrameworkElement
    {
        if(margin!=0)child.Margin=new(margin,0,margin,0);
        DockPanel.SetDock(child,dock);panel.Children.Add(child);return child;
    }
    public static StackPanel Row()=>new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    public static Border Box(UIElement child,string color,double radius=0,double padding=0)=>new(){Child=child,Background=B(color),CornerRadius=new(0),Padding=new(padding)};
    public static Border Divider()=>new(){Width=1,Height=20,Background=B("#434854"),Margin=new(8,0,8,0)};
    public static Button Btn(object label,Action action,string? tip=null,double width=double.NaN,double height=28,string? bg=null)
    {
        var btn=new Button{Content=label,ToolTip=tip,Width=width,Height=height,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        if(!double.IsNaN(width))btn.Padding=new(1);
        if(bg!=null)btn.Background=B(bg);
        btn.Click+=(_,_)=>action();
        return btn;
    }
    public static Button Icon(string code,Action action,string tip,double width=30,double size=15,string color=Ink)=>Btn(Glyph(code,size,color),action,tip,width);
    public static StackPanel Pair(string icon,string title,string ink=Ink,double size=13)
    {
        var row=Row();row.Put(Glyph(icon,size+1,ink));row.Put(Label(title,size,ink,true)).Margin=new(7,0,0,0);return row;
    }
    public static void Mark(Button b,bool on,string color=Accent)
    {
        b.Background=on?B(Alpha(color,"2A")):Brushes.Transparent;
        if(b.Content is TextBlock t)t.Foreground=B(on?color:Muted);
    }
    public static ContextMenu MenuOf(params (string title,string key,Action? action)[] entries)
    {
        var menu=new ContextMenu();
        foreach(var (title,key,action) in entries)
        {
            if(title=="-"){menu.Items.Add(new Separator{Opacity=.26,Margin=new(5,3,5,3)});continue;}
            var item=new MenuItem{Header=title,InputGestureText=key,IsEnabled=action!=null};
            item.Click+=(_,_)=>action?.Invoke();
            menu.Items.Add(item);
        }
        return menu;
    }
    public static void ShowMenu(FrameworkElement target,ContextMenu menu,bool mouse=false)
    {
        menu.PlacementTarget=target;menu.Placement=mouse?PlacementMode.MousePoint:PlacementMode.Bottom;
        menu.IsOpen=true;
    }
    public static Button Drop(string name,Func<ContextMenu> items,string? tip=null)
    {
        Button b=null!;b=Btn(name,()=>ShowMenu(b,items()),tip);return b;
    }
    public static void Rect(this DrawingContext dc,string c,double x,double y,double w,double h,double r=0)
    {
        if(w>0&&h>0)dc.DrawRectangle(B(c),null,new Rect(x,y,w,h));
    }
    // FormattedText can cache dispatcher-
    // specific glyph runs. Each offline renderer keeps an independent cache.
    [ThreadStatic] static Dictionary<(string,string,double,bool,FontFamily,double,bool),FormattedText>? glyphs;
    internal static void ClearTextCache()=>glyphs?.Clear();
    public static void Txt(this DrawingContext dc,string text,double x,double y,double size=12,string color=Muted,bool bold=false,FontFamily? font=null,double max=0)
    {
        var textCache=glyphs??=[];
        var k=(text,color,size,bold,font??Face,max,AppTheme.Literal);
        if(!textCache.TryGetValue(k,out var ft))
        {
            ft=new(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(font??Face,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,B(color),1.0);
            if(max>0){ft.MaxTextWidth=max;ft.MaxLineCount=1;ft.Trimming=TextTrimming.CharacterEllipsis;}
            if(textCache.Count>2400)textCache.Clear();
            textCache[k]=ft;
        }
        dc.DrawText(ft,new Point(x,y-ft.Height/2));
    }
    public static DrawingImage Logo()
    {
        using var colors=AppTheme.Artwork();
        var group=new DrawingGroup();
        using(var dc=group.Open())
        {
            var grad=new LinearGradientBrush(B("#86F6CC").Color,B("#30BFCB").Color,62);
            dc.DrawRoundedRectangle(grad,null,new Rect(0,0,64,64),16,16);
            var pen=new Pen(B("#102830"),5.5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            dc.DrawLine(pen,new(12,29),new(12,36));
            dc.DrawLine(pen,new(21,20),new(21,44));
            dc.DrawLine(pen,new(30,26),new(30,38));
            dc.DrawGeometry(null,pen,Geometry.Parse("M40,42 L40,16 L52,21 L52,29"));
            dc.DrawEllipse(B("#102830"),null,new(35,45),8,6.5);
        }
        group.Freeze();return new DrawingImage(group);
    }
}

public sealed class Fader:FrameworkElement
{
    public int Low,High,Value;
    public string Tint;
    public bool Vertical;
    public Action<int>? Changed;
    public Action? Begin,Done;
    public Fader(int low,int high,int value,string tint,bool vertical=false)
    {
        Low=low;High=high;Value=value;Tint=tint;Vertical=vertical;
        Cursor=vertical?Cursors.SizeNS:Cursors.SizeWE;
        if(vertical)Width=26;else Height=22;
    }
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight,k=(Value-Low)/(double)(High-Low);
        d.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        if(Vertical)
        {
            double x=w/2,y=h-8-k*(h-16);
            d.Rect(Base,x-2,6,4,h-12,2);d.Rect(Tint,x-1.5,y,3,h-6-y,2);
            for(int i=0;i<=10;i++)d.Rect("#555C68",2,8+i*(h-16)/10,i%5==0?6:4,1);
            d.Rect("#0E1015",x-9,y-7,18,16,3);d.Rect("#BCC3CF",x-8,y-7,16,14,2);d.Rect("#454D5B",x-8,y-1,16,2);
        }
        else
        {
            double x=6+k*(w-12),start=Low<0?w/2:5;
            d.Rect(Base,5,h/2-2,w-10,4,2);
            d.Rect(Tint,Math.Min(start,x),h/2-2,Math.Abs(x-start),4,2);
            d.Rect("#C9CDD0",x-3,h/2-7,6,14);d.Rect("#62666A",x-.5,h/2-5,1,10);
        }
    }
    void Set(Point p)
    {
        double k=Vertical?(ActualHeight-8-p.Y)/Math.Max(1,ActualHeight-16):(p.X-6)/Math.Max(1,ActualWidth-12);
        int val=Math.Clamp((int)Math.Round(k*(High-Low)+Low),Low,High);
        if(val==Value)return;
        Value=val;Changed?.Invoke(val);InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){CaptureMouse();Begin?.Invoke();Set(e.GetPosition(this));e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured)Set(e.GetPosition(this));}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e){Done?.Invoke();}
}
