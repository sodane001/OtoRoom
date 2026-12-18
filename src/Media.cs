using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLayer;
namespace OtoRoom;

// The original file is embedded once per digest. All clips and undo snapshots
// share the immutable decoded source, including its min/max waveform cache.
public sealed class AudioAsset
{
    public const int FileLimit=256*1024*1024;
    public const long MemoryLimit=1024L*1024*1024;
    const int Page=16384, Group=128;
    readonly List<short[]> audio=[];
    readonly List<short> peaks=[];
    readonly byte[] original;
    public string Key {get;}
    public int Frames {get;private set;}
    public string Type=>Path.GetExtension(Key)[1..].ToUpperInvariant();
    public int OriginalRate {get;}
    public int Channels {get;}
    public long Cost=>original.Length+(long)audio.Count*Page*4+peaks.Count*2;

    sealed class Mp3Samples(MpegFile reader):ISampleProvider
    {
        public WaveFormat WaveFormat {get;}=WaveFormat.CreateIeeeFloatWaveFormat(reader.SampleRate,reader.Channels);
        public int Read(float[] buffer,int offset,int count)=>reader.ReadSamples(buffer,offset,count);
    }
    sealed class StandardWave(WaveFileReader reader):IWaveProvider
    {
        public WaveFormat WaveFormat {get;}=Normalize(reader.WaveFormat);
        static WaveFormat Normalize(WaveFormat format)
        {
            int channels=format.Channels,bits=format.BitsPerSample,rate=format.SampleRate;
            var encoding=format.Encoding;
            if(encoding==WaveFormatEncoding.Extensible)
            {
                Guid sub=format switch
                {
                    WaveFormatExtensible ext=>ext.SubFormat,
                    WaveFormatExtraData data when data.ExtraSize>=22=>new Guid(data.ExtraData.AsSpan(6,16)),
                    _=>Guid.Empty
                };
                if(sub==new Guid("00000001-0000-0010-8000-00aa00389b71"))encoding=WaveFormatEncoding.Pcm;
                if(sub==new Guid("00000003-0000-0010-8000-00aa00389b71"))encoding=WaveFormatEncoding.IeeeFloat;
            }
            if(channels is 1 or 2 && format.BlockAlign==channels*bits/8 && rate is >=8000 and <=384000)
            {
                if(encoding==WaveFormatEncoding.Pcm && bits is 8 or 16 or 24 or 32)return new WaveFormat(rate,bits,channels);
                if(encoding==WaveFormatEncoding.IeeeFloat && bits is 32 or 64)
                    return WaveFormat.CreateCustomFormat(encoding,rate,channels,format.AverageBytesPerSecond,format.BlockAlign,bits);
            }
            throw new InvalidDataException("WAV はモノラル・ステレオの PCM または浮動小数点に対応しています。");
        }
        public int Read(byte[] b,int offset,int count)=>reader.Read(b,offset,count);
    }
    public static AudioAsset Read(string path,CancellationToken token=default,long available=MemoryLimit)
    {
        using var stream=File.OpenRead(path);
        return Read(stream,stream.Length,Path.GetExtension(path).ToLowerInvariant(),token,available);
    }
    internal static AudioAsset Read(Stream stream,long length,string extension,CancellationToken token,long available)
    {
        if(length is <=0 or >FileLimit)throw new InvalidDataException("音声ファイルは 1 件につき 256 MB までです。");
        if(extension is not (".wav" or ".mp3"))throw new InvalidDataException("WAV または MP3 を選んでください。");
        token.ThrowIfCancellationRequested();
        var bytes=new byte[(int)length];stream.ReadExactly(bytes);
        return new AudioAsset(bytes,extension,token,available);
    }
    AudioAsset(byte[] bytes,string extension,CancellationToken token,long available)
    {
        original=bytes;
        Key=Convert.ToHexString(SHA256.HashData(bytes))+extension;
        using var source=new MemoryStream(bytes,false);
        using var mp3=extension==".mp3"?new MpegFile(source):null;
        using var wave=extension==".wav"?new WaveFileReader(source):null;
        ISampleProvider input=mp3!=null?new Mp3Samples(mp3):new StandardWave(wave!).ToSampleProvider();
        Channels=input.WaveFormat.Channels;OriginalRate=input.WaveFormat.SampleRate;
        if(Channels is not (1 or 2) || OriginalRate is <8000 or >384000)
            throw new InvalidDataException("8〜384 kHz のモノラル・ステレオ音声を選んでください。");
        if(OriginalRate!=Synth.Rate)input=new WdlResamplingSampleProvider(input,Synth.Rate);
        if(Channels==1)input=new MonoToStereoSampleProvider(input);
        float[] buf=new float[Page*2];
        while(true)
        {
            token.ThrowIfCancellationRequested();
            int n=0;
            while(n<buf.Length)
            {
                int read=input.Read(buf,n,buf.Length-n);
                if(read<=0)break;
                n+=read;
            }
            if(n<2)break;
            if(Cost+Page*4>available)throw new InvalidDataException("このプロジェクトの音声容量の上限（展開データ込み 1 GB）を超えます。");
            var pcm=new short[Page*2];audio.Add(pcm);
            for(int i=0;i<n;i+=Group*2)
            {
                int peak=0;
                for(int j=i;j<Math.Min(i+Group*2,n);j++)
                {
                    float v=buf[j];int val=float.IsFinite(v)?(int)MathF.Round(Math.Clamp(v,-1,1)*32767):0;
                    pcm[j]=(short)val;peak=Math.Max(peak,Math.Abs(val));
                }
                peaks.Add((short)peak);
            }
            Frames+=n/2;
            if(n<buf.Length)break;
        }
        if(Frames==0)throw new InvalidDataException("音声データがありません。");
    }
    public float Peak(int from,int to)
    {
        int first=Math.Clamp(from/Group,0,peaks.Count-1);
        int last=Math.Clamp((to-1)/Group,first,peaks.Count-1);
        short peak=0;
        for(int i=first;i<=last;i++)peak=Math.Max(peak,peaks[i]);
        return peak/32767f;
    }
    public void Mix(AudioClip clip,float[] dest,int offset,int local,int frames)
    {
        float gain=clip.Gain/100f/32767;
        int fadeIn=(int)(clip.FadeIn*44.1),fadeOut=(int)(clip.FadeOut*44.1);
        for(int i=0;i<frames;i++)
        {
            int t=local+i,index=t+clip.In;
            var page=audio[index/Page];
            int p=(index%Page)*2;
            float vol=gain;
            if(t<fadeIn)vol*=t/(float)fadeIn;
            if(clip.Frames-t<=fadeOut)vol*=(clip.Frames-t-1)/(float)fadeOut;
            dest[offset++]+=page[p]*vol;
            dest[offset++]+=page[p+1]*vol;
        }
    }
    internal void Store(ZipArchive zip)
    {
        var entry=zip.CreateEntry("media/"+Key,CompressionLevel.NoCompression);
        using var stream=entry.Open();stream.Write(original);
    }
}

