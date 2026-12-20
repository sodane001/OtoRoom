using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace OtoRoom;

internal sealed record InstalledPlugin(RoomPlugin Package,bool Enabled,string Fingerprint);
internal sealed record PluginList(InstalledPlugin[] Installed,string[] Warnings)
{
    internal IEnumerable<RoomPlugin> Active=>Installed.Where(p=>p.Enabled).Select(p=>p.Package);
}
internal sealed record PluginImport(RoomPlugin Package,byte[] Content)
{
    internal InstalledPlugin Snapshot(bool enabled)=>new(Package,enabled,Convert.ToHexString(SHA256.HashData(Content)));
}

internal static class PluginStore
{
    internal static string Root=>Path.Combine(Studio.SettingsFolder,"Plugins");
    internal const int MaxBytes=256*1024,MaxCount=64;
    internal static string Location(string id,bool enabled=true)
    {
        RoomPlugin.Require(RoomPlugin.Key(id),"不正なプラグイン ID です。");
        return Path.Combine(Root,"pack."+id+RoomPlugin.Extension+(enabled?"":".disabled"));
    }
    static readonly JsonSerializerOptions Json=new(){
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,AllowDuplicateProperties=false,MaxDepth=16
    };
    static PluginImport Parse(string path)
    {
        using var stream=File.OpenRead(path);
        RoomPlugin.Require(stream.Length is >0 and <=MaxBytes,"プラグインは空でない 256 KiB 以内の UTF-8 JSON にしてください。");
        var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
        try{
            var data=bytes.AsSpan();
            if(data.StartsWith("\uFEFF"u8))data=data[3..];
            // Optional values must be omitted. No v1 field accepts explicit null,
            // even where the host uses nullable backing fields for defaults.
            var reader=new Utf8JsonReader(data,new JsonReaderOptions{MaxDepth=Json.MaxDepth});
            while(reader.Read())RoomPlugin.Require(reader.TokenType!=JsonTokenType.Null,"null は使えません。任意の項目は省略してください。");
            var package=JsonSerializer.Deserialize<RoomPlugin>(data,Json)??throw new InvalidDataException("プラグインの内容がありません。");
            package.Validate();
            return new(package,bytes);
        }catch(JsonException ex){
            throw new InvalidDataException($"JSON の {ex.LineNumber+1} 行目付近を確認してください。　{ex.Path}\n{ex.Message}",ex);
        }
    }
    internal static PluginImport Read(string path)
    {
        RoomPlugin.Require(RoomPlugin.IsFile(path),"拡張子が .otoroomp のファイルを選択してください。");
        return Parse(path);
    }
    static void NoLink(string path)
    {
        try{
            RoomPlugin.Require(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint),"プラグイン保管場所のリンクは使用できません。");
        }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
    }
    static bool Expected(Exception e)=>e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
    internal static PluginList Load()
    {
        List<InstalledPlugin> installed=[];List<string> warnings=[];int skipped=0;
        if(!Directory.Exists(Root))return new([],[]);
        try{
            NoLink(Root);
            HashSet<string> seen=[];
            foreach(string path in Directory.EnumerateFiles(Root,"pack.*").Where(p=>RoomPlugin.IsFile(p)||p.EndsWith(".otoroomp.disabled",StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)){
                if(installed.Count>=MaxCount){warnings.Add($"読み込めるプラグインは {MaxCount} 件までです。");break;}
                try{
                    NoLink(path);
                    var import=Parse(path);var package=import.Package;bool enabled=RoomPlugin.IsFile(path);
                    RoomPlugin.Require(path.Equals(Location(package.Id,enabled),StringComparison.OrdinalIgnoreCase)&&seen.Add(package.Id),
                        "ファイル名と ID が一致しないか、ID が重複しています。");
                    installed.Add(import.Snapshot(enabled));
                }catch(Exception e)when(Expected(e)){
                    // Bad files must never prevent later valid entries from loading.
                    if(warnings.Count<MaxCount)warnings.Add(Path.GetFileName(path)+"　"+e.Message);
                    else skipped++;
                }
            }
        }catch(Exception e)when(Expected(e)){warnings.Add(e.Message);}
        if(skipped>0)warnings.Add($"ほか {skipped} 件のファイルを読み込めませんでした。");
        return new(installed.ToArray(),warnings.ToArray());
    }
    static FileStream Lock()
    {
        Directory.CreateDirectory(Root);NoLink(Root);
        return new(Path.Combine(Root,".edit.lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
    }
    internal static InstalledPlugin? Find(string id)
    {
        NoLink(Root);
        InstalledPlugin? result=null;
        foreach(bool enabled in new[]{true,false}){
            var path=Location(id,enabled);NoLink(path);
            if(!File.Exists(path))continue;
            var import=Parse(path);
            RoomPlugin.Require(import.Package.Id==id,"保存済みプラグインの ID が一致しません。");
            RoomPlugin.Require(result==null,"保存済みプラグインの ID が重複しています。保管場所を確認してください。");
            result=import.Snapshot(enabled);
        }
        return result;
    }
    // A second process can change the registered copy while a confirmation
    // dialog is open. The version string alone is not a content identifier.
    static void Verify(InstalledPlugin? current,InstalledPlugin? approved)
    {
        if(current?.Fingerprint!=approved?.Fingerprint||current?.Enabled!=approved?.Enabled)
            throw new IOException("登録内容が変わりました。再読み込みしてから、もう一度確認してください。");
    }
    internal static bool Install(PluginImport import,InstalledPlugin? previous=null,bool shellOpen=false)
    {
        using var guard=Lock();
        string id=import.Package.Id;
        var old=Find(id);
        Verify(old,previous);
        if(old==null&&Load().Installed.Length>=MaxCount)throw new IOException($"プラグインは {MaxCount} 件までです。");
        // Use the exact bytes shown for confirmation. An update preserves disabled state.
        string path=Location(id,old?.Enabled??true);
        Atomic(path,tmp=>File.WriteAllBytes(tmp,import.Content));
        return PluginChanges.Notify(shellOpen);
    }
    internal static void Change(InstalledPlugin selected,bool remove)
    {
        using var guard=Lock();
        string id=selected.Package.Id;
        Verify(Find(id),selected);
        string path=Location(id,selected.Enabled);
        string dest=Location(id,!selected.Enabled);
        if(remove)File.Delete(path);
        else File.Move(path,dest,false);
        PluginChanges.Notify(false);
    }
}
