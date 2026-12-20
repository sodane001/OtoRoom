using System.Diagnostics;
namespace OtoRoom;

// The ID is the Windows VST3 class exposed by Yamaha. The ARA bridge has
// a different purpose and is not an audio generator.
public static class Vocaloid7
{
    internal static string KeyLabel(int pitch)=>Music.Names[pitch%12]+(pitch/12-2);
    public const string ClassId="VST3i:532BD871B09C0947A118F0E99C0521C5";
    public const string FileName="VOCALOID7VSTi.vst3";
    public const string Title="VOCALOID7 Editor";
    public const string Waiting="VOCALOID7 を起動中　｜　ヤマハの確認画面が出たら操作してください。";
    public const string Missing="VOCALOID7 VSTi が見つかりません。通常版の Windows 用 VST3 音源を確認してください。";
    public const string BridgeMessage="VOCALOID7 Bridge は ARA 用です。ボーカロイド → VOCALOID7 Editor に接続 から VOCALOID7VSTi.vst3 をお使いください。";
    public static string SystemFolder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),"VST3");
    public static bool IsBridge(string path)=>string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)),"VOCALOID7Bridge.vst3",StringComparison.OrdinalIgnoreCase);
    public static bool IsEditor(VstRegistration entry)=>entry.Id==ClassId&&entry.Key==ClassId&&entry.Instrument;
    public static bool IsEditor(Effect? fx)=>fx?.External?.Id==ClassId;
    public static bool HasEditor(Song song)=>song.Tracks.Any(t=>t.Items.Any(m=>IsEditor(m.Generator)));
    public static string? Find(VstCatalog catalog,string? root=null)
    {
        root??=SystemFolder;
        var existing=catalog.Find(ClassId);
        string?[] paths=[existing?.Path,Path.Combine(root,FileName),Path.Combine(root,"Yamaha",FileName),Path.Combine(root,"Yamaha","VOCALOID7",FileName)];
        foreach(var path in paths){
            if(string.IsNullOrEmpty(path)||IsBridge(path)||!File.Exists(path)&&!Directory.Exists(path))continue;
            try{return VstCatalog.Resolve(path);}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
        }
        return null;
    }
    public static string VersionOf(string? path)
    {
        try{if(path!=null&&FileVersionInfo.GetVersionInfo(path) is {} v&&v.FileMajorPart==7)return $"{v.FileMajorPart}.{v.FileMinorPart}.{v.FileBuildPart}";}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){}
        return "";
    }
    public static VstRegistration Scan(string path,CancellationToken token=default)
    {
        if(IsBridge(path))throw new InvalidDataException(BridgeMessage);
        if(!Path.GetExtension(Path.TrimEndingDirectorySeparator(path)).Equals(".vst3",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Windows x64 版の "+FileName+" を選んでください。");
        return VstSession.Scan(path,token).FirstOrDefault(IsEditor)??
            throw new InvalidDataException("VOCALOID7 VSTi の音源クラスを確認できませんでした。"+FileName+" を選んでください。");
    }
    public static MusicItem NewItem(Song song,Effect instrument)
    {
        if(!IsEditor(instrument))throw new ArgumentException("VOCALOID7 VSTi を選んでください。");
        return new(){Name=Title,Tags="歌声 VOCALOID7 VST3",Generator=instrument,Span=song.Duration,FollowSong=true};
    }
    public static (int Track,int Part)? Locate(Song song,MusicItem? preferred)
    {
        (int Track,int Part)? first=null;
        for(int t=0;t<song.Tracks.Count;t++){
            var parts=song.Tracks[t].Items;
            for(int i=0;i<parts.Count;i++){
                if(!IsEditor(parts[i].Generator))continue;
                if(parts[i]==preferred)return (t,i);
                first??=(t,i);
            }
        }
        return first;
    }
}
