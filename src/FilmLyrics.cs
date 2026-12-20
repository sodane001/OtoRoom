using static System.Math;
using System.Globalization;
namespace OtoRoom;

// Rendering captions is always an explicit choice. A blank override reads
// note lyrics. The free-form project memo is never rendered automatically.
public sealed record FilmLyrics(int Track=-1,bool Follow=true,int Size=100,bool Plate=true,string Lines="",string Name="")
{
    internal const int MaxText=64000;
    internal bool Valid()=>Track is >=-1 and <64&&Size is >=60 and <=155&&Lines is {Length:<=MaxText}&&Name is {Length:<=256};
    internal string Label=>Follow?"色送り":"1 行表示";
    internal FilmLyrics Choose(Song s,int index)=>this with{Track=index,Name=index<0?"":s.Tracks[index].Name};
}

internal readonly record struct LyricSegment(int Start,int End,double From,double To);
internal sealed record ScreenLine(string Text,string Reading,int Tick,int Begin,int End,LyricSegment[] Syllables)
{
    internal double Fraction(int frame)
    {
        foreach(var s in Syllables){
            if(frame<=s.Start)return s.From;
            if(frame<s.End)return s.From+(s.To-s.From)*(frame-s.Start)/Max(1d,s.End-s.Start);
        }
        return 1;
    }
}
internal readonly record struct LyricCue(string Text,double Ratio);

internal sealed class FilmScript
{
    internal int Track{get;}
    internal ScreenLine[] Lines{get;}
    readonly int[] appear,disappear;
    const int Anticipation=Synth.Rate*23/100,Hold=Synth.Rate*22/100;
    internal static bool HasWords(MusicItem part)=>part.Notes.Count>0&&(part.Vocal||part.Notes.Any(n=>!string.IsNullOrWhiteSpace(n.Lyric)));
    internal static bool HasWords(Track t)=>t.Items.Any(HasWords);
    internal static int ChooseTrack(Song song,FilmLyrics options,int? stem=null,bool all=false)
    {
        bool solo=song.Tracks.Any(t=>t.Solo);
        bool Eligible(int i)=>i>=0&&i<song.Tracks.Count&&(!stem.HasValue||stem==i)&&
            (all||AudioExportOptions.Audible(song.Tracks[i],solo))&&
            song.Tracks[i].Items.Any(m=>(all||!m.Mute&&m.Audible)&&HasWords(m));
        int preferred=options.Track;
        if(preferred>=0){
            if(options.Name!=""&&(preferred>=song.Tracks.Count||song.Tracks[preferred].Name!=options.Name)){
                int named=song.Tracks.FindIndex(t=>t.Name==options.Name);
                if(named>=0)preferred=named;
            }
            return Eligible(preferred)?preferred:-1;
        }
        var candidates=Enumerable.Range(0,song.Tracks.Count).Where(Eligible).ToArray();
        return candidates.FirstOrDefault(i=>song.Tracks[i].Items.Any(m=>m.Vocal&&HasWords(m)),candidates.FirstOrDefault(-1));
    }
    internal FilmScript(Song song,FilmLyrics options,int? stem=null,bool all=false)
    {
        Track=ChooseTrack(song,options,stem,all);
        // Custom rows belong to the track displayed in the lyric editor.
        // If the mix or a stem selects a different singer, use its words.
        if(Track>=0&&options.Track<0&&options.Lines.Length>0&&Track!=ChooseTrack(song,options,all:true))
            options=options with{Lines=""};
        Lines=Track<0?[]:Build(song,song.Tracks[Track],options,all).ToArray();
        appear=new int[Lines.Length];disappear=new int[Lines.Length];
        for(int i=0;i<Lines.Length;i++){
            var n=Lines[i];
            int gap=i==0?Anticipation*2:n.Begin-Lines[i-1].End;
            appear[i]=Max(0,n.Begin-Clamp(gap/2,0,Anticipation));
            if(i>0)disappear[i-1]=Min(disappear[i-1],appear[i]);
            disappear[i]=n.End+Hold;
        }
    }
    internal LyricCue Cue(int frame)
    {
        int i=Array.BinarySearch(appear,frame);
        if(i<0)i=~i-1;
        if(i<0||frame>=disappear[i])return default;
        return new(Lines[i].Text,Lines[i].Fraction(frame));
    }
    static string Word(Note n,bool singing)
    {
        string s=n.Lyric?.ReplaceLineEndings(" ").Trim()??"";
        if(s==""&&singing)return "あ";
        if(!singing)return s;
        if(s.Length>=3&&s[1]==' '&&"-aiueonAIUEON".Contains(s[0]))s=s[2..].TrimStart();
        return s=="-"?"ー":s;
    }
    readonly record struct Token(string Text,int Tick,int Start,int End);
    static IEnumerable<ScreenLine> Build(Song song,Track t,FilmLyrics options,bool all)
    {
        var lines=options.Lines.ReplaceLineEndings("\n").Split('\n');
        int row=0;
        // The editor assigns a row to every phrase, even when its item is
        // muted. Keep that numbering when playing a mix or rendering a stem.
        var parts=t.Items.Where(HasWords).OrderBy(m=>m.From);
        var pool=new List<(Note Note,MusicItem Item)>();
        foreach(var item in parts)pool.AddRange(item.Notes.Select(n=>(n,item)));
        var group=new List<Token>();MusicItem? prior=null;int letters=0;
        ScreenLine? Finish(){
            var result=all||prior is {Mute:false,Audible:true}
                ?Compose(group,row<lines.Length?lines[row].Trim():""):null;
            group.Clear();row++;letters=0;
            return result;
        }
        foreach(var (n,item) in pool.OrderBy(p=>p.Note.Tick).ThenByDescending(p=>p.Note.Pitch)){
            if(n.Length<=0)continue;
            int onset=song.Frame(n.Tick);
            bool pause=item.Vocal&&(VoiceCurve.Rest(n)||VocalBreath.Is(n));
            string word=pause?"":Word(n,item.Vocal);
            if(group.Count>0&&(pause||prior!=item||onset-group[^1].End>=Synth.Rate*.34||letters>=24||group.Count>=30)
                &&Finish() is {} line)yield return line;
            if(word.Length==0||group.Count>0&&group[^1].Start==onset)continue;
            group.Add(new(word,n.Tick,onset,song.Frame(n.End)));
            letters+=word.Length;prior=item;
            if(n.PhraseBreak&&Finish() is {} phrase)yield return phrase;
        }
        if(group.Count>0&&Finish() is {} last)yield return last;
    }
    static ScreenLine Compose(List<Token> tokens,string custom)
    {
        string reading=string.Concat(tokens.Select(t=>t.Text));
        var parts=custom.Length==0?tokens.Select(t=>t.Text).ToArray():custom.Split('|');
        string shown=string.Concat(parts);
        if(string.IsNullOrWhiteSpace(shown)){parts=tokens.Select(t=>t.Text).ToArray();shown=reading;}
        double[] positions=new double[tokens.Count+1];
        if(parts.Length==tokens.Count){
            // Optional vertical bars provide exact per-note alignment of
            // written lyrics. A blank token extends the preceding kanji.
            static double Units(string text){
                var chars=StringInfo.GetTextElementEnumerator(text);
                double units=0;
                while(chars.MoveNext()){
                    string c=chars.GetTextElement();
                    units+=c[0]<128?(c==" "?.34:.57):1;
                }
                return units;
            }
            for(int i=0;i<tokens.Count;){
                int stop=i+1;
                while(stop<parts.Length&&parts[stop].Length==0)stop++;
                double length=Units(parts[i]);
                for(int j=i;j<stop;j++)positions[j+1]=positions[i]+length*(j+1-i)/(stop-i);
                i=stop;
            }
        }else for(int i=1;i<=tokens.Count;i++)positions[i]=i;
        double sum=Max(.01,positions[^1]);
        var timing=new LyricSegment[tokens.Count];
        for(int i=0;i<tokens.Count;i++){
            var t=tokens[i];
            int end=i+1<tokens.Count?Min(t.End,tokens[i+1].Start):t.End;
            timing[i]=new(t.Start,end,positions[i]/sum,positions[i+1]/sum);
        }
        return new(shown,reading,tokens[0].Tick,tokens[0].Start,tokens[^1].End,timing);
    }
}

