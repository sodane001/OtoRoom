using System.Buffers.Binary;
using System.Globalization;
using System.Text;
namespace OtoRoom;

// Media Foundation writes a v2.3 COMM/iTunSMPB record. The reported
// length can include the last PCM packet's fill, and mono padding can
// overflow. Update only this encoder's known CBR layout, in-place in its
// existing tag. No MP3 audio frames are rewritten or re-encoded.
internal readonly record struct Mp3Timing(int Skip,int Frames,long RawFrames)
{
    const int DecoderDelay=529,MaxTag=65536;
    static ReadOnlySpan<byte> Marker=>"\0OtoRoom / Windows Media Foundation"u8;
    static int TagLength(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length<10||!bytes[..6].SequenceEqual("ID3\x03\0\0"u8))return 0;
        int len=0;
        foreach(byte b in bytes[6..10]){
            if(b>=128)return 0;
            len=len*128+b;
        }
        return len is >=16 and <=MaxTag?10+len:0;
    }
    static bool Find(ReadOnlySpan<byte> bytes,out int at,out int blank,out bool own)
    {
        at=blank=0;own=false;
        int end=TagLength(bytes);
        if(end==0||bytes.Length<end+4)return false;
        int i=10;
        while(i+10<=end&&bytes[i]!=0){
            int n=BinaryPrimitives.ReadInt32BigEndian(bytes[(i+4)..]);
            if(n<=0||n>end-i-10||bytes[i+8]!=0||bytes[i+9]!=0)return false;
            var name=bytes.Slice(i,4);var data=bytes.Slice(i+10,n);
            if(name.SequenceEqual("COMM"u8)&&n>=57&&data[0]==0&&data[4..].StartsWith("iTunSMPB\0 "u8)){
                if(at!=0)return false;
                at=i+10+13;
            }
            if(name.SequenceEqual("TSSE"u8)){
                if(!data.SequenceEqual(Marker))return false;
                own=true;
            }
            i+=10+n;
        }
        blank=i;
        return at!=0;
    }
    static bool Number(ReadOnlySpan<byte> tag,int start,int count,out int value)=>
        int.TryParse(tag.Slice(start,count),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out value)&&value>=0;
    internal static void Stamp(string path,AudioExportOptions options,int frames)
    {
        using var file=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        byte[] header=new byte[(int)Math.Min(file.Length,MaxTag+14)];
        file.ReadExactly(header);
        var b=header.AsSpan();
        if(!Find(b,out int at,out int blank,out bool own)||own)return;
        int end=TagLength(b),size=Marker.Length;
        if(end-blank<size+10||b[blank..end].IndexOfAnyExcept((byte)0)>=0)return;
        if(!Number(b,at+10,8,out int delay)||delay is <=0 or >4096||
           !Number(b,at+28,16,out int original)||original!=Math.Max(frames,4096/options.Channels))return;
        // MPEG-1 Layer III, unpadded, fixed bit rate. Check the first and
        // last headers and derive packet count without rescanning long files.
        int bytes=144000*options.BitRate/options.Rate;
        long encoded=file.Length-end;
        if(b[end]!=255||b[end+1]!=251||(b[end+2]&2)!=0||encoded%bytes!=0||encoded<2*bytes)return;
        Span<byte> last=stackalloc byte[3];
        file.Position=file.Length-bytes;file.ReadExactly(last);
        if(!last.SequenceEqual(b.Slice(end,3)))return;
        long pad=encoded/bytes*1152-frames-delay;
        if(pad is <DecoderDelay or >8192)return;
        Encoding.ASCII.GetBytes($" {0:x8} {delay:x8} {pad:x8} {frames:x16}",b.Slice(at,44));
        "TSSE"u8.CopyTo(b[blank..]);
        BinaryPrimitives.WriteInt32BigEndian(b[(blank+4)..],size);
        Marker.CopyTo(b[(blank+10)..]);
        file.Position=0;file.Write(b[..end]);
    }
    internal static Mp3Timing? Read(ReadOnlySpan<byte> source)
    {
        if(!Find(source,out int at,out _,out bool own)||!own||
           !Number(source,at+10,8,out int delay)||delay is <=0 or >4096||
           !Number(source,at+19,8,out int pad)||pad is <DecoderDelay or >8192||
           !Number(source,at+28,16,out int frames)||frames<=0)return null;
        long total=(long)delay+pad+frames;
        if(total%1152!=0)return null;
        return new(delay+DecoderDelay,frames,total);
    }
}
