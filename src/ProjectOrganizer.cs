using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace OtoRoom;

// Keep the lease in the profile so it also covers legacy songs on read-only
// media and never becomes part of a copied project. Multiple readers can edit.
internal static class RoomProjectLock
{
    internal static bool Tracks(string path)=>string.Equals(Path.GetExtension(path),".otoroom",StringComparison.OrdinalIgnoreCase);
    internal static FileStream Open(string file,bool exclusive)
    {
        string dir=Path.Combine(Studio.SettingsFolder,"ProjectLocks");
        Directory.CreateDirectory(dir);
        string id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToUpperInvariant())));
        try{
            return new(Path.Combine(dir,id+".lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,
                exclusive?FileShare.None:FileShare.ReadWrite,1,FileOptions.None);
        }catch(IOException ex)when(exclusive){
            throw new IOException("開いている曲は整理できません。ほかの曲に切り替えるか、編集画面を閉じてください。",ex);
        }
    }
}

internal sealed record RemovedProject(ProjectEntry Entry,Guid Ticket,bool WholeFolder,DateTimeOffset Removed)
{
    // Derive the bin location. Never accept a second, arbitrary source path
    // from projects.json. Moves stay on the original drive.
    internal string Parent=>WholeFolder?Directory.GetParent(Entry.Folder)!.FullName:Entry.Folder;
    internal string Bin=>Path.Combine(Parent,"OtoRoom ごみ箱");
    internal string Container=>Path.Combine(Bin,Ticket.ToString("N"));
    internal string Stored=>Path.Combine(Container,WholeFolder?Path.GetFileName(Entry.Folder):Entry.FileName);
    internal string StoredFile=>WholeFolder?Path.Combine(Stored,Entry.FileName):Stored;
    internal bool Valid()=>Ticket!=Guid.Empty&&Entry?.Valid()==true&&(!WholeFolder||
        Entry.Id!=Guid.Empty&&Directory.GetParent(Entry.Folder)!=null&&string.Equals(Path.GetFileName(Entry.Folder),Path.GetFileNameWithoutExtension(Entry.FileName),StringComparison.OrdinalIgnoreCase));
}

