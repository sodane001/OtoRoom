using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
namespace OtoRoom;

// Optional file reference stores only relative note positions and lyrics.
// No external file paths, vendor configuration, or audio is saved with it.
internal sealed record VocaloidReference(string Name,VocaloidScore.Entry[] Notes)
{
    internal bool Valid()=>Name is {Length:>0 and <=255}&&Notes is {Length:>0 and <=100000}&&
        Notes.All(n=>n.Tick is >=0 and <=6_400_000&&n.Length is >=1 and <=6_400_000&&
            n.Pitch is >=0 and <=127&&n.Velocity is >=1 and <=127&&n.Lyric is {Length:<=128}&&n.Track>0);
    internal VocaloidScore Restore(){
        var score=new VocaloidScore();score.Entries.AddRange(Notes);return score;
    }
}

// A one-way view of the sequencer's own project. Never patch the VST state or
// turn these notes into a second set of MIDI events. A draft is kept separately.
internal sealed class VocaloidScore
{
    const int MaxJson=24*1024*1024, MaxNotes=100000, MaxState=8*1024*1024;
    internal readonly record struct Entry(int Tick,int Length,int Pitch,int Velocity,string Lyric,int Track,bool Muted);
    internal readonly List<Entry> Entries=[];
    internal readonly Dictionary<Note,Entry> Visible=[];
    internal int[] Tracks=>Entries.Select(t=>t.Track).Distinct().Order().ToArray();
    internal int Outside {get;private set;}
    internal Note[] Project(MusicItem item,int limit,int track=0)
    {
        Outside=0;Visible.Clear();
        var result=new List<Note>(Entries.Count);
        int end=Math.Min(limit,item.End),from=item.From;
        foreach(var row in Entries){
            if(track!=0&&row.Track!=track)continue;
            int start=from+row.Tick,stop=Math.Min(end,start+row.Length);
            if(start>=stop||start<from){Outside++;continue;}
            var note=new Note{Tick=start,Length=stop-start,Pitch=row.Pitch,Velocity=row.Velocity,Lyric=row.Lyric};
            result.Add(note);Visible.Add(note,row);
        }
        return result.ToArray();
    }
    static int ReadInt(ReadOnlySpan<byte> p)=>BinaryPrimitives.ReadInt32LittleEndian(p);
    internal static VocaloidScore? ReadState(byte[] state)
    {
        if(state.Length<16||state.Length>MaxState||ReadInt(state)!=3)return null;
        // Host.cpp writes independent VST3 component and controller chunks.
        int offset=4;
        VocaloidScore? result=null;
        for(int i=0;i<2;i++){
            if(state.Length-offset<4)return null;
            int size=ReadInt(state.AsSpan(offset));offset+=4;
            if(size<0||size>state.Length-offset)return null;
            if(size>0&&ReadChunk(state,offset,size) is {} score&&(result==null||score.Entries.Count>result.Entries.Count))result=score;
            offset+=size;
        }
        return result;
    }
    internal static VocaloidReference LoadFile(string path)
    {
        var info=new FileInfo(path);
        if(info.Length>512L*1024*1024)throw new InvalidDataException("参照できるファイルは 512 MB までです。");
        VocaloidScore? score;
        switch(info.Extension.ToLowerInvariant()){
            case ".mid":case ".midi":
                var midi=MidiIO.Read(path);
                score=new VocaloidScore();int track=0;
                foreach(var t in midi.Tracks){
                    track++;
                    foreach(var n in t.AllNotes)
                        score.Entries.Add(new(n.Tick,n.Length,n.Pitch,n.Velocity,n.Lyric??"",track,t.Mute));
                }
                score.Entries.Sort((a,b)=>a.Tick.CompareTo(b.Tick));
                break;
            case ".vprx":case ".vpr":
                using(var stream=info.OpenRead())score=ReadArchive(stream);
                break;
            default:throw new InvalidDataException("VPRX、VPR または MIDI を選択してください。");
        }
        var reference=new VocaloidReference(info.Name,score?.Entries.ToArray()??[]);
        if(!reference.Valid())throw new InvalidDataException("表示できる歌詞付き音符がありません。ファイルの形式と内容を確認してください。");
        return reference;
    }
    static VocaloidScore? ReadChunk(byte[] data,int at,int length,bool unpack=true)
    {
        var span=data.AsSpan(at,length);
        int start=span.IndexOf("PK\x03\x04"u8),end=span.LastIndexOf("PK\x05\x06"u8);
        try{
            if(start>=0&&end>start&&end<=length-22){
                int comment=BinaryPrimitives.ReadUInt16LittleEndian(span[(end+20)..]);
                if(comment>length-22-end||BinaryPrimitives.ReadUInt16LittleEndian(span[(end+10)..])>4096)return null;
                using var zip=new MemoryStream(data,at+start,end-start+22+comment,false);
                return ReadArchive(zip);
            }
            if(unpack&&length>10){
                // Some plug-in versions prepend a binary size to a compressed
                // project. Bound both decompressed bytes and nesting depth.
                for(int i=0;i<Math.Min(length-2,64);i++){
                    bool gzip=span[i]==31&&span[i+1]==139;
                    bool zlib=span[i]==120&&span[i+1] is 1 or 94 or 156 or 218;
                    if(!gzip&&!zlib)continue;
                    try{
                        using var stream=new MemoryStream(data,at+i,length-i,false);
                        using Stream reader=gzip?new GZipStream(stream,CompressionMode.Decompress):new ZLibStream(stream,CompressionMode.Decompress);
                        using var result=new MemoryStream();
                        byte[] buffer=new byte[32768];int used;
                        while((used=reader.Read(buffer))>0){
                            if(result.Length+used>MaxJson)return null;
                            result.Write(buffer,0,used);
                        }
                        if(result.Length>0&&ReadChunk(result.GetBuffer(),0,(int)result.Length,false) is {} inner)return inner;
                    }catch(Exception caught)when(BadData(caught)){}
                }
            }
            int json=span.IndexOf((byte)'{'),finish=span.LastIndexOf((byte)'}');
            if(json>=0&&json<4096&&finish>json&&finish-json<MaxJson)return ReadSequence(data.AsMemory(at+json,finish-json+1));
        }catch(Exception ex)when(BadData(ex)){}
        return null;
    }
    static bool BadData(Exception ex)=>ex is IOException or InvalidDataException or NotSupportedException or JsonException or ArgumentException or OverflowException or FormatException or InvalidOperationException;
    internal static VocaloidScore? ReadArchive(Stream source)
    {
        try{
            using var archive=new ZipArchive(source,ZipArchiveMode.Read,true);
            if(archive.Entries.Count>4096)return null;
            var entry=archive.Entries.FirstOrDefault(e=>e.FullName.Replace('\\','/').Equals("Project/sequence.json",StringComparison.OrdinalIgnoreCase));
            if(entry==null||entry.Length<=0||entry.Length>MaxJson)return null;
            // No directories, audio or other archive entries are extracted.
            byte[] data=new byte[(int)entry.Length];
            using var stream=entry.Open();stream.ReadExactly(data);
            if(stream.ReadByte()!=-1)return null;
            return ReadSequence(data);
        }catch(Exception ex)when(BadData(ex)){return null;}
    }
    static int Number(JsonElement e,string key,int fallback=0)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out var n)?n:fallback;
    static bool Muted(JsonElement e)=>e.TryGetProperty("isMuted",out var m)&&m.ValueKind==JsonValueKind.True||e.TryGetProperty("isTrackOn",out var enabled)&&enabled.ValueKind==JsonValueKind.False;
    static int Tick(long v)=>(int)((v*Beat+240)/480);
    internal static VocaloidScore? ReadSequence(ReadOnlyMemory<byte> json)
    {
        if(json.Length>MaxJson)return null;
        if(json.Span.StartsWith("\uFEFF"u8))json=json[3..];
        try{
            using var doc=JsonDocument.Parse(json);
            if(!doc.RootElement.TryGetProperty("tracks",out var tracks)||tracks.ValueKind!=JsonValueKind.Array)return null;
            var score=new VocaloidScore();int index=0;
            foreach(var t in tracks.EnumerateArray()){
                index++;
                if(!t.TryGetProperty("parts",out var parts)||parts.ValueKind!=JsonValueKind.Array)continue;
                foreach(var part in parts.EnumerateArray()){
                    if(!part.TryGetProperty("notes",out var notes)||notes.ValueKind!=JsonValueKind.Array)continue;
                    int offset=Number(part,"pos");
                    bool muted=Muted(t)||Muted(part);
                    foreach(var n in notes.EnumerateArray()){
                        int key=Number(n,"number",-1),duration=Number(n,"duration");
                        long abs=(long)offset+Number(n,"pos");
                        if(key is <0 or >127||duration<=0||abs<0||abs>32_000_000||duration>32_000_000)continue;
                        int start=Tick(abs),len=Math.Max(1,Tick(abs+duration)-start);
                        string lyric=n.TryGetProperty("lyric",out var l)&&l.ValueKind==JsonValueKind.String?l.GetString()??"":"";
                        if(lyric.Length>128)lyric=lyric[..(char.IsHighSurrogate(lyric[127])?127:128)];
                        if(score.Entries.Count==MaxNotes)return null;
                        score.Entries.Add(new(start,len,key,Math.Clamp(Number(n,"velocity",64),1,127),lyric.ReplaceLineEndings(" "),index,muted||Muted(n)));
                    }
                }
            }
            score.Entries.Sort((a,b)=>a.Tick!=b.Tick?a.Tick.CompareTo(b.Tick):a.Pitch.CompareTo(b.Pitch));
            return score;
        }catch(Exception ex)when(BadData(ex)){return null;}
    }
}
