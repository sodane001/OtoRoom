using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NAudio.Midi;

namespace OtoRoom;

// Only the user-facing attachment picker/drop target can create a snapshot.
// Neither tool calls nor text containing paths can open a local file.
internal sealed record AiAttachment(string Name,string Kind,string Mime,byte[] Bytes,string? Text=null):IDisposable
{
    internal const long MaxBytes=50_000_000,MaxMediaBytes=2_000_000_000;
    // Large media stay on disk, held read-only until sent or detached. The
    // path is never passed to a model. Retry starts with the same bytes.
    FileStream? source;
    internal string? LocalVideo=>Mime=="video/mp4"?source?.Name:null;
    internal long Size=>source?.Length??Bytes.LongLength;
    public void Dispose()=>source?.Dispose();
    internal bool Same(AiAttachment other)=>Name==other.Name&&(source!=null?
        string.Equals(source.Name,other.source?.Name,StringComparison.OrdinalIgnoreCase):
        other.source==null&&Bytes.AsSpan().SequenceEqual(other.Bytes));
    internal HttpContent Body()=>source==null?new ByteArrayContent(Bytes):new MediaBody(source);
    sealed class MediaBody(FileStream stream):HttpContent
    {
        protected override bool TryComputeLength(out long length){length=stream.Length;return true;}
        protected override Task SerializeToStreamAsync(Stream target,TransportContext? context)=>SerializeToStreamAsync(target,context,default);
        protected override Task SerializeToStreamAsync(Stream target,TransportContext? context,CancellationToken token)
        {
            stream.Position=0;
            return stream.CopyToAsync(target,token);
        }
    }
    internal const string Filter="添付できるファイル|*.txt;*.md;*.json;*.csv;*.tsv;*.srt;*.lrc;*.vtt;*.xml;*.musicxml;*.ust;*.mid;*.midi;*.otoroom;*.otoroomp;*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.wav;*.mp3;*.flac;*.m4a;*.ogg;*.mp4;*.mov;*.webm;*.m4v|すべてのファイル|*.*";
    internal bool Media=>Kind is "audio" or "video";
    internal static async Task<AiAttachment> Read(string path,CancellationToken token,Func<AiAttachment,bool>? streamMedia=null)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||path.AsSpan(2).Contains(':'))
            throw new AiApiException("この PC 上のファイルを指定してください。");
        string name=Path.GetFileName(path),ext=Path.GetExtension(name).ToLowerInvariant();
        if(!RoomPlugin.Text(name,255))throw new AiApiException("ファイル名を確認してください。");
        string mime=ext switch{
            ".txt" or ".md" or ".json" or ".csv" or ".tsv" or ".srt" or ".lrc" or ".vtt" or ".xml" or ".musicxml" or
            ".ust" or ".mid" or ".midi" or ".otoroom" or ".otoroomp"=>"text/plain",
            ".png"=>"image/png",".jpg" or ".jpeg"=>"image/jpeg",".webp"=>"image/webp",
            ".pdf"=>"application/pdf",".wav"=>"audio/wav",".mp3"=>"audio/mpeg",".flac"=>"audio/flac",
            ".ogg"=>"audio/ogg",".m4a"=>"audio/mp4",".mp4" or ".m4v"=>"video/mp4",".mov"=>"video/quicktime",".webm"=>"video/webm",
            _=>throw new AiApiException("添付に対応していないファイル形式です。")
        };
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new AiApiException("リンク先を直接選んでください。");
        string kind=ext==".pdf"?"document":mime.Split('/')[0];
        byte[] data;
        FileStream? file=new(path,FileMode.Open,FileAccess.Read,FileShare.Read,8192,true);
        try{
            if(file.Length==0)throw new AiApiException("空のファイルは添付できません。");
            if(file.Length>MaxMediaBytes||file.Length>MaxBytes&&kind is not ("video" or "audio"))
                throw new AiApiException("音声・動画は 2 GB、ほかのファイルは 50 MB 以内で選んでください。");
            if(kind is "audio" or "video"){
                var media=new AiAttachment(name,kind,mime,[]){source=file};
                if(file.Length>MaxBytes||streamMedia?.Invoke(media)==true){
                    file=null;return media;
                }
            }
            data=new byte[(int)file.Length];await file.ReadExactlyAsync(data,token);
        }finally{if(file!=null)await file.DisposeAsync();}
        token.ThrowIfCancellationRequested();
        if(mime!="text/plain")return new(name,kind,mime,data);
        try{
            string text=ext switch{
                ".mid" or ".midi"=>Midi(data,token),".otoroom"=>Score(data),
                _=>Decode(data,ext)
            };
            if(text.Contains('\0')||string.IsNullOrWhiteSpace(text))throw new InvalidDataException();
            return new(name,"text",mime,data,text);
        }catch(OperationCanceledException){throw;}
        catch(Exception){throw new AiApiException("ファイルを読み取れません。形式と文字コードを確認してください。");}
    }
    static string Decode(byte[] data,string ext)
    {
        string text;
        try{
            using var reader=new StreamReader(new MemoryStream(data),new UTF8Encoding(false,true),true);
            text=reader.ReadToEnd();
        }catch(DecoderFallbackException){
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            text=Encoding.GetEncoding(932,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(data);
        }
        if(ext==".ust")text=string.Join('\n',text.ReplaceLineEndings("\n").Split('\n').Where(line=>
            !new[]{"VoiceDir","OutFile","CacheDir","Tool1","Tool2"}.Contains(line.Split('=',2)[0].Trim(),StringComparer.OrdinalIgnoreCase)));
        return text;
    }
    static string Midi(byte[] data,CancellationToken token)
    {
        using var stream=new MemoryStream(data);
        var song=new MidiFile(stream,false);
        var text=new StringBuilder($"MIDI PPQ={song.DeltaTicksPerQuarterNote}\ntrack,tick,channel,note,velocity,length\n");
        for(int i=0;i<song.Tracks;i++){
            foreach(var item in song.Events[i]){
                token.ThrowIfCancellationRequested();
                if(item is NoteOnEvent n&&n.Velocity>0)text.AppendLine($"{i},{n.AbsoluteTime},{n.Channel},{n.NoteNumber},{n.Velocity},{(n.OffEvent==null?0:n.NoteLength)}");
                else if(item is TempoEvent t)text.AppendLine($"tempo tick={t.AbsoluteTime} bpm={t.Tempo:0.###}");
                else if(item is TextEvent e&&e.MetaEventType==MetaEventType.Lyric)text.AppendLine($"lyric track={i} tick={e.AbsoluteTime} {VocaloidMidi.Decode(e.Data)}");
            }
        }
        return text.ToString();
    }
    // Supply notation only. Never deserialize a project into the editor, load
    // its plugins or send embedded audio, saved plugin states and local paths.
    static string Score(byte[] data)
    {
        using var file=new MemoryStream(data);
        using var zip=data.AsSpan().StartsWith("PK"u8)?new ZipArchive(file,ZipArchiveMode.Read):null;
        var entry=zip?.GetEntry("song.json");
        if(zip!=null&&(entry==null||entry.Length>MaxBytes))throw new InvalidDataException();
        using var stream=entry?.Open()??file;
        using var doc=JsonDocument.Parse(stream);
        var song=doc.RootElement;
        static int Num(JsonElement obj,string key)=>obj.TryGetProperty(key,out var n)?n.GetInt32():0;
        static string? Word(JsonElement obj,string key)=>obj.TryGetProperty(key,out var n)?n.GetString():null;
        return JsonSerializer.Serialize(new{ticksPerBeat=Music.Beat,bpm=Num(song,"Bpm"),bars=Num(song,"Bars"),
            numerator=Num(song,"Numerator"),denominator=Num(song,"Denominator"),
            tracks=song.GetProperty("Tracks").EnumerateArray().Select(t=>new{name=Word(t,"Name"),
                items=t.GetProperty("Items").EnumerateArray().Select(i=>new{tick=Num(i,"Tick"),sound=Num(i,"Sound"),
                    notes=i.GetProperty("Notes").EnumerateArray().Select(n=>new{tick=Num(n,"Tick"),pitch=Num(n,"Pitch"),
                        length=Num(n,"Length"),velocity=Num(n,"Velocity"),lyric=Word(n,"Lyric")})})})},McpTransport.TextOptions);
    }
}

