using System.Windows.Automation;
namespace OtoRoom;

internal sealed class PluginCenter:DockPanel
{
    readonly Studio studio;
    readonly StackPanel stack=new(){Margin=new(10,7,10,10),MaxWidth=880};
    readonly TextBlock count=Label("",12,Muted);
    readonly Dictionary<string,FrameworkElement> rows=[];
    readonly Dictionary<string,(Button Button,string Name)> detach=[];
    internal void UpdateWindows()
    {
        foreach(var (key,(button,name)) in detach){
            string action=studio.Workspace.Floating(key)?"戻す":"分離";
            button.Content=action;button.ToolTip=action+"　"+name;
        }
    }
    internal PluginCenter(Studio owner)
    {
        studio=owner;
        var bar=ToolsUI.Toolbar(this);
        bar.Put(ToolsUI.Primary("読み込む…",studio.BrowsePlugin,95,".otoroomp ファイルを登録・更新する"),margin:2);
        bar.Put(Btn("再読み込み",()=>studio.ReloadPlugins(),null,83,26,Edge),margin:2);
        bar.Put(Btn("開発ガイド PDF",studio.OpenPluginGuide,null,112,26,Header),margin:2);
        bar.Put(Icon("\uE8B7",()=>Studio.Explore(PluginInstaller.Samples,studio),"同梱サンプルを開く",30,15,Accent));
        var footer=this.Put(new DockPanel{Background=B(Header),Height=30},Dock.Bottom);
        footer.Put(count,margin:10);
        var location=footer.Put(Btn("保管場所を開く",()=>{
            try{Directory.CreateDirectory(PluginStore.Root);Studio.Explore(PluginStore.Root,studio);}
            catch(Exception e){studio.Status(e.Message);}
        },PluginStore.Root,120,24,Field),Dock.Right,4);
        location.HorizontalAlignment=HorizontalAlignment.Right;
        this.Put(ToolsUI.Scroll(stack));
    }
    internal void Reveal(string id)
    {
        if(rows.TryGetValue(id,out var row))Dispatcher.BeginInvoke(()=>row.BringIntoView());
    }
    internal void RenderList()
    {
        stack.Children.Clear();rows.Clear();detach.Clear();
        var list=studio.RoomPlugins;
        count.Text=$"有効 {list.Active.Count()} / 登録 {list.Installed.Length} 件";
        foreach(string warning in list.Warnings)stack.Put(ToolsUI.Note(warning,Hot));
        if(list.Installed.Length==0){
            var empty=stack.Put(new StackPanel{Margin=new(14,19,14,12),MaxWidth=524});
            empty.Put(Label("専用プラグインを追加",18,Ink,true));
            empty.Put(Label(".otoroomp",13,Accent,true,Mono)).Margin=new(0,5,0,13);
            empty.Put(ToolsUI.Note("ファイルをここにドロップするか、「読み込む」から選びます。Windows でファイルをダブルクリックしても登録できます。",Ink)).Margin=new(0,0,0,15);
            if(File.Exists(PluginInstaller.Example)){
                empty.Put(ToolsUI.Primary("サンプルを試す",()=>studio.ImportPlugin(PluginInstaller.Example),155,"Glass Garden を登録")).HorizontalAlignment=HorizontalAlignment.Left;
                empty.Put(ToolsUI.Note("Glass Garden には演奏パネル、倍音で作る楽器と、響きを調整するエフェクトが入っています。")).Margin=new(0,7,0,15);
            }
            empty.Put(ToolsUI.Note("VST2 / VST3 は「ツール」→「VSTエフェクト」から登録します。")).Margin=new(0,8,0,4);
            return;
        }
        stack.Put(ToolsUI.Note("ウィンドウは「ツール」、楽器は「音源」、エフェクトは「エフェクト」の「プラグイン」分類にも表示します。"));
        foreach(var entry in list.Installed){
            var pack=entry.Package;
            var box=new StackPanel{Margin=new(11,9,11,10)};
            var card=stack.Put(Box(box,Field));card.Margin=new(0,5,0,4);
            card.BorderBrush=B(entry.Enabled?Accent:Edge);card.BorderThickness=new(3,0,0,0);
            rows.Add(pack.Id,card);
            var head=box.Put(new DockPanel{Height=31});
            head.Put(Icon("\uE74D",()=>studio.ChangePlugin(entry,true),"登録を削除…",29,13,Muted),Dock.Right);
            head.Put(Btn(entry.Enabled?"無効にする":"有効にする",()=>studio.ChangePlugin(entry,false),null,89,24,Edge),Dock.Right,3);
            head.Put(Label(pack.Name,15,entry.Enabled?Ink:Muted,true)).ToolTip=pack.Name;
            string info=pack.Id+"  /  v"+pack.Version+(pack.Author==""?"":"  /  "+pack.Author);
            box.Put(Label(info,11.5,Muted)).ToolTip=info;
            if(pack.Description!="")box.Put(ToolsUI.Note(pack.Description,Ink)).Margin=new(0,6,0,3);
            if(!entry.Enabled){box.Put(ToolsUI.Note("無効　・　"+pack.Summary));continue;}
            foreach(var win in pack.Windows){
                string key=win.ToolId(pack.Id);
                Add("ウィンドウ",win,()=>studio.Workspace.Activate(key),"表示",()=>studio.Workspace.Float(key),studio.Workspace.Floating(key)?"戻す":"分離");
            }
            foreach(var sound in pack.Instruments)Add("楽器",sound,()=>studio.PluginAction(pack.Id,"instrument",sound.Id),"適用",
                ()=>studio.PluginAction(pack.Id,"preview",sound.Id),"試聴");
            foreach(var fx in pack.Effects)Add("効果",fx,()=>studio.PluginAction(pack.Id,"effect",fx.Id),"追加");
            void Add(string group,PluginEntry item,Action use,string verb,Action? extra=null,string? second=null)
            {
                var line=box.Put(new DockPanel{Height=31,Margin=new(0,3,0,0),Background=B(Bg)});
                line.Put(Label(group,11,Muted),margin:7).Width=66;
                line.Put(Btn(verb,use,verb+"　"+item.Name,49,24,"#345751"),Dock.Right,3);
                if(extra!=null){
                    var button=line.Put(Btn(second!,extra,second+"　"+item.Name,47,24,Edge),Dock.Right);
                    if(item is PluginWindow win)detach.Add(win.ToolId(pack.Id),(button,item.Name));
                }
                var name=line.Put(Btn(Label(item.Name,12.5,Ink,true),use,item.Name+"\n"+item.Description));
                name.HorizontalContentAlignment=HorizontalAlignment.Left;name.Padding=new(0,1,2,1);
            }
        }
    }
}

