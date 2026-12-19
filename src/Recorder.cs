using NAudio.Wave;
using System.Buffers.Binary;
using System.Text;
using static System.Math;

namespace OtoRoom;

internal sealed record Microphone(int Id,string Title,int Channels)
{
    // Enumeration never opens a device. WinMM can expose several inputs with
    // identical (and truncated) names; keep the device number in the picker.
    internal string Label=>$"{Id+1:00}　{Title}";
    internal static List<Microphone> Available()
    {
        List<Microphone> choices=[];
        try{
            int count=WaveInEvent.DeviceCount;
            for(int i=0;i<count;i++){
                try{
                    var input=WaveInEvent.GetCapabilities(i);
                    choices.Add(new(i,input.ProductName,Max(1,(int)input.Channels)));
                }catch(NAudio.MmException){}
            }
        }catch(Exception ex)when(ex is NAudio.MmException or DllNotFoundException or EntryPointNotFoundException){}
        return choices;
    }
}

internal sealed record RecordingSetup(int Tick,int Rate,int Channels,int CountBars,bool Backing,bool Click,int LatencyMs)
{
    internal void Validate(Song song)
    {
        if(Tick<0||Tick>=song.Limit||Rate is not (44100 or 48000)||Channels is not (1 or 2)||CountBars is <0 or >2||
            LatencyMs is <0 or >500)throw new InvalidDataException("録音位置、音質、補正値を確認してください。");
    }
    internal double CountSeconds(Song song)
    {
        var m=song.MeasureAt(Tick);
        return CountBars*m.Numerator*60d*4/m.Denominator/song.TempoAt(Tick);
    }
    internal int OutputFrames(Song song)=>(int)Round(Synth.Rate*CountSeconds(song));
    internal int Skip(Song song)=>(int)Round(Rate*(CountSeconds(song)+LatencyMs*.001));
    internal int Room(Song song)
    {
        Validate(song);
        long available=AudioAsset.MemoryLimit-song.Sources.Sum(a=>a.Cost)-131072;
        long byCost=(long)(available/(Channels*2+4.05*Synth.Rate/Rate));
        long bySong=(long)Floor(song.FrameSpan(Tick,song.Limit)*(double)Rate/Synth.Rate);
        long byFile=(AudioAsset.FileLimit-44)/(Channels*2);
        return (int)Clamp(Min(bySong,Min(byCost,byFile)),0,int.MaxValue);
    }
}

internal readonly record struct TakeMeter(int Frames,int Remaining,double Left,double Right,bool Over,bool Full);

// PCM stays in memory until the performer chooses to keep a take. Count-in
// and latency samples are skipped at the input boundary, so neither gets
// written into a WAV file or into the project.
internal sealed class TakeBuffer:IDisposable
{
    const int Pages=640;
    readonly object gate=new();
    readonly MemoryStream data=new();
    readonly float[] peaks=new float[Pages];
    readonly int stride,skip,rate,bins;
    readonly int limit;
    int seen,written,head;
    double left,right;
    internal double MaximumLeft{get;private set;}
    internal double MaximumRight{get;private set;}
    bool clipped,closed;
    internal int Limit=>limit;
    internal TakeBuffer(Song song,RecordingSetup setup)
    {
        limit=setup.Room(song);rate=setup.Rate;stride=setup.Channels*2;skip=setup.Skip(song);
        bins=Max(1,rate/100);
        if(limit<rate/10)throw new InvalidDataException("録音できる残り時間がありません。録音位置またはプロジェクトの音声容量を確認してください。");
        data.SetLength(44);data.Position=44;
    }
    internal bool Append(ReadOnlySpan<byte> input)
    {
        lock(gate){
            if(closed||written>=limit)return true;
            int frames=input.Length/stride;
            int omit=Clamp(skip-seen,0,frames);
            frames=Min(frames,limit-written+omit);
            for(int i=0;i<frames;i++){
                int a=Abs((int)BinaryPrimitives.ReadInt16LittleEndian(input.Slice(i*stride)));
                int b=stride==2?a:Abs((int)BinaryPrimitives.ReadInt16LittleEndian(input.Slice(i*stride+2)));
                if(skip>0&&seen+i==skip)left=right=0;
                left=Max(left,a/32768d);right=Max(right,b/32768d);
                if(i<omit)continue;
                MaximumLeft=Max(MaximumLeft,a/32768d);MaximumRight=Max(MaximumRight,b/32768d);
                if(a>=32765||b>=32765)clipped=true;
                int sample=written+i-omit;
                if(sample%bins==0){head=(head+1)%Pages;peaks[head]=0;}
                peaks[head]=Max(peaks[head],Max(a,b)/32768f);
            }
            data.Write(input.Slice(omit*stride,(frames-omit)*stride));
            seen+=frames;written+=frames-omit;
            return written>=limit;
        }
    }
    internal TakeMeter Read(float[]? history=null)
    {
        lock(gate){
            if(history!=null)for(int i=0;i<history.Length;i++){
                int ago=history.Length-1-i;history[i]=ago>=Pages?0:peaks[(head+Pages-ago)%Pages];
            }
            TakeMeter state=new(written,Max(0,skip-seen),left,right,clipped,written>=limit);
            left*=.82;right*=.82;return state;
        }
    }
    internal AudioAsset Finish(long available,CancellationToken token)
    {
        lock(gate){
            if(closed)throw new InvalidOperationException("この録音は確定済みです。");
            closed=true;
            if(written<rate/20)throw new InvalidDataException("録音が短すぎます。カウントが終わってから録音してください。");
            int bytes=written*stride;
            data.Position=0;
            using(var file=new BinaryWriter(data,Encoding.ASCII,true)){
                file.Write("RIFF"u8);file.Write(bytes+36);file.Write("WAVEfmt "u8);
                file.Write(16);file.Write((short)1);file.Write((short)(stride/2));file.Write(rate);
                file.Write(rate*stride);file.Write((short)stride);file.Write((short)16);
                file.Write("data"u8);file.Write(bytes);
            }
            data.Position=0;
            return AudioAsset.Read(data,data.Length,".wav",token,available);
        }
    }
    public void Dispose(){lock(gate){closed=true;data.Dispose();}}
}

