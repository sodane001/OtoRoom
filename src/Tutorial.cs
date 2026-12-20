using System.Windows.Shell;
using static System.Math;
namespace OtoRoom;

internal sealed class Tutorial:Window
{
    readonly Lesson[] pages;
    readonly Studio? studio;
    readonly TextBlock kicker=Label("",12,Accent,true),heading=Label("",21,Ink,true),page=Label("",13,Accent,true,Mono);
    readonly ScrollViewer scroll;
    readonly Border sample=new(){Height=166,Margin=new(0,9,0,13),ClipToBounds=true,Background=B(Base)};
    readonly StackPanel body=new();
    readonly List<Button> navigation=[];
    readonly Button previous,next,open;
    readonly Grid progress=new(){Height=2,Background=B(Edge)};
    readonly Border fill=new(){Background=B(Accent),HorizontalAlignment=HorizontalAlignment.Left};
    internal int Index{get;private set;}
    internal int Count=>pages.Length;
    internal Lesson Chapter=>pages[Index];
    internal Tutorial(Window? owner=null,int from=0,bool silent=false)
    {
        studio=owner as Studio;
        pages=Lesson.For(from);
        if(pages.Length==0)throw new ArgumentOutOfRangeException(nameof(from));
        string intro=from==0?"チュートリアル":"アップデートガイド";
        Title=intro+"   —   OtoRoom "+UI.Version;Icon=Logo();FontFamily=Face;FontSize=13;
        Background=B(Bg);Foreground=B(Ink);UseLayoutRounding=SnapsToDevicePixels=true;
        if(owner!=null){Owner=owner;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        else WindowStartupLocation=WindowStartupLocation.CenterScreen;
        if(silent){Opacity=0;ShowActivated=false;ShowInTaskbar=false;}
        Width=Min(860,SystemParameters.WorkArea.Width);Height=Min(598,SystemParameters.WorkArea.Height);
        MinWidth=Min(628,Width);MinHeight=Min(378,Height);
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=40,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        var root=new DockPanel();Content=new Border{Child=root,BorderBrush=B("#50545A"),BorderThickness=new(1)};
        var title=root.Put(new DockPanel{Height=42,Background=B("#1B1D20")},Dock.Top);
        title.Put(new Image{Source=Logo(),Width=22,Height=22,Margin=new(13,0,9,0)});
        title.Put(Label("OtoRoom",15,Ink,true));title.Put(Divider());
        title.Put(Label(intro,13,Ink,true));
        var close=title.Put(UI.Icon("\uE8BB",Close,"閉じる    Esc",40,12),Dock.Right);
        WindowChrome.SetIsHitTestVisibleInChrome(close,true);
        title.Put(Label((from>0?"0.0."+from+"  →  ":"")+UI.Version,12,Muted,false,Mono),margin:12);
        var foot=root.Put(new DockPanel{Height=53,Background=B("#202225")},Dock.Bottom);
        foot.Put(Btn("閉じる",Close,"ヘルプでいつでも読み返せます。    Esc",77,29,Edge),margin:12).Focusable=true;
        next=foot.Put(Btn("",Next,"次のページ    →",104,30,Accent),Dock.Right,13);next.Focusable=true;
        previous=foot.Put(Btn("‹  前へ",()=>Select(Index-1),"前のページ    ←",85,30,Edge),Dock.Right);
        previous.Focusable=true;foot.Put(page,Dock.Right,18);
        open=foot.Put(Btn("",Launch,"ガイドを閉じてツールを開きます",double.NaN,29,"#364B50"));
        open.Focusable=true;open.MaxWidth=229;open.HorizontalAlignment=HorizontalAlignment.Left;
        if(studio==null){
            open.Visibility=Visibility.Collapsed;
            var tip=foot.Put(Label("あとで「ヘルプ」から読み返せます",12,Muted));
            tip.Visibility=Visibility.Visible;
        }
        root.Put(progress,Dock.Bottom);progress.Put(fill);
        progress.SizeChanged+=(_,_)=>Progress();
        var left=root.Put(new DockPanel{Width=208,Background=B("#222427")});
        var tabs=new StackPanel{Margin=new(0,3,0,8)};
        left.Put(new ScrollViewer{Content=tabs,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        int group=-1;
        for(int i=0;i<pages.Length;i++){
            int n=i;
            var lesson=pages[i];
            int section=from>0||lesson.Since>=16?lesson.Since:0;
            if(section!=group){
                var tag=tabs.Put(Label(section==0?"基本の操作":"0.0."+section+"  の新機能",11.8,Muted,true));
                tag.Margin=new(14,12,3,6);group=section;
            }
            var row=new DockPanel();
            row.Put(Label((i+1).ToString("00"),12,Muted,false,Mono)).Width=26;
            row.Put(Label(lesson.Label,12.8,Ink,true));
            var b=tabs.Put(Btn(row,()=>Select(n),lesson.Title,double.NaN,32));
            b.Padding=new(11,0,3,0);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            navigation.Add(b);
        }
        scroll=root.Put(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var contents=new StackPanel{Margin=new(23,14,22,12)};
        scroll.Content=contents;
        contents.Put(kicker).Margin=new(0,0,0,4);
        heading.TextWrapping=TextWrapping.Wrap;contents.Put(heading);
        contents.Put(sample);contents.Put(body);
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape)Close();
            else if(e.Key is Key.Left or Key.PageUp)Select(Index-1);
            else if(e.Key is Key.Right or Key.PageDown)Select(Index+1);
            else if(e.Key==Key.Home)Select(0);
            else if(e.Key==Key.End)Select(Count-1);
            else return;
            e.Handled=true;
        };
        Select(0);
    }

    void Progress()=>fill.Width=progress.ActualWidth*(Index+1)/Count;
    void Next(){if(Index+1==Count)Close();else Select(Index+1);}
    void Launch()
    {
        if(studio==null)return;
        var lesson=Chapter;
        Close();
        if(lesson.Tool=="expression")studio.OpenExpression(lesson.Diagram switch{"breath"=>DirectionMode.Breath,"harmony"=>DirectionMode.Harmony,_=>DirectionMode.Emotion});
        else if(lesson.Tool=="backing")studio.OpenBacking();
        else if(lesson.Diagram=="projects")studio.ChooseProject();
        else studio.Workspace.Activate(lesson.Tool);
    }
    internal void Select(int index)
    {
        if(index<0||index>=Count)return;
        Index=index;
        for(int i=0;i<Count;i++){
            var b=navigation[i];
            b.Background=i==index?B("#32484D"):Brushes.Transparent;
            b.BorderBrush=i==index?B(Accent):Brushes.Transparent;b.BorderThickness=new(3,0,0,0);
        }
        navigation[Index].BringIntoView();
        var c=Chapter;
        string section=c.Diagram=="projects"?"プロジェクト一覧":studio?.Workspace.All.First(t=>t.Id==c.Tool).Title??c.Label;
        string shortcut=c.Diagram switch{"reverse"=>"clipReverse","pitch"=>"clipPitch","textfile"=>"lyricOut","projects"=>"new",_=>c.Tool};
        string key=studio!=null&&studio.Shortcuts.Any(t=>t.Id==shortcut)?studio.ShortcutText(shortcut):"";
        kicker.Text="STEP "+(Index+1).ToString("00")+"     /     "+c.Label+(key!=""?"     "+key:"");
        heading.Text=c.Title;
        sample.Child=new TourDiagram(c.Diagram.Length==0?c.Tool:c.Diagram);
        body.Children.Clear();
        int position=0;
        foreach(var text in new[]{c.Start,c.Try,c.Finish}){
            var line=body.Put(new DockPanel{Margin=new(0,2,0,9)});
            var box=line.Put(new Border{Background=B("#334947"),Margin=new(0,2,10,0),Width=22,Height=21,VerticalAlignment=VerticalAlignment.Top});
            box.Child=Label((++position).ToString(),12.5,Accent,true,Mono);box.Child.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
            var label=line.Put(Label(text,13.5,"#E1E5E9"));
            label.TextWrapping=TextWrapping.Wrap;label.TextTrimming=TextTrimming.None;label.LineHeight=22;
        }
        open.Content=Pair("\uE8A7",section+"を開く",Ink,12);
        page.Text=$"{index+1:00} / {Count:00}";previous.IsEnabled=index!=0;
        next.Content=Label(Index+1==Count?"完了":"次へ  ›",13,Dark,true);
        scroll.ScrollToHome();Progress();
    }

    internal const string InstallFlag="--tutorial-only=";
    internal static bool Run(string[] args)
    {
        if(args.Length!=1||!args[0].StartsWith(InstallFlag,StringComparison.Ordinal))return false;
        int from=Lesson.From(args[0][InstallFlag.Length..]);
        if(from<Lesson.Latest)new Tutorial(null,from).ShowDialog();
        return true;
    }
}

public partial class Studio
{
    void OpenHandbook()
    {
        string file=Path.Combine(AppContext.BaseDirectory,"図解ガイド.html");
        if(!File.Exists(file)){
            Status("図解ガイドが見つからないため、チュートリアルを開きます。");
            TutorialFull();return;
        }
        try{
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){UseShellExecute=true})?.Dispose();
        }catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException){
            Status("ブラウザーで図解ガイドを開けません。"+ex.Message);
        }
    }
    void TutorialFull()=>new Tutorial(this).ShowDialog();
    void TutorialChanges()=>new Tutorial(this,Lesson.Latest-1).ShowDialog();
}
