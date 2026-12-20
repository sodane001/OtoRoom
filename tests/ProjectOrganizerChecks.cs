using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using OtoRoom;
using static ExtendedChecks;

static partial class Studio18Checks
{
    static void Projects(Studio s,Action<string> view)
    {
        var root=Directory.CreateDirectory(Path.Combine(Studio.SettingsFolder,"曲集")).FullName;
        var other=Directory.CreateDirectory(Path.Combine(Studio.SettingsFolder,"仕上げ")).FullName;
        ProjectFolder Create(string name,bool audio=false)
        {
            var song=new Song{Bpm=117};
            if(audio)song.Tracks[0].Clips.Add(AudioClip.Create(AudioAsset.Read("tests/fixtures/Stereo24.wav"),"原音"));
            var work=ProjectFolder.Create(ProjectFolder.Location(root,name,true),song);
            ProjectIndex.Remember(work.FilePath,work.Id,root);return work;
        }
        ProjectEntry Entry(Guid id)=>ProjectIndex.Read().Projects.Single(p=>p.Id==id);
        var first=Create("星のしずく",true);
        var important=Path.Combine(first.ExportDirectory,"仮ミックス.txt");
        File.WriteAllText(important,"残す");
        var second=Create("夏のアリア");
        var third=Create("春のピアノ");
        ProjectIndex.Pin(Entry(first.Id),true);ProjectIndex.Remember(first.FilePath,first.Id);
        ProjectIndex.Remember(second.FilePath,second.Id);
        Check(ProjectIndex.Read().Projects[0] is {Pinned:true} top&&top.Id==first.Id,"pin persists when songs are opened or saved");
        Check(ProjectIndex.WholeProject(Entry(first.Id)),"verified managed project with embedded audio");
        Reject(()=>ProjectIndex.Rename(Entry(first.Id),"../escape",true),"reject path as new name");
        Reject(()=>ProjectIndex.Rename(Entry(first.Id),"夏のアリア",true),"reject rename onto another project");
        using(RoomProjectLock.Open(first.FilePath,false)){
            Reject(()=>ProjectIndex.Discard(Entry(first.Id),true),"refuse trash while another editor holds the project");
            Reject(()=>ProjectIndex.Rename(Entry(first.Id),"編集中",true),"refuse rename while in use");
        }
        var bytes=File.ReadAllBytes(first.FilePath);
        Check(File.Exists(important)&&bytes.SequenceEqual(File.ReadAllBytes(first.FilePath)),"preserve contents on rejection");
        ProjectIndex.Rename(Entry(first.Id),"星のしずく 完成版",true);
        var renamed=Entry(first.Id);
        Check(renamed.Name=="星のしずく 完成版"&&Path.GetFileName(renamed.Folder)==renamed.Name&&renamed.Pinned&&
            !Directory.Exists(first.Root)&&ProjectIndex.WholeProject(renamed)&&bytes.SequenceEqual(File.ReadAllBytes(renamed.FullPath)),"rename song and work folder, preserve ID, pin, metadata and bytes");
        Reject(()=>ProjectIndex.MoveFolder(renamed,renamed.Folder),"no folder move into itself");
        ProjectIndex.MoveFolder(renamed,other);
        var moved=Entry(first.Id);
        Check(Directory.GetParent(moved.Folder).FullName==other&&Song.Load(moved.FullPath).AllClips.Count()==1,"audio project relocates with assets");
        using(var held=File.Open(ProjectIndex.Config,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(()=>ProjectIndex.Rename(moved,"中断",true),"roll back rename if index cannot be committed");
        }
        Check(ProjectIndex.WholeProject(moved)&&bytes.SequenceEqual(File.ReadAllBytes(moved.FullPath)),"rolled-back project remains openable");
        var clutter=Path.Combine(third.Root,"個人のメモ.txt");File.WriteAllText(clutter,"残す");
        Check(!ProjectIndex.WholeProject(Entry(third.Id)),"foreign sibling forces file-only operation");
        Reject(()=>ProjectIndex.Discard(Entry(third.Id),true),"reject attempt to move a mixed folder");
        void Snap(ProjectPicker picker,string name)
        {
            picker.UpdateLayout();var page=(FrameworkElement)picker.Content;
            Smoke.Png(page,(int)page.ActualWidth,(int)page.ActualHeight,Output+name+".png");
        }
        var picker=new ProjectPicker{Opacity=0,ShowActivated=false,ShowInTaskbar=false};
        picker.Show();Snap(picker,"Projects");
        Check(picker.VisibleProjects==3&&picker.OrganizerMenu(0).Items.OfType<MenuItem>().Any(m=>m.Header as string=="固定を解除"),"project picker exposes pin, rename, move and trash");
        picker.Width=760;picker.Height=410;Snap(picker,"SmallProjects");picker.Close();
        // The offline manual must not include a local path or profile name.
        var demo=new ProjectPicker{Opacity=0,ShowActivated=false,ShowInTaskbar=false};
        demo.Show();demo.FolderField.Text=@"D:\音楽\曲集";demo.UpdateLayout();
        foreach(var label in Find<TextBlock>(demo)){
            if(label.Text.Contains(Studio.SettingsFolder,StringComparison.OrdinalIgnoreCase))
                label.Text=label.Text.Replace(Studio.SettingsFolder,@"D:\音楽",StringComparison.OrdinalIgnoreCase);
        }
        Check(!Find<TextBlock>(demo).Any(t=>t.Text.Contains(Studio.SettingsFolder,StringComparison.OrdinalIgnoreCase))&&
            !Find<TextBox>(demo).Any(t=>t.Text.Contains(Studio.SettingsFolder,StringComparison.OrdinalIgnoreCase)),"no profile paths in the project guide");
        Snap(demo,"OrganizerGuide");demo.Close();
        using(var held=File.Open(ProjectIndex.Config,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(()=>ProjectIndex.Discard(moved,true),"roll back trash when the index cannot be committed");
        }
        Check(!Directory.Exists(Path.Combine(other,"OtoRoom ごみ箱"))&&ProjectIndex.Read().Trash.Count==0&&
            bytes.SequenceEqual(File.ReadAllBytes(moved.FullPath)),"failed trash operation leaves no orphan data or ticket folder");
        ProjectIndex.Discard(moved,true);
        var deleted=ProjectIndex.Read().Trash.Single();
        Check(!Directory.Exists(moved.Folder)&&deleted.WholeFolder&&File.Exists(deleted.StoredFile)&&
            File.ReadAllText(Path.Combine(deleted.Stored,ProjectFolder.Output,"仮ミックス.txt"))=="残す","managed trash is reversible, including renders");
        File.WriteAllText(moved.Folder,"既存");
        Reject(()=>ProjectIndex.Restore(deleted),"restore never overwrites newly created data");
        Check(File.ReadAllText(moved.Folder)=="既存"&&ProjectIndex.Read().Trash.Count==1,"name conflict leaves both versions intact");
        File.Delete(moved.Folder);
        using(var held=File.Open(ProjectIndex.Config,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(()=>ProjectIndex.Restore(deleted),"roll back restore when the index cannot be committed");
        }
        Check(!Directory.Exists(moved.Folder)&&ProjectIndex.Read().Trash.Single()==deleted&&
            bytes.SequenceEqual(File.ReadAllBytes(deleted.StoredFile)),"failed restore preserves bin, record and file bytes");
        var fileOnly=Entry(third.Id);ProjectIndex.Discard(fileOnly,false);
        Check(File.Exists(clutter)&&!File.Exists(fileOnly.FullPath)&&Directory.Exists(fileOnly.Folder),"file-only delete keeps unrelated files and directory");
        picker=new ProjectPicker{Opacity=0,ShowActivated=false,ShowInTaskbar=false};
        picker.Show();picker.ShowTrash(true);Snap(picker,"Trash");
        Check(picker.VisibleProjects==2&&picker.OrganizerMenu(0).Items.OfType<MenuItem>().First().IsEnabled,"show restorable projects");
        picker.Close();
        foreach(var item in ProjectIndex.Read().Trash)ProjectIndex.Restore(item);
        Check(ProjectIndex.Read().Trash.Count==0&&Entry(first.Id).Pinned&&bytes.SequenceEqual(File.ReadAllBytes(moved.FullPath))&&
            Song.Load(fileOnly.FullPath).LoadedFrom.Id==third.Id&&File.Exists(clutter),"restore original paths, data and index");
        Reject(()=>ProjectIndex.Discard(renamed,true),"stale selection cannot move a different project");
        var stale=Entry(second.Id);
        new Song().Save(stale.FullPath);
        Reject(()=>ProjectIndex.Discard(stale,true),"refuse replaced project with different ownership");
        var single=Path.Combine(other,"旧形式.otoroom");
        new Song().Save(single);ProjectIndex.Remember(single,Guid.Empty);
        Check(!ProjectIndex.WholeProject(Entry(Guid.Empty)),"standalone song never owns its parent");
        ProjectIndex.Rename(Entry(Guid.Empty),"単独",false);
        var row=Entry(Guid.Empty);ProjectIndex.Discard(row,false);
        Check(!File.Exists(row.FullPath)&&File.Exists(moved.FullPath),"standalone file moves without its siblings");
        ProjectIndex.Restore(ProjectIndex.Read().Trash.Single());
        ProjectIndex.Remove(row);Check(File.Exists(row.FullPath),"unlist is non-destructive");
        var keep=ProjectIndex.Read().Projects.Count;
        s.New();
        Check(keep==ProjectIndex.Read().Projects.Count,"project actions do not change the edited song");
    }
}