// Always render text as text. Action targets are selected from the validated
// package or a short list of host operations. A package supplies no executable UI.
internal sealed class PluginPane:DockPanel
{
    readonly Studio studio;
    readonly List<TextBlock> readouts=[];
    readonly List<Meter> meters=[];
    internal string Id {get;}
    internal string Caption {get;}
    internal string Keywords {get;}
    internal PluginPane(Studio owner,RoomPlugin pack,PluginWindow window)
    {
        studio=owner;Id=window.ToolId(pack.Id);Caption=window.Name;
        Keywords="プラグイン 音作り otoroomp "+pack.Name+" "+pack.Author+" "+window.Tags;
        var bar=this.Put(new DockPanel{Height=31,Background=B(Header)},Dock.Top);
        bar.Put(Icon("\uE713",()=>owner.Workspace.Activate("plugins"),"専用プラグインを管理",32,13),Dock.Right);
        bar.Put(Label("プラグイン",11,Accent,true),margin:9);
        bar.Put(Label(pack.Name+"  ·  v"+pack.Version,11.5,Muted)).ToolTip=pack.Id;
        var content=new StackPanel{Margin=new(13,7,13,15),MaxWidth=600};
        this.Put(ToolsUI.Scroll(content));
        if(window.Description!="")content.Put(ToolsUI.Note(window.Description));
        foreach(var control in window.Controls){
            var target=control.Target;
            switch(control.Type){
                case "heading":
                    var title=content.Put(Label(control.Label,15,Ink,true));title.Margin=new(3,11,0,5);title.TextWrapping=TextWrapping.Wrap;
                    continue;
                case "text":content.Put(ToolsUI.Note(control.Label,Ink));continue;
                case "status":
                    var status=Label("",12.5,Accent,true);status.TextWrapping=TextWrapping.Wrap;
                    content.Put(Box(status,Field,0,9)).Margin=new(0,5,0,5);readouts.Add(status);continue;
                case "meter":
                    var meter=content.Put(new Meter(owner.Audio,64,true){Height=18,Margin=new(2,5,2,7),ToolTip="マスター出力　L / R"});
                    meters.Add(meter);continue;
            }
            (string verb,string name)=control.Type switch{
                "command" when target=="playPause"=>("再生","再生 / 一時停止"),
                "command"=>("停止","先頭に戻って停止"),
                "tool"=>("表示",owner.Workspace.All.First(t=>t.Id==target).Title),
                "effect"=>("効果 ＋",pack.Effects.First(e=>e.Id==target).Name),
                _=>(control.Type switch{"preview"=>"試聴","newInstrument"=>"楽器 ＋",_=>"適用"},pack.Instruments.First(e=>e.Id==target).Name)
            };
            var row=new DockPanel();
            row.Put(Label(verb,11.5,Accent,true),margin:8).Width=62;
            var label=control.Label==""?name:control.Label;
            row.Put(Label(label,13,Ink,true));
            var action=content.Put(Btn(row,()=>owner.PluginAction(pack.Id,control.Type,target),verb+"　"+name,double.NaN,35,Header));
            action.Margin=new(0,3,0,2);action.Padding=new(0,1,6,1);action.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            action.Focusable=true;action.Tag=control.Type+"."+target;AutomationProperties.SetName(action,verb+" "+label);
        }
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Update();};
    }
    internal void Update()
    {
        foreach(var meter in meters)meter.InvalidateVisual();
        if(readouts.Count==0)return;
        int tick=studio.PositionTick;
        var text=$"{studio.Song.Position(tick)}   ·   {studio.Song.TempoAt(tick)} BPM\n{studio.Current.Name}   /   {studio.FxTarget}";
        foreach(var panel in readouts)if(panel.Text!=text)panel.Text=text;
    }
}
