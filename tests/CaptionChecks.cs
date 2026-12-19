using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static async Task CaptionChecks(Studio s,Action<string> view)
    {
        var song=VoiceExample16(15);
        var part=song.Tracks[0].Item;song.Tracks[0].Name="主旋律";
        string[] kana=["きみのうた","あおいそら","ひかるみち"];
        for(int i=0;i<15;i++)part.Notes[i].Lyric=kana[i/5][i%5].ToString();
        part.Notes[0].Lyric="- き";part.Notes[1].Lyric="i み";part.Notes[4].PhraseBreak=true;
        part.Notes.Add(new(){Tick=436,Pitch=55,Lyric="息",Length=46});
        song.LyricMemo="[Aメロ]\n君の歌\n青い空\n\n【サビ】\n光る道";
        song.TempoMap=[new(128,106),new(768,144,3,4),new(1056,101,6,8)];part.Span=song.Duration;
        var harmony=part.Copy();harmony.Name="別の旋律";harmony.Notes[0].Lyric="な";
        song.Tracks.Add(new(){Name="コーラス",Items=[harmony],Volume=26});
        var words=new FilmLyrics();
        var list=new FilmScript(song,words);
        Check(list.Track==0&&list.Lines.Select(l=>l.Reading).SequenceEqual(kana)&&list.Lines[0].Text==kana[0],
            "read only the sung kana, removing VCV prefixes and omitting generated breath; never overlay private memo automatically");
        var first=list.Lines[0];
        Check(Abs(first.Fraction(song.Frame(part.Notes[3].Tick))-.6)<.00001&&first.Begin==song.Frame(24)&&first.End==song.Frame(408),
            "karaoke syllables use the tempo map and retain exact note edges");
        Check(list.Cue(first.Begin).Ratio==0&&list.Cue(first.End).Ratio==1&&list.Cue(song.Frame(1900)).Text==null&&
            list.Cue(song.Frame(558)).Text==kana[1],"caption lead, hold and rest");
        var fixedWords=words.Choose(song,0) with{Lines="君||の|歌|\n青い空\n光る道"};
        Check(new FilmScript(song,fixedWords,1).Lines.Length==0&&new FilmScript(song,words,1).Lines[0].Reading.StartsWith('な'),"separate vocal files display only their own words");
        var list2=new FilmScript(song,fixedWords);
        Check(list2.Lines[0].Text=="君の歌"&&Abs(list2.Cue(song.Frame(72)).Ratio-1d/6)<.000001,"manual kanji alignment over a sustained reading");
        var moved=song.Copy();
        moved.Tracks.Reverse();
        Check(new FilmScript(moved,fixedWords).Track==1,"explicit lyric source follows the named track after reordering");
        Check(!(words with{Track=66}).Valid()&&!(words with{Size=999}).Valid()&&!(words with{Lines=new string('あ',64001)}).Valid(),"bound subtitle data on input");
        var split=part.Copy();
        split.Notes=split.Notes.Take(4).ToList();split.Notes[1].PhraseBreak=true;
        var tiny=new Song{Tracks=[new(){Items=[split]}]};
        Check(new FilmScript(tiny,words).Lines.Length==2,"punctuation splits display even without a rest");
        Reset(s,song);view("");
        var dialog=new LyricsWindow(s,song,null,true);
        try{
            dialog.Show();view("");
            Check(dialog.Result==null&&dialog.TrackMenu().Items.Count==3,"video lyrics opt in; auto plus two track choices");
            Press(Named(dialog,"歌詞メモから"));view("");
            Check(dialog.Result is {Follow:true}&&dialog.Script.Lines.Select(x=>x.Text).SequenceEqual(new[]{"君の歌","青い空","光る道"})&&
                song.LyricMemo.Contains("【サビ】")&&part.Notes[0].Lyric=="- き","explicit copy skips headings and preserves the performance and memo");
            var root=(FrameworkElement)dialog.Content;
            Smoke.Png(root,(int)root.ActualWidth,(int)root.ActualHeight,Root+"LyricsFilm.png");
            dialog.SelectMode(1);
            Check(!dialog.Result.Follow,"plain subtitles without a moving highlight");
            dialog.Width=615;dialog.Height=453;dialog.UpdateLayout();
            dialog.Words.Text=fixedWords.Lines;dialog.SelectMode(2);view("");
            Check(dialog.Words.ActualWidth>310&&dialog.Words.ActualHeight>80&&dialog.Script.Lines[0].Text=="君の歌","small laptop caption sheet");
            Smoke.Png(root,(int)root.ActualWidth,(int)root.ActualHeight,Root+"LyricsCompact.png");
        }finally{dialog.Close();}
        s.Workspace.Activate("visual");
        var design=new VisualStyle(1,9,Title:"君の歌",Artist:"OtoRoom",Lyrics:fixedWords);
        s.SetVisualStyle(design);s.Seek(120);s.VisualTool.Update(true);view("LyricsStage");
        Check(s.VisualTool.Art.Subtitle.Text=="君の歌"&&s.VisualTool.Art.Subtitle.Ratio>0,"live picture follows the playhead");
        s.Song.Save(Root+"Lyrics.otoroom");
        Check(Song.Load(Root+"Lyrics.otoroom").Visuals==design,"visual lyrics persist across projects");
        var panel=s.ExportSettings();
        panel.Show();view("");
        try{
            panel.SetFilm(2);panel.Preview.Seek(song.Frame(97));
            Check(panel.Preview.CurrentCaption.Text=="君の歌","export preview uses the chosen line");
            panel.SetFilm(0);panel.Preview.Seek(song.Frame(562));
            Check(panel.Preview.Piano!=null&&panel.Preview.CurrentCaption.Text=="青い空","keyboard scene uses the same caption timeline");
        }finally{panel.Close();}
        await FilmOrder(s,s.Song,2);
        var output=new AudioExportOptions(Start:40,End:638,TailMs:0);
        await s.WriteFilm(Root+"LyricsRing.mp4",new(2,0,1280,30,design),output);
        await s.WriteFilm(Root+"LyricsPiano.mp4",new(0,1,960,24,design),output);
        Check(File.Exists(Root+"LyricsRing.mp4")&&File.Exists(Root+"LyricsPiano.mp4"),"render subtitles in landscape and portrait");
        Reset(s);
    }
}