internal static class YouTubeInput
{
    static readonly Regex Link=new("""(?<![a-zA-Z0-9._%/@=&?#-])(?:https?://)?(?:(?:www|m|music)\.)?(?:youtube\.com|youtu\.be|youtube-nocookie\.com)/[a-zA-Z0-9_?&=+#%./~-]+""",
        RegexOptions.Compiled|RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2));
    static readonly Regex Id=new(@"\A[A-Za-z0-9_-]{11}\z",RegexOptions.CultureInvariant);
    internal static string[] Extract(string prompt)
    {
        if(!prompt.Contains("youtu",StringComparison.OrdinalIgnoreCase))return [];
        var urls=new List<string>();
        foreach(Match hit in Link.Matches(prompt)){
            string value=hit.Value.TrimEnd('.');
            if(!value.StartsWith("http",StringComparison.OrdinalIgnoreCase))value="https://"+value;
            if(!Uri.TryCreate(value,UriKind.Absolute,out var url))continue;
            var parts=url.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
            string? id=null;
            if(url.Host is "youtu.be" or "www.youtu.be"&&parts.Length==1)id=parts[0];
            else if(parts.Length==2&&parts[0] is "shorts" or "live" or "embed" or "v")id=parts[1];
            else if(url.AbsolutePath=="/watch")id=url.Query.TrimStart('?').Split('&').FirstOrDefault(p=>p.StartsWith("v=",StringComparison.Ordinal))?[2..];
            if(id!=null&&Id.IsMatch(id))urls.Add("https://www.youtube.com/watch?v="+id);
        }
        return urls.Distinct(StringComparer.Ordinal).ToArray();
    }
}
