using System.IO;
using System.Text.Json;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using OtoRoom;
using static ExtendedChecks;

static class VocaloidDockChecks
{
    [DllImport("user32")] static extern nint GetParent(nint w);
    [DllImport("user32")] static extern uint GetWindowLongW(nint w,int index);
    [DllImport("user32")] static extern bool IsWindowVisible(nint w);
    [DllImport("user32")] static extern bool IsZoomed(nint w);
    [DllImport("user32")] static extern bool IsWindowEnabled(nint w);
    [DllImport("user32")] static extern nint GetAncestor(nint w,int flag);
    public static void Run(Studio studio,Action<string> layout)
    {
        var dock=studio.Workspace;
        Check(!dock.Visible("vocaloid")&&dock.All.Single(t=>t.Id=="vocaloid").Title==Vocaloid7.Title,"editor is a tool and initially hidden");
        var legacy=new WorkspaceState();
        legacy.Root.Remove("vocaloid");legacy.Hidden.Remove("vocaloid");
        legacy.Root.Find("roll").Active="score";legacy.Root.Ratio=.61;
        string path="checks/DockLayout.json";File.WriteAllText(path,JsonSerializer.Serialize(legacy));
        dock.Restore(true,path);
        dock.Save(path);
        Check(!dock.Visible("vocaloid")&&dock.IsCurrent("score")&&JsonSerializer.Deserialize<WorkspaceState>(File.ReadAllText(path)).Root.Ratio==.61,
            "0.0.6 layout migrates with the active score tab and custom split");
        dock.Restore();
        var view=studio.vocaloidView;
        dock.Activate("vocaloid");layout("VocaloidDock");
        Check(!view.Embedded&&Find<Button>(dock).Any(b=>b.Content as string=="VST3 音源に接続"),"opening the disconnected tab offers an explicit connection");
        var manager=studio.ToolManager();
        manager.Measure(new Size(305,800));manager.Arrange(new Rect(manager.DesiredSize));manager.UpdateLayout();
        Check(Find<TextBlock>(manager).Any(v=>v.Text==Vocaloid7.Title),"right hand tools list contains the editor");
        dock.Toggle("vocaloid");
        var clock=VstSession.Scan("build/native/ClockInstrument.vst3").Single();
        using var host=VstSession.Start(clock,clock.Make().External);
        var patch=new VstRegistration(Vocaloid7.ClassId,Vocaloid7.ClassId,"Test","Test","",new string('0',64)).Make();
        patch.External.State=host.Snapshot();
        studio.Audio.Plugins.Attach(patch,host);studio.CreateVocaloid7(patch);
        Pump(studio.ConnectVocaloid7());layout("");
        var h=host.EditorHandle;
        var anchor=view.AnchorHandle;
        bool Same()=>h!=0&&h==host.EditorHandle&&GetParent(h)==anchor&&view.Embedded&&view.Editor.Handle==h;
        Check(dock.IsCurrent("vocaloid")&&Same()&&IsWindowVisible(h),"VST3 native view is a visible child of the editor viewport");
        Check(view.Editor.Client==(468,248)&&IsWindowEnabled(h),"fixed size VST3 keeps its content size and accepts input");
        Check(host.Healthy&&host.Snapshot().Length>16,"state capture while embedded");
        void Press(string title)=>Find<Button>(dock).Single(b=>b.Content as string==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Press("外部表示");layout("");
        Check(!view.Embedded&&IsWindowVisible(h)&&GetParent(h)==0&&host.EditorOpen,"toolbar restores the native top-level window");
        Press("ここに戻す");
        for(int i=0;i<50&&studio.VstBusy;i++)Pump(Task.Delay(20));
        layout("");
        Check(Same()&&IsWindowVisible(h)&&!studio.VstBusy,"return button reuses the same editor and VST session");
        dock.Activate("roll");layout("");Pump(Task.Delay(300));
        Check(Same()&&!IsWindowVisible(h),"a backgrounded tab parks the same native editor");
        dock.Activate("vocaloid");layout("");
        Check(Same()&&IsWindowVisible(h),"return from piano roll");
        studio.DraggingPanel(true);layout("");
        Check(!IsWindowVisible(h)&&Same(),"tab drag exposes the WPF placement targets");
        studio.DraggingPanel(false);layout("");
        dock.Place("vocaloid","arrange","左");layout("");
        Check(Same()&&IsWindowVisible(h)&&dock.IsCurrent("arrange")&&!dock.Grouped("vocaloid","arrange"),"split to the left of timeline");
        var root=GetAncestor(h,2);
        dock.Float("vocaloid");layout("");
        Check(dock.Floating("vocaloid")&&Same()&&IsWindowVisible(h)&&root!=GetAncestor(h,2),"floating tab owns the original live editor");
        dock.Save(path);dock.Restore(true,path);layout("");
        Check(Same()&&dock.Floating("vocaloid")&&IsWindowVisible(h),"recreate floating layout without destroying the native view");
        dock.Float("vocaloid");layout("");
        Check(Same()&&root==GetAncestor(h,2),"return to the main window");
        dock.ToggleEnlarge("vocaloid");layout("");
        Check(Same()&&dock.Enlarged("vocaloid")&&!dock.IsCurrent("arrange")&&view.ActualWidth>1100,"enlarge editor inside workspace");
        dock.Save(path);dock.Restore(true,path);layout("");
        Check(Same()&&!dock.Enlarged("vocaloid")&&dock.IsCurrent("arrange"),"enlarge does not overwrite split layout");
        dock.Toggle("vocaloid");layout("");Pump(Task.Delay(350));
        Check(!dock.Visible("vocaloid")&&!IsWindowVisible(h)&&Same()&&host.Healthy,"hiding a tab keeps the session and view");
        Pump(studio.ConnectVocaloid7());layout("");
        Check(Same()&&IsWindowVisible(h)&&studio.Audio.Plugins.Sessions.Count==1,"reopen without a second instrument");
        host.Set(101,.5);studio.ReceiveTransport();
        Check(studio.Audio.Playing&&studio.PositionTick==192,"embedded editor sends a playback request to the studio");
        host.Set(101,0);studio.ReceiveTransport();
        Check(!studio.Audio.Playing,"embedded editor sends a stop request");
        host.CloseEditor();layout("");
        Check(!host.EditorOpen&&!view.Embedded&&host.Healthy,"editor close releases child before VST detach");
        Pump(studio.ConnectVocaloid7());layout("");
        Check(view.Embedded&&host.EditorOpen,"reopen after closing VST view");
        studio.RemovePart();layout("");
        Check(!view.Embedded&&!host.Healthy&&studio.Workspace.IsEnabled,"removing a docked song item stops its host cleanly");
        dock.Restore();
        TestPeer(studio,layout);
    }

    // A second WPF process reproduces a top-level, maximized sequencer and
    // a separate non-resizable prompt. It does not load any licensed product.
    public static int Peer(string token)
    {
        using var ready=EventWaitHandle.OpenExisting(token+".ready");
        using var stop=EventWaitHandle.OpenExisting(token+".stop");
        var app=new Application();
        var editor=new Window{Title=Vocaloid7.Title,ShowActivated=false,Opacity=0,
            Width=1110,Height=720,MinWidth=900,MinHeight=450,Content=new TextBox{Text="test sequence"}};
        var prompt=new Window{Title=Vocaloid7.Title,ResizeMode=ResizeMode.NoResize,Opacity=0,
            Width=620,Height=350,ShowActivated=false};
        var other=new Window{Title="Other editor",Opacity=0,ShowActivated=false};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
        long end=Environment.TickCount64+30000;
        timer.Tick+=(_,_)=>{if(stop.WaitOne(0)||Environment.TickCount64>end)app.Shutdown();};
        app.Startup+=(_,_)=>{editor.Show();editor.ShowActivated=true;editor.WindowState=WindowState.Maximized;other.Show();prompt.Show();timer.Start();ready.Set();};
        return app.Run();
    }
    static void TestPeer(Studio studio,Action<string> layout)
    {
        string token=@"Local\OtoRoom.TestPeer."+Guid.NewGuid().ToString("N");
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,token+".ready");
        using var stop=new EventWaitHandle(false,EventResetMode.ManualReset,token+".stop");
        var info=new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
        if(Path.GetFileNameWithoutExtension(Environment.ProcessPath)=="dotnet")info.ArgumentList.Add(typeof(Smoke).Assembly.Location);
        info.ArgumentList.Add("dockPeer");info.ArgumentList.Add(token);
        using var peer=Process.Start(info);
        try{
            for(int i=0;i<100&&!ready.WaitOne(75);i++){
                if(peer.HasExited)throw new Exception(peer.ExitCode+" "+peer.StandardError.ReadToEnd()+" "+peer.StandardOutput.ReadToEnd());
            }
            Check(ready.WaitOne(500),"WPF sequencer peer ready");
            var h=VstEditorWindow.FindMain(peer.Id);
            Check(h!=0&&IsZoomed(h)&&VstEditorWindow.FindMain(-1)==0,"only a maximized resizable editor in the intended process qualifies");
            var style=GetWindowLongW(h,-16);
            var editor=new VstEditorWindow(h,peer.Id,true);
            var view=studio.vocaloidView;var dock=studio.Workspace;
            dock.Activate("vocaloid");layout("");
            view.Visibility=Visibility.Visible;layout("");
            Check(view.Embed(editor),"WPF sequencer window accepts a parent in the studio");
            layout("");Pump(Task.Delay(100));layout("");
            Check(view.Embedded&&GetParent(h)==view.AnchorHandle&&IsWindowVisible(h)&&!IsZoomed(h)&&
                (GetWindowLongW(h,-16)&0x40CF0000)==0x40000000,"maximized peer becomes an undecorated child");
            Check(VstEditorWindow.FindMain(peer.Id)==0,"the other editor and same-title prompt were left untouched");
            var scroll=Find<ScrollBar>(view).Single(b=>b.Orientation==Orientation.Vertical);
            Check(scroll.IsVisible&&scroll.Maximum>0,"a short panel scrolls to reach all controls");
            scroll.Value=scroll.Maximum;layout("");
            dock.ToggleEnlarge("vocaloid");layout("");
            Check(view.Embedded&&editor.Client==VstEditorWindow.SizeOf(view.AnchorHandle)&&!scroll.IsVisible,"large viewport fits without scrollbars");
            dock.ToggleEnlarge("vocaloid");layout("");
            dock.Float("vocaloid");layout("");dock.Float("vocaloid");layout("");
            Check(view.Embedded&&editor.Live&&IsWindowVisible(h),"same top-level WPF editor survives a dock cycle");
            view.Release(true);layout("");
            Check(!editor.Attached&&GetParent(h)==0&&IsZoomed(h)&&IsWindowVisible(h)&&(GetWindowLongW(h,-16)&0x41CF0000)==(style&0x41CF0000),
                "restore external editor, original title frame and maximized placement");
            Check(view.Embed(new(h,peer.Id,true)),"return external editor to tab");
            view.Release(false);
            Check(!IsWindowVisible(h)&&GetParent(h)==0,"shutdown releases the native child without resurfacing its window");
        }finally{stop.Set();if(!peer.WaitForExit(4500))throw new Exception("WPF peer failed to shut down");}
    }
}
