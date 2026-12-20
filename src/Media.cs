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
public sealed partial class AudioAsset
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

    sealed class Mp3Samples:ISampleProvider
    {
        readonly MpegFile reader;
        long left=long.MaxValue;
        internal int TrimmedFrames {get;}
        public WaveFormat WaveFormat {get;}
        public Mp3Samples(MpegFile reader,byte[] source)
        {
            this.reader=reader;
            WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat(reader.SampleRate,reader.Channels);
            // Existing imports keep their original sample offsets. If a decoder
            // already removed delay/padding, do not trim the audio a second time.
            if(Mp3Timing.Read(source) is not {} timing||reader.Length!=timing.RawFrames*reader.Channels*sizeof(float))return;
            var discard=new float[timing.Skip*reader.Channels];
            int i=0;
            while(i<discard.Length){
                int n=reader.ReadSamples(discard,i,discard.Length-i);
                if(n<=0)throw new InvalidDataException("MP3 の先頭を読み込めませんでした。");
                i+=n;
            }
            TrimmedFrames=timing.Frames;
            left=(long)timing.Frames*reader.Channels;
        }
        public int Read(float[] buffer,int offset,int count)
        {
            if(left<=0)return 0;
            int n=reader.ReadSamples(buffer,offset,(int)Math.Min(count,left));
            left-=n;return n;
        }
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
    internal static void CheckVoiceWave(string path)
    {
        using var reader=new WaveFileReader(path);
        var provider=new StandardWave(reader);
        long sourceFrames=reader.Length/provider.WaveFormat.BlockAlign;
        long frames=sourceFrames*Synth.Rate/provider.WaveFormat.SampleRate;
        if(frames<200)throw new InvalidDataException("原音の長さが足りません。");
        if(new FileInfo(path).Length+((frames+Page-1)/Page)*Page*4+frames/Group*2>64L*1024*1024)
            throw new InvalidDataException("原音は展開データを含めて 1 件あたり 64 MB までです。短い WAV を選んでください。");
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
        ISampleProvider input=mp3!=null?new Mp3Samples(mp3,bytes):new StandardWave(wave!).ToSampleProvider();
        Channels=input.WaveFormat.Channels;OriginalRate=input.WaveFormat.SampleRate;
        if(Channels is not (1 or 2) || OriginalRate is <8000 or >384000)
            throw new InvalidDataException("8〜384 kHz のモノラル・ステレオ音声を選んでください。");
        if(OriginalRate==48000&&input is Mp3Samples {TrimmedFrames:>0} own)
            input=new AlignedResampler(input,Synth.Rate,(int)Math.Round(own.TrimmedFrames*(double)Synth.Rate/OriginalRate));
        else if(OriginalRate!=Synth.Rate)input=new WdlResamplingSampleProvider(input,Synth.Rate);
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
    public void Mix(AudioClip clip,float[] dest,int offset,int local,int frames)=>
        Mix(clip,dest,offset,local,frames,clip.PreparePitch());
    internal void Mix(AudioClip clip,float[] dest,int offset,int local,int frames,PitchPlayback? vocal)
    {
        float gain=clip.Gain/100f/32767;
        int fadeIn=(int)(clip.FadeIn*44.1),fadeOut=(int)(clip.FadeOut*44.1);
        for(int i=0;i<frames;i++)
        {
            int t=local+i,index=clip.SourceFrame(t);
            float vol=gain;
            if(t<fadeIn)vol*=t/(float)fadeIn;
            if(clip.Frames-t<=fadeOut)vol*=(clip.Frames-t-1)/(float)fadeOut;
            var (l,r)=vocal!=null?vocal.Read(index):Stereo16(index);
            dest[offset++]+=l*vol;
            dest[offset++]+=r*vol;
        }
    }
    internal Stream OriginalStream()=>new MemoryStream(original,false);
    internal void Store(ZipArchive zip)
    {
        var entry=zip.CreateEntry("media/"+Key,CompressionLevel.NoCompression);
        using var stream=entry.Open();stream.Write(original);
    }
}

public sealed partial class AudioClip
{
    public string AssetKey {get;set;}="";
    public string Name {get;set;}="";
    public string Tags {get;set;}="";
    public int Tick {get;set;}
    public int In {get;set;}
    public int Frames {get;set;}
    public int Gain {get;set;}=100;
    public int Pan {get;set;}
    public bool Mute {get;set;}
    public int FadeIn {get;set;}
    public int FadeOut {get;set;}
    [JsonIgnore] public AudioAsset Source {get;set;}=null!;
    [JsonIgnore] public double Seconds=>Frames/(double)Synth.Rate;
    public List<Effect> Effects {get;set;}=[];
    public AudioClip Copy()
    {
        var copy=(AudioClip)MemberwiseClone();
        copy.Automation=Automation.CopyLanes();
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
    public List<MediaItem> Materials {get;set;}=[];
    [JsonIgnore] public IEnumerable<AudioClip> AllClips=>Tracks.SelectMany(t=>t.Clips).Concat(Materials.Select(m=>m.Audio).OfType<AudioClip>());
    [JsonIgnore] public IEnumerable<AudioAsset> Sources=>AllClips.Select(c=>c.Source).DistinctBy(a=>a.Key);
    public void Save(string file)
    {
        Validate();
        if(Sources.Sum(a=>a.Cost)>AudioAsset.MemoryLimit)throw new InvalidDataException("プロジェクトの音声容量の上限を超えています。");
        Atomic(file,tmp=>{
            var json=JsonSerializer.SerializeToUtf8Bytes(this);
            if(json.Length>JsonLimit)throw new InvalidDataException("プロジェクトのノート数が多すぎます。");
            if(!AllClips.Any()){File.WriteAllBytes(tmp,json);return;}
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
        }
        foreach(var c in song.AllClips)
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
        if(song.Format<3){
            song.GroupLegacyNotes();
            foreach(var c in song.Tracks.SelectMany(t=>t.Clips))song.RememberAudio(c);
        }
        song.Format=3;
        song.Validate();
        song.AttachProject(file,token);
        return song;
    }
    static bool ValidClip(AudioClip c,int duration,Song song)=>c!=null&&c.VoicePressure is >=0 and <=100&&c.ValidMotion()&&(c.Correction?.Valid(c.Source?.Frames??int.MaxValue)??true)&&c.AssetKey is {Length:68}&&c.Name is {Length:<=128}&&
        c.Tags is {Length:<=100}&&c.Effects is {Count:<=64}&&c.Effects.All(e=>e!=null&&e.Valid()&&e.External?.Instrument!=true)&&
        c.In>=0&&c.Frames>0&&c.Gain is >=0 and <=200&&c.Pan is >=-100 and <=100&&c.Tick>=0&&
        c.Tick<duration&&(duration==int.MaxValue||song.Clock.ClipEnd(c.Tick,c.Frames)<=duration)&&c.FadeIn is >=0 and <=10000&&c.FadeOut is >=0 and <=10000;
    void Validate()
    {
        if(Visuals!=null&&!Visuals.Valid()||!ValidComposition()||Format is not (1 or 2 or 3)|| !ValidMeter(Numerator,Denominator) || Bpm is <30 or >300 || Bars is <1 or >MaxBars || Duration<LastChange ||
            LyricMemo is not {Length:<=MemoLimit}||Markers is not {Count:<=MarkerLimit}||Markers.Any(m=>m==null||!m.Valid(Duration))||
            Master is <0 or >100 || Mastering!=null&&!Mastering.Valid()|| Tracks is not {Count:>=1 and <=64} || Tracks.Any(t=>t==null ||
            t.Name is not {Length:<=128} || t.Tags is not {Length:<=100} || t.Color<0 || t.Color>=StageColors.Length ||
            t.CustomColor!=null&&!ValidColor(t.CustomColor)||t.ViewColor < -1 || t.ViewColor>=StageColors.Length ||
            t.Volume is <0 or >100 || t.Pan is <-100 or >100 ||t.Reverb is <0 or >100 || t.Delay is <0 or >100 ||
            t.Items is not {Count:>0}||t.Items.Any(m=>m==null||!m.Valid(Duration))||
            t.Clips==null||t.Clips.Any(c=>!ValidClip(c,Duration,this)))||
            Materials==null||Materials.Any(m=>m==null||m.Name is not {Length:<=128}||m.Parts==null||m.Lanes==null||m.Lanes.Count!=0&&(m.Lanes.Count!=m.Parts.Count||m.Lanes.Any(i=>i<0||i>=64))||
                m.Bpm is <30 or >300||m.Timing!=null&&(m.Audio!=null||!m.Timing.Valid(m.Bpm))||m.Audio==null&&(m.Parts.Count==0||!m.Parts.Any(p=>p?.Notes?.Count>0))||m.Parts.Any(p=>p==null||!p.Valid(MaxBars*16*Whole))||
                m.Audio!=null&&!ValidClip(m.Audio,int.MaxValue,this)))
            throw new InvalidDataException("対応していないプロジェクトか、データが壊れています。");
    }
    public static bool ValidColor(string color)=>color.Length==7&&color[0]=='#'&&color.Skip(1).All(char.IsAsciiHexDigit);
}
public sealed partial class MediaItem
{
    public string Name {get;set;}="";
    public AudioClip? Audio {get;set;}
    public List<MusicItem> Parts {get;set;}=[];
    public List<int> Lanes {get;set;}=[];
    public int Lane(int part)=>Lanes.Count==0?part:Lanes[part];
    public int Bpm {get;set;}=120;
    public MediaItem Copy()=>new(){Name=Name,Audio=Audio?.Copy(),Parts=Parts.Select(m=>m.Copy()).ToList(),Lanes=[..Lanes],Bpm=Bpm,Timing=Timing==null?null:Timing with{Changes=[..Timing.Changes]}};
}
public sealed partial class Song
{
    public MediaItem RememberAudio(AudioClip clip)
    {
        var match=Materials.FirstOrDefault(m=>m.Audio?.AssetKey==clip.AssetKey);
        if(match!=null)return match;
        var full=AudioClip.Create(clip.Source,clip.Name);
        var entry=new MediaItem{Name=clip.Name,Audio=full};Materials.Add(entry);return entry;
    }
    public MediaItem RememberMidi(Song midi,string name)
    {
        var entry=new MediaItem{Name=name[..Math.Min(128,name.Length)],Bpm=midi.Bpm,Timing=MaterialTiming.Read(midi),Parts=midi.Tracks.SelectMany(t=>t.Items).Where(p=>p.Notes.Count>0).Select(p=>p.Copy()).ToList()};
        entry.Lanes=midi.Tracks.SelectMany((t,i)=>t.Items.Where(p=>p.Notes.Count>0).Select(p=>i)).ToList();
        if(entry.Parts.Count==0)throw new InvalidDataException("MIDI に音符がありません。");
        Materials.Add(entry);return entry;
    }
}
