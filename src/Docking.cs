using System.Text.Json;
namespace OtoLoom;

public sealed class Partition
{
    public string? Id {get;set;}
    public bool Across {get;set;}
    public double Ratio {get;set;}=.5;
    public Partition? A {get;set;}
    public Partition? B {get;set;}
    public static Partition Leaf(string id)=>new(){Id=id};
    public static Partition Split(Partition a,Partition b,bool horizontal,double ratio=.5)=>new(){A=a,B=b,Across=horizontal,Ratio=ratio};
    public static Partition Default()=>Split(Split(Leaf("arrange"),Leaf("roll"),false,.46),Split(Leaf("track"),Leaf("mix"),false,.54),true,.749);
    public IEnumerable<string> Keys()=>Id==null?A!.Keys().Concat(B!.Keys()):[Id];
    public Partition? Remove(string id)
    {
        if(Id!=null)return Id==id?null:this;
        A=A!.Remove(id);B=B!.Remove(id);return A==null?B:B==null?A:this;
    }
    public Partition Insert(string id,Partition node)
    {
        if(Id!=null)return Id==id?node:this;
        A=A!.Insert(id,node);B=B!.Insert(id,node);return this;
    }
    public void Swap(string first,string second)
    {
        if(Id==null){A!.Swap(first,second);B!.Swap(first,second);}
        else if(Id==first)Id=second;else if(Id==second)Id=first;
    }
}

