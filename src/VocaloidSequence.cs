using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OtoRoom;

// One-based track and part numbers are local to the editor. The stamp prevents
// an older draft from overwriting changes made in the Yamaha window.
internal sealed record VocaloidTarget(int Track,int Part,string Stamp,bool Ai)
{
    internal bool Valid=>Track is >=1 and <=4096&&Part is >=1 and <=100000&&
        Stamp is {Length:64}&&Stamp.All(char.IsAsciiHexDigit);
    internal string Label=>$"トラック {Track:00}　パート {Part:00}";
}

// Row is an index into this particular version of the original part. Copying
// notes between projects must not borrow another note's articulations.
internal sealed record VocaloidNote(int Row=0,string Source="",string? Phoneme=null,
    int? Fine=null,int? Power=null,int? Attack=null,int? Release=null,int? StartDepth=null,int? EndDepth=null,bool CurveKnown=false)
{
    internal bool Valid=>Row is >=0 and <=100000&&Source is {Length:0 or 16}&&
        (Phoneme==null||Phoneme.Length is >0 and <=128&&!Phoneme.Any(char.IsControl))&&
        new[]{Fine,Power,Attack,Release,StartDepth,EndDepth}.All(v=>v==null||v is >=0 and <=100);
    internal bool Adjusted=>Fine!=null||Power!=null||Attack!=null||Release!=null||StartDepth!=null||EndDepth!=null;
    internal VocaloidNote Detached()=>this with{Row=0,Source=""};
}
public sealed partial class Note
{
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    internal VocaloidNote? Vocaloid {get;set;}
}