internal interface IRecorderInput:IDisposable
{
    void Begin(Microphone device,RecordingSetup setup,Action<byte[],int> data,Action<Exception?> stopped);
    void End();
}

internal sealed class LiveInput:IRecorderInput
{
    WaveInEvent? capture;
    public void Begin(Microphone device,RecordingSetup setup,Action<byte[],int> data,Action<Exception?> stopped)
    {
        if(!Microphone.Available().Contains(device))
            throw new InvalidOperationException("入力機器が変更されました。一覧を更新して選び直してください。");
        capture=new WaveInEvent{
            DeviceNumber=device.Id,WaveFormat=new WaveFormat(setup.Rate,16,setup.Channels),
            BufferMilliseconds=25,NumberOfBuffers=4
        };
        capture.DataAvailable+=(_,e)=>data(e.Buffer,e.BytesRecorded);
        capture.RecordingStopped+=(_,e)=>stopped(e.Exception);
        capture.StartRecording();
    }
    public void End()=>capture?.StopRecording();
    public void Dispose(){capture?.Dispose();capture=null;}
}

public sealed partial class Synth
{
    int countLength,countFrame,countBeats,countAccent;
    bool startOnCount,recording,playBacking;
    int recordEnd;
    internal int Counting{get{lock(gate)return countLength-countFrame;}}
    // Count-in and click-only mode can have Playing == false while the
    // microphone is open. Audition requests must leave that timeline alone.
    internal bool Capturing{get{lock(gate)return recording;}}
    internal void PrepareInput(bool live)
    {
        Pause();
        if(live)Device();
    }
    internal void BeginTake(Song song,RecordingSetup setup)
    {
        lock(gate){
            Reset(song.Frame(setup.Tick),true);
            countAccent=song.MeasureAt(setup.Tick).Numerator;
            countBeats=countAccent*setup.CountBars;
            countLength=setup.OutputFrames(song);countFrame=0;
            recording=true;playBacking=setup.Backing;Click=setup.Click;
            recordEnd=setup.Click?song.Frame(song.Limit):end+tailFrames;
            startOnCount=setup.Click||setup.Backing&&frame<end;
            Playing=countLength==0&&startOnCount;
        }
    }
    void CountIn(float[] audio,int offset,int length)
    {
        int stop=countFrame+length;
        for(int i=0;i<countBeats;i++){
            int beat=(int)Round(i*(double)countLength/countBeats);
            int from=Max(countFrame,beat),until=Min(stop,beat+1600);
            double frequency=i%countAccent==0?.23:.16;
            for(int t=from;t<until;t++){
                int k=t-beat,p=offset+(t-countFrame)*2;
                float v=(float)(.22*Sin(k*frequency)*Exp(-k/320d));
                audio[p]=audio[p+1]=v;
            }
        }
        countFrame=stop;
        if(countFrame==countLength)Playing=startOnCount;
    }
}