internal sealed partial class ProjectIndex
{
    internal static void Pin(ProjectEntry row,bool pinned)=>Change(index=>{
        int i=index.Find(row);index.Projects[i]=index.Projects[i] with{Pinned=pinned};
    });
    int Find(ProjectEntry row)
    {
        int i=Projects.FindIndex(p=>Equal(p.FullPath,row.FullPath)&&p.Id==row.Id);
        if(i<0)throw new IOException("プロジェクト一覧が変わりました。更新してからやり直してください。");
        return i;
    }
    static void CheckPath(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\?\")||path.StartsWith(@"\\.\")||
            !Equal(Path.GetFullPath(path),path))throw new InvalidDataException("作業フォルダーの場所を確認してください。");
        for(string? p=path;p!=null;p=Path.GetDirectoryName(p)){
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("リンクを含む場所は OtoRoom から移動できません。");
        }
    }
    // Verify ownership without loading waveforms, launching plug-ins, or
    // trusting a catalogue entry alone to designate a whole directory.
    sealed record WorkHeader(Guid Id,bool Backup=false);
    sealed record SongHeader(WorkHeader? WorkFolder);
    static void CheckIdentity(ProjectEntry row,string path)
    {
        CheckPath(path);
        if(!ProjectFolder.FileName(row.FileName)||!RoomProjectLock.Tracks(path)||!File.Exists(path))
            throw new IOException("プロジェクトファイルがありません。");
        if(row.Id==Guid.Empty)return;
        using var stream=File.OpenRead(path);
        bool archive=stream.ReadByte()=='P'&&stream.ReadByte()=='K';stream.Position=0;
        using var zip=archive?new ZipArchive(stream,ZipArchiveMode.Read):null;
        var meta=zip?.GetEntry("song.json");
        if(archive&&meta==null||(meta?.Length??stream.Length)>64*1024*1024)throw new InvalidDataException("プロジェクト形式を確認してください。");
        using var input=meta?.Open()??stream;
        if(JsonSerializer.Deserialize<SongHeader>(input)?.WorkFolder is not {Backup:false} folder||folder.Id!=row.Id)
            throw new InvalidDataException("別の曲に置き換わっています。もう一度開いて一覧を更新してください。");
    }
    static string Metadata(string folder)=>Path.Combine(folder,ProjectFolder.Settings,"プロジェクト.json");
    static JsonObject? OwnedMetadata(ProjectEntry row)
    {
        string path=Metadata(row.Folder);
        if(row.Id==Guid.Empty||!File.Exists(path))return null;
        CheckPath(path);
        if(new FileInfo(path).Length>16*1024*1024)return null;
        try{
            var meta=JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
            return meta!=null&&Guid.TryParse(meta["Id"]?.ToString(),out var id)&&id==row.Id&&
                Equal(meta["Project"]?.ToString()??"",row.FileName)?meta:null;
        }catch(JsonException){return null;}
    }
    static readonly HashSet<string> ManagedDirs=new(StringComparer.OrdinalIgnoreCase){
        ProjectFolder.Media,ProjectFolder.Voices,ProjectFolder.Output,ProjectFolder.Settings,ProjectFolder.Backup
    };
    internal static bool WholeProject(ProjectEntry row)
    {
        CheckIdentity(row,row.FullPath);
        if(row.Id==Guid.Empty||Directory.GetParent(row.Folder)==null||
           !Equal(Path.GetFileName(row.Folder),Path.GetFileNameWithoutExtension(row.FileName))||OwnedMetadata(row)==null)return false;
        foreach(string entry in Directory.EnumerateFileSystemEntries(row.Folder)){
            if(Equal(entry,row.FullPath))continue;
            if(!ManagedDirs.Contains(Path.GetFileName(entry))||!Directory.Exists(entry)||
               (File.GetAttributes(entry)&FileAttributes.ReparsePoint)!=0)return false;
        }
        return true;
    }
    // File moves never overwrite an existing destination. Roll back earlier
    // steps if a later rename or the atomic catalogue write fails.
    sealed class Moves
    {
        readonly Stack<Action> undo=new();
        internal void PrepareDirectory(string path)
        {
            if(!Directory.Exists(path)){
                Directory.CreateDirectory(path);
                undo.Push(()=>TryRemoveEmpty(path));
            }
            CheckPath(path);
        }
        internal void Move(string from,string to,bool directory)
        {
            if(File.Exists(to)||Directory.Exists(to))throw new IOException("移動先に同じ名前があります。上書きはできません。");
            if(directory){Directory.Move(from,to);undo.Push(()=>Directory.Move(to,from));}
            else{File.Move(from,to);undo.Push(()=>File.Move(to,from));}
        }
        internal void Rewrite(string path,JsonObject meta,string file)
        {
            var before=File.ReadAllBytes(path);meta["Project"]=file;
            Atomic(path,temp=>File.WriteAllText(temp,meta.ToJsonString(Format)));
            undo.Push(()=>Atomic(path,temp=>File.WriteAllBytes(temp,before)));
        }
        internal void Cancel()
        {
            while(undo.TryPop(out var rollback))rollback();
        }
    }
    static void TryRemoveEmpty(string path)
    {
        try{Directory.Delete(path,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void EditEntry(ProjectEntry row,bool folder,Action<ProjectIndex,int,Moves> action)
    {
        using var lease=RoomProjectLock.Open(row.FullPath,true);
        var moves=new Moves();
        Change(index=>{
            int i=index.Find(row);
            bool whole=WholeProject(row);
            if(folder&&(!whole||index.Projects.Any(p=>!Equal(row.FullPath,p.FullPath)&&
                p.FullPath.StartsWith(row.Folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))))
                throw new IOException("フォルダー内の内容が変わったか、別のプロジェクトがあります。一覧を更新してください。");
            action(index,i,moves);
        },moves.Cancel);
    }
    internal static void Rename(ProjectEntry row,string name,bool folder)
    {
        string target=Path.GetFileName(ProjectFolder.Location(row.Folder,name,false));
        if(Equal(target,row.FileName))return;
        EditEntry(row,folder,(index,i,moves)=>{
            var prior=index.Projects[i];
            var metadata=OwnedMetadata(row);
            string next=folder?Path.Combine(Directory.GetParent(row.Folder)!.FullName,name):row.Folder;
            var updated=prior with{Name=name,FileName=target,Folder=next};
            if(index.Projects.Any(p=>Equal(p.FullPath,updated.FullPath)))throw new IOException("移動先が既に一覧にあります。");
            if(folder)moves.Move(row.Folder,next,true);
            moves.Move(Path.Combine(next,row.FileName),updated.FullPath,false);
            if(metadata!=null)moves.Rewrite(Metadata(next),metadata,target);
            index.Projects[i]=updated;
        });
    }
    internal static void MoveFolder(ProjectEntry row,string parent)
    {
        parent=Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));CheckPath(parent);
        if(!Directory.Exists(parent)||!Equal(Path.GetPathRoot(parent)!,Path.GetPathRoot(row.Folder)!))
            throw new IOException("同じドライブの親フォルダーを選んでください。別のドライブには「名前を付けて保存」を使えます。");
        if(Equal(row.Folder,parent)||parent.StartsWith(row.Folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("元のフォルダーの外を選んでください。");
        string next=Path.Combine(parent,Path.GetFileName(row.Folder));
        EditEntry(row,true,(index,i,moves)=>{
            var updated=index.Projects[i] with{Folder=next};
            if(index.Projects.Any(p=>Equal(p.FullPath,updated.FullPath)))throw new IOException("移動先が既に一覧にあります。");
            moves.Move(row.Folder,next,true);index.Projects[i]=updated;
        });
    }
    internal static void Discard(ProjectEntry row,bool folder)
    {
        EditEntry(row,folder,(index,i,moves)=>{
            var removed=new RemovedProject(index.Projects[i],Guid.NewGuid(),folder,DateTimeOffset.Now);
            if(Equal(row.Folder,removed.Bin))throw new IOException("この場所にはごみ箱を作成できません。");
            moves.PrepareDirectory(removed.Bin);
            moves.PrepareDirectory(removed.Container);
            moves.Move(folder?row.Folder:row.FullPath,removed.Stored,folder);
            index.Projects.RemoveAt(i);index.Trash.Insert(0,removed);
        });
    }
    internal static void Restore(RemovedProject removed)
    {
        var row=removed.Entry;
        using var lease=RoomProjectLock.Open(removed.StoredFile,true);
        using var target=RoomProjectLock.Open(row.FullPath,true);
        var moves=new Moves();
        Change(index=>{
            if(!index.Trash.Remove(removed))throw new IOException("ごみ箱を更新してください。");
            CheckIdentity(row,removed.StoredFile);
            string dest=removed.WholeFolder?row.Folder:row.FullPath;
            if(index.Projects.Any(p=>Equal(p.FullPath,row.FullPath)))throw new IOException("元の場所が既に一覧にあります。");
            moves.Move(removed.Stored,dest,removed.WholeFolder);
            index.Projects.Add(row);
        },moves.Cancel);
        // Remove only the now-empty ticket directory. Never recurse.
        TryRemoveEmpty(removed.Container);
    }
    internal static void Forget(RemovedProject removed)=>Change(index=>{
        if(File.Exists(removed.StoredFile)||Directory.Exists(removed.Stored))throw new IOException("ごみ箱にファイルが残っています。");
        index.Trash.Remove(removed);
    });
}
