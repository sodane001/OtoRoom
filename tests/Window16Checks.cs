using OtoRoom;
using static ExtendedChecks;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

static partial class Studio16Checks
{
    static void WindowChecks(Studio s,Action<string> view)
    {
        Reset(s,VoiceExample16());
        var dock=s.Workspace;
        var control=s.ToolManager();
        void Paint(string file){
            control.Measure(new Size(300,595));control.Arrange(new Rect(control.DesiredSize));control.UpdateLayout();
            Smoke.Png(control,(int)control.ActualWidth,(int)control.ActualHeight,Root+file+".png");
        }
        Paint("WindowsList");
        var text=Find<TextBox>(control).Single();
        Button[] Shown()=>Find<Button>(control).Where(b=>b.Tag is string tag&&tag.StartsWith("show.")).ToArray();
        text.Text="ﾊﾓﾘ";Paint("WindowsVoice");
        Check(Shown().Length==1&&Shown()[0].Tag as string=="show.expression","search tool by Japanese expression alias");
        text.Text="マイク";Paint("WindowsInput");
        Check(Shown().Length==1&&Shown()[0].Tag as string=="show.record","find recorder by microphone");
        foreach(var (query,id) in new[]{("ピッチ補正","roll"),("逆再生","track"),("SRT","lyrics"),("テーマ","settings"),("CPU","monitor"),("操作履歴","history")}){
            text.Text=query;
            Check(Shown().Any(b=>b.Tag as string=="show."+id),"tool search "+query);
        }
        text.Text="";Press(Find<Button>(control).Single(b=>b.Tag as string=="新機能"));Paint("NewWindows");
        Check(Shown().Length==13&&Shown().All(b=>dock.All.Any(t=>"show."+t.Id==b.Tag as string)),"display new workspaces including plugins, monitor and history");
        var menu=(ContextMenu)typeof(Studio).GetMethod("ToolbarMenu",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(s,null);
        menu.Measure(new Size(920,710));menu.Arrange(new Rect(menu.DesiredSize));menu.UpdateLayout();
        Smoke.Png(menu,(int)System.Math.Ceiling(menu.ActualWidth),(int)System.Math.Ceiling(menu.ActualHeight),Root+"ToolsDirect.png");
        Check(menu.Items.OfType<MenuItem>().Count()==dock.All.Count()+2&&menu.ActualHeight<606,"main tools list fits on a laptop screen");
        s.Width=1100;s.Height=684;
        foreach(var tool in dock.All.Where(t=>t.Body is ToolViewport)){
            string id=tool.Id;
            dock.Activate(id);view("");
            var area=(ToolViewport)tool.Body;
            Check(area.IsVisible&&area.ActualWidth>175&&area.ActualHeight>140,"new window active "+id);
            if(id is "master" or "record" or "progression" or "backing" or "tempo" or "presets" or "scale")view("Narrow-"+id);
            if(id is "progression" or "scale")Check(area.ScrollableHeight<1&&area.ScrollableWidth<1,"fits laptop dock "+id);
            dock.Float(id);view("");
            var win=Window.GetWindow(area);
            Check(win!=null&&win!=s&&area.ScrollableHeight<1&&area.ScrollableWidth<1,"float uses usable native size "+id);
            win.Height=190;win.Width=298;view("");win.UpdateLayout();
            Check(area.ScrollableHeight>0&&area.ScrollableWidth>0&&area.ExtentHeight>=150,"small dock exposes scroll bars "+id);
            area.ScrollToBottom();area.ScrollToRightEnd();win.UpdateLayout();
            Check(area.VerticalOffset>0&&area.HorizontalOffset>0,"can reach all controls "+id);
            dock.Float(id);view("");
            Check(!dock.Floating(id)&&area.IsVisible&&area.ScrollableHeight<60,"re-dock "+id);
            dock.Toggle(id);view("");
        }
        s.Width=1440;s.Height=900;Reset(s);
    }
}
