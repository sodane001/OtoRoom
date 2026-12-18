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
    [JsonIgnore] public bool Instrument=>Id.StartsWith("VST3i:");
    [JsonIgnore] public string Format=>Instrument||Id.StartsWith("VST3:")?"VST3":"VST2";
    public bool Valid()=>Id is {Length:>5 and <=256}&&(Instrument||Id.StartsWith("VST3:")||Id.StartsWith("VST2:"))
        &&Name is {Length:>0 and <=512}&&Vendor is {Length:<=512}&&State is {Length:<8388608};
    // Snapshots share immutable opaque state. A subsequent edit replaces the byte array.
    internal object Identity {get;set;}=new();
    public VstPatch Copy()=>new(){Id=Id,Name=Name,Vendor=Vendor,State=State};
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

public sealed class VstSession:IDisposable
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
    public bool Native {get;private set;}
    public bool EditorOpen=>Healthy&&map.ReadInt32(44)!=0;
    public IntPtr EditorHandle=>EditorOpen?new(map.ReadInt64(1088)):IntPtr.Zero;
    public int Revision=>disposed?0:map.ReadInt32(48);
    public int Latency=>disposed?0:map.ReadInt32(56);
    public int ProcessId=>process.Id;
    public VstControl[] Controls {get;private set;}=[];
    public int Bpm=120,Numerator=4,Denominator=4;
    public bool Offline;
    static EventWaitHandle Signal(string name)=>new(false,EventResetMode.AutoReset,name);
    VstSession()
    {
        string tag=@"Local\OtoRoomFX."+Guid.NewGuid().ToString("N");
        file=MemoryMappedFile.CreateNew(tag,EventsOffset+8+16*MaxEvents);
        map=file.CreateViewAccessor();
        map.Write(12,5);map.Write(24,Bpm);map.Write(28,Numerator);map.Write(32,Denominator);
        command=Signal(tag+".command");answer=Signal(tag+".answer");audio=Signal(tag+".audio");done=Signal(tag+".done");
        var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OtoRoom.VstHost.exe")){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=AppContext.BaseDirectory};
        info.ArgumentList.Add(tag);info.ArgumentList.Add(Environment.ProcessId.ToString());
        process=new Process{StartInfo=info};
    }
    bool started;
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
            if(Environment.TickCount64>=end)throw new TimeoutException("プラグインの応答がありません。");
        }
    }
    BinaryReader Request(int op,Action<BinaryWriter>? write=null,CancellationToken token=default)
    {
        lock(sync)
        {
            if(disposed||fault!=null)throw new IOException(fault??"VST ホストは停止中です。");
            using var memory=new MemoryStream();using var w=new BinaryWriter(memory);
            write?.Invoke(w);int size=(int)memory.Length;
            if(size>Capacity)throw new InvalidDataException("VST の設定データは 8 MB 未満にしてください。");
            if(size!=0)map.WriteArray(DataOffset,memory.GetBuffer(),0,size);
            map.Write(0,op);map.Write(4,0);map.Write(8,size);
            try{
                if(op==0)started=process.Start();
                else command.Set();
                Wait(op is 0 or 4?15000:3000,token);
            }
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
    public static VstSession Start(VstRegistration registration,VstPatch patch,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        string path=VstCatalog.Resolve(registration.Path);
        using var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(registration.Id!=patch.Id||registration.Hash!=VstCatalog.Fingerprint(file))
            throw new InvalidDataException("登録後に VST が変わりました。ファイルから再登録してください。");
        var client=new VstSession();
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
    public byte[] Snapshot(){using var r=Request(3);return Read(r);}
    public bool OpenEditor(bool show=true,CancellationToken token=default)
    {
        if(!Native)return false;
        using var r=Request(4,w=>w.Write(show?1:0),token);return Native=r.ReadInt32()!=0;
    }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    public void FocusEditor()
    {
        var window=EditorHandle;
        if(window!=0&&GetWindowThreadProcessId(window,out var pid)!=0&&pid==process.Id)SetForegroundWindow(window);
    }
    public void CloseEditor(){if(EditorOpen){using var r=Request(5);}}
    public void Reset()=>Interlocked.Increment(ref reset);
    public void ProcessBlock(float[] samples,int count,int frame,double mix)=>ProcessMidi(samples,count,frame,mix,[],0);
    internal void ProcessMidi(float[] samples,int count,int frame,double mix,MidiMessage[] events,int used)
    {
        if(disposed||fault!=null||count==0||mix<=0)return;
        if(count<0||count>wet.Length||count>samples.Length||count%2!=0)throw new ArgumentOutOfRangeException(nameof(count));
        try{
            map.WriteArray(AudioOffset,samples,0,count);
            map.Write(EventsOffset,used);
            if(used>0)map.WriteArray(EventsOffset+8,events,0,used);
            map.Write(16,count/2);map.Write(20,0);map.Write(24,Bpm);map.Write(28,Numerator);
            map.Write(32,Denominator);map.Write(36,frame);map.Write(40,reset);audio.Set();
            if(!done.WaitOne(Offline?5000:250)||map.ReadInt32(20)!=1)
                throw new IOException("プラグインが応答しないため、処理をバイパスしました。");
            map.ReadArray(AudioOffset,wet,0,count);
            for(int i=0;i<count;i++)if(!float.IsFinite(wet[i]))throw new IOException("VST の出力が不正です。");
            for(int i=0;i<count;i++)samples[i]=(float)Math.Clamp(samples[i]+(wet[i]-samples[i])*mix,-8,8);
        }
        catch(Exception e){fault=e.Message;if(Offline)throw;}
    }
    public void Dispose()
    {
        lock(sync)
        {
            if(disposed)return;
            disposed=true;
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
