using System.Text.Json;
using System.Windows.Threading;
namespace OtoRoom;

// Hidden and floating tabs keep their place in the main tree. Closing and
// reopening a tool does not destroy the user's splits or tab order.
public sealed class Partition
{
    public List<string> Tabs {get;set;}=[];
    public string Active {get;set;}="";
    public bool Across {get;set;}
    public double Ratio {get;set;}=.5;
    public Partition? A {get;set;}
    public Partition? B {get;set;}
    public static Partition Leaf(params string[] ids)=>new(){Tabs=[..ids],Active=ids[0]};
    public static Partition Split(Partition a,Partition b,bool across,double ratio=.5)=>new(){A=a,B=b,Across=across,Ratio=ratio};
    public static Partition Default()=>Split(Split(Leaf("arrange","view"),Leaf("roll","score","mix","beat","settings","utau","mcp","vocaloid"),false,.46),
        Split(Leaf("track","sounds","actions","fxpanel","synth","chord","arp"),Leaf("fx","media","vst","tune","lyrics","stamps"),false,.42),true,.73);
    public IEnumerable<string> Keys()=>A==null?Tabs:A.Keys().Concat(B!.Keys());
    public Partition? Find(string tab)=>A==null?(Tabs.Contains(tab)?this:null):A.Find(tab)??B!.Find(tab);
    public Partition? Remove(string id)
    {
        if(A==null)
        {
            Tabs.Remove(id);
            if(Tabs.Count==0)return null;
            if(Active==id)Active=Tabs[0];
            return this;
        }
        A=A.Remove(id);B=B!.Remove(id);
        return A==null?B:B==null?A:this;
    }
    public Partition Insert(string id,Partition node)
    {
        if(A==null)return Tabs.Contains(id)?node:this;
        A=A.Insert(id,node);B=B!.Insert(id,node);return this;
    }
    public bool Valid()=>A==null?B==null&&Tabs is {Count:>0}&&Tabs.Contains(Active)
        :B!=null&&A.Valid()&&B.Valid()&&Ratio is >=.01 and <=.99;
}

public sealed class FloatState
{
    public List<string> Tabs {get;set;}=[];
    public string Active {get;set;}="";
    public double X {get;set;}
    public double Y {get;set;}
    public double Width {get;set;}
    public double Height {get;set;}
}
public sealed class WorkspaceState
{
    public Partition Root {get;set;}=Partition.Default();
    public HashSet<string> Hidden {get;set;}=["settings","vst","fxpanel","utau","mcp","vocaloid","tune","synth","lyrics","stamps","chord","arp","beat"];
    public List<FloatState> Floating {get;set;}=[];
}

