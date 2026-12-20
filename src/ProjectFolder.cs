using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OtoRoom;

// Only file names and content digests are stored. Paths always start at the
// directory containing the song. Moving a project never rewrites a voice ID.
internal sealed record SourceFile(string Name,string Hash);
internal sealed record BankFile(string Id,string Name,string DirectoryName,string Hash,int Waves,int Aliases)
{
    internal VoiceRef At(string folder)=>new(Id,Name,folder){Digest=Hash,Waves=Waves,AliasCount=Aliases};
}
internal sealed record ProjectData(Guid Id,SourceFile[] Sources,BankFile[] Singers,bool Backup=false);

public sealed partial class MusicItem
{
    [JsonIgnore] internal VoiceBank? ProjectVoice;
    internal VoiceBank? ResolveVoice()=>ProjectVoice?.Ref.Id==Singer?ProjectVoice:VoiceLibrary.Get(Singer);
}

public sealed partial class Song
{
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    internal ProjectData? WorkFolder {get;set;}
    [JsonIgnore] internal ProjectFolder? LoadedFrom {get;private set;}
    [JsonIgnore] internal bool IsBackup {get;private set;}
    internal void AttachProject(string file,CancellationToken token)
    {
        if(WorkFolder==null)return;
        IsBackup=WorkFolder.Backup||Path.GetFileName(file)==ProjectFolder.Previous&&Path.GetFileName(Path.GetDirectoryName(file))==ProjectFolder.Backup;
        LoadedFrom=ProjectFolder.Read(file,WorkFolder,token);
        LoadedFrom.Bind(this);
        WorkFolder=null;
    }
}

