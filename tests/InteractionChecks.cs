using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Reflection;
using OtoRoom;

static class InteractionChecks
{
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK   "+name);}
    public static IEnumerable<T> All<T>(DependencyObject parent) where T:DependencyObject
    {
        if(parent is T t)yield return t;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            foreach(var child in All<T>(VisualTreeHelper.GetChild(parent,i)))yield return child;
    }
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static void Click(MenuItem item)=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,item));
    static ContextMenu Menu(Studio s,string name)=>(ContextMenu)typeof(Studio).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(s,null);
    public static void InDialog(Studio s,Button open,Action<Window> run)
    {
        Exception fail=null;
        s.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,()=>{
            var dlg=s.OwnedWindows.OfType<Window>().Single();
            try {run(dlg);}
            catch(Exception ex){fail=ex;}
            finally{if(dlg.IsVisible)dlg.DialogResult=false;}
        });
        Press(open);
        if(fail!=null)throw fail;
    }
    static void LegacyProfile()
    {
        string root=Path.Combine("checks","Migration",Guid.NewGuid().ToString("N"));
        var old=Directory.CreateDirectory(Path.Combine(root,"OtoLoom")).FullName;
        string dest=Path.Combine(root,"OtoRoom");
        var legacy=new Preferences{Wheel=4,Bindings={{"play","D3"}},ShowNames=true};
        legacy.Save(Path.Combine(old,"preferences.json"));
        File.Copy("tests/fixtures/Layout-0.0.2.json",Path.Combine(old,"workspace.json"));
        File.WriteAllText(Path.Combine(old,"library.json"),"{\"Stars\":[\"i.2\"]}");
        void Migrate()=>typeof(Studio).GetMethod("ImportProfile",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,[old,dest]);
        Migrate();
        var imported=Preferences.Load(Path.Combine(dest,"preferences.json"));
        Check(imported.Wheel==0&&imported.ShowNames&&imported.Bindings["play"]=="D3"&&
            File.ReadAllText(Path.Combine(dest,"workspace.json"))==File.ReadAllText(Path.Combine(old,"workspace.json"))&&
            File.ReadAllText(Path.Combine(dest,"library.json"))==File.ReadAllText(Path.Combine(old,"library.json")),"profile migration preserves custom keys, library and workspace");
        imported.Wheel=2;imported.Save(Path.Combine(dest,"preferences.json"));Migrate();
        Check(Preferences.Load(Path.Combine(dest,"preferences.json")).Wheel==2&&Preferences.Load(Path.Combine(old,"preferences.json")).Wheel==4,"one-time migration leaves old profile and current changes intact");
    }
    static double RowHeight(Studio s)=>Math.Clamp((s.Timeline.ActualHeight-37)/s.Song.Tracks.Count,32,61);
    static double X(Studio s,int tick)=>194+(tick-s.Timeline.Start)*s.Timeline.ZoomFactor*Math.Max(28,(s.Timeline.ActualWidth-194)/Math.Min(8,s.Song.Bars))/s.Song.Bar;
    public static void Audio(Studio s,AudioClip a)
    {
        double y=25+RowHeight(s)*(s.Index+.5);
        double x=X(s,a.Tick+24);
        var before=s.PositionTick;
        Check(!s.Timeline.SeekBlank(new(x,y))&&s.PositionTick==before&&s.ClipSelection==a,"seek leaves waveform and selection untouched");
        Check(s.Timeline.SeekBlank(new(X(s,48),y))&&s.PositionTick==48&&s.ClipSelection==a,"seek gap before audio");
    }
    public static void Run(Studio s,Action<string> layout,Action<Visual,int,int,string> png)
    {
        void Snap(Window w,string file)
        {
            var body=(FrameworkElement)w.Content;
            var shot=new DrawingVisual();
            int width=(int)Math.Ceiling(body.ActualWidth)+36,height=(int)Math.Ceiling(body.ActualHeight)+36;
            using(var d=shot.RenderOpen())
            {
                d.DrawRectangle(w.Background,null,new Rect(0,0,width,height));
                d.DrawRectangle(new VisualBrush(body),null,new Rect(18,18,body.ActualWidth,body.ActualHeight));
            }
            png(shot,width,height,"checks/"+file+".png");
        }
        LegacyProfile();
        var a=s.Timeline;var dock=s.Workspace;
        var song=Song.Load("tests/fixtures/Legacy-0.0.1.otoloom");
        Check(song.Tracks.Any(t=>t.Clips.Count>0)&&song.Tracks.All(t=>t.ViewColor==-1&&t.ViewLight),"0.0.1 project, clips and default visualization");
        dock.Restore(true,"tests/fixtures/Layout-0.0.1.json");layout("");
        Check(!dock.Visible("roll")&&dock.Grouped("fx","track")&&dock.IsCurrent("media")&&dock.Floating("sounds")&&
            dock.Grouped("arrange","view")&&dock.Grouped("roll","score")&&dock.Grouped("track","actions")&&!dock.Visible("settings"),"preserve 0.0.1 floating and hidden tabs while adding 4 tools");
        var previous=Song.Load("tests/fixtures/Legacy-0.0.2.otoloom");
        Check(previous.Tracks[0].ViewColor==10&&!previous.Tracks[0].ViewLight&&previous.Tracks[0].AllNotes.Any(n=>n.Flat),"legacy 0.0.2 project retains stage colors and flats");
        dock.Restore(true,"tests/fixtures/Layout-0.0.2.json");layout("");
        Check(!dock.Visible("vst")&&dock.IsCurrent("view")&&dock.IsCurrent("score")&&!dock.Visible("settings"),"preserve the 0.0.2 workspace when adding VST");
        dock.Restore();layout("");
        int t=Music.Beat*3+17;double x=X(s,t);
        var blank=new Point(x,25+RowHeight(s)*3.5);
        Check(a.SeekBlank(blank)&&s.PositionTick==t&&s.Index==0&&s.Selected.Count==0,"precise playhead in empty part of note track");
        Check(!a.SeekBlank(new(x,40))&&!a.SeekBlank(new(27,65))&&!a.SeekBlank(new(x,a.ActualHeight-7))&&a.CanSeekAt(new(x,15)),"do not steal notes, track header or scrollbar");
        s.Seek(123);a.Start=0;s.Roll.Start=0;s.Prefs.Wheel=0;
        void Wheel(Board b,int delta){
            var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.MouseWheelEvent};
            b.RaiseEvent(wheel);Check(wheel.Handled&&s.PositionTick==123,"wheel consumed without seeking");
        }
        Wheel(a,-60);Check(a.Start==0,"high resolution wheel accumulates");
        Wheel(a,-60);Check(a.Start>0&&s.Roll.Start==0,"timeline horizontal scroll");
        int start=a.Start;Wheel(s.Roll,-120);Check(s.Roll.Start>0&&a.Start==start,"piano roll horizontal scroll");
        int top=s.Roll.Top,rollStart=s.Roll.Start;
        s.Roll.Wheel(-1,ModifierKeys.Alt,blank);Check(s.Roll.Top<top&&s.Roll.Start==rollStart,"Alt wheel scrolls vertically");
        s.Roll.Top=top;
        s.Prefs.Wheel=1;a.Wheel(-1,0,blank);Check(a.Start==start+s.GridTicks,"grid scroll");
        s.Prefs.Wheel=2;a.Wheel(-2,0,blank);Check(a.Start==start+s.GridTicks+s.Song.Pulse*2,"beat scroll");
        a.Wheel(2,ModifierKeys.Control,blank);Check(a.ZoomFactor>1&&123==s.PositionTick,"Ctrl + wheel zoom about cursor");
        start=a.Start;
        a.Wheel(-1,ModifierKeys.Shift,blank);Check(a.Start>start&&s.PositionTick==123,"Shift + wheel pan");
        start=a.Start;s.Prefs.Wheel=3;a.Wheel(1,0,blank);Check(a.Start==Math.Max(0,start-s.Song.Bar),"configurable wheel scroll");
        s.Prefs.Wheel=0;a.Zoom(0);s.Roll.Start=0;
        a.Wheel(100,0,blank);Check(a.Start==0&&s.PositionTick==123,"wheel clamps to start without moving playhead");s.Seek(0);layout("");
        var pick=Menu(s,"QuickSounds");
        var chosen=pick.Items.OfType<MenuItem>().Single(m=>m.Header as string=="管楽器").Items.OfType<MenuItem>().Single(m=>m.Header as string=="ファゴット");
        Click(chosen);
        Check(s.Current.Sound==68&&s.Audio.PreviewSound==68&&dock.IsCurrent("track"),"properties select and preview without losing panel");
        s.Audio.StopPreview();s.Undo();layout("");
        var slow=Effects.ByKey["phaser"].A;
        Check(ParameterPanel.TryParse(slow,"２．４ Hz",out int val)&&val==24&&!ParameterPanel.TryParse(slow,"1.25",out _)&&!ParameterPanel.TryParse(slow,"NaN",out _),"full-width input, units and step validation");
        Button Parameter()=>All<Button>(s.Workspace).First(b=>b.Content as string=="48 %"&&b.ToolTip is string tip&&tip.StartsWith("クリックで調整"));
        InDialog(s,Parameter(),w=>{
            var input=All<TextBox>(w).Single();
            input.Text="101";Check(!All<Button>(w).Single(b=>b.IsDefault).IsEnabled,"out-of-range value blocks apply");
            input.Text="58";Check(s.Current.Effects[0].A==58,"numeric effect preview");
            w.DialogResult=false;
        });
        Check(s.Current.Effects[0].A==48,"cancel restores original effect");
        InDialog(s,Parameter(),w=>{
            All<TextBox>(w).Single().Text="63";
            Press(All<Button>(w).Single(b=>b.Content as string=="＋"));
            w.UpdateLayout();Snap(w,"Parameter");
            Press(All<Button>(w).Single(b=>b.IsDefault));
        });
        Check(s.Current.Effects[0].A==64,"accept typed value and step button");
        s.Undo();Check(s.Current.Effects[0].A==48,"undo numeric change");
        layout("");
        Check(s.RunGesture(Key.F9,0)&&dock.IsCurrent("settings"),"F9 settings");
        s.SetPreferencesTab(true);layout("");
        var rebind=All<Button>(dock).First(b=>b.ToolTip as string=="クリックして新しいキーを入力");
        InDialog(s,rebind,w=>{
            void KeyPress(Key key)
            {
                var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
                w.RaiseEvent(e);
            }
            KeyPress(Key.F8);
            Check(!All<Button>(w).Single(b=>b.IsDefault).IsEnabled,"prevent shortcut conflict");
            KeyPress(Key.P);w.UpdateLayout();Snap(w,"Rebind");
            Press(All<Button>(w).Single(b=>b.IsDefault));
        });
        Check(!s.RunGesture(Key.Space,0)&&s.RunGesture(Key.P,0)&&s.Audio.Playing,"rebind playback and release previous key");
        s.RunGesture(Key.P,0,true);Check(s.Audio.Playing,"held key avoids duplicate toggle");
        s.RunGesture(Key.P,0);
        Check(!s.AssignShortcut("play","Alt+F4",out _)&&!s.AssignShortcut("play","Ctrl+S",out _),"reject reserved and duplicate key");
        s.Prefs.Wheel=3;s.Prefs.Save("checks/Keys.json");var pref=Preferences.Load("checks/Keys.json");
        Check(pref.Bindings["play"]=="P"&&pref.Wheel==3,"key binding and wheel settings roundtrip");
        s.Prefs.Wheel=0;
        s.AssignShortcut("play","",out _);Check(!s.RunGesture(Key.P,0),"disable key");
        Check(s.AssignShortcut("play","Space",out _)&&s.ShortcutText("play")=="Space","restore initial key");
        Check(s.RunGesture(Key.F6,0)&&dock.IsCurrent("actions"),"F6 opens operations");
        Check(s.RunGesture(Key.F7,0)&&dock.IsCurrent("view")&&s.RunGesture(Key.F8,0)&&dock.IsCurrent("score"),"F7 view and F8 score");
        dock.Restore();s.Seek(0);layout("");
    }
}