// Read and write a *copy* of the known V7 sequencer archive. The more generous
// display reader is intentionally never used to find a write offset.
internal sealed partial class VocaloidSequence
{
    const int MaxState=8*1024*1024, MaxExpanded=24*1024*1024, Start=14;
    const string PathInProject="Project/sequence.json";
    static readonly JsonSerializerOptions Json=new(){Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    readonly byte[] source;
    readonly JsonObject project;
    readonly int end;
    // ZIP timestamps are regenerated on every snapshot. Compare entry
    // contents and the VST parameter tail before creating undo history.
    internal bool Equivalent(VocaloidSequence other)=>SameArchive(source,end,other.source,other.end);
    internal bool SameControls(VocaloidSequence other)=>source.AsSpan(8,6).SequenceEqual(other.source.AsSpan(8,6));
    internal static bool SameSnapshot(byte[] saved,byte[] current)
    {
        // Only used for a previously validated, unchanged part. On an idle
        // tick avoid parsing an entire score just to ignore a ZIP timestamp.
        if(saved.Length!=current.Length||saved.Length<48||!saved.AsSpan(0,10).SequenceEqual(current.AsSpan(0,10))||
            BitConverter.ToSingle(current,10) is not (>=0f and <=1f))return false;
        int end=8+BitConverter.ToInt32(saved,4);
        if(end<Start+22||end>saved.Length-8||BitConverter.ToUInt16(current,end-12)>4096)return false;
        return SameArchive(saved,end,current,end);
    }
    static bool SameArchive(byte[] left,int endLeft,byte[] right,int endRight)
    {
        if(left==right)return true;
        // Latching a controller value on the first audio block is not an
        // edit. The authoritative VST parameter list still has to match.
        if(!left.AsSpan(endLeft).SequenceEqual(right.AsSpan(endRight)))return false;
        using var a=Archive(left,endLeft);
        using var b=Archive(right,endRight);
        return a.Entries.Count==b.Entries.Count&&a.Entries.Zip(b.Entries).All(pair=>
            pair.First.FullName==pair.Second.FullName&&pair.First.Length==pair.Second.Length&&pair.First.Crc32==pair.Second.Crc32);
    }
    internal readonly List<Part> Parts=[];
    internal static InvalidDataException Unsupported()=>new("この歌声は直接反映できません。歌詞付き MIDI を書き出して、VOCALOID7 で読み込んでください。");
    static int Number(JsonNode? obj,string key,int fallback=-1)=>
        obj?[key] is JsonValue v&&v.TryGetValue<int>(out int n)?n:fallback;
    static string Text(JsonNode? obj,string key)=>obj?[key]?.GetValue<string>()??"";
    static bool Flag(JsonNode? obj,string key)=>obj?[key]?.GetValue<bool>()==true;
    static int Ticks(int pos)=>(pos+2)/5;
    static string Stamp(JsonNode node)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(node,Json)));
    static ZipArchive Archive(byte[] bytes,int end)=>new(new MemoryStream(bytes,Start,end-Start,false),ZipArchiveMode.Read);
    static bool SequenceFile(ZipArchiveEntry e)=>e.FullName.Replace('\\','/').Equals(PathInProject,StringComparison.OrdinalIgnoreCase);
    internal static VocaloidSequence? TryRead(byte[] bytes)
    {
        try{return Read(bytes);}
        catch(Exception ex)when(ex is InvalidDataException or IOException or JsonException or NotSupportedException or
            InvalidOperationException or ArgumentException or FormatException or OverflowException){return null;}
    }
    static VocaloidSequence? Read(byte[] b)
    {
        // The outer packet version is Int32. The V7 component starts with a
        // UInt16 version and a normalized Float32 controller value. Audio
        // processing latches this value even when the transport is stopped.
        if(b.Length is <48 or >=MaxState||BitConverter.ToInt32(b)!=3||BitConverter.ToUInt16(b,8)!=3||
           BitConverter.ToSingle(b,10) is not (>=0f and <=1f)||!b.AsSpan(Start).StartsWith("PK\x03\x04"u8))return null;
        int size=BitConverter.ToInt32(b,4);
        if(size<28||size>b.Length-16)return null;
        int end=8+size;
        // The V7 layout has no second controller project. Keep the parameter
        // list byte-for-byte. Unknown envelopes remain available for viewing.
        if(BitConverter.ToInt32(b,end)!=0||BitConverter.ToInt32(b,end+4) is not (>=0 and <=16384)||
            end+8+12*BitConverter.ToInt32(b,end+4)!=b.Length||!b.AsSpan(end-22,4).SequenceEqual("PK\x05\x06"u8)||
            BitConverter.ToUInt16(b,end-2)!=0||BitConverter.ToUInt16(b,end-12)>4096)return null;
        using var archive=Archive(b,end);
        if(archive.Entries.Count>4096||archive.Entries.Sum(e=>e.Length)>MaxExpanded)return null;
        var entry=archive.Entries.SingleOrDefault(SequenceFile);
        if(entry==null||entry.Length is <=0 or >MaxExpanded)return null;
        using var stream=entry.Open();
        var data=new byte[(int)entry.Length];stream.ReadExactly(data);
        if(stream.ReadByte()!=-1)return null;
        int bom=data.AsSpan().StartsWith("\uFEFF"u8)?3:0;
        if(JsonNode.Parse(data.AsSpan(bom),documentOptions:new(){AllowDuplicateProperties=false}) is not JsonObject root||
            Number(root["version"],"major")!=7||root["tracks"] is not JsonArray tracks||tracks.Count>4096)return null;
        return new(b,end,root,tracks);
    }
    VocaloidSequence(byte[] b,int offset,JsonObject root,JsonArray tracks)
    {
        source=b;end=offset;project=root;
        int total=0;
        for(int t=0;t<tracks.Count;t++){
            if(tracks[t] is not JsonObject track||Number(track,"type") is not (0 or 2)||track["parts"] is not JsonArray parts)continue;
            if(parts.Count>100000)throw Unsupported();
            int previousEnd=0;
            for(int p=0;p<parts.Count;p++){
                if(parts[p] is not JsonObject part)throw Unsupported();
                int pos=Number(part,"pos"),duration=Number(part,"duration");
                if(pos<previousEnd||pos>32000000||duration is <1 or >32000000)throw Unsupported();
                previousEnd=pos+duration;
                int next=p+1<parts.Count?Number(parts[p+1],"pos"):32000000;
                var notes=part["notes"] as JsonArray;
                if(part["notes"]!=null&&notes==null)throw Unsupported();
                total+=notes?.Count??0;
                if(total>100000||Parts.Count>=100000)throw Unsupported();
                var parsed=new Part(this,t+1,p+1,track,part,notes??[],pos,duration,next);
                parsed.CheckLayout();
                Parts.Add(parsed);
            }
        }
    }
    internal Part? Find(VocaloidTarget? target)=>target==null?null:Parts.FirstOrDefault(p=>p.Track==target.Track&&p.Index==target.Part);
    internal Part Resolve(VocaloidTarget? target)
    {
        if(target==null){
            if(Parts.Count==1&&Parts[0].Count==0)return Parts[0];
            throw new InvalidDataException("反映先のパートを確認してください。「歌声」から編集するパートを選べます。");
        }
        if(Find(target) is not {} part||part.Target!=target)
            throw new InvalidDataException("VOCALOID7 側でパートが変わりました。上書きせずに止めました。下書きを MIDI に保存するか、歌声を読み直してください。");
        return part;
    }
    byte[] Save(JsonObject part,JsonArray notes,int duration)
    {
        var before=part["notes"];var oldLength=part["duration"];
        bool had=part.ContainsKey("notes");
        using var output=new MemoryStream();
        try{
            if(notes.Count>0)part["notes"]=notes;else part.Remove("notes");
            part["duration"]=duration;
            using var archive=Archive(source,end);
            using var dest=new ZipArchive(output,ZipArchiveMode.Create,true);
            byte[] buffer=new byte[32768];
            foreach(var item in archive.Entries){
                var copy=dest.CreateEntry(item.FullName,item.Length==item.CompressedLength?CompressionLevel.NoCompression:CompressionLevel.Optimal);
                copy.LastWriteTime=item.LastWriteTime;copy.ExternalAttributes=item.ExternalAttributes;copy.Comment=item.Comment;
                if(item.Length==0&&item.FullName.EndsWith('/'))continue;
                using var write=copy.Open();
                if(SequenceFile(item))JsonSerializer.Serialize(write,project,Json);
                else{
                    using var read=item.Open();
                    long remaining=item.Length;
                    while(remaining>0){
                        int n=read.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));
                        if(n==0)throw Unsupported();
                        write.Write(buffer,0,n);remaining-=n;
                    }
                    if(read.ReadByte()!=-1)throw Unsupported();
                }
            }
        }finally{
            if(had)part["notes"]=before;else part.Remove("notes");
            part["duration"]=oldLength;
        }
        int size=(int)output.Length+6;
        if(8+size+source.Length-end>=MaxState)throw new InvalidDataException("歌声データが 8 MB を超えます。歌詞付き MIDI をお使いください。");
        byte[] result=[..source.AsSpan(0,4),..BitConverter.GetBytes(size),..source.AsSpan(8,6),..output.GetBuffer().AsSpan(0,(int)output.Length),..source.AsSpan(end)];
        return result;
    }
}