public sealed class DockWorkspace:Grid
{
    readonly Studio owner;
    public record Tool(string Id,string Title,string Icon,FrameworkElement Body,StackPanel Actions);
    readonly Dictionary<string,Tool> tools=[];
    readonly Dictionary<FloatState,Window> windows=[];
    WorkspaceState state=new();
    const string DataKey="OtoRoom.Panel";
    public static string Config=>Path.Combine(Studio.SettingsFolder,"workspace.json");
    public IEnumerable<Tool> All=>tools.Values;
    public bool Visible(string id)=>!state.Hidden.Contains(id);
    public bool Floating(string id)=>Host(id)!=null;
    // Enlarging a tab is transient. Never serialize a flattened layout.
    string? enlarged;
    public bool IsCurrent(string id)=>Visible(id)&&(Host(id)?.Active??enlarged??state.Root.Find(id)?.Active)==id;
    internal bool Enlarged(string id)=>Host(id) is {} host
        ?windows.TryGetValue(host,out var w)&&w.WindowState==WindowState.Maximized:enlarged==id;
    internal void ToggleEnlarge(string id)
    {
        if(!IsCurrent(id))return;
        if(Host(id) is {} host){
            if(windows.TryGetValue(host,out var w))w.WindowState=Enlarged(id)?WindowState.Normal:WindowState.Maximized;
        }else{
            enlarged=Enlarged(id)?null:id;
            Redraw();
        }
    }
    public bool Grouped(string a,string b)=>Host(a)==Host(b)&&(Floating(a)||state.Root.Find(a)==state.Root.Find(b));
    FloatState? Host(string id)=>state.Floating.FirstOrDefault(w=>w.Tabs.Contains(id));
    public DockWorkspace(Studio owner)
    {
        this.owner=owner;Background=B(Base);Margin=new(2,0,2,0);
    }
    public void AddPanel(string id,string title,string icon,FrameworkElement body,StackPanel toolsRow)
    {
        tools.Add(id,new(id,title,icon,body,toolsRow));
    }
    readonly Dictionary<string,string> additional=[];
    internal void AddTool(string id,string title,string icon,FrameworkElement body,string target="roll")
    {
        AddPanel(id,title,icon,new ToolViewport(id,body),Row());additional.Add(id,target);
    }
    internal static bool PluginTab(string? id)=>id?.StartsWith("plugin:",StringComparison.Ordinal)==true;
    // A layout can travel to a machine without these packages. Remove only
    // missing extension tabs, preserving other tabs in the same floating group.
    void PrunePlugins(WorkspaceState layout)
    {
        bool Missing(string id)=>PluginTab(id)&&!tools.ContainsKey(id);
        foreach(string id in layout.Root.Keys().Where(Missing).Distinct().ToArray())
            layout.Root=layout.Root.Remove(id)??throw new InvalidDataException();
        layout.Hidden.RemoveWhere(Missing);
        foreach(var host in layout.Floating){
            host.Tabs.RemoveAll(Missing);
            if(Missing(host.Active)&&host.Tabs.Count!=0)host.Active=host.Tabs[0];
        }
        layout.Floating.RemoveAll(f=>f.Tabs.Count==0);
    }
    internal void SetPluginTools(IEnumerable<PluginPane> panes,bool initial)
    {
        var old=tools.Keys.Where(PluginTab).ToArray();
        foreach(var id in old){additional.Remove(id);tools.Remove(id);}
        foreach(var pane in panes)AddTool(pane.Id,pane.Caption,"\uE74C",pane,"track");
        if(initial)return;
        foreach(string id in old.Where(id=>!tools.ContainsKey(id))){
            if(enlarged==id)enlarged=null;
            Detach(id);
        }
        PrunePlugins(state);AddMissing(state);Redraw();
    }
    void AddMissing(WorkspaceState placement)
    {
        foreach(var (key,target) in additional){
            if(placement.Root.Find(key)!=null)continue;
            var group=placement.Root.Find(target)??throw new InvalidDataException();
            group.Tabs.Add(key);placement.Hidden.Add(key);
        }
    }
    public void Activate(string id)
    {
        state.Hidden.Remove(id);
        if(Host(id) is FloatState host)
        {
            host.Active=id;
            if(windows.TryGetValue(host,out var win))
            {
                if(win.WindowState==WindowState.Minimized)win.WindowState=WindowState.Normal;
                if(owner.Opacity>0)win.Activate();
            }
        }
        else{
            if(enlarged!=id)enlarged=null;
            state.Root.Find(id)!.Active=id;
        }
        Redraw();
    }
    public void Toggle(string id)
    {
        if(!Visible(id)){Activate(id);return;}
        if(enlarged==id)enlarged=null;
        state.Hidden.Add(id);Detach(id);Redraw();
        owner.Status(tools[id].Title+" を非表示にしました。右上の「ツール」で再表示できます。");
    }
    public void ShowAll()
    {
        if(state.Hidden.Count==tools.Count)
        {
            foreach(var id in tools.Keys)
            {
                var group=state.Root.Find(id)!;
                group.Active=group.Tabs[0];
            }
        }
        enlarged=null;state.Hidden.Clear();Redraw();
    }
    void Detach(string id)
    {
        if(Host(id) is not FloatState host)return;
        host.Tabs.Remove(id);
        if(host.Tabs.Count!=0)
        {
            if(host.Active==id)host.Active=host.Tabs[0];
            return;
        }
        state.Floating.Remove(host);
        if(windows.Remove(host,out var win))
        {
            win.Content=null;win.Close();
        }
    }
    string? Neighbor(string id)=>state.Root.Find(id)?.Tabs.FirstOrDefault(t=>t!=id&&Visible(t)&&!Floating(t));
    public void Place(string src,string target,string zone)
    {
        if(!tools.ContainsKey(src)||!tools.ContainsKey(target))return;
        if(src==target)
        {
            if(zone=="中央"||Floating(src)||Neighbor(src) is not string other)return;
            target=other;
        }
        enlarged=null;state.Hidden.Remove(src);state.Hidden.Remove(target);
        var destination=Host(target);
        Detach(src);
        if(destination!=null)
        {
            destination.Tabs.Insert(destination.Tabs.IndexOf(target)+1,src);destination.Active=src;
        }
        else
        {
            var root=state.Root.Remove(src)!;
            var group=root.Find(target)!;
            if(zone=="中央")
            {
                group.Tabs.Insert(group.Tabs.IndexOf(target)+1,src);
                group.Active=src;
            }
            else
            {
                var a=Partition.Leaf(src);var b=group;
                if(zone is "右" or "下")(a,b)=(b,a);
                root=root.Insert(target,Partition.Split(a,b,zone is "左" or "右"));
            }
            state.Root=root;
        }
        Redraw();
        owner.Status(tools[src].Title+(zone=="中央"?" をタブにまとめました":" をドッキングしました"));
    }
    public void Float(string id)
    {
        enlarged=null;state.Hidden.Remove(id);
        if(Floating(id))
        {
            Detach(id);state.Root.Find(id)!.Active=id;
        }
        else
        {
            var next=new FloatState{Tabs=[id],Active=id,Width=id is "roll" or "arrange" or "mix" or "score" or "view"?930:id=="settings"?620:id=="vst"?535:430,Height=520};
            if(additional.ContainsKey(id)){
                var size=ToolViewport.Floating(id);
                next.Width=Math.Min(size.Width,SystemParameters.WorkArea.Width);
                next.Height=Math.Min(size.Height,SystemParameters.WorkArea.Height);
            }
            if(id=="vocaloid"){
                next.Width=Math.Min(1240,SystemParameters.WorkArea.Width);
                next.Height=Math.Min(800,SystemParameters.WorkArea.Height);
            }
            state.Floating.Add(next);
            OpenFloat(next,false);
        }
        Redraw();
    }
    void OpenFloat(FloatState host,bool restore)
    {
        var bounds=SystemParameters.WorkArea;
        var window=new Window{Owner=owner,Icon=Logo(),FontFamily=Face,FontSize=13,
            WindowStartupLocation=restore?WindowStartupLocation.Manual:WindowStartupLocation.CenterOwner,
            Width=Math.Clamp(host.Width,295,Math.Max(295,SystemParameters.VirtualScreenWidth)),
            Height=Math.Clamp(host.Height,175,Math.Max(175,SystemParameters.VirtualScreenHeight)),
            MinHeight=175,MinWidth=295,Background=B(Base),ShowInTaskbar=false,UseLayoutRounding=true,SnapsToDevicePixels=true};
        if(restore)
        {
            var desktop=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
            window.Left=desktop.Contains(new Point(host.X+36,host.Y+12))?host.X:bounds.X+20;
            window.Top=desktop.Contains(new Point(host.X+36,host.Y+12))?host.Y:bounds.Y+20;
        }
        windows.Add(host,window);
        owner.AttachCommands(window);
        window.Closing+=(_,_)=>{
            if(windows.Remove(host))
            {
                window.Content=null;
                foreach(string tab in host.Tabs)state.Hidden.Add(tab);
                state.Floating.Remove(host);
                Redraw();
            }
        };
        if(owner.Opacity==0){window.Opacity=0;window.ShowActivated=false;}
        window.Show();
    }
    void Redraw()
    {
        foreach(var t in tools.Values)
            foreach(FrameworkElement child in new FrameworkElement[]{t.Body,t.Actions})
                if(child.Parent is Panel old)old.Children.Remove(child);
        Children.Clear();
        var main=enlarged==null?Build(state.Root):Group([enlarged],enlarged,false);
        if(main==null)
        {
            var box=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            box.Put(Label("表示するウィンドウを選んでください",15,Ink));
            box.Put(Btn("ツールを開く",owner.ShowTools,null,205,32,Edge)).Margin=new(0,15,0,8);
            box.Put(Btn("初期配置に戻す",()=>Restore()));
            main=box;
        }
        Children.Add(main);
        foreach(var (host,win) in windows)
        {
            win.Title=tools[host.Active].Title+"   —   OtoRoom";
            win.Content=Group(host.Tabs,host.Active,true);
        }
        owner.WindowsChanged();
    }
    FrameworkElement? Build(Partition node)
    {
        if(node.A==null)
        {
            var tabs=node.Tabs.Where(id=>Visible(id)&&!Floating(id)).ToList();
            if(tabs.Count==0)return null;
            if(!tabs.Contains(node.Active))node.Active=tabs[0];
            return Group(tabs,node.Active,false);
        }
        var first=Build(node.A);var second=Build(node.B!);
        if(first==null)return second;if(second==null)return first;
        var grid=new Grid{ClipToBounds=true};
        var a=grid.Put(first);var b=grid.Put(second);
        var bar=grid.Put(new GridSplitter{Background=B(Base),ResizeBehavior=GridResizeBehavior.PreviousAndNext,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,Focusable=false});
        var x=new GridLength(node.Ratio,GridUnitType.Star);var y=new GridLength(1-node.Ratio,GridUnitType.Star);
        if(node.Across)
        {
            grid.ColumnDefinitions.Add(new(){Width=x,MinWidth=135});grid.ColumnDefinitions.Add(new(){Width=new(4)});grid.ColumnDefinitions.Add(new(){Width=y,MinWidth=165});
            Grid.SetColumn(bar,1);Grid.SetColumn(b,2);bar.ResizeDirection=GridResizeDirection.Columns;
        }
        else
        {
            grid.RowDefinitions.Add(new(){Height=x,MinHeight=100});grid.RowDefinitions.Add(new(){Height=new(4)});grid.RowDefinitions.Add(new(){Height=y,MinHeight=100});
            Grid.SetRow(bar,1);Grid.SetRow(b,2);bar.ResizeDirection=GridResizeDirection.Rows;
        }
        bar.MouseEnter+=(_,_)=>bar.Background=B(Accent);bar.MouseLeave+=(_,_)=>bar.Background=B(Base);
        bar.DragCompleted+=(_,_)=>node.Ratio=Math.Clamp(node.Across?a.ActualWidth/Math.Max(1,grid.ActualWidth-4):a.ActualHeight/Math.Max(1,grid.ActualHeight-4),.05,.95);
        return grid;
    }
    FrameworkElement Group(List<string> tabs,string active,bool floating)
    {
        var tool=tools[active];
        var layer=new Grid{Background=B(Bg),ClipToBounds=true,AllowDrop=true};
        var area=layer.Put(new DockPanel());
        var title=area.Put(new DockPanel{Height=29,Background=B("#222426"),ClipToBounds=true},Dock.Top);
        title.Put(Icon("\uE8BB",()=>Toggle(active),"このタブを閉じる",25,11),Dock.Right);
        title.Put(Icon(floating?"\uE8A6":"\uE8A7",()=>Float(active),floating?"本体に戻す":"別ウィンドウに分離",25,12),Dock.Right);
        var more=title.Put(UI.Drop("",()=>MenuOf(tabs.Select<string,(string,string,Action?)>(id=>
            (tools[id].Title,active==id?"✓":"",()=>Activate(id))).ToArray()),"タブ一覧"),Dock.Right);
        more.Content=Glyph("\uE70D",10);more.Width=22;more.Padding=new(0);more.Visibility=tabs.Count>1?Visibility.Visible:Visibility.Collapsed;
        var row=title.Put(new StackPanel{Orientation=Orientation.Horizontal,ClipToBounds=true,Background=Brushes.Transparent});
        foreach(string id in tabs)
        {
            bool selected=id==active;var descriptor=tools[id];
            var contents=Row();
            contents.Put(ToolMark.Draw(descriptor,13,selected?Accent:Muted),margin:5);
            contents.Put(Label(descriptor.Title,12.5,selected?Ink:Muted,selected)).Margin=new(2,0,7,0);
            var tab=row.Put(Box(contents,selected?Header:"#242628"));
            tab.BorderBrush=B(selected?Accent:"#242628");tab.BorderThickness=new(0,2,0,0);tab.Padding=new(4,0,1,1);
            tab.Cursor=Cursors.Hand;
            tab.ToolTip=descriptor.Title+"　｜　中央に重ねてタブ化、端に置いて分割、ダブルクリックで分離";
            if(!selected)
            {
                tab.MouseEnter+=(_,_)=>tab.Background=B(Edge);
                tab.MouseLeave+=(_,_)=>tab.Background=B("#242628");
            }
            DragTab(tab,id,selected);
        }
        // A StackPanel can report its unclipped width at compact window sizes.
        // Use the actual header width so the active tab always has room.
        title.SizeChanged+=(_,_)=>{
            double available=title.ActualWidth-(tabs.Count>1?72:50);
            if(available<1)return;
            double even=available/tabs.Count;
            double selectedCap=even;
            if(even<80&&tabs.Count>1){
                double desired=tool.Title.Length*12.5+11;
                selectedCap=Math.Max(even,Math.Min(desired,available-(tabs.Count-1)*Math.Min(28,even)));
            }
            for(int i=0;i<tabs.Count;i++)
            {
                var tab=(Border)row.Children[i];bool on=tabs[i]==active;
                double cap=Math.Max(1,on?selectedCap:(available-selectedCap)/Math.Max(1,tabs.Count-1));
                tab.MaxWidth=cap;
                if(tab.Child is StackPanel content){
                    if(!tools.TryGetValue(tabs[i],out var descriptor))continue;
                    bool glyphOnly=cap<33&&!on,icon=glyphOnly||cap>=Math.Max(85,37+descriptor.Title.Length*12.5);
                    content.Children[0].Visibility=icon?Visibility.Visible:Visibility.Collapsed;
                    if(content.Children[1] is TextBlock text){
                        text.Visibility=glyphOnly?Visibility.Collapsed:Visibility.Visible;
                        text.FontSize=cap<72?11:12.5;
                        text.Margin=!icon?new(0,0,1,0):new(2,0,7,0);
                        string label=descriptor.Title;
                        text.Text=on||cap>=7+label.Length*text.FontSize?label:tabs[i] switch{
                            "synth"=>"シンセ","arp"=>"アルペジオ","stamps"=>"タイムスタンプ","track"=>"属性","fxpanel"=>"パネル","fx"=>"効果",
                            "utau"=>"UTAU","view"=>"ビュー","media"=>"素材","arrange"=>"時間","roll"=>"ロール",
                            "motion"=>"中間点","tempo"=>"テンポ","scale"=>"音階","master"=>"マスター","presets"=>"保存",
                            "progression"=>"進行","expression"=>"歌唱","visual"=>"映像",_=>label};
                        text.MaxWidth=Math.Max(1,cap-(icon?37:6));
                    }
                }
            }
        };
        if(tool.Actions.Children.Count!=0)
        {
            var line=area.Put(new DockPanel{Height=30,Background=B(Header),ClipToBounds=true},Dock.Top);
            line.Put(tool.Actions);
        }
        area.Put(tool.Body);
        DropOverlay(layer,active,floating);
        return layer;
    }
    void DragTab(Border tab,string id,bool selected)
    {
        Point? origin=null;
        tab.MouseDown+=(_,e)=>{
            if(e.ChangedButton==MouseButton.Middle){Toggle(id);return;}
            if(e.ChangedButton==MouseButton.Right)
            {
                ShowMenu(tab,MenuOf((Floating(id)?"本体に戻す":"別ウィンドウに分離","",()=>Float(id)),
                    ("閉じる","",()=>Toggle(id)),("ウィンドウ一覧","",owner.ShowTools)),true);
                return;
            }
            if(e.ClickCount==2){Float(id);origin=null;return;}
            origin=e.GetPosition(tab);tab.CaptureMouse();e.Handled=true;
        };
        tab.MouseLeftButtonUp+=(_,e)=>{
            bool activate=origin.HasValue&&!selected;
            origin=null;tab.ReleaseMouseCapture();
            if(activate)Activate(id);e.Handled=true;
        };
        tab.LostMouseCapture+=(_,_)=>origin=null;
        tab.MouseMove+=(_,e)=>{
            if(origin is not Point p || e.LeftButton!=MouseButtonState.Pressed || (p-e.GetPosition(tab)).Length<5)return;
            origin=null;tab.ReleaseMouseCapture();
            // A native child window would cover the WPF drop targets.
            owner.DraggingPanel(true);
            try{DragDrop.DoDragDrop(tab,new DataObject(DataKey,id),DragDropEffects.Move);}
            finally{owner.DraggingPanel(false);}
        };
    }
    void DropOverlay(Grid layer,string active,bool floating)
    {
        var hint=layer.Put(Box(Label("",14,Ink,true),"#993A6777"));
        ((TextBlock)hint.Child).HorizontalAlignment=HorizontalAlignment.Center;
        hint.BorderThickness=new(2);hint.BorderBrush=B(Accent);hint.Visibility=Visibility.Collapsed;hint.IsHitTestVisible=false;
        string Zone(Point p)
        {
            if(floating||p.Y<30)return "中央";
            double x=p.X/layer.ActualWidth,y=p.Y/layer.ActualHeight;
            if(Math.Min(x,1-x)<Math.Min(y,1-y)&&(x<.23||x>.77))return x<.5?"左":"右";
            if(y<.25||y>.75)return y<.5?"上":"下";
            return "中央";
        }
        layer.PreviewDragOver+=(_,e)=>{
            if(!e.Data.GetDataPresent(DataKey))return;
            string z=Zone(e.GetPosition(layer));
            if(e.Data.GetData(DataKey) is not string src||!tools.ContainsKey(src)||src==active&&(z=="中央"||Neighbor(src)==null))
            {
                hint.Visibility=Visibility.Collapsed;e.Effects=DragDropEffects.None;e.Handled=true;return;
            }
            double w=layer.ActualWidth/2,h=layer.ActualHeight/2;
            hint.Margin=new(z=="右"?w:2,z=="下"?h:2,z=="左"?w:2,z=="上"?h:2);
            ((TextBlock)hint.Child).Text=z=="中央"?"タブにまとめる":z+"にドッキング";
            hint.Visibility=Visibility.Visible;e.Effects=DragDropEffects.Move;e.Handled=true;
        };
        layer.PreviewDragLeave+=(_,_)=>hint.Visibility=Visibility.Collapsed;
        layer.PreviewDrop+=(_,e)=>{
            hint.Visibility=Visibility.Collapsed;
            if(!e.Data.GetDataPresent(DataKey)||e.Data.GetData(DataKey) is not string src)return;
            string zone=Zone(e.GetPosition(layer));e.Handled=true;
            Dispatcher.BeginInvoke(()=>Place(src,active,zone),DispatcherPriority.Input);
        };
    }
    internal WorkspaceState ParseLayout(string json)
    {
            if(json.Length>1048576)throw new InvalidDataException("レイアウトが大きすぎます。");
            var data=JsonSerializer.Deserialize<WorkspaceState>(json)??throw new InvalidDataException();
            if(data.Root==null||data.Hidden==null||data.Floating==null||!data.Root.Valid())
                throw new InvalidDataException("レイアウトの分割情報が不正です。");
            // Add tools introduced since 0.0.1 without disturbing existing splits or floating groups.
            foreach(var (id,target) in new[]{("view","arrange"),("score","roll"),("actions","track"),("settings","roll"),("vst","fx"),("fxpanel","track"),("utau","roll"),("mcp","roll"),("vocaloid","roll"),("tune","fx"),("synth","track"),("chord","track"),("arp","track"),("lyrics","fx"),("stamps","fx"),("beat","roll")})
            {
                if(data.Root.Find(id)!=null||data.Root.Find(target) is not Partition group)continue;
                if(id=="score")group.Tabs.Insert(group.Tabs.IndexOf(target)+1,id);
                else group.Tabs.Add(id);
                if(id is "settings" or "vst" or "fxpanel" or "utau" or "mcp" or "vocaloid" or "tune" or "synth" or "lyrics" or "stamps" or "chord" or "arp" or "beat")data.Hidden.Add(id);
            }
            if(data.Floating.Any(f=>f?.Tabs==null||f.Tabs.Count==0||!double.IsFinite(f.Width+f.Height+f.X+f.Y)))
                throw new InvalidDataException("子ウィンドウの位置が不正です。");
            PrunePlugins(data);AddMissing(data);
            var away=data.Floating.SelectMany(f=>f.Tabs).Concat(data.Hidden).ToList();
            if(!data.Root.Valid()||!data.Root.Keys().Order().SequenceEqual(tools.Keys.Order())||
                !away.All(tools.ContainsKey)||away.Distinct().Count()!=away.Count||
                data.Floating.Any(f=>!f.Tabs.Contains(f.Active)))throw new InvalidDataException();
            return data;
    }
    public void Restore(bool read=false,string? path=null)
    {
        WorkspaceState? data=null;
        path??=Config;
        if(read&&File.Exists(path))try
        {
            if(new FileInfo(path).Length>1048576)throw new InvalidDataException();
            data=ParseLayout(File.ReadAllText(path));
        }catch(Exception){owner.Status("レイアウトを初期化しました。");}
        if(data==null){data=new();AddMissing(data);}
        ApplyLayout(data);
    }
    internal void ApplyLayout(WorkspaceState data)
    {
        enlarged=null;
        owner.Loaded-=OpenRestored;
        var existing=windows.Values.ToArray();windows.Clear();
        foreach(var win in existing){win.Content=null;win.Close();}
        state=data;
        if(owner.IsLoaded)foreach(var host in state.Floating)OpenFloat(host,true);
        else if(state.Floating.Count>0)owner.Loaded+=OpenRestored;
        Redraw();
    }
    void OpenRestored(object sender,RoutedEventArgs e)
    {
        owner.Loaded-=OpenRestored;
        foreach(var host in state.Floating)OpenFloat(host,true);
        Redraw();
    }
    internal string CaptureLayout()
    {
        foreach(var (host,win) in windows)
        {
            var r=win.RestoreBounds;
            if(r.IsEmpty)continue;
            host.X=r.Left;host.Y=r.Top;host.Width=r.Width;host.Height=r.Height;
        }
        return JsonSerializer.Serialize(state);
    }
    public void Save(string? path=null)
    {
        try
        {
            string layout=CaptureLayout();
            if(path==null){layout=owner.GlobalLayout(layout);path=Config;}
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            Atomic(path,p=>File.WriteAllText(p,layout));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