public sealed class DockWorkspace:Grid
{
    readonly Studio owner;
    readonly Dictionary<string,Grid> panes=[];
    readonly Dictionary<string,string> titles=[];
    readonly Dictionary<string,Window> floats=[];
    const string DataKey="OtoLoom.Panel";
    Partition root=Partition.Default();
    static string Config=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OtoLoom","layout.json");
    public DockWorkspace(Studio owner){this.owner=owner;Background=B(Base);Margin=new(4,0,4,0);}
    public void AddPanel(string id,string title,string icon,FrameworkElement body,StackPanel tools)
    {
        var layer=panes[id]=new Grid{Background=B(Bg),ClipToBounds=true,AllowDrop=true};
        titles[id]=title;
        var wrap=layer.Put(new DockPanel());
        var header=wrap.Put(new DockPanel{Background=B(Header),Height=34,ClipToBounds=true},Dock.Top);
        var pop=header.Put(Icon("\uE8A7",()=>Float(id),"ウィンドウを分離 / 元に戻す",29,13,Muted),Dock.Right);
        var grip=header.Put(new StackPanel{Orientation=Orientation.Horizontal,Cursor=Cursors.SizeAll,Background=Brushes.Transparent,
            ToolTip="ドラッグで移動・分割　｜　ダブルクリックで分離"});
        grip.Put(Glyph("\uE700",11,"#8792A0"),margin:7);
        grip.Put(Glyph(icon,14,Accent));grip.Put(Label(title,13,Ink,true)).Margin=new(7,0,10,0);
        var blank=header.Put(new DockPanel{Background=Brushes.Transparent,Cursor=Cursors.SizeAll,ClipToBounds=true,LastChildFill=false});
        blank.Put(tools,Dock.Left);
        wrap.Put(body);
        var hint=layer.Put(Box(Label("入れ替え",14,Ink,true),"#6632A997",4));
        ((TextBlock)hint.Child).HorizontalAlignment=HorizontalAlignment.Center;
        hint.BorderThickness=new(2);hint.BorderBrush=B(Accent);hint.Visibility=Visibility.Collapsed;hint.IsHitTestVisible=false;
        Point? start=null;
        foreach(var handle in new FrameworkElement[]{grip,blank})
        {
            handle.MouseLeftButtonDown+=(_,e)=>{
                if(e.ClickCount==2){Float(id);start=null;return;}
                start=e.GetPosition(layer);
            };
            handle.MouseLeftButtonUp+=(_,_)=>start=null;
            handle.MouseMove+=(_,e)=>{
                if(e.LeftButton!=MouseButtonState.Pressed){start=null;return;}
                if(start is Point p && (p-e.GetPosition(layer)).Length>6)
                {
                    start=null;
                    DragDrop.DoDragDrop(layer,new DataObject(DataKey,id),DragDropEffects.Move);
                    hint.Visibility=Visibility.Collapsed;
                }
            };
        }
        string Zone(Point p)
        {
            double x=p.X/layer.ActualWidth,y=p.Y/layer.ActualHeight;
            if(Math.Min(x,1-x)<Math.Min(y,1-y) && (x<.25||x>.75))return x<.5?"左":"右";
            if(y<.25||y>.75)return y<.5?"上":"下";
            return "中央";
        }
        layer.DragOver+=(_,e)=>{
            if(e.Data.GetData(DataKey) is not string src || src==id || floats.ContainsKey(id))return;
            string z=Zone(e.GetPosition(layer));
            double w=layer.ActualWidth/2,h=layer.ActualHeight/2;
            hint.Margin=new(z=="右"?w:2,z=="下"?h:2,z=="左"?w:2,z=="上"?h:2);
            ((TextBlock)hint.Child).Text=z=="中央"?(floats.ContainsKey(src)?"ここに戻す":"入れ替え"):z+"にドッキング";
            hint.Visibility=Visibility.Visible;e.Effects=DragDropEffects.Move;e.Handled=true;
        };
        layer.DragLeave+=(_,_)=>hint.Visibility=Visibility.Collapsed;
        layer.Drop+=(_,e)=>{
            hint.Visibility=Visibility.Collapsed;
            if(e.Data.GetData(DataKey) is not string src || !panes.ContainsKey(src)|| src==id||floats.ContainsKey(id))return;
            Place(src,id,Zone(e.GetPosition(layer)));e.Handled=true;
        };
    }
    public void Place(string src,string target,string zone)
    {
        if(floats.Remove(src,out var window)){window.Content=null;window.Close();if(zone=="中央")zone="下";}
        if(zone=="中央")root.Swap(src,target);
        else
        {
            root=root.Remove(src)!;
            var a=Partition.Leaf(src);var b=Partition.Leaf(target);
            if(zone is "右" or "下")(a,b)=(b,a);
            root=root.Insert(target,Partition.Split(a,b,zone is "左" or "右"));
        }
        Redraw();
    }
    public void Float(string id)
    {
        if(floats.TryGetValue(id,out var existing)){existing.Close();return;}
        if(root.Id!=null){owner.Status("最後のパネルはメイン画面に残してください。");return;}
        root=root.Remove(id)!;
        Redraw();
        var window=new Window{Owner=owner,Icon=Logo(),Title=titles[id]+"  |  OtoLoom",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=id is "track" or "mix"?390:900,Height=490,MinHeight=230,MinWidth=300,Background=B(Base),Content=panes[id],ShowInTaskbar=false};
        floats.Add(id,window);
        window.PreviewKeyDown+=owner.Keys;
        window.Closing+=(_,_)=>{
            window.Content=null;
            if(floats.Remove(id)){root=Partition.Split(root,Partition.Leaf(id),id is "track" or "mix",.64);Redraw();}
        };
        if(owner.Opacity==0){window.Opacity=0;window.ShowActivated=false;}window.Show();
    }
    void Redraw()
    {
        foreach(var p in panes.Values)if(p.Parent is Panel old)old.Children.Remove(p);
        Children.Clear();Children.Add(Build(root));
    }
    FrameworkElement Build(Partition node)
    {
        if(node.Id!=null)return panes[node.Id];
        var grid=new Grid{ClipToBounds=true};
        var a=grid.Put(Build(node.A!));var b=grid.Put(Build(node.B!));
        var bar=grid.Put(new GridSplitter{Background=B(Base),ResizeBehavior=GridResizeBehavior.PreviousAndNext,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,Focusable=false});
        var x=new GridLength(node.Ratio,GridUnitType.Star);var y=new GridLength(1-node.Ratio,GridUnitType.Star);
        if(node.Across)
        {
            grid.ColumnDefinitions.Add(new(){Width=x,MinWidth=145});grid.ColumnDefinitions.Add(new(){Width=new(5)});grid.ColumnDefinitions.Add(new(){Width=y,MinWidth=230});
            Grid.SetColumn(bar,1);Grid.SetColumn(b,2);bar.ResizeDirection=GridResizeDirection.Columns;
        }
        else
        {
            grid.RowDefinitions.Add(new(){Height=x,MinHeight=95});grid.RowDefinitions.Add(new(){Height=new(5)});grid.RowDefinitions.Add(new(){Height=y,MinHeight=95});
            Grid.SetRow(bar,1);Grid.SetRow(b,2);bar.ResizeDirection=GridResizeDirection.Rows;
        }
        bar.MouseEnter+=(_,_)=>bar.Background=B(Accent);bar.MouseLeave+=(_,_)=>bar.Background=B(Base);
        bar.DragCompleted+=(_,_)=>node.Ratio=Math.Clamp(node.Across?a.ActualWidth/(grid.ActualWidth-5):a.ActualHeight/(grid.ActualHeight-5),.05,.95);
        return grid;
    }
    public void Restore(bool read=false)
    {
        foreach(var win in floats.Values.ToList())win.Close();
        root=Partition.Default();
        if(read && File.Exists(Config))try
        {
            var data=JsonSerializer.Deserialize<Partition>(File.ReadAllText(Config));
            if(data!=null && data.Keys().Order().SequenceEqual(panes.Keys.Order()))root=data;
        }catch(Exception){owner.Status("レイアウトを初期化しました。");}
        Redraw();
    }
    public void Save()
    {
        try
        {
            var tree=root;
            foreach(var id in floats.Keys)tree=Partition.Split(tree,Partition.Leaf(id),id is "track" or "mix",.66);
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            Atomic(Config,p=>File.WriteAllText(p,JsonSerializer.Serialize(tree)));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

