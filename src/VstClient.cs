using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OtoRoom;

// Projects carry data and a class identifier, never an executable path.
public sealed class VstPatch
{
    public string Id {get;set;}="";
    public string Name {get;set;}="";
    public string Vendor {get;set;}="";
    public byte[] State {get;set;}=[];
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    internal VocaloidReference? ScoreReference {get;set;}
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    internal VocaloidTarget? EditTarget {get;set;}
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    internal bool SyncPaused {get;set;}
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    internal bool DeferWhilePlaying {get;set;}
    // Only present when a conflict was saved. Keep the source of each local
    // row, including vendor fields not represented by an OtoRoom Note.
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    internal byte[]? DraftBase {get;set;}
    [JsonIgnore] public bool Instrument=>Id.StartsWith("VST3i:");
    [JsonIgnore] public string Format=>Instrument||Id.StartsWith("VST3:")?"VST3":"VST2";
    public bool Valid()=>Id is {Length:>5 and <=256}&&(Instrument||Id.StartsWith("VST3:")||Id.StartsWith("VST2:"))
        &&Name is {Length:>0 and <=512}&&Vendor is {Length:<=512}&&State is {Length:<8388608}
        &&(ScoreReference==null||Id==Vocaloid7.ClassId&&ScoreReference.Valid())
        &&(EditTarget==null||Id==Vocaloid7.ClassId&&EditTarget.Valid)
        &&(DraftBase==null||EditTarget!=null&&DraftBase.Length is >0 and <8388608);
    // Snapshots share immutable opaque state. A subsequent edit replaces the byte array.
    internal object Identity {get;set;}=new();
    public VstPatch Copy()=>new(){Id=Id,Name=Name,Vendor=Vendor,State=State,ScoreReference=ScoreReference,
        EditTarget=EditTarget,SyncPaused=SyncPaused,DeferWhilePlaying=DeferWhilePlaying,DraftBase=DraftBase};
}
public sealed record VstRegistration(string Id,string Key,string Name,string Vendor,string Path,string Hash)
{
    [JsonIgnore] public bool Instrument=>Key.StartsWith("VST3i:");
    public string Format=>Instrument||Key.StartsWith("VST3:")?"VST3":"VST2";
    public Effect Make()=>new(){Kind="vst",Mix=100,External=new(){Id=Id,Name=Name,Vendor=Vendor}};
    internal static string Identifier(string key,string name,string vendor)=>key.StartsWith("VST2:")
        ?key+"-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name+"\n"+vendor)))[..16]:key;
}
public sealed class VstCatalog
{
    readonly Dictionary<string,VstRegistration> entries=new(StringComparer.Ordinal);
    public IEnumerable<VstRegistration> Items=>entries.Values.OrderBy(r=>r.Name);
    public static string Config=>Path.Combine(Studio.SettingsFolder,"vst-effects.json");
    public VstRegistration? Find(string id)=>entries.GetValueOrDefault(id);
    public void Add(VstRegistration item)=>entries[item.Id]=item;
    public void Remove(string id)=>entries.Remove(id);
    public VstCatalog Copy(){var c=new VstCatalog();foreach(var f in Items)c.Add(f);return c;}
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Atomic(path,tmp=>File.WriteAllText(tmp,JsonSerializer.Serialize(Items.ToList())));
    }
    public static VstCatalog Read(string path)
    {
        var catalog=new VstCatalog();
        if(File.Exists(path))try{
            var list=JsonSerializer.Deserialize<List<VstRegistration>>(File.ReadAllText(path));
            foreach(var item in list??[])
                if(item is {Id:not null,Key:not null,Name:not null,Vendor:not null,Path:not null,Hash:{Length:64}}&&
                    item.Id==VstRegistration.Identifier(item.Key,item.Name,item.Vendor)&&Path.IsPathFullyQualified(item.Path))catalog.Add(item);
        }catch(Exception ex)when(ex is JsonException or IOException or UnauthorizedAccessException){}
        return catalog;
    }
    public static string Resolve(string path)
    {
        path=Path.GetFullPath(path);
        if(Directory.Exists(path)&&path.EndsWith(".vst3",StringComparison.OrdinalIgnoreCase))
        {
            var folder=Path.Combine(path,"Contents","x86_64-win");
            string inside=Path.Combine(folder,Path.GetFileName(path));
            path=File.Exists(inside)?inside:Directory.Exists(folder)?Directory.EnumerateFiles(folder,"*.vst3").FirstOrDefault()??inside:inside;
        }
        if(Path.GetExtension(path).ToLowerInvariant() is not (".vst3" or ".dll"))
            throw new InvalidDataException("Windows x64 の .vst3 または VST2 の .dll を選んでください。");
        if(!File.Exists(path))throw new FileNotFoundException("プラグイン本体が見つかりません。ファイルから再登録してください。",path);
        return path;
    }
    internal static string Fingerprint(FileStream file)
    {
        using var reader=new BinaryReader(file,Encoding.UTF8,true);
        if(file.Length<68||reader.ReadUInt16()!=0x5a4d)throw new InvalidDataException("Windows 用のプラグインではありません。");
        file.Position=60;int offset=reader.ReadInt32();
        if(offset<=0||offset>file.Length-24)throw new InvalidDataException("プラグインのファイルを確認してください。");
        file.Position=offset;
        if(reader.ReadUInt32()!=0x4550||reader.ReadUInt16()!=0x8664)throw new InvalidDataException("Windows x64 版の VST エフェクトを選んでください。");
        file.Position=0;return Convert.ToHexString(SHA256.HashData(file));
    }
}

