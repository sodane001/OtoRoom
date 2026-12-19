using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static ExtendedChecks;

static partial class Studio14Checks
{
    const string Folder="checks/Studio014/";
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static string Caption(Button b)=>b.Content is TextBlock t?t.Text:b.Content as string??"";
    static Button Named(DependencyObject pane,string text)=>Find<Button>(pane).First(b=>Caption(b)==text&&b.IsVisible);
    static void Require(bool pass,string message){if(!pass)throw new InvalidOperationException(message);}
    static void Keep(Studio s,string name)
    {
        var folder=Path.GetFullPath(Environment.GetEnvironmentVariable("OTOROOM_PROFILE"));
        var project=ProjectFolder.Create(ProjectFolder.Location(folder,name,true),s.Song);
        s.AdoptCopy(project);Check(s.SaveProject()&&!s.Modified,"work folder saved "+name);
    }
    public static async Task Run(Studio s,Action<string> layout)
    {
        Directory.CreateDirectory(Folder);
        void View(string name)=>layout(name==""?"":"Studio014/"+name);
        var guide=new OperationGuide(s,true);
        guide.Show();guide.UpdateLayout();
        try{
            guide.Search.Text="ききくらべ";Check(guide.Section.StartsWith("該当"),"empty help search");
            guide.Search.Text="ＭＰ３ トラック別";Check(guide.Section.Contains("MP3"),"guide matches full-width format and category");
            guide.Search.Text="選択調声";guide.UpdateLayout();
            Check(guide.Section.Contains("選択調声")&&Find<TextBlock>(guide).Any(t=>t.Text==s.ShortcutText("delivery")),"guide shows assigned shortcut");
            var frame=(FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(guide,0);
            Smoke.Png(frame,(int)frame.ActualWidth,(int)frame.ActualHeight,Folder+"Guide.png");
            guide.Search.Text="";guide.Width=600;guide.Height=375;
            foreach(string q in new[]{"ドッキング","手動調声","アイテムの長さ","選択ミックス","ドラム","ピアノロール"}){
                guide.Search.Text=q;guide.UpdateLayout();
                Require(!guide.Section.StartsWith("該当"),"no guide for "+q);
            }
            Check(true,"search and resize guide");
        }finally{guide.Close();}
        Patterns();VoiceEngine14Checks.Run();PlaybackChecks();
        AudioExport();
        await Delivery(s,View);Keep(s,"選択調声");
        ItemLength(s,View);Keep(s,"範囲編集");
        await ExportDialog(s,View);Keep(s,"書き出し");
        Beats(s,View);Keep(s,"ビート");
        View("");
    }
}
