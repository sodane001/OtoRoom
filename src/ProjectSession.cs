using Microsoft.Win32;
using System.Diagnostics;
namespace OtoRoom;

public partial class Studio
{
    internal ProjectFolder? Work {get;private set;}
    readonly HashSet<string> pendingOriginals=new(StringComparer.OrdinalIgnoreCase);
    readonly Button openWorkFolder=new();
    long backupAt,backupRevision=-1;
    Task? backupTask;
    internal string? ProjectFile=>file;
    FileStream? openProjectLock;
    internal bool Modified=>saved!=revision;

    internal static void Explore(string path,Window owner)
    {
        try{
            if(!Directory.Exists(path))throw new DirectoryNotFoundException("フォルダーが見つかりません。");
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }catch(Exception e){MessageBox.Show(owner,e.Message,"作業フォルダー",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    void ShowWorkFolder(){
        if(Work!=null)Explore(Work.Root,this);
        else if(file!=null)Explore(Path.GetDirectoryName(Path.GetFullPath(file))!,this);
    }
    internal void ChooseProject()
    {
        if(loading!=null||rendering!=null||VstBusy)return;
        if(!Confirm())return;
        var picker=new ProjectPicker{Owner=this,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        if(picker.ShowDialog()==true)StartProject(picker);
    }
    internal void StartProject(ProjectPicker picker)
    {
        if(picker.Created is {} created&&picker.InitialSong is {} blank){
            Reset(blank,created.Name,created.FilePath,created);
            SaveProjectOptions();RememberProject(picker.ParentFolder);
            Status("作成しました　｜　"+created.FilePath);
        }else if(picker.ChosenFile!=null)OpenCore(picker.ChosenFile,picker.Relocated,true);
    }
    void RememberProject(string? parent=null,ProjectEntry? relocated=null)
    {
        if(file==null||testing&&Environment.GetEnvironmentVariable("OTOROOM_PROFILE")==null)return;
        try{ProjectIndex.Remember(file,Work?.Id??Guid.Empty,parent,relocated);}
        catch(Exception ex){Status("プロジェクト一覧を更新できません。　"+ex.Message);}
    }
    void ChangeWork(ProjectFolder? folder)
    {
        openProjectLock?.Dispose();openProjectLock=null;
        if(file!=null&&RoomProjectLock.Tracks(file)&&(!testing||Environment.GetEnvironmentVariable("OTOROOM_PROFILE")!=null))
            try{openProjectLock=RoomProjectLock.Open(file,false);}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Status("編集中の表示を更新できません。"+ex.Message);}
        Work=folder;pendingOriginals.Clear();backupRevision=-1;NextBackup();
        DisconnectAi(true);
        RestoreAiPreferences();
        Work?.Bind(Song);
        RefreshVoiceList();
        UpdateFolderButton();
    }
    void UpdateFolderButton()
    {
        openWorkFolder.Visibility=file==null?Visibility.Collapsed:Visibility.Visible;
        openWorkFolder.ToolTip=Work==null?"保存先を開く　｜　"+file:"作業フォルダーを開く　｜　"+Work.Root;
        project.ToolTip=file;
    }
    bool SaveInNewFolder(){
        var picker=new ProjectPicker(Song.Copy(),title,Work,pendingOriginals.ToArray()){
            Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false
        };
        if(picker.ShowDialog()!=true||picker.Created==null)return false;
        AdoptCopy(picker.Created,picker.ParentFolder);
        return true;
    }
    internal void AdoptCopy(ProjectFolder folder,string? parent=null)
    {
        file=folder.FilePath;title=folder.Name;
        ChangeWork(folder);saved=revision;UpdateTitle();
        Status(folder.Warning??"作業フォルダーに保存しました　｜　"+file);
        SaveProjectOptions();RememberProject(parent);
    }
    internal bool SaveProject()
    {
        if(file==null)return false;
        if(Work!=null){
            Work.Write(Song);
            Work.Bind(Song);
        }else Song.Save(file);
        saved=revision;backupRevision=revision;UpdateTitle();
        Status(Work?.Warning??"保存しました　"+file);
        SaveProjectOptions();RememberProject();
        return true;
    }

    // Archive original MIDI/UST/reference files even after conversion to notes.
    // Before a stand-alone song is collected, keep the import paths in RAM only.
    internal async Task KeepOriginal(string path,CancellationToken token)
    {
        if(Work is {} work)await Task.Run(()=>work.AddOriginal(path,token),token);
        else pendingOriginals.Add(Path.GetFullPath(path));
    }
    internal async Task KeepAudio(IEnumerable<AudioClip> clips,CancellationToken token){
        if(Work is not {} work)return;
        await Task.Run(()=>{
            foreach(var clip in clips.DistinctBy(c=>c.AssetKey))
                work.AddAudio(clip.Source,clip.Name,token);
        },token);
    }
    internal bool SetExportDirectory(SaveFileDialog dlg)
    {
        if(Work==null)return true;
        try{dlg.InitialDirectory=Work.ExportDirectory;return true;}
        catch(Exception e){Error(e);return false;}
    }
    void SaveProjectOptions()
    {
        if(Work==null)return;
        try{
            Workspace.Save(Work.Setting(ProjectFolder.Layout));
            Prefs.Save(Work.Setting(ProjectFolder.View));
        }catch(Exception ex){Status("プロジェクト設定を保存できません。"+ex.Message);}
    }
    internal void RestoreProjectOptions()
    {
        if(Work==null)return;
        try{
            var view=Work.Setting(ProjectFolder.View,false);
            var layout=Work.Setting(ProjectFolder.Layout,false);
            if(File.Exists(view)&&new FileInfo(view).Length<1024*1024){
                // Keep machine-level shortcuts, startup settings and MCP access local.
                var p=Preferences.Load(view);
                Prefs.RowHeight=p.RowHeight;SetHeight(p.RowHeight);
                SetGrid(p.Grid,false);LengthTicks=Prefs.Length=p.Length;RefreshUnits();Prefs.Velocity=DefaultVel=p.Velocity;
                Prefs.VideoWidth=p.VideoWidth;Prefs.VideoRate=p.VideoRate;
                Prefs.Glow=p.Glow;Prefs.LightKeys=p.LightKeys;Prefs.ShowNames=p.ShowNames;Prefs.ViewRange=p.ViewRange;
                Prefs.ViewBeats=p.ViewBeats;Prefs.ViewBrightness=p.ViewBrightness;
                Prefs.ShowLyrics=p.ShowLyrics;ShowGhost(p.ShowGhost);SetRollTool((RollTool)p.NoteTool,false);
                View.Refresh();SetPreferencesTab(shortcutsOpen);
            }
            if(File.Exists(layout)&&new FileInfo(layout).Length<1024*1024)Workspace.Restore(true,layout);
        }catch(Exception ex){Status("プロジェクト設定を開けません。　"+ex.Message);}
    }

    void NextBackup()=>backupAt=Environment.TickCount64+(long)Math.Max(1,Prefs.BackupMinutes)*60000;
    void PollBackup()
    {
        if(Work==null||Prefs.BackupMinutes==0||Environment.TickCount64<backupAt||backupTask is {IsCompleted:false}||
           !IsEnabled||loading!=null||rendering!=null||mcpBusy||VstBusy||Audio.Audible||Mouse.Captured!=null)return;
        NextBackup();
        if(Audio.Plugins.Sessions.Any(p=>p.Value.Healthy&&VstEditorWindow.DialogOpen(p.Value.ProcessId)))return;
        if(!FlushVst()||!Modified||revision==backupRevision)return;
        backupTask=BackupNow();
    }
    internal async Task BackupNow()
    {
        if(Work is not {} target||!Modified)return;
        long id=revision;
        var snapshot=Song.Copy();
        try{
            await Task.Run(()=>target.Write(snapshot,true));
            if(Work==target){backupRevision=id;Status(target.Warning??"復元用の自動保存が完了しました。　"+DateTime.Now.ToString("HH:mm"));}
        }catch(Exception ex){if(Work==target)Status("自動保存できません。　"+ex.Message);}
    }
    void RestoreBackup(string backup){
        if(Work==null||loading!=null||rendering!=null||!Confirm())return;
        OpenCore(Work.FilePath,null,true,backup);
    }
    bool HasBackup(string name){
        try{return Work!=null&&File.Exists(Work.BackupFile(name));}
        catch(Exception){return false;}
    }
    void BackupMenu()
    {
        var m=MenuOf(("自動保存から復元…","",HasBackup(ProjectFolder.Recovery)?()=>RestoreBackup(ProjectFolder.Recovery):null),
            ("前回の保存に戻す…","",HasBackup(ProjectFolder.Previous)?()=>RestoreBackup(ProjectFolder.Previous):null),
            ("フォルダーを開く","",Work!=null?()=>Explore(Path.GetDirectoryName(Work.BackupFile(ProjectFolder.Recovery))!,this):null));
        ShowMenu(openWorkFolder,m,true);
    }
    internal async Task<Song> LoadBackup(Song original,string name,CancellationToken token)
    {
        var work=original.LoadedFrom??throw new InvalidOperationException("作業フォルダーがありません。");
        var restored=await Task.Run(()=>Song.Load(work.BackupFile(name),token),token);
        if(!restored.IsBackup||restored.LoadedFrom?.Id!=work.Id)throw new InvalidDataException("別の曲のバックアップです。");
        return restored;
    }
}