internal sealed partial class ProjectFolder
{
    internal const string Media="素材",Sound="音声",Midi="MIDI",SongFiles="歌声",Voices="音源",Banks="UTAU",Output="書き出し",Backup="バックアップ",Settings="設定";
    internal const string Recovery="自動保存.otoroom",Previous="前回の保存.otoroom",Layout="レイアウト.json",View="編集設定.json";
    readonly object gate=new();
    readonly List<SourceFile> sources=[];
    readonly Dictionary<string,(BankFile Entry,VoiceBank Bank)> banks=[];
    readonly HashSet<string> verified=[];
    readonly List<string> warnings=[];
    internal string? Warning=>warnings.Count==0?null:string.Join("　",warnings.Distinct().Take(3));
    internal string Root {get;}
    internal string FilePath {get;}
    internal string Name=>Path.GetFileNameWithoutExtension(FilePath);
    internal Guid Id {get;}
    internal string ExportDirectory=>DirectoryIn(true,Output);
    internal string SourceRoot=>DirectoryIn(true,Media);
    internal string BankRoot=>DirectoryIn(true,Voices,Banks);
    internal string Setting(string name,bool create=true)=>Leaf(DirectoryIn(create,Settings),name);
    internal string BackupFile(string name,bool create=false)=>Leaf(DirectoryIn(create,Backup),name);
    internal IReadOnlyList<SourceFile> Sources {get{lock(gate)return sources.ToArray();}}
    internal VoiceBank? Local(string id){lock(gate)return banks.GetValueOrDefault(id).Bank;}
    internal VoiceRef[] LocalVoices {get{lock(gate)return banks.Values.Select(v=>v.Bank.Ref).ToArray();}}
    internal void Bind(Song song)
    {
        lock(gate)foreach(var m in song.Tracks.SelectMany(t=>t.Items))
            m.ProjectVoice=m.Vocal?banks.GetValueOrDefault(m.Singer).Bank:null;
    }
    ProjectFolder(string file,Guid id)
    {
        FilePath=Path.GetFullPath(file);Root=Path.GetDirectoryName(FilePath)!;Id=id;
    }
    static bool Equal(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static bool Digest(string? s)=>s is {Length:64}&&s.All(char.IsAsciiHexDigit);
    static bool Device(string s)=>Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool FileName(string? s)=>s is {Length:>0 and <=240}&&s==s.Trim()&&!s.EndsWith('.')&&!Device(s)&&s.IndexOfAny(Path.GetInvalidFileNameChars())<0;
    internal static string Stem(string name,int limit=110)
    {
        string s=new(name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).ToArray());
        if(s.Length>limit)s=s[..(char.IsHighSurrogate(s[limit-1])?limit-1:limit)];
        s=s.Trim().TrimEnd('.').TrimEnd();
        return FileName(s)?s:"素材";
    }
    internal static string Location(string parent,string name,bool child)
    {
        if(!FileName(name)||name.Length>100||name.EndsWith(".otoroom",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("プロジェクト名は拡張子なしで 1〜100 文字です。末尾の空白や「\\ / : * ? \" < > |」は使えません。");
        if(string.IsNullOrWhiteSpace(parent)||!Path.IsPathFullyQualified(parent)||parent.StartsWith(@"\\?\")||parent.StartsWith(@"\\.\"))
            throw new InvalidDataException("作業フォルダーの場所を指定してください。");
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(child?Path.Combine(parent,name):parent));
        if(Directory.GetParent(root)==null)throw new InvalidDataException("ドライブ直下を作業フォルダーにはできません。");
        return Path.Combine(root,name+".otoroom");
    }
    internal static string? Find(string root)
    {
        if(!Directory.Exists(root))return null;
        var files=Directory.EnumerateFiles(root,"*.otoroom",SearchOption.TopDirectoryOnly)
            .Where(p=>Equal(Path.GetExtension(p),".otoroom")).Take(2).ToArray();
        if(files.Length==1)return files[0];
        string same=Path.Combine(root,Path.GetFileName(Path.TrimEndingDirectorySeparator(root))+".otoroom");
        return File.Exists(same)?same:null;
    }
    static void NoLink(string path)
    {
        try{
            if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("作業フォルダーの中のリンクは使用できません。　"+Path.GetFileName(path));
        }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
    }
    static string Leaf(string root,string name)
    {
        if(!FileName(name))throw new InvalidDataException("プロジェクト内のファイル名が不正です。");
        string file=Path.Combine(root,name);NoLink(file);return file;
    }
    string DirectoryIn(bool create,params string[] names)
    {
        string dir=Root;
        foreach(var name in names){
            dir=Leaf(dir,name);
            if(create)Directory.CreateDirectory(dir);
        }
        return dir;
    }
    internal static string Kind(string name)=>Path.GetExtension(name).ToLowerInvariant() switch{
        ".mp3" or ".wav"=>Sound,".mid" or ".midi"=>Midi,".ust" or ".vpr" or ".vprx"=>SongFiles,
        _=>throw new InvalidDataException("対応していない素材です。")
    };
    string SourcePath(string name,bool create=false)=>Leaf(DirectoryIn(create,Media,Kind(name)),name);

    static ProjectFolder ReadData(string file,ProjectData info)
    {
        if(info.Id==Guid.Empty||info.Sources is not {Length:<=100000}||info.Singers is not {Length:<=1024})
            throw new InvalidDataException("プロジェクトの管理情報が壊れています。");
        var result=new ProjectFolder(file,info.Id);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in info.Sources){
            if(f==null||!FileName(f.Name)||!Digest(f.Hash)||!seen.Add(f.Name))throw new InvalidDataException("素材の管理情報が壊れています。");
            Kind(f.Name);result.sources.Add(f);
        }
        return result;
    }
    internal static ProjectFolder Read(string file,ProjectData info,CancellationToken token)
    {
        // A backup may look up the sibling voice directory, but opening one
        // directly never redirects Save to the original project.
        string path=Path.GetFullPath(file);
        if((info.Backup||Equal(Path.GetFileName(path),Previous))&&Equal(Path.GetFileName(Path.GetDirectoryName(path)),Backup)){
            string parent=Directory.GetParent(Path.GetDirectoryName(path)!)!.FullName;
            path=Path.Combine(parent,Path.GetFileName(path));
        }
        var result=ReadData(path,info);result.stamp=result.Stamp();
        var seen=new HashSet<string>();
        foreach(var v in info.Singers){
            token.ThrowIfCancellationRequested();
            if(v==null||!FileName(v.DirectoryName)||!Digest(v.Hash)||v.Name is not {Length:>0 and <=128}||
               v.Id is not {Length:>0 and <=150}||v.Id==VoiceLibrary.Demo||!seen.Add(v.Id)||v.Waves is <1 or >50000)
                throw new InvalidDataException("歌声音源の管理情報が壊れています。");
            try{
                string folder=result.DirectoryIn(false,Voices,Banks,v.DirectoryName);
                var bank=VoiceStorage.OpenProjectBank(v,folder,token);
                result.banks.Add(v.Id,(v,bank));
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException){
                result.warnings.Add("「"+v.Name+"」の原音を確認できません。保存済み音源を確認してください。");
            }
        }
        return result;
    }
    // A restored song can reference banks and sources that weren't present
    // at the last manual save. Keep its inventory and write to the main file
    // with the original timestamp guard.
    internal ProjectFolder RestoreTo(ProjectFolder target)
    {
        if(Id!=target.Id||!Equal(Root,target.Root))
            throw new InvalidDataException("別の曲のバックアップです。");
        var restored=new ProjectFolder(target.FilePath,Id){stamp=target.stamp};
        restored.sources.AddRange(sources);
        restored.warnings.AddRange(warnings);
        foreach(var pair in banks)restored.banks.Add(pair.Key,pair.Value);
        return restored;
    }
    internal static ProjectFolder Create(string file,Song song,ProjectFolder? copy=null,IEnumerable<string>? originals=null,CancellationToken token=default)
    {
        var target=new ProjectFolder(file,Guid.NewGuid());
        string root=target.Root;
        if(!Equal(Location(root,target.Name,false),target.FilePath))throw new InvalidDataException("プロジェクトの保存先が正しくありません。");
        if(copy!=null&&(Equal(copy.Root,root)||root.StartsWith(copy.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("元のプロジェクトの外に保存先を指定してください。");
        NoLink(root);
        bool existing=Directory.Exists(root);
        if(File.Exists(root)||existing&&Directory.EnumerateFileSystemEntries(root).Any())
            throw new IOException("このフォルダーには既にファイルがあります。空の場所か別のプロジェクト名を選んでください。");
        var parent=Directory.GetParent(root)!.FullName;
        Directory.CreateDirectory(parent);
        string stage=Path.Combine(existing?root:parent,".OtoRoom-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try{
            var draft=new ProjectFolder(Path.Combine(stage,Path.GetFileName(file)),target.Id);
            foreach(string kind in new[]{Sound,Midi,SongFiles})draft.DirectoryIn(true,Media,kind);
            draft.DirectoryIn(true,Voices,Banks);draft.DirectoryIn(true,Output);draft.DirectoryIn(true,Settings);draft.DirectoryIn(true,Backup);
            if(copy!=null)foreach(var source in copy.Sources){
                var path=copy.SourcePath(source.Name);
                if(File.Exists(path))draft.AddOriginal(path,token,source.Hash);
                else draft.warnings.Add(source.Name+" の元ファイルが見つかりません。");
            }
            if(originals!=null)foreach(string original in originals)
                if(File.Exists(original))draft.AddOriginal(original,token);
            draft.Write(song,false,token,true);
            token.ThrowIfCancellationRequested();
            if(existing){
                if(Directory.EnumerateFileSystemEntries(root).Any(p=>!Equal(p,stage)))
                    throw new IOException("作業フォルダーに別のファイルが追加されました。保存先を確認してください。");
                foreach(var dir in Directory.GetDirectories(stage))Directory.Move(dir,Path.Combine(root,Path.GetFileName(dir)));
                File.Move(draft.FilePath,target.FilePath,false);
            }else Directory.Move(stage,root);
            target.stamp=target.Stamp();
            target.sources.AddRange(draft.sources);target.warnings.AddRange(draft.warnings);
            foreach(var (id,(entry,bank)) in draft.banks){
                string dir=target.DirectoryIn(false,Voices,Banks,entry.DirectoryName);
                bank.Relocate(dir);bank.Identify(entry.At(dir));target.banks[id]=(entry,bank);
            }
            return target;
        }finally{
            if(Directory.Exists(stage)&&Equal(Path.GetDirectoryName(stage)!,existing?root:parent))Directory.Delete(stage,true);
        }
    }
}