public sealed class AudioClip
{
    public string AssetKey {get;set;}="";
    public string Name {get;set;}="";
    public string Tags {get;set;}="";
    public int Tick {get;set;}
    public int In {get;set;}
    public int Frames {get;set;}
    public int Gain {get;set;}=100;
    public int FadeIn {get;set;}
    public int FadeOut {get;set;}
    [JsonIgnore] public AudioAsset Source {get;set;}=null!;
    [JsonIgnore] public double Seconds=>Frames/(double)Synth.Rate;
    public List<Effect> Effects {get;set;}=[];
    public AudioClip Copy()
    {
        var copy=(AudioClip)MemberwiseClone();
        copy.Effects=Effects.Select(e=>e.Copy()).ToList();
        return copy;
    }
    public static AudioClip Create(AudioAsset source,string name,int tick=0)=>new()
    {
        Source=source,AssetKey=source.Key,Name=name[..Math.Min(name.Length,128)],Tick=tick,
        Frames=source.Frames,Tags=source.Type+" "+(source.Channels==1?"モノラル":"ステレオ")
    };
}

public sealed partial class Song
{
    const int JsonLimit=64*1024*1024;
    [JsonIgnore] public IEnumerable<AudioAsset> Sources=>Tracks.SelectMany(t=>t.Clips).Select(c=>c.Source).DistinctBy(a=>a.Key);
    public void Save(string file)
    {
        Validate();
        if(Sources.Sum(a=>a.Cost)>AudioAsset.MemoryLimit)throw new InvalidDataException("プロジェクトの音声容量の上限を超えています。");
        Atomic(file,tmp=>{
            var json=JsonSerializer.SerializeToUtf8Bytes(this);
            if(json.Length>JsonLimit)throw new InvalidDataException("プロジェクトのノート数が多すぎます。");
            if(!Tracks.Any(t=>t.Clips.Count!=0)){File.WriteAllBytes(tmp,json);return;}
            using var zip=ZipFile.Open(tmp,ZipArchiveMode.Create);
            using(var data=zip.CreateEntry("song.json",CompressionLevel.Fastest).Open())data.Write(json);
            foreach(var source in Sources)source.Store(zip);
        });
    }
    public static Song Load(string file,CancellationToken token=default)
    {
        using var stream=File.OpenRead(file);
        bool archive=stream.ReadByte()=='P'&&stream.ReadByte()=='K';
        stream.Position=0;
        using var zip=archive?new ZipArchive(stream,ZipArchiveMode.Read):null;
        var meta=zip?.GetEntry("song.json");
        if(archive&&meta==null || (meta?.Length??stream.Length)>JsonLimit)throw new InvalidDataException("プロジェクト形式を確認してください。");
        using var input=meta?.Open()??stream;
        var json=new byte[(int)(meta?.Length??stream.Length)];input.ReadExactly(json);
        var song=JsonSerializer.Deserialize<Song>(json)??throw new InvalidDataException();
        song.Validate();
        Dictionary<string,AudioAsset> known=[];
        long available=AudioAsset.MemoryLimit;
        foreach(var track in song.Tracks)
        {
            if(song.Format==1)
            {
                if(track.Reverb>0)track.Effects.Add(Effect.Create("room",track.Reverb));
                if(track.Delay>0)track.Effects.Add(Effect.Create("delay",track.Delay));
            }
            track.Reverb=null;track.Delay=null;
            foreach(var c in track.Clips)
            {
                token.ThrowIfCancellationRequested();
                if(!known.TryGetValue(c.AssetKey,out var asset))
                {
                    var entry=zip?.GetEntry("media/"+c.AssetKey)??throw new InvalidDataException("音声素材が見つかりません。");
                    using var media=entry.Open();
                    asset=AudioAsset.Read(media,entry.Length,Path.GetExtension(c.AssetKey),token,available);
                    if(asset.Key!=c.AssetKey)throw new InvalidDataException("音声素材が破損しています。");
                    known[c.AssetKey]=asset;available-=asset.Cost;
                }
                if(c.In>asset.Frames-c.Frames)throw new InvalidDataException("クリップ範囲が不正です。");
                c.Source=asset;
            }
        }
        song.Format=2;
        return song;
    }
    void Validate()
    {
        if(Format is not (1 or 2)|| !ValidMeter(Numerator,Denominator) || Bpm is <30 or >300 || Bars is <1 or >MaxBars ||
           Master is <0 or >100 || Tracks is not {Count:>=1 and <=64} || Tracks.Any(t=>t==null ||
           t.Name is not {Length:<=128} || t.Tags is not {Length:<=100} || t.Color<0 || t.Color>=Music.Colors.Length ||
           t.ViewColor < -1 || t.ViewColor>=StageColors.Length || t.Sound<0 || t.Sound>=Sounds.Length || t.Volume is <0 or >100 || t.Pan is <-100 or >100 ||
           t.Reverb is <0 or >100 || t.Delay is <0 or >100 || t.Notes==null ||
           t.Notes.Any(n=>n==null || n.Tick<0 || n.Tick>=Duration || n.Length<1 || n.Length>Duration-n.Tick ||
           n.Pitch is <0 or >127 || n.Velocity is <1 or >127) || t.Effects is not {Count:<=32} || t.Effects.Any(f=>f==null||!f.Valid()) ||
           t.Clips==null||t.Clips.Any(c=>c==null || c.AssetKey is not {Length:68} || c.Name is not {Length:<=128} ||
           c.Tags is not {Length:<=100} || c.Effects is not {Count:<=32} || c.Effects.Any(e=>e==null||!e.Valid()) || c.In<0 || c.Frames<1 || c.Gain is <0 or >200 || c.Tick<0 ||
           c.Tick>=Duration || Ticks(c.Frames)>Duration-c.Tick || c.FadeIn is <0 or >10000 || c.FadeOut is <0 or >10000)))
            throw new InvalidDataException("対応していないプロジェクトか、データが壊れています。");
    }
}
