using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace OtoRoom;

// Grants are issued by the desktop window. A song snapshot can change on
// Undo, so bind to the open project session, not the current Song reference.
internal sealed class AiAccess(Studio owner,bool write,AiArea? area):IDisposable
{
    readonly ProjectFolder? project=owner.Work;
    readonly string? path=owner.ProjectFile;
    readonly CancellationTokenSource lifetime=new();
    internal CancellationToken Token=>lifetime.Token;
    internal bool Write {get;private set;}=write;
    internal AiArea? Area {get;private set;}=area;
    internal void Check()
    {
        if(lifetime.IsCancellationRequested)throw new OperationCanceledException();
        if(owner.Access!=this||owner.Work!=project||owner.ProjectFile!=path||owner.Dispatcher.HasShutdownStarted)
            throw new InvalidOperationException("AI 連携が終了したか、プロジェクトが切り替わりました。");
    }
    internal void Configure(bool edit,AiArea? next)
    {
        Check();
        Write=edit;Area=next;
    }
    internal static string Error(Exception e)
    {
        if(e is OperationCanceledException)return "操作を中止しました。";
        if(e is IOException or UnauthorizedAccessException)return "ファイルを読み書きできません。作業領域とファイルを確認してください。";
        if(e is ArgumentException or InvalidOperationException or InvalidDataException&&e.Message.Length<512&&
            !e.Message.Contains('\\')&&!e.Message.Contains(":/"))return e.Message;
        return "操作を完了できません。対象と指定した値を確認してください。";
    }
    public void Dispose(){lifetime.Cancel();lifetime.Dispose();}
}

// AI clients send bare music file names, never directories. Pin the real
// directories across asynchronous imports/exports. Opening links themselves
// allows them to be rejected without following them outside the project.
internal sealed class AiArea
{
    readonly ProjectFolder project;
    readonly (uint Volume,ulong Index) identity,rootIdentity;
    internal string Folder {get;}
    internal bool ProjectRoot=>Folder==project.Root;
    internal AiArea(ProjectFolder? current,string folder)
    {
        project=current??throw new InvalidOperationException("ファイルを使うには、先に作業フォルダー付きのプロジェクトを保存してください。");
        if(!Path.IsPathFullyQualified(folder)||folder.StartsWith(@"\\")||project.Root.StartsWith(@"\\"))
            throw Outside();
        string relative=Path.GetRelativePath(project.Root,Path.GetFullPath(folder));
        if(Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(@"..\",StringComparison.Ordinal))throw Outside();
        Folder=relative=="."?project.Root:Path.TrimEndingDirectorySeparator(Path.GetFullPath(relative,project.Root));
        using var held=new Lease(this);
        identity=held.Identity;rootIdentity=held.RootIdentity;
    }
    static InvalidOperationException Outside()=>new("現在のプロジェクト内のフォルダーを選択してください。別のプロジェクト、リンク、共有パスは指定できません。");
    internal Lease Pin()
    {
        var held=new Lease(this);
        if(held.Identity==identity&&held.RootIdentity==rootIdentity)return held;
        held.Dispose();throw Outside();
    }
    internal string FilePath(string name)
    {
        if(!ProjectFolder.FileName(name)||name.StartsWith('.')||name.Length>226||Path.GetFileName(name)!=name)
            throw new ArgumentException("作業領域直下のファイル名だけを指定してください。");
        return Path.Combine(Folder,name);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoByHandle
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
        public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,FileShare share,IntPtr security,FileMode mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInfoByHandle info);
    static SafeFileHandle Hold(string path,bool directory,out FileInfoByHandle info)
    {
        const uint backupSemantics=0x02000000,openReparsePoint=0x00200000;
        // A metadata-only (zero-access) handle does not participate in
        // sharing checks on Windows. Request FILE_LIST_DIRECTORY for
        // directories / FILE_READ_DATA for files and never share deletes.
        const uint readData=1;
        var file=CreateFileW(path,readData,directory?FileShare.ReadWrite:FileShare.Read,IntPtr.Zero,FileMode.Open,
            backupSemantics|openReparsePoint,IntPtr.Zero);
        if(file.IsInvalid||!GetFileInformationByHandle(file,out info)||info.Attributes.HasFlag(FileAttributes.ReparsePoint)
            ||directory!=info.Attributes.HasFlag(FileAttributes.Directory)||!directory&&info.Links!=1){
            file.Dispose();throw Outside();
        }
        return file;
    }
    internal SafeFileHandle HoldInput(string name)=>Hold(FilePath(name),false,out _);
    internal bool Readable(string name)
    {
        try{using var held=HoldInput(name);return true;}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException){return false;}
    }

    internal sealed class Lease:IDisposable
    {
        readonly List<SafeFileHandle> handles=[];
        internal (uint Volume,ulong Index) Identity {get;}
        internal (uint Volume,ulong Index) RootIdentity {get;}
        internal Lease(AiArea area)
        {
            try{
                var chain=new Stack<DirectoryInfo>();
                for(var dir=new DirectoryInfo(area.Folder);dir.Parent!=null;dir=dir.Parent)chain.Push(dir);
                bool inside=false;
                foreach(var dir in chain){
                    handles.Add(Hold(dir.FullName,true,out var info));
                    Identity=(info.Volume,((ulong)info.IndexHigh<<32)|info.IndexLow);
                    if(inside){
                        // Do not grant a separate, nested work project.
                        if(File.Exists(Path.Combine(dir.FullName,ProjectFolder.Settings,"プロジェクト.json"))
                            ||File.Exists(Path.Combine(dir.FullName,dir.Name+".otoroom")))throw Outside();
                    }
                    if(dir.FullName.Equals(area.project.Root,StringComparison.OrdinalIgnoreCase)){
                        inside=true;RootIdentity=Identity;
                    }
                }
                if(!inside)throw Outside();
                using var main=Hold(area.project.FilePath,false,out _);
            }catch{Dispose();throw;}
        }
        public void Dispose(){foreach(var file in handles)file.Dispose();handles.Clear();}
    }
}
