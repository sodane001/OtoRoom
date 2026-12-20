using OtoRoom;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ExtendedChecks;

static partial class Studio16Checks
{
    static void TutorialChecks(Studio s,Action<string> view)
    {
        Check(UI.Version=="1.0.0"&&typeof(UI).Assembly.GetName().Version==new Version(1,0,0,0),
            "1.0.0 product version and Windows assembly version");
        Check(Lesson.Latest==22&&Lesson.From("fresh")==0&&Lesson.From("0.1.0.0")==0&&Lesson.From("0.0.14.0")==14&&Lesson.From("0.0.15")==15,
            "installer version, file or product version, fresh install");
        Check(Lesson.For(0).Length==44&&Lesson.For(Lesson.From("0.0.21.0")).Length==2&&
            new[]{"0.0.22","0.0.22.0","1.0.0","1.0.0.0","same"}.All(v=>Lesson.For(Lesson.From(v)).Length==0),
            "major version rollover preserves all lessons and skips chapters already covered by 0.0.22");
        var newest=Lesson.For(16);var previous=Lesson.For(15);var upgrade=Lesson.For(14);
        Check(newest.Length==17&&newest.Count(l=>l.Since==17)==9&&previous.Count(l=>l.Since==16)==14&&upgrade.Length==previous.Length+1&&upgrade[0].Since==15&&
            Lesson.For(13).Select(l=>l.Since).Distinct().SequenceEqual(new[]{14,15,16,17,18,19,20,21,22}),"only new tutorials including skipped releases");
        Check(Lesson.For(18).Length==5&&Lesson.For(19).First().Diagram=="mp4api"&&Lesson.For(20).First().Diagram=="vocaloidSync"&&
            Lesson.For(21).Select(c=>c.Diagram).SequenceEqual(new[]{"voiceShape","voiceCapture"})&&
            Tutorial.Run(["--tutorial-only=0.0.22.0"])&&Tutorial.Run(["--tutorial-only=1.0.0.0"])&&
            !Tutorial.Run(["--mcp"])&&!Tutorial.Run(["曲.otoroom"]),"same-version setup exits, normal startup and MCP unaffected");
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
            more.Select(Array.FindIndex(previous,c=>c.Diagram=="harmony"));more.UpdateLayout();
            var button=Find<Button>(more).First(b=>Find<TextBlock>(b).Any(t=>t.Text.Contains("歌唱表現を開く")));
            Press(button);view("");
            Check(!more.IsVisible&&s.Workspace.IsCurrent("expression")&&s.SingingPanel.Mode==DirectionMode.Harmony,
                "in-project walkthrough opens the chosen subpage");
        }finally{if(more.IsVisible)more.Close();}
        var recent=new Tutorial(null,16,true);
        try{
            recent.Show();Capture(recent,"Latest");
            Check(recent.Count==17&&recent.Chapter.Diagram=="pitch","0.0.16 upgrade starts on pitch and includes 0.0.22 chapters");
            recent.Select(8);Check(recent.Chapter.Diagram=="scenes","last 0.0.17 lesson previews new scenes");
        }finally{recent.Close();}
        var plugins=new Tutorial(null,17,true);
        try{
            plugins.Show();Capture(plugins,"Plugins");
            Check(plugins.Count==8&&plugins.Chapter.Diagram=="plugins","0.0.17 upgrade starts on dedicated plugins");
            plugins.Select(1);Check(plugins.Chapter.Diagram=="pressure","pressure lesson");
            plugins.Select(2);Check(plugins.Chapter.Diagram=="projects","project organizer lesson");
        }finally{plugins.Close();}
        var guide=new OperationGuide(s,true);
        try{
            guide.Show();
            foreach(string query in new[]{"感情カーブ","自動ブレス","中間点","伴奏を配置","出力を補正","曲名 MP4","マイクを選び","テンポマップ","新着","ピッチ補正","レイアウト","パフォーマンス","操作履歴","SRT","音圧","逆再生","otoroomp","200 %","ごみ箱","YouTube","暗号化","添付","MP4 互換モード","AI 調声","歌声の変換","鼻歌","再生中も同期"}){
                guide.Search.Text=query;guide.UpdateLayout();Check(!guide.Section.StartsWith("該当"),"F1 help for "+query);
            }
        }finally{guide.Close();}
    }
}
