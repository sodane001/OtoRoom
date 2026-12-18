using System.Windows.Interop;
using System.Windows.Media.Media3D;
namespace OtoRoom;

public partial class Studio
{
    Button toolsTab=null!;
    Popup? panelList;

    // The native key route also receives Space after a title drag or when no
    // control has WPF focus. Text editing and modal dialogs keep normal input.
    public void AttachCommands(Window window)
    {
        window.AddHandler(PreviewKeyDownEvent,new KeyEventHandler(Keys),true);
        window.SourceInitialized+=(_,_)=>{
            var source=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            source?.AddHook((IntPtr hwnd,int msg,IntPtr key,IntPtr data,ref bool handled)=>{
                if(msg==0x100 && window.IsActive && window.IsEnabled && !window.IsKeyboardFocusWithin &&
                    RunGesture(KeyInterop.KeyFromVirtualKey((int)key),Keyboard.Modifiers,((long)data&0x40000000)!=0))handled=true;
                return IntPtr.Zero;
            });
        };
        window.PreviewMouseDown+=(_,e)=>{
            if(!WritingText())return;
            var current=e.OriginalSource as DependencyObject;
            while(current!=null)
            {
                if(current is TextBoxBase)return;
                current=current is Visual or Visual3D?VisualTreeHelper.GetParent(current):LogicalTreeHelper.GetParent(current);
            }
            window.Focus();
        };
        window.AllowDrop=true;
        window.DragOver+=(_,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effects=DragDropEffects.Copy;};
        window.Drop+=OnFilesDropped;
    }
    static bool WritingText()=>Keyboard.FocusedElement is TextBoxBase or PasswordBox;
    ContextMenu ToolbarMenu()
    {
        var menu=new ContextMenu();
        // A name opens a hidden or background tab. Clicking the active tab hides it.
        foreach(var tool in Workspace.All)
        {
            if(tool.Id=="vst")continue;
            string key=ShortcutForWindow(tool.Id);
            var row=new MenuItem{Header=Pair(tool.Icon,tool.Title,Workspace.IsCurrent(tool.Id)?Accent:Ink),
                InputGestureText=(Workspace.Visible(tool.Id)?"✓   ":"")+(key==""?"\u2007\u2007":key),
                ToolTip=Workspace.IsCurrent(tool.Id)?"非表示にする":"このウィンドウを表示"};
            row.Click+=(_,_)=>{if(Workspace.IsCurrent(tool.Id))Workspace.Toggle(tool.Id);else Workspace.Activate(tool.Id);};
            menu.Items.Add(row);
        }
        menu.Items.Add(VstMenu());
        menu.Items.Add(new Separator{Opacity=.3});
        var all=new MenuItem{Header="すべて表示"};all.Click+=(_,_)=>Workspace.ShowAll();menu.Items.Add(all);
        var layout=new MenuItem{Header="初期配置に戻す"};layout.Click+=(_,_)=>Workspace.Restore();menu.Items.Add(layout);
        return menu;
    }
    string ShortcutForWindow(string id)=>ShortcutText(id switch{"arrange"=>"timeline","track"=>"props",_=>id});
    public void ShowTools()
    {
        if(panelList?.IsOpen==true){panelList.IsOpen=false;return;}
        panelList=new Popup{PlacementTarget=toolsTab,Placement=PlacementMode.Bottom,StaysOpen=false,
            AllowsTransparency=true,HorizontalOffset=toolsTab.ActualWidth-287,VerticalOffset=1};
        panelList.Closed+=(_,_)=>toolsTab.Background=B(Header);
        toolsTab.Background=B("#435058");
        WindowsChanged();
        panelList.IsOpen=true;
    }
    public void WindowsChanged()
    {
        if(panelList==null)return;
        var panel=ToolManager();
        panelList.Child=panel;
    }
    public FrameworkElement ToolManager()
    {
        var panel=new StackPanel{Width=285};
        var title=panel.Put(new DockPanel{Height=32,Background=B(Header)});
        title.Put(UI.Icon("\uE8BB",()=>{if(panelList!=null)panelList.IsOpen=false;},"一覧を閉じる",27,11),Dock.Right);
        title.Put(Label("ウィンドウ",13,Ink,true),margin:10);
        var legend=panel.Put(new DockPanel{Height=24});
        legend.Put(Label("表示",11,Muted),margin:7);
        legend.Put(Label("分離",11,Muted),Dock.Right,9);
        legend.Put(Label("ツール名を押すと前面に表示",11,Muted),margin:3);
        foreach(var t in Workspace.All)
        {
            var id=t.Id;
            bool shown=Workspace.Visible(id),floating=Workspace.Floating(id);
            var row=panel.Put(new DockPanel{Height=32,Background=B(Workspace.IsCurrent(id)?"#303B3D":Bg)});
            row.Put(UI.Icon(shown?"\uE73A":"\uE739",()=>Workspace.Toggle(id),shown?"非表示にする":"表示する",37,15,shown?Accent:Muted));
            row.Put(UI.Icon(floating?"\uE8A6":"\uE8A7",()=>Workspace.Float(id),floating?"本体に戻す":"別ウィンドウに分離",41,14,floating?Accent:Muted),Dock.Right);
            string key=ShortcutForWindow(id);
            if(key!="")row.Put(Label(key,10.5,Muted),Dock.Right,3);
            var jump=row.Put(Btn(Pair(t.Icon,t.Title,shown?Ink:Muted),()=>{
                if(panelList!=null)panelList.IsOpen=false;
                Workspace.Activate(id);
            },"表示してこのタブへ移動"));
            jump.HorizontalContentAlignment=HorizontalAlignment.Left;
        }
        var foot=panel.Put(new UniformGrid{Rows=1,Columns=2,Margin=new(5)});
        foot.Put(Btn("すべて表示",Workspace.ShowAll,null,double.NaN,27,Edge),margin:2);
        foot.Put(Btn("初期配置に戻す",()=>Workspace.Restore(),null,double.NaN,27,Edge),margin:2);
        var frame=Box(new ScrollViewer{Content=panel,MaxHeight=Math.Max(200,SystemParameters.WorkArea.Height-55),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Bg);frame.BorderThickness=new(1);frame.BorderBrush=B("#606468");
        return frame;
    }
    ContextMenu MeterMenu()
    {
        var mm=MenuOf(Meters.Select<(int N,int D),(string,string,Action?)>(m=>
            ($"{m.N} / {m.D}",m.N==Song.Numerator&&m.D==Song.Denominator?"✓":"",()=>SetMeter(m.N,m.D))).ToArray());
        var more=new MenuItem{Header="その他の拍子…"};
        more.Click+=(_,_)=>{
            var text=Prompt("拍子（分子 1〜16 ／ 分母 2・4・8・16）",$"{Song.Numerator}/{Song.Denominator}",8);
            if(text==null)return;
            var parts=text.Replace('／','/').Split('/');
            if(parts.Length==2&&int.TryParse(parts[0],out int n)&&int.TryParse(parts[1],out int d)&&ValidMeter(n,d))SetMeter(n,d);
            else Status("拍子は 3/4 や 6/8 の形式で入力してください。");
        };
        mm.Items.Add(more);return mm;
    }
}
