using OtoRoom;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ExtendedChecks;

static partial class Studio16Checks
{
    static void TutorialChecks(Studio s,Action<string> view)
    {
        Check(Lesson.Latest==16&&Lesson.From("fresh")==0&&Lesson.From("0.0.14.0")==14&&Lesson.From("0.0.15")==15,
            "installer version, file or product version, fresh install");
        var newest=Lesson.For(15);var upgrade=Lesson.For(14);
        Check(newest.Length>=12&&newest.All(l=> l.Since==16)&&upgrade.Length==newest.Length+1&&upgrade[0].Since==15&&
            Lesson.For(13).Select(l=>l.Since).Distinct().SequenceEqual(new[]{14,15,16}),"only new tutorials including skipped releases");
        Check(Lesson.For(16).Length==0&&Tutorial.Run(["--tutorial-only=0.0.16.0"])&&!Tutorial.Run(["--mcp"])&&!Tutorial.Run(["曲.otoroom"]),"same-version setup exits, normal startup and MCP unaffected");
        Check(Lesson.All.All(l=>s.Workspace.All.Any(t=>t.Id==l.Tool)),"all lessons target real dockable tools");
        void Capture(Window window,string name)
        {
            view("");window.UpdateLayout();
            var f=(FrameworkElement)VisualTreeHelper.GetChild(window,0);
            Smoke.Png(f,(int)f.ActualWidth,(int)f.ActualHeight,Root+"Tutorial-"+name+".png");
        }
        Reset(s);
        var start=new Tutorial(silent:true);
        try{
            start.Show();Capture(start,"Welcome");
            Check(start.Count==Lesson.All.Length&&start.Chapter.Since==1,"first setup starts at the first note");
            foreach(var i in Enumerable.Range(0,start.Count)){
                start.Select(i);start.UpdateLayout();
                var demo=Find<TourDiagram>(start).Single();
                foreach(var b in Find<Button>(demo)){Press(b);start.UpdateLayout();}
                start.Select(i);
                if(i>=13)Capture(start,i.ToString());
            }
            Check(!s.Modified&&!s.Recorder.Active&&!s.Audio.Playing,"all tutorials rendered and preview buttons exercised without editing or recording");
        }finally{start.Close();}
        var update=new Tutorial(null,14,true);
        try{
            update.Show();Capture(update,"Update");
            Check(update.Count==upgrade.Length&&update.Chapter.Label=="部分ごとの歌い方","0.0.14 upgrade introduces 0.0.15 vocals first");
            Press(Named(update,"次へ  ›"));
            Check(update.Chapter.Tool=="motion","next moves from previous release to current features");
            update.Width=632;update.Height=380;
            Capture(update,"Compact");
            update.Select(update.Count-1);Press(Named(update,"完了"));
            Check(!update.IsVisible,"finish closes the installer-only guide");
        }finally{if(update.IsVisible)update.Close();}
        var more=new Tutorial(s,15,true);
        try{
            more.Show();Capture(more,"Help");
            more.Select(Array.FindIndex(newest,c=>c.Diagram=="harmony"));more.UpdateLayout();
            var button=Find<Button>(more).First(b=>Find<TextBlock>(b).Any(t=>t.Text.Contains("歌唱表現を開く")));
            Press(button);view("");
            Check(!more.IsVisible&&s.Workspace.IsCurrent("expression")&&s.SingingPanel.Mode==DirectionMode.Harmony,
                "in-project walkthrough opens the chosen subpage");
        }finally{if(more.IsVisible)more.Close();}
        var guide=new OperationGuide(s,true);
        try{
            guide.Show();
            foreach(string query in new[]{"感情カーブ","自動ブレス","中間点","伴奏を配置","出力を補正","曲名 MP4","マイクを選び","テンポマップ","新着"}){
                guide.Search.Text=query;guide.UpdateLayout();Check(!guide.Section.StartsWith("該当"),"F1 help for "+query);
            }
        }finally{guide.Close();}
    }
}
