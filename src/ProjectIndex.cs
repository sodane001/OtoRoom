using System.Text.Json;
using System.Text.Json.Serialization;
namespace OtoRoom;

internal sealed record ProjectEntry(string Name,string Folder,string FileName,Guid Id,DateTimeOffset Opened)
{
    [JsonIgnore] internal string FullPath=>Path.Combine(Folder,FileName);
    internal bool Valid()=>Name is {Length:>0 and <=256}&&Folder!=null&&Path.IsPathFullyQualified(Folder)&&
        FileName is {Length:>0 and <=255}&&FileName.IndexOfAny(Path.GetInvalidFileNameChars())<0&&
        Path.GetExtension(FileName).Equals(".otoroom",StringComparison.OrdinalIgnoreCase);
}

// Application-level catalogue. It never owns the actual projects, so removing
// a row, moving a folder or uninstalling OtoRoom cannot erase a song.
internal sealed class ProjectIndex
{
    internal static string Config=>Path.Combine(Studio.SettingsFolder,"projects.json");
    public string? LastParent {get;set;}
    public List<ProjectEntry> Projects {get;set;}=[];
    static bool Equal(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    internal static ProjectIndex Read()
    {
        if(!File.Exists(Config))return new();
        if(new FileInfo(Config).Length>32*1024*1024)throw new InvalidDataException("プロジェクト一覧のサイズを確認してください。");
        var current=JsonSerializer.Deserialize<ProjectIndex>(File.ReadAllText(Config));
        if(current?.Projects==null||current.Projects.Any(p=>p==null||!p.Valid()))throw new InvalidDataException("プロジェクト一覧の形式を確認してください。");
        current.Projects=current.Projects.DistinctBy(p=>p.FullPath,StringComparer.OrdinalIgnoreCase).OrderByDescending(p=>p.Opened).ToList();
        return current;
    }
    static readonly JsonSerializerOptions Format=new(){WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    static void Change(Action<ProjectIndex> edit)
    {
        Directory.CreateDirectory(Studio.SettingsFolder);
        using var handle=new FileStream(Config+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
        var index=Read();edit(index);
        Atomic(Config,tmp=>File.WriteAllText(tmp,JsonSerializer.Serialize(index,Format)));
    }
    internal static void Remember(string path,Guid id,string? parent=null,ProjectEntry? relocated=null)
    {
        path=Path.GetFullPath(path);
        if(!File.Exists(path)||!Equal(Path.GetExtension(path),".otoroom"))return;
        var item=new ProjectEntry(Path.GetFileNameWithoutExtension(path),Path.GetDirectoryName(path)!,Path.GetFileName(path),id,DateTimeOffset.Now);
        Change(index=>{
            index.Projects.RemoveAll(p=>Equal(p.FullPath,path)||relocated!=null&&Equal(p.FullPath,relocated.FullPath)||
                id!=Guid.Empty&&p.Id==id&&!File.Exists(p.FullPath));
            index.Projects.Insert(0,item);
            if(parent!=null)index.LastParent=Path.GetFullPath(parent);
        });
    }
    internal static void Remove(ProjectEntry row)=>Change(index=>index.Projects.RemoveAll(p=>Equal(p.FullPath,row.FullPath)));
    internal string SuggestedFolder(){
        if(!string.IsNullOrWhiteSpace(LastParent)&&Path.IsPathFullyQualified(LastParent))return LastParent;
        string music=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if(music=="")music=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Music");
        return Path.Combine(music,"OtoRoom");
    }
}