public sealed record VstControl(uint Id,int Steps,double Value,double Default,string Title,string Unit,string Display)
{
    public int Maximum=>Steps is >0 and <=1000000?Steps:10000;
    public int Index(double value)=>(int)Math.Round(Math.Clamp(value,0,1)*Maximum);
    public string Caption=>CaptionFor(Value,Display);
    public string CaptionFor(double value,string display)=>string.IsNullOrWhiteSpace(display)?(value*100).ToString("0.##")+" %":
        string.IsNullOrWhiteSpace(Unit)||display.EndsWith(Unit,StringComparison.OrdinalIgnoreCase)?display:display+" "+Unit;
}

public sealed partial class VstSession:IDisposable
{
    const int AudioOffset=4096,DataOffset=8192,Capacity=8*1024*1024;
    const int EventsOffset=DataOffset+Capacity;
    internal const int MaxEvents=2048;
    readonly MemoryMappedFile file;
    readonly MemoryMappedViewAccessor map;
    readonly EventWaitHandle command,answer,audio,done;
    readonly Process process;
    readonly float[] wet=new float[1024];
    readonly object sync=new();
    bool disposed;
    volatile string? fault;
    int reset;
    public string? Fault=>fault;
    public bool Healthy=>!disposed&&fault==null&&!process.HasExited;
    public bool Sequencer {get;private init;}
    public bool Native {get;private set;}
    public bool EditorOpen=>Healthy&&map.ReadInt32(44)!=0;
    public IntPtr EditorHandle=>EditorOpen?new(map.ReadInt64(1088)):IntPtr.Zero;
    public int Revision=>disposed?0:map.ReadInt32(48);
    public int Latency=>disposed?0:map.ReadInt32(56);
    public int ProcessId=>process.Id;
    public VstControl[] Controls {get;private set;}=[];
    public int Bpm=120,Numerator=4,Denominator=4;
    sealed record ClockOrigin(TempoClock Clock,int Tick,int Frame);
    ClockOrigin? origin;
    internal void SetClock(TempoClock clock,int start)=>origin=new(clock,start,clock.Frame(start));
    void WriteTime(int frame)
    {
        int bpm=Bpm,num=Numerator,den=Denominator;
        var local=origin;
        bool mapped=local?.Clock.Variable==true;
        if(mapped){
            var timing=local!.Clock;int at=frame+local.Frame;
            int tick=timing.FloorTick(at);var meter=timing.At(tick);
            bpm=timing.Tempo(tick);num=meter.Numerator;den=meter.Denominator;
            double exact=timing.Frame(tick)==at?tick:timing.Tick(at);
            map.Write(1120,(exact-local.Tick)/Beat);
            map.Write(1128,Math.Max(0,meter.Start-local.Tick)/(double)Beat);
        }
        map.Write(1116,mapped?1:0);map.Write(24,bpm);map.Write(28,num);map.Write(32,den);
    }
    public bool Offline;
    static EventWaitHandle Signal(string name)=>new(false,EventResetMode.AutoReset,name);
    VstSession()
    {
        string tag=@"Local\OtoRoomFX."+Guid.NewGuid().ToString("N");
        file=MemoryMappedFile.CreateNew(tag,EventsOffset+8+16*MaxEvents);
        map=file.CreateViewAccessor();
        map.Write(12,6);map.Write(24,Bpm);map.Write(28,Numerator);map.Write(32,Denominator);
        command=Signal(tag+".command");answer=Signal(tag+".answer");audio=Signal(tag+".audio");done=Signal(tag+".done");
        var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OtoRoom.VstHost.exe")){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=AppContext.BaseDirectory};
        info.ArgumentList.Add(tag);info.ArgumentList.Add(Environment.ProcessId.ToString());
        process=new Process{StartInfo=info};
    }
    bool started,replyPending;
    volatile bool capturing;
    static void Write(BinaryWriter w,byte[] bytes){w.Write(bytes.Length);w.Write(bytes);}
    static void Write(BinaryWriter w,string value)=>Write(w,Encoding.UTF8.GetBytes(value));
    static byte[] Read(BinaryReader r)
    {
        int n=r.ReadInt32();
        if(n<0||n>Capacity||n>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException("VST からの応答が不正です。");
        return r.ReadBytes(n);
    }
    static string Text(BinaryReader r)=>Encoding.UTF8.GetString(Read(r)).Trim();
    static int Count(BinaryReader r,int max)
    {
        int n=r.ReadInt32();
        return n>=0&&n<=max?n:throw new InvalidDataException("VST の項目数を読み取れません。");
    }
    void Wait(int milliseconds,CancellationToken token)
    {
        long end=Environment.TickCount64+milliseconds;
        while(!answer.WaitOne(24))
        {
            token.ThrowIfCancellationRequested();
            if(process.HasExited){
                if(answer.WaitOne(0))break;
                throw new IOException("VST ホストが終了しました。プラグインを確認してください。");
            }
            if(Environment.TickCount64>=end)throw new TimeoutException(Sequencer?"VOCALOID7 の応答がありません。ヤマハの確認画面やボイスバンクを確認して再接続してください。":"プラグインの応答がありません。");
        }
    }
    BinaryReader Request(int op,Action<BinaryWriter>? write=null,CancellationToken token=default,bool forDisplay=false)
    {
        lock(sync)
        {
            if(disposed||fault!=null)throw new IOException(fault??"VST ホストは停止中です。");
            if(replyPending){
                if(!answer.WaitOne(0))throw new IOException("VOCALOID7 の処理が完了してからもう一度お試しください。");
                replyPending=false;
            }
            using var memory=new MemoryStream();using var w=new BinaryWriter(memory);
            write?.Invoke(w);int size=(int)memory.Length;
            if(size>Capacity)throw new InvalidDataException("VST の設定データは 8 MB 未満にしてください。");
            if(size!=0)map.WriteArray(DataOffset,memory.GetBuffer(),0,size);
            map.Write(0,op);map.Write(4,0);map.Write(8,size);
            try{
                if(op==0){map.Write(1096,Sequencer?1:0);EnableTransport(Sequencer);started=process.Start();}
                else command.Set();
                int timeout=op switch{0 or 4 when Sequencer=>180000,0 or 4 or 9 or 10=>15000,3 when Sequencer=>forDisplay?900:15000,_=>3000};
                Wait(timeout,token);
            }
            catch(TimeoutException)when(Sequencer&&op==3){replyPending=true;throw;}
            catch(Exception ex){fault=ex.Message;throw;}
            if(map.ReadInt32(4)!=1){
                byte[] error=new byte[1024];map.ReadArray(64,error,0,error.Length);
                throw new InvalidDataException("VST を処理できません。"+Encoding.Unicode.GetString(error).TrimEnd('\0'));
            }
            int length=map.ReadInt32(8);
            if(length<0||length>Capacity)throw new InvalidDataException("VST の応答が大きすぎます。");
            byte[] bytes=new byte[length];if(length!=0)map.ReadArray(DataOffset,bytes,0,length);
            return new BinaryReader(new MemoryStream(bytes,false));
        }
    }
    BinaryReader Launch(string path,string key,byte[] state,CancellationToken token)=>Request(0,w=>{
        Write(w,path);Write(w,key);Write(w,state);
    },token);
    public static List<VstRegistration> Scan(string input,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        if(Vocaloid7.IsBridge(input))throw new InvalidDataException(Vocaloid7.BridgeMessage);
        string path=VstCatalog.Resolve(input);
        using var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        string hash=VstCatalog.Fingerprint(file);
        using var client=new VstSession();
        using var data=client.Launch(path,"",[],token);
        int n=Count(data,4096);
        var result=new List<VstRegistration>();
        for(int i=0;i<n;i++)
        {
            string key=Text(data),name=Text(data),vendor=Text(data);
            if(key.Length is <6 or >128||name.Length is <1 or >512||vendor.Length>512)continue;
            result.Add(new(VstRegistration.Identifier(key,name,vendor),key,name,vendor,path,hash));
        }
        if(result.Count==0)throw new InvalidDataException("対応する VST3 音源または VST エフェクトがありません。");
        return result;
    }
    public static VstSession Start(VstRegistration registration,VstPatch patch,CancellationToken token=default)=>
        StartCore(registration,patch,token,Vocaloid7.IsEditor(registration));
    internal static VstSession StartCore(VstRegistration registration,VstPatch patch,CancellationToken token,bool sequencer)
    {
        token.ThrowIfCancellationRequested();
        string path=VstCatalog.Resolve(registration.Path);
        using var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(registration.Id!=patch.Id||registration.Hash!=VstCatalog.Fingerprint(file))
            throw new InvalidDataException("登録後に VST が変わりました。ファイルから再登録してください。");
        var client=new VstSession{Sequencer=sequencer};
        try{
            using var data=client.Launch(path,registration.Key,patch.State,token);
            client.ReadControls(data);
            return client;
        }catch{client.Dispose();throw;}
    }
    void ReadControls(BinaryReader r)
    {
        Text(r);Text(r);Text(r);Native=r.ReadInt32()!=0;
        var result=new VstControl[Count(r,16384)];
        for(int i=0;i<result.Length;i++){
            uint id=r.ReadUInt32();int steps=r.ReadInt32();
            double value=r.ReadDouble(),initial=r.ReadDouble();
            string title=Text(r),unit=Text(r),display=Text(r);
            result[i]=new(id,steps,value,initial,string.IsNullOrWhiteSpace(title)?"パラメーター "+(i+1):title,unit,display);
        }
        Controls=result;
    }
    public void Refresh(){using var r=Request(1);ReadControls(r);}
    public string Set(uint id,double value)
    {
        if(!double.IsFinite(value))throw new ArgumentException("数値を入力してください。");
        using var r=Request(2,w=>{w.Write(id);w.Write(Math.Clamp(value,0,1));});return Text(r);
    }
    public string FormatValue(uint id,double value)
    {
        using var r=Request(7,w=>{w.Write(id);w.Write(Math.Clamp(value,0,1));});return Text(r);
    }
    public double? ParseValue(uint id,string value)
    {
        using var r=Request(8,w=>{w.Write(id);Write(w,value);});
        var x=r.ReadDouble();return x is >=0 and <=1?x:null;
    }
    public byte[] Snapshot(CancellationToken token=default,bool forDisplay=false)
    {
        if(forDisplay&&!Monitor.TryEnter(sync))throw new IOException("VST は処理中です。");
        if(!forDisplay)Monitor.Enter(sync);
        capturing=true;
        try{
            using var r=Request(3,token:token,forDisplay:forDisplay);
            var state=Read(r);
            if(Sequencer&&(state.Length<16||BitConverter.ToInt32(state,4)==0&&BitConverter.ToInt32(state,8)==0))
                throw new InvalidDataException("VOCALOID7 のシーケンスが空です。専用画面でも保存してください。");
            return state;
        }
        finally{capturing=false;Monitor.Exit(sync);}
    }
    internal void ApplySequence(byte[] state,int expectedRevision)
    {
        if(!Sequencer||Offline||state.Length is <16 or >=Capacity||BitConverter.ToInt32(state)!=3)
            throw new InvalidDataException("VOCALOID7 の接続と保存データを確認してください。");
        int length=BitConverter.ToInt32(state,4);
        if(length<1||length>state.Length-16)throw new InvalidDataException("歌声のデータを読み取れません。");
        lock(sync){
            capturing=true;
            try{
                using var reply=Request(10,w=>{w.Write(expectedRevision);w.Write(length);w.Write(state,8,length);});
                Reset();
            }finally{capturing=false;}
        }
    }
    public bool OpenEditor(bool show=true,CancellationToken token=default)
    {
        if(!Native)return false;
        using var r=Request(4,w=>w.Write(show?1:0),token);return Native=r.ReadInt32()!=0;
    }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
    public void FocusEditor()
    {
        if(!Healthy)return;
        var window=Sequencer?VstEditorWindow.FindMain(ProcessId):0;
        if(window==0)window=EditorHandle;
        // Some sequencers supply a separate top-level editor in the same host.
        if(Sequencer&&window==0)try{process.Refresh();window=process.MainWindowHandle;}
        catch(InvalidOperationException){return;}
        if(window!=0&&GetWindowThreadProcessId(window,out var pid)!=0&&pid==process.Id){
            if(IsIconic(window))ShowWindowAsync(window,9);
            SetForegroundWindow(window);
        }
    }
    internal VstEditorWindow? ParkedEditor;
    internal event Action<VstSession>? EditorClosing;
    public void CloseEditor()
    {
        EditorClosing?.Invoke(this);
        if(EditorOpen){using var r=Request(5);}
    }
    internal void EnableTransport(bool enabled)=>map.Write(1112,enabled?1:0);
    internal (int Action,double Quarter)? ReadTransport()
    {
        if(!Healthy)return null;
        int request=map.ReadInt32(1100);
        if(request<=0)return null;
        Thread.MemoryBarrier();
        double quarter=map.ReadDouble(1104);
        if(map.ReadInt32(1140)!=0)quarter=origin is {} local?
            (local.Clock.Tick(quarter+local.Frame)-local.Tick)/Beat:quarter*Bpm/(60.0*Synth.Rate);
        Thread.MemoryBarrier();map.Write(1100,0);
        if(!double.IsFinite(quarter)||quarter<0||quarter>1e6)return null;
        return (request-1,quarter);
    }
    internal void RenderMode(bool offline)
    {
        if(!Healthy)return;
        try{using var reply=Request(9,w=>w.Write(offline?1:0));Offline=offline;Reset();}
        catch(Exception ex){if(!offline)fault=ex.Message;throw;}
    }
    public void Reset()=>Interlocked.Increment(ref reset);
    public void ProcessBlock(float[] samples,int count,int frame,double mix)=>ProcessMidi(samples,count,frame,mix,[],0);
    internal void ProcessMidi(float[] samples,int count,int frame,double mix,MidiMessage[] events,int used,bool stopped=false)
    {
        var motion=automation;
        if(disposed||fault!=null||count==0||mix<=0&&motion?.Mix==null)return;
        if(count<0||count>wet.Length||count>samples.Length||count%2!=0)throw new ArgumentOutOfRangeException(nameof(count));
        try{
            map.WriteArray(AudioOffset,samples,0,count);
            map.Write(EventsOffset,used);
            if(used>0)map.WriteArray(EventsOffset+8,events,0,used);
            map.Write(16,count/2);map.Write(20,0);WriteTime(frame);
            map.Write(1136,motion?.Ramps.Length??0);
            if(motion?.Ramps.Length>0){
                motion.Evaluate(frame,count/2);
                map.WriteArray(1144,motion.Ramps,0,motion.Ramps.Length);
            }
            map.Write(36,frame);map.Write(40,reset);map.Write(60,stopped?1:0);audio.Set();
            if(!done.WaitOne(Offline?5000:Sequencer&&(capturing||stopped)?3000:250)||map.ReadInt32(20)!=1)
                throw new IOException("プラグインが応答しないため、処理をバイパスしました。");
            map.ReadArray(AudioOffset,wet,0,count);
            for(int i=0;i<count;i++)if(!float.IsFinite(wet[i]))throw new IOException("VST の出力が不正です。");
            for(int i=0;i<count;i+=2){
                double amount=motion?.Mix!=null?motion.Level(frame+i/2):mix;
                samples[i]=(float)Math.Clamp(samples[i]+(wet[i]-samples[i])*amount,-8,8);
                samples[i+1]=(float)Math.Clamp(samples[i+1]+(wet[i+1]-samples[i+1])*amount,-8,8);
            }
        }
        catch(Exception e){fault=e.Message;if(Offline)throw;}
    }
    public void Dispose()
    {
        EditorClosing?.Invoke(this);
        lock(sync)
        {
            if(disposed)return;
            disposed=true;ParkedEditor=null;
            if(started)try{
                if(!process.HasExited){
                    map.Write(0,6);map.Write(8,0);command.Set();
                    if(!process.WaitForExit(fault==null?1400:120)){process.Kill();process.WaitForExit(1000);}
                }
            }catch(Exception ex)when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}
            process.Dispose();map.Dispose();file.Dispose();command.Dispose();answer.Dispose();audio.Dispose();done.Dispose();
        }
    }
}
