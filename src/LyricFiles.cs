using Microsoft.Win32;
using System.Text;
using static System.Math;
namespace OtoRoom;

internal enum LyricFormat { Lrc, Srt, Vtt, Txt }
internal static class LyricFiles
{
    internal const string Filter="時刻付き歌詞（LRC）|*.lrc|字幕（SubRip）|*.srt|字幕（WebVTT）|*.vtt|歌詞のみ（テキスト）|*.txt";
    static long Units(int frame,int scale)=>((long)frame*scale+Synth.Rate/2)/Synth.Rate;
    static string When(long ms,char point)=>FormattableString.Invariant($"{ms/3600000:00}:{ms/60000%60:00}:{ms/1000%60:00}{point}{ms%1000:000}");
    internal static string Text(FilmScript script,LyricFormat type)
    {
        if(script.Lines.Length==0)throw new InvalidOperationException("書き出せる歌詞がありません。");
        var output=new StringBuilder();
        if(type==LyricFormat.Vtt)output.Append("WEBVTT\r\n\r\n");
        int index=0;
        for(int i=0;i<script.Lines.Length;i++){
            var l=script.Lines[i];
            // A chord at a phrase boundary can start two lines together.
            // Coalesce these so the previous subtitle never has a negative span.
            string text=l.Text;
            int end=l.End;
            while(i+1<script.Lines.Length&&script.Lines[i+1].Begin==l.Begin){
                var other=script.Lines[++i];text+="　"+other.Text;end=Max(end,other.End);
            }
            if(type==LyricFormat.Lrc){
                long cs=Units(l.Begin,100);
                output.Append(FormattableString.Invariant($"[{cs/6000:00}:{cs/100%60:00}.{cs%100:00}]"));
            }else if(type!=LyricFormat.Txt){
                long start=Units(l.Begin,1000),stop=Units(end,1000);
                if(i+1<script.Lines.Length)stop=Min(stop,Units(script.Lines[i+1].Begin,1000));
                char point=type==LyricFormat.Srt?',':'.';
                if(type==LyricFormat.Srt)output.Append(++index).Append("\r\n");
                output.Append(When(start,point)).Append(" --> ").Append(When(Max(start+1,stop),point)).Append("\r\n");
                text=text.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;");
            }
            output.Append(text).Append("\r\n");
            if(type is LyricFormat.Srt or LyricFormat.Vtt)output.Append("\r\n");
        }
        return output.ToString();
    }

    internal static void Write(string path,FilmScript? script,string memo)
    {
        if(!Enum.TryParse<LyricFormat>(Path.GetExtension(path).TrimStart('.'),true,out var type)||
           !string.Equals(Path.GetExtension(path),"."+type,StringComparison.OrdinalIgnoreCase)||
           !Enum.IsDefined(type)||script==null&&type!=LyricFormat.Txt)
            throw new InvalidDataException(script==null?"歌詞メモの拡張子は .txt です。":"拡張子を .lrc / .srt / .vtt / .txt から選んでください。");
        var text=script==null?memo:Text(script,type);
        if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("歌詞メモが空です。");
        Atomic(path,tmp=>File.WriteAllText(tmp,text,new UTF8Encoding(false)));
    }
}

public partial class Studio
{
    internal void ExportLyrics()=>OpenLyricFile(this,Song.Visuals?.Lyrics);
    internal void OpenLyricFile(Window parent,FilmLyrics? previous)
    {
        if(loading!=null||rendering!=null)return;
        previous??=FilmScript.HasWords(Current)?new FilmLyrics().Choose(Song,Index):new();
        var box=new LyricsWindow(parent,Song,previous,testing,files:true);
        box.SaveLyrics=script=>SaveLyrics(box,script);
        box.ShowDialog();
    }
    bool SaveLyrics(Window parent,FilmScript? script)
    {
        var dlg=new SaveFileDialog{Title=script==null?"歌詞メモを保存":"歌詞ファイルを書き出す",
            FileName=AudioExportPlan.SafeName(title)+(script==null?" - 歌詞メモ":" - 歌詞"),
            Filter=script==null?"歌詞メモ（テキスト）|*.txt":LyricFiles.Filter,
            AddExtension=true,OverwritePrompt=true};
        if(!SetExportDirectory(dlg)||dlg.ShowDialog(parent)!=true)return false;
        try{
            LyricFiles.Write(dlg.FileName,script,Song.LyricMemo);
            Status("歌詞を保存しました　"+dlg.FileName);return true;
        }catch(Exception e){
            MessageBox.Show(parent,e.Message,"歌詞ファイル",MessageBoxButton.OK,MessageBoxImage.Warning);return false;
        }
    }
}
