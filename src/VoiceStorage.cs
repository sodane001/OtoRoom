using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace OtoRoom;

// External banks are copied once per digest. Projects only contain a singer ID.
// Loading does not execute install scripts or depend on any UTAU installation.
public static class VoiceStorage
{
    public static string Root=>Path.Combine(Studio.SettingsFolder,"Voices");
    const int MaxEntries=100000;
    const long MaxBytes=2L*1024*1024*1024;
    const int MaxWave=64*1024*1024;
    sealed record Part(string Path,long Size,Func<Stream> Open);
    public static bool Accepts(string path)=>Directory.Exists(path)||Path.GetExtension(path).ToLowerInvariant() is ".wav" or ".zip" or ".uar"
        ||Path.GetFileName(path).ToLowerInvariant() is "character.txt" or "oto.ini";
    static bool Keep(string name)=>Path.GetFileName(name).ToLowerInvariant() is "character.txt" or "oto.ini" or "prefix.map"
        ||Path.GetExtension(name).ToLowerInvariant() is ".wav" or ".frq" or ".txt" or ".bmp" or ".jpg" or ".jpeg" or ".png";
    static bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static string SafeRelative(string path)
    {
        var names=path.Replace('/','\\').Split('\\').Where(n=>n!=".").ToArray();
        if(path.Length>1500||names.Length is 0 or >16||names.Any(n=>n.Length is 0 or >255||n.EndsWith('.')||n.EndsWith(' ')||
            n.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Regex.IsMatch(n,@"^(CON|PRN|AUX|NUL|COM[¹²³0-9]|LPT[¹²³0-9]) *(?:\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)))
            throw new InvalidDataException("音源の中に使用できないパスがあります。");
        return string.Join('\\',names);
    }
    static bool Inside(string parent,string path)=>path.StartsWith(Path.TrimEndingDirectorySeparator(parent)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    static string FolderOf(string path)
    {
        if(Directory.Exists(path))return Path.TrimEndingDirectorySeparator(path);
        string dir=Path.GetDirectoryName(path)!;
        if(Same(Path.GetFileName(path),"oto.ini")){
            string? p=dir;
            for(int i=0;i<4&&p!=null;i++,p=Path.GetDirectoryName(p))
                if(File.Exists(Path.Combine(p,"character.txt")))return p;
        }
        return dir;
    }
    public static VoiceBank Import(string path,bool prefer=false,CancellationToken cancel=default,IProgress<(int done,int total)>? progress=null)
    {
        cancel.ThrowIfCancellationRequested();
        path=Path.GetFullPath(path);
        if(!File.Exists(path)&&!Directory.Exists(path))throw new FileNotFoundException("読み込む音源が見つかりません。",path);
        if(!Accepts(path))throw new InvalidDataException("UTAU の音源フォルダー、ZIP、UAR、character.txt、oto.ini または WAV を選択してください。");
        string ext=Directory.Exists(path)?"":Path.GetExtension(path).ToLowerInvariant();
        if(ext is ".zip" or ".uar"){
            try{
                using var stream=File.OpenRead(path);
                using var zip=new ZipArchive(stream,ZipArchiveMode.Read,false,Kana.Japanese);
                if(zip.Entries.Count>MaxEntries)throw new InvalidDataException("音源のファイル数が 10 万件を超えています。");
                var parts=new List<Part>();
                foreach(var entry in zip.Entries){
                    cancel.ThrowIfCancellationRequested();
                    if((entry.ExternalAttributes&0x400)!=0||((entry.ExternalAttributes>>16)&0xf000)==0xa000)
                        throw new InvalidDataException("リンクを含む音源は展開できません。");
                    if(entry.FullName is "./" or ".\\")continue;
                    string name=SafeRelative(entry.FullName.TrimEnd('/','\\'));
                    if(entry.Name.Length==0||name.StartsWith("__MACOSX\\",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(name).StartsWith("._")||!Keep(name))continue;
                    parts.Add(new(name,entry.Length,entry.Open));
                }
                return Store(parts,Path.GetFileNameWithoutExtension(path),null,prefer,cancel,progress);
            }catch(InvalidDataException ex){throw new InvalidDataException("ZIP 形式の音源を読み込めません。展開済みのフォルダーからも読み込めます。\n"+ex.Message,ex);}
        }
        if(ext==".wav"){
            string name=Path.GetFileNameWithoutExtension(path);
            Part Meta(string file,string text){
                var bytes=Encoding.UTF8.GetBytes(text);
                return new(file,bytes.Length,()=>new MemoryStream(bytes,false));
            }
            // A one-sample bank works with the default lyric and with the file name.
            string alias=name.Length<=128&&!name.Contains(',')&&name!="あ"?"sample.wav="+name+",0,55,0,38,8\n":"";
            return Store([new("sample.wav",new FileInfo(path).Length,()=>File.OpenRead(path)),Meta("character.txt","name="+name+"\n"),
                Meta("oto.ini","sample.wav=あ,0,55,0,38,8\n"+alias)],name,null,prefer,cancel,progress);
        }
        string root=FolderOf(path);
        if(Directory.GetParent(root)==null||Same(root,Root)||Inside(root,Root)||File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("個別の音源フォルダーを選択してください。");
        var files=Collect(root,cancel);
        return Store(files,Path.GetFileName(root),root,prefer,cancel,progress);
    }
    static List<Part> Collect(string root,CancellationToken cancel)
    {
        var files=new List<Part>();
        var options=new EnumerationOptions{RecurseSubdirectories=true,MaxRecursionDepth=12,IgnoreInaccessible=false,
            AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System};
        foreach(string file in Directory.EnumerateFiles(root,"*",options)){
            cancel.ThrowIfCancellationRequested();
            if(!Keep(file))continue;
            if(files.Count>=MaxEntries)throw new InvalidDataException("音源のファイル数が 10 万件を超えています。");
            files.Add(new(SafeRelative(Path.GetRelativePath(root,file)),new FileInfo(file).Length,()=>File.OpenRead(file)));
        }
        return files;
    }
    static int CheckParts(List<Part> parts)
    {
        long total=0;
        int waves=0;
        var distinct=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in parts){
            if(!distinct.Add(f.Path))throw new InvalidDataException("重複したファイル名があります。　"+f.Path);
            if(f.Path.Count(c=>c=='\\')>8)throw new InvalidDataException("音源内のフォルダーは 8 階層までです。");
            bool wave=Same(Path.GetExtension(f.Path),".wav");
            if(wave&&++waves>50000)throw new InvalidDataException("原音は 5 万個までです。");
            if(f.Size<0||f.Size>(wave?MaxWave:32*1024*1024))throw new InvalidDataException("ファイルが大きすぎます。　"+f.Path);
            if((total+=f.Size)>MaxBytes)throw new InvalidDataException("音源の展開サイズは 2 GB までです。");
        }
        if(waves==0)throw new InvalidDataException("character.txt と同じフォルダー内に WAV がありません。");
        return waves;
    }
    static string CopyParts(List<Part> parts,string stage,byte[] buffer,CancellationToken cancel,IProgress<(int done,int total)>? progress)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int index=0;
        foreach(var f in parts.OrderBy(f=>f.Path,StringComparer.Ordinal)){
            cancel.ThrowIfCancellationRequested();
            string output=Path.GetFullPath(f.Path,stage);
            if(!Inside(stage,output))throw new InvalidDataException("音源内のファイル名が不正です。");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            hash.AppendData(Encoding.UTF8.GetBytes(f.Path+"\0"));
            hash.AppendData(BitConverter.GetBytes(f.Size));
            using(var input=f.Open())
            using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                long left=f.Size;
                while(left>0){
                    cancel.ThrowIfCancellationRequested();
                    int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,left));
                    if(n==0)throw new InvalidDataException("ファイルが途中で切れています。　"+f.Path);
                    file.Write(buffer,0,n);hash.AppendData(buffer,0,n);left-=n;
                }
                if(input.ReadByte()!=-1)throw new InvalidDataException("ファイルのサイズが一致しません。　"+f.Path);
            }
            if(Same(Path.GetExtension(output),".wav")){
                try{AudioAsset.CheckVoiceWave(output);}
                catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or FormatException or NotSupportedException){
                    throw new InvalidDataException("WAV を確認してください。　"+f.Path+"\n"+e.Message,e);
                }
            }
            if(++index%20==0||index==parts.Count)progress?.Report((index,parts.Count));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // Project copies stay independent of the application voice catalogue.
    internal static (BankFile Entry,VoiceBank Bank) CopyToProject(VoiceBank source,string root,CancellationToken cancel)
    {
        var voice=source.Ref;
        string from=Path.GetFullPath(voice.Folder);
        if(Inside(from,root)||Same(from,root)||File.GetAttributes(from).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("音源フォルダーの中に作業フォルダーを置くことはできません。");
        var parts=Collect(from,cancel);
        int waves=CheckParts(parts);
        string stage=Path.Combine(root,".import-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try{
            var buffer=new byte[128*1024];
            string digest=CopyParts(parts,stage,buffer,cancel,null);
            if(voice.Stored&&!Same(voice.Digest,digest))throw new InvalidDataException($"「{voice.Name}」の原音が登録時と異なります。音源を確認してください。");
            string name=ProjectFolder.Stem(voice.Name,46)+"-"+digest[..12];
            string target=Path.Combine(root,name);
            bool reuse=Directory.Exists(target)&&Matches(target,parts,digest,buffer,cancel);
            if(!reuse&&(File.Exists(target)||Directory.Exists(target))){
                name+="-"+Guid.NewGuid().ToString("N")[..10];
                target=Path.Combine(root,name);
            }
            var bank=VoiceBank.Open(stage,cancel,voice.Name);
            var entry=new BankFile(voice.Id,voice.Name,name,digest,waves,bank.Count);
            bank.Relocate(target);bank.Identify(entry.At(target));
            cancel.ThrowIfCancellationRequested();
            if(!reuse)Directory.Move(stage,target);
            return (entry,bank);
        }finally{
            if(Inside(Path.GetFullPath(root),stage)&&Directory.Exists(stage))Directory.Delete(stage,true);
        }
    }
    internal static VoiceBank OpenProjectBank(BankFile entry,string folder,CancellationToken cancel)
    {
        var parts=Collect(folder,cancel);
        if(CheckParts(parts)!=entry.Waves||!Matches(folder,parts,entry.Hash,new byte[128*1024],cancel))
            throw new InvalidDataException("作業フォルダーの音源が保存時と異なります。");
        return VoiceBank.Open(folder,cancel).Identify(entry.At(folder));
    }

    // A re-import repairs missing or altered samples by creating another private
    // copy. A directory the user has changed is left intact.
    static bool Matches(string folder,List<Part> parts,string digest,byte[] buffer,CancellationToken cancel)
    {
        try{
            if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))return false;
            var options=new EnumerationOptions{RecurseSubdirectories=true,MaxRecursionDepth=8,IgnoreInaccessible=false,
                AttributesToSkip=FileAttributes.ReparsePoint};
            var existing=Directory.EnumerateFiles(folder,"*",options).Take(parts.Count+1)
                .Select(p=>Path.GetRelativePath(folder,p)).ToHashSet(StringComparer.Ordinal);
            if(existing.Count!=parts.Count)return false;
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach(var part in parts.OrderBy(p=>p.Path,StringComparer.Ordinal)){
                if(!existing.Contains(part.Path))return false;
                using var file=File.OpenRead(Path.Combine(folder,part.Path));
                if(file.Length!=part.Size)return false;
                hash.AppendData(Encoding.UTF8.GetBytes(part.Path+"\0"));
                hash.AppendData(BitConverter.GetBytes(part.Size));
                int n;
                while((n=file.Read(buffer))>0){cancel.ThrowIfCancellationRequested();hash.AppendData(buffer,0,n);}
            }
            return Convert.ToHexString(hash.GetHashAndReset())==digest;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return false;}
    }
    static VoiceBank Store(List<Part> parts,string name,string? source,bool prefer,CancellationToken cancel,IProgress<(int done,int total)>? progress)
    {
        if(!parts.Any(f=>Same(Path.GetExtension(f.Path),".wav")))throw new InvalidDataException("歌声の WAV が見つかりません。音源のフォルダーを確認してください。");
        // Trim archive wrappers but retain every sub-bank beneath character.txt.
        var roots=parts.Where(f=>Same(Path.GetFileName(f.Path),"character.txt")).Select(f=>Path.GetDirectoryName(f.Path)!).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r=>r.Length).ToArray();
        string prefix=roots.FirstOrDefault()??"";
        if(prefix!=""&&roots.Skip(1).Any(r=>!Inside(prefix,r)))
            throw new InvalidDataException("複数の音源が入っています。展開して使いたい音源のフォルダーを 1 つ選んでください。");
        if(roots.Length==0&&source==null){
            var samples=parts.Where(f=>Same(Path.GetExtension(f.Path),".wav")||Same(Path.GetFileName(f.Path),"oto.ini")).ToArray();
            prefix=Path.GetDirectoryName(samples[0].Path)!;
            while(prefix!=""&&samples.Any(p=>!Inside(prefix,p.Path)))prefix=Path.GetDirectoryName(prefix)!;
        }
        if(prefix!=""){
            name=Path.GetFileName(prefix);
            source=source==null?null:Path.Combine(source,prefix);
            parts=parts.Where(f=>Inside(prefix,f.Path)).Select(f=>f with{Path=f.Path[(prefix.Length+1)..]}).ToList();
        }
        if(!parts.Any(p=>Same(Path.GetFileName(p.Path),"oto.ini")||Same(Path.GetFileName(p.Path),"character.txt")))
            parts.RemoveAll(p=>!Same(Path.GetExtension(p.Path),".wav"));
        int waves=CheckParts(parts);
        Directory.CreateDirectory(Root);
        string stage=Path.GetFullPath(Path.Combine(Root,".import-"+Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(stage);
        try{
            byte[] buffer=new byte[128*1024];
            string digest=CopyParts(parts,stage,buffer,cancel,progress);
            string root=Path.GetFullPath(Root);
            string target=Path.Combine(root,digest);
            string? earlier=VoiceLibrary.All.FirstOrDefault(v=>v.Digest==digest)?.Folder;
            if(earlier!=null&&Same(Path.GetDirectoryName(earlier)??"",root)&&Path.GetFileName(earlier).StartsWith(digest,StringComparison.Ordinal))
                target=earlier;
            var bank=VoiceBank.Open(stage,cancel,name);
            bool reuse=Directory.Exists(target)&&Matches(target,parts,digest,buffer,cancel);
            if(!reuse&&(Directory.Exists(target)||File.Exists(target)))target=Path.Combine(root,digest+"-"+Guid.NewGuid().ToString("N"));
            bank.Relocate(target);
            cancel.ThrowIfCancellationRequested();
            VoiceLibrary.SaveCopy(bank,digest,source,prefer,()=>{
                cancel.ThrowIfCancellationRequested();
                if(!reuse)Directory.Move(stage,target);
            });
            return bank;
        }finally{
            if(Inside(Path.GetFullPath(Root),stage)&&Directory.Exists(stage))Directory.Delete(stage,true);
        }
    }
}