internal static class LyricInk
{
    internal static void Draw(DrawingContext dc,FilmLyrics? settings,LyricCue caption,double width,double height,
        double baseline,Brush tint)
    {
        if(settings==null||string.IsNullOrWhiteSpace(caption.Text)||width<96||height<64)return;
        double unit=Min(width,height),size=Max(9,unit*.0445*settings.Size*.01);
        // Bound the drawing work only. File formats receive the complete text.
        string shown=caption.Text;
        if(shown.Length>512)shown=shown[..(char.IsHighSurrogate(shown[511])?511:512)]+"…";
        var text=new FormattedText(shown,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(Face,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),size,Brushes.White,1);
        if(text.Width>width*.89)text.SetFontSize(Max(size*.51,size*width*.89/text.Width));
        text.MaxTextWidth=width*.90;text.MaxLineCount=1;text.Trimming=TextTrimming.CharacterEllipsis;
        double x=(width-text.Width)*.5,y=baseline-text.Height*.5;
        if(settings.Plate){
            double padx=unit*.024,pady=Max(2,unit*.007);
            dc.DrawRectangle(B("#C109101B"),null,new Rect(x-padx,y-pady,text.Width+2*padx,text.Height+2*pady));
        }
        double shadow=Max(.85,size*.038);
        text.SetForegroundBrush(B("#CE020610"));dc.DrawText(text,new(x+shadow,y+shadow));
        text.SetForegroundBrush(Brushes.White);dc.DrawText(text,new(x,y));
        if(settings.Follow&&caption.Ratio>0){
            var edge=x+text.Width*caption.Ratio;
            text.SetForegroundBrush(tint);
            dc.PushClip(new RectangleGeometry(new Rect(Max(0,x-2),y-2,edge-x+2,text.Height+4)));
            dc.DrawText(text,new(x,y));
            dc.Pop();
            double rise=unit*.0032;
            dc.DrawRectangle(tint,null,new Rect(x,y+text.Height,edge-x,Max(.8,rise*.57)));
            if(caption.Ratio<1)dc.DrawEllipse(tint,null,new(edge,y+text.Height),Max(1,rise),Max(1,rise));
        }
    }
}
