using System.IO;
using System.Windows;
using System.Windows.Input;
using OtoRoom;

static class PerformanceChecks
{
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK   "+name);}
    public static void Run(Studio s,Action<string> layout)
    {
        var dock=s.Workspace;
        var score=s.Score;
        var view=s.View;
        dock.Activate("view");dock.Activate("score");
        s.Seek(s.Song.Bar*4+Music.Beat+3);
        layout("Performance");
        dock.Save("checks/InstallWorkspace.json");
        Check(view.IsVisible&&score.IsVisible&&view.VisibleNotes>10&&view.ActiveNotes>=3,"falling roll with live keys");
        var note=s.Current.AllNotes.First(n=>n.Tick>=s.Song.Bar*4);
        var center=score.ScreenPoint(note);
        Check(center.HasValue&&score.NoteAt(center.Value)==note,"staff mapping and note hit");
        int count=s.Current.Notes.Count;
        s.Seek(0);layout("FirstNotes");
        var target=s.Current.Notes.First(n=>n.Tick==Music.Beat);
        void Progress(string state)
        {
            var previous=view.NoteBounds(target).Value.Bottom;
            float[] audio=new float[Synth.Rate/2];s.Audio.Read(audio,0,audio.Length);
            s.RefreshPlayback();layout("");
            Check(audio.Any(x=>x!=0)&&view.NoteBounds(target).Value.Bottom>previous+2,state+" audio advances falling notes");
        }
        s.Audio.Playing=true;
        Progress("docked");
        dock.Float("view");layout("");Progress("floating");
        dock.Float("view");layout("");Progress("redocked");
        s.Audio.Pause(true);s.Seek(0);s.RefreshPlayback(true);layout("");
        var begin=score.StaffPoint(48,64).Value;
        score.SeekAt(begin);layout("ScoreReadOnly");
        Check(s.Current.Notes.Count==count&&s.Selected.Count==0&&Math.Abs(s.PositionTick-48)<2,"read-only score only seeks");
        Check(score.StaffCount==s.Song.Tracks.Count&&score.StaffNames.Contains(s.Song.Tracks[^1].Item.Instrument),"all tracks and instruments in score");
        var middle=s.Current.AllNotes.First(n=>n.Tick>=s.Song.Bar*6);
        s.Selected.Add(middle);s.UpdateSelection();layout("");
        score.Clef(3);layout("");Check(score.ScreenPoint(middle)!=null,"retain selected measure through grand staff reflow");
        s.Selected.Clear();s.UpdateSelection();score.Clef(0);layout("");
        var tail=s.Current.AllNotes.Last();s.Selected.Add(tail);s.UpdateSelection();layout("");
        Check(score.ScreenPoint(tail)!=null,"reveal selected piano roll note on staff");
        s.Selected.Clear();s.UpdateSelection();s.Seek(0);layout("");
        Check(score.FirstBar==0,"follow playhead to first measure");
        s.Prefs.ScoreAutoScroll=false;score.Follow(tail.Tick,false);Check(score.FirstBar==0,"manual score paging");
        s.Prefs.ScoreAutoScroll=true;score.Follow(tail.Tick,false);layout("");
        Check(score.ScreenPoint(tail)!=null,"follow last staff page");
        s.Seek(0);view.StageStyle(10,false,false);
        s.Edit(()=>s.Item.Notes.Add(new Note{Tick=360,Pitch=70,Length=48,Flat=true}));
        var project="checks/Visual.otoloom";
        s.Song.Save(project);
        var restored=Song.Load(project);
        Check(restored.Tracks[0].Item.ViewColor==10&&restored.Tracks[0].Item.ViewLight==false&&restored.Tracks[0].Notes.Any(n=>n.Flat)&&restored.Tracks[1].ViewColor==-1,"score spelling, independent color and light saved");
        layout("FlatTie");
        s.Undo();s.Undo();layout("");
        Check(s.Current.ViewColor==-1&&s.Current.ViewLight&&s.Current.Notes.Count==count,"undo visual and score changes");
        s.SelectTrack(1);layout("Chords");
        s.Selected.Add(s.Current.Notes[0]);s.UpdateSelection();score.Clef(3);layout("GrandStaff");
        var bass=s.Current.Notes[0];var upper=s.Current.Notes[3];
        Check(score.Grand&&score.ScreenPoint(bass).Value.Y>score.ScreenPoint(upper).Value.Y+55,"grand staff aligns hands in separate staves");
        s.Selected.Clear();score.Clef(0);layout("");
        s.SelectTrack(2);layout("Bass");
        s.SelectTrack(4);s.Seek(4*s.Song.Bar);layout("Percussion");
        s.SelectTrack(0);s.Seek(0);
        dock.Float("view");layout("");Check(dock.Floating("view")&&view.IsVisible,"detached viewer");
        dock.Float("view");dock.Place("score","roll","上");dock.Activate("roll");layout("ScoreAndRoll");
        Check(s.Roll.IsVisible&&score.IsVisible,"simultaneous piano roll and notation");
        dock.Restore();dock.Activate("score");dock.Activate("view");
        s.SetMeter(7,8);layout("Score78");
        Check(score.StaffPoint(336,69).HasValue,"score in 7/8");
        s.Undo();s.SelectTrack(0);s.Seek(0);
        s.OpenSettings(true);dock.Activate("actions");layout("Shortcuts");
        s.SetPreferencesTab(false);layout("Settings");
        dock.Restore();layout("");
    }
}
