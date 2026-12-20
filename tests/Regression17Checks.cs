using System.IO;
using OtoRoom;
using static System.Math;
using static ExtendedChecks;

static partial class Studio17Checks
{
    static async Task RegressionChecks(Studio s,Action<string> view)
    {
        var song=new Song{Bpm=120,Bars=2};
        var track=song.Tracks[0];
        track.Item.Mute=true;
        track.Notes.Add(new(){Tick=0,Pitch=60,Length=96,Lyric="あ"});
        track.Items.Add(new(){Tick=192,Span=96,Notes=[new(){Pitch=64,Tick=192,Length=96,Lyric="い"}]});
        var style=new FilmLyrics(Lines:"朝\n昼");
        var script=new FilmScript(song,style);
        Check(script.Lines.Single().Text=="昼"&&script.Cue(song.Frame(200)).Text=="昼"&&
            new FilmScript(song,style,all:true).Lines[0].Text=="朝","muted phrases keep their caption row");
        track.Item.Mute=false;track.Item.Gain=0;
        Check(new FilmScript(song,style).Lines.Single().Text=="昼","zero-gain phrases do not shift custom captions");
        var duo=song.Copy();
        duo.Tracks[0].Mute=true;
        duo.Tracks.Add(new Track{Items=[new(){Notes=[new(){Tick=0,Pitch=60,Length=96,Lyric="別の歌"}]}]});
        Check(new FilmScript(duo,style).Lines.Single().Text=="別の歌"&&new FilmScript(duo,style,1).Lines.Single().Text=="別の歌",
            "auto-selected singer never receives the muted track's caption overrides");
        string line=new string('あ',199)+"🎵終";
        var words=new FilmScript(song,new(Lines:"はじめ\n"+line),all:true);
        foreach(var ext in new[]{"txt","srt","lrc","vtt"}){
            string path=Root+"long."+ext;
            LyricFiles.Write(path,words,"");
            Check(File.ReadAllText(path).Contains(line),"unabridged caption in "+ext);
        }
        song=TestVocal();Reset(s,song);
        var clip=s.Current.Clips.Single();
        s.SelectAudio(clip);s.Workspace.Activate("roll");view("");
        await s.AnalyzePitch();
        var graph=s.PitchEditor.Graph;
        graph.Selected.Add(0);graph.SplitAt(85);graph.Selected.Remove(0);
        Check(graph.Selected.SetEquals([1])&&clip.Correction.Regions.Length==3,"select second half of split note");
        await s.AnalyzePitch();
        s.PitchEditor.Nudge(100);
        Check(graph.Selected.Count==0&&clip.Correction.Regions.Length==2&&!clip.Correction.Audible,"reanalyzing clears stale pitch selection");
        graph.SelectAll();
        s.PitchEditor.Change(clip.Correction with{Bypass=true});s.PitchEditor.Nudge(100);
        Check(clip.Correction.Bypass&&!clip.Correction.Audible&&clip.Correction.Regions[0].Shift==100,"editing respects dry audition");
        clip.Correction=null;
        clip.Automation=[new("Pitch",[new(0,1200)])];s.Commit();
        float[] Listen(int start=0,int? count=null){
            s.Audio.Pause();s.Audio.AuditionClip(clip,false,start,count);
            var data=new float[(count??Rate)*2];
            s.Audio.Read(data,0,data.Length);s.Audio.StopPreview();return data;
        }
        Check(Abs(Measure(Listen(),453.4)-453.4)<1,"clip audition applies pitch automation");
        clip.Automation=[new("Gain",[new(0,0)])];s.Commit();
        s.HearPitch();var silent=new float[Rate*2];s.Audio.Read(silent,0,silent.Length);s.Audio.StopPreview();
        Check(silent.All(x=>x==0),"pitch editor respects gain automation");
        clip.Automation=null;clip.Gain=50;clip.VoicePressure=100;
        var plain=Studio16Checks.Render(song);clip.Automation=[new("Pan",[new(0,0),new(384,0)])];
        Check(plain.SequenceEqual(Studio16Checks.Render(song)),"neutral pan lane does not change vocal pressure");
        clip.VoicePressure=0;clip.Gain=100;clip.Tick=96;song.Bars=3;song.TempoMap=[new(192,60)];
        clip.Reverse=true;clip.Automation=[new("Pan",[new(0,-100),new(144,100)]),new("Gain",[new(0,50),new(192,100)])];
        s.Commit();s.Seek(57);
        var preview=Listen(Rate,Rate/2);
        var whole=Listen(0,clip.Frames);
        Check(preview.Skip(600).SkipLast(600).SequenceEqual(whole.Skip(Rate*2+600).Take(preview.Length-1200))
            &&preview.Max(x=>Abs(x))>.01&&s.PositionTick==57,"selection audition in absolute time across tempo changes");
        foreach(bool reverse in new[]{false,true}){
            song=TestVocal();clip=song.Tracks[0].Clips[0];clip.Reverse=reverse;
            clip.FadeIn=1400;clip.FadeOut=1500;
            Reset(s,song);s.SelectAudio(clip);
            var full=Studio16Checks.Render(song);
            var range=new AudioExportPlan(song,new(End:144,TailMs:0));
            var part=Studio16Checks.Render(range.Mix(0),until:144);
            Check(part.SequenceEqual(full.Take(part.Length)),"range cut preserves overlapping ramps, reverse="+reverse);
            foreach(int tick in new[]{48,201,301}){s.Seek(tick);s.SplitAudio();}
            Check(s.Current.Clips.Count==4&&Studio16Checks.Render(song).SequenceEqual(full),"repeat split in fades, reverse="+reverse);
            string path=Root+"fades.otoroom";
            song.Save(path);
            Check(Studio16Checks.Render(Song.Load(path)).SequenceEqual(full),"split fade offsets persist, reverse="+reverse);
            s.Undo();s.Undo(true);
            Check(Studio16Checks.Render(s.Song).SequenceEqual(full),"undo and redo preserve fade offsets");
        }
    }
}
