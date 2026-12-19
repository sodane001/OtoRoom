using OtoRoom;
using System.Windows.Controls;
using System.Windows.Input;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static async Task VoiceLabChecks(Studio s,Action<string> view)
    {
        Reset(s,VoiceExample16(15));
        Note[] N()=>s.Item.Notes.ToArray();
        var w=s.SingingPanel;
        void Select(params int[] indexes){
            s.Selected=indexes.Select(i=>N()[i]).ToHashSet();s.UpdateSelection();view("");
        }
        s.Workspace.Activate("utau");view("");
        s.VocalRoll.Center();Select(4);
        Keyboard.ClearFocus();
        Check(s.RunGesture(Key.U,ModifierKeys.Control),"open voice expression via Ctrl+U");
        view("Expression");var graph=w.Graph;
        Check(w.IsVisible&&graph.ActualHeight>=100&&graph.ActualWidth>360&&s.VocalRoll.IsVisible,"dock above UTAU and edit while looking at notes");
        Check(graph.Begin(graph.Cell(430,17)),"place an intra-note point");
        graph.Drag(graph.Cell(540,32));graph.Finish();
        var p=graph.Current;
        Check(p.Tick==540&&p.Value==32&&N()[4].Emotion==null&&graph.CanUndo,"move point as a draft");
        graph.Modify(p with{Method=MotionKind.Wave,Count=2});view("ExpressionEdit");
        graph.Begin(graph.Cell(p.Tick,p.Value));graph.Drag(graph.Cell(700,55));graph.Cancel();
        Check(graph.Current.Tick==540&&graph.Current.Method==MotionKind.Wave,"escape soft-cancels graph drag");
        graph.Delete(1);graph.UndoDraft();Check(graph.Shape.Points.Count==3,"restore an erased point before applying");
        float[] Previous(){float[] heard=new float[44100];s.Audio.Read(heard,0,heard.Length);return heard;}
        int at=s.PositionTick;
        await w.Listen(false);var original=Previous();w.Stop();
        await w.Listen(true);var sample=Previous();
        Check(s.Audio.PreviewSound==Synth.ChorusPreview&&sample.Any(v=>Abs(v)>.01)&&!sample.SequenceEqual(original)&&
            N()[4].Emotion==null&&s.PositionTick==at,"A/B audition from the graph without project edits");
        w.Stop();var desired=graph.Shape;
        await w.Commit(false);view("");
        Check(desired.Equals(N()[4].Emotion)&&N().Count(n=>n.Emotion!=null)==1,"apply only to the selected note");
        s.Undo();view("");
        Check(N().All(n=>n.Emotion==null)&&s.Selected.Count==1&&s.Selected.Contains(N()[4]),"undo graph performance and restore selection");
        Select(0,1,2,3,4);
        var multi=new VoiceDirection(DirectionMode.Emotion,Curve:EmotionCurve.Rise(),Across:true);
        await s.ApplyVoice(multi);
        Check(N()[0].Emotion.Weight(0)==0&&N()[4].Emotion.Weight(1)==1&&
            N()[1].Emotion.Weight(0)==N()[0].Emotion.Weight(1)&&N()[5].Emotion==null,"one continuous gesture over five notes");
        Select(2);var excerpt=N()[2].Emotion;
        Check(!w.Request().Across&&excerpt.Range!=null&&graph.Shape.Equals(excerpt)&&
            Abs(graph.Current.Value-100*excerpt.Weight(graph.Current.Tick/1000d))<=.51,"edit one syllable of the full expression with local handles");
        Select(0,1,2,3,4);
        Check(w.Request().Across&&graph.Shape.Equals(multi.Curve)&&!s.PlanVoice(w.Request()).Changed,"reselect whole phrase and reuse the original unquantized expression");
        Press(Named(w,"人間らしさ"));w.SetHuman(new(24,13,77));view("Humanize");
        await w.Commit(false);view("");
        Check(N().Take(5).All(n=>n.Humanize==new VocalHumanize(24,13,77))&&N()[5].Humanize==null&&s.Item.Humanize==null,"humanize selected notes");
        Select();w.SetHuman(new(12,8,89));
        await w.Commit(false);view("");
        Check(s.Item.Humanize==new VocalHumanize(12,8,89)&&N().All(n=>n.Humanize==null),"apply variation to the whole item and clear overrides");
        Press(Named(w,"自動ブレス"));w.SetBreaths(new(Distance:0));view("Breaths");
        await w.Commit(false);view("");
        Check(N().Count(n=>n.GeneratedBreath)==2&&N().Length==17,"place automatic breaths from UI");
        Check(s.PlanLyrics(LyricScope.Item,LyricMode.Same,"あ").Assigned==15,"bulk lyric edits leave automatic inhales alone");
        await w.Commit(true);view("");
        Check(N().Length==15&&N().All(n=>!n.GeneratedBreath),"remove only automatic breaths through UI");
        Select(0,1,3,4,6,7);
        Press(Named(w,"選択末尾で区切る"));view("");
        Check(N().Where(n=>n.PhraseBreak).SequenceEqual(new[]{N()[1],N()[4],N()[7]})&&s.Selected.Count==6,"one musical phrase marker for each separate selection");
        Press(Named(w,"選択内の区切りを外す"));view("");
        Check(!N().Any(n=>n.PhraseBreak),"remove only the selected phrase marks");
        s.Undo();view("");Check(N().Count(n=>n.PhraseBreak)==3&&s.Selected.Count==6,"undo phrasing restores the same notes and marks");
        s.Undo();view("");
        Select(0,1,2,3,4);
        int changed=await s.ChangeLyrics(s.PlanLyrics(LyricScope.Selection,LyricMode.Sequence,"きみ、のうた"));
        Check(changed==1&&N()[1].PhraseBreak&&N()[1].Lyric=="み","phrase mark when only punctuation changes");
        foreach(var d in new[]{VocalDelivery.Sad,VocalDelivery.Happy,VocalDelivery.Wistful,VocalDelivery.Angry}){
            var menu=s.DeliveryMenu().Items.OfType<MenuItem>().Single(v=>v.Header.ToString()==d.Label);
            menu.RaiseEvent(new(System.Windows.Controls.MenuItem.ClickEvent,menu));view("");
            Check(N().Take(5).All(n=>n.Delivery==d)&&N()[5].Delivery==null,"quick preset "+d.Label);
        }
        Select(0,1,2,3,4,5,6);
        Press(Named(w,"ハモリ"));w.SetParts(2);view("Chorus");
        await w.Listen(true);
        Check(s.Audio.PreviewSound==Synth.ChorusPreview&&Previous().Any(v=>Abs(v)>.001)&&s.Song.Tracks.Count==1,"listen to harmony without adding tracks");
        w.Stop();
        int pitch=N()[0].Pitch;
        await w.Commit(false);view("ChorusAdded");
        Check(s.Song.Tracks.Count==3&&s.Song.Tracks[0].Notes[0].Pitch==pitch&&s.Song.Tracks.Skip(1).All(t=>t.Notes.Count==7),
            "add harmony parts without overwriting the lead");
        s.Undo();view("");
        Check(s.Song.Tracks.Count==1,"undo both harmony parts at once");
        s.Width=1100;s.Height=684;s.Workspace.Activate("expression");Select(4);
        w.ChoosePage(DirectionMode.Emotion);view("ExpressionCompact");
        Check(Find<ScrollViewer>(w).All(o=>!o.IsVisible||!o.IsAncestorOf(graph)||o.ScrollableHeight<1),"compact emotion editor fits its dock");
        Check(graph.ActualWidth>320&&Find<Button>(w).Any(b=>b.IsVisible&&b.IsEnabled),"compact expression layout");
        s.Workspace.Float("expression");view("");Check(s.Workspace.Floating("expression"),"detach vocal expression tool");
        s.Width=1440;s.Height=900;Reset(s);s.OpenExpression();view("ExpressionEmpty");
    }
}
