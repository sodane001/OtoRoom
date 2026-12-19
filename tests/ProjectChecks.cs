using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using static ExtendedChecks;
static class ProjectChecks
{
    static void Reject(Action f,string label){
        try{f();throw new Exception("Expected rejection: "+label);}
        catch(Exception e)when(e is InvalidDataException or IOException or OperationCanceledException){Check(true,label);}
    }
    static void Snap(ProjectPicker picker,string name){
        picker.UpdateLayout();var root=(FrameworkElement)picker.Content;
        Smoke.Png(root,(int)root.ActualWidth,(int)root.ActualHeight,"checks/"+name+".png");
    }
    static byte[] Hash(string file)=>SHA256.HashData(File.ReadAllBytes(file));
    public static async Task Run(Studio s,Action<string> layout)
    {
        var test=Directory.CreateDirectory(Path.Combine(Studio.SettingsFolder,"作業 テスト")).FullName;
        var root=Path.GetFullPath("checks/曲集-"+Guid.NewGuid().ToString("N")[..6]);
        var picker=new ProjectPicker{Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        Exception problem=null;
        _=s.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,async ()=>{
            try{
                picker.NameField.Text="夏の散歩";picker.FolderField.Text=root;
                Snap(picker,"ProjectStart009");
                Check(picker.CreateEnabled&&picker.Destination==Path.Combine(root,"夏の散歩","夏の散歩.otoroom"),"preview actual filename and subfolder");
                picker.NameField.Text="CON.txt";Check(!picker.CreateEnabled,"reserved device name");
                picker.NameField.Text="..\\bad";Check(!picker.CreateEnabled,"parent escape");
                picker.NameField.Text="夏の散歩";
                await picker.CreateAsync();
                if(picker.Created==null)throw new Exception("Creation failed: "+picker.ErrorText);
            }catch(Exception ex){problem=ex;if(picker.IsVisible)picker.DialogResult=false;}
        });
        bool? ok=picker.ShowDialog();
        if(problem!=null)throw problem;
        Check(ok==true&&File.Exists(picker.ChosenFile),"start dialog created project");
        s.StartProject(picker);layout("ProjectEmpty009");
        var work=s.Work;
        Check(work!=null&&s.ProjectFile==picker.ChosenFile&&!s.Modified&&s.Song.Tracks.Count==1&&!s.Current.AllNotes.Any(),"empty project without demo, already saved");
        Check(s.Singers.Length==0&&VoiceLibrary.Default==VoiceLibrary.Unassigned,"clean install no demo singer");
        Check(ProjectIndex.Read().Projects.Single().FullPath==work.FilePath&&ProjectIndex.Read().LastParent==root,"profile persists project and chosen location");
        Check(new[]{"素材/音声","素材/MIDI","素材/歌声","音源/UTAU","設定","書き出し","バックアップ"}.All(d=>Directory.Exists(Path.Combine(work.Root,d))),"working tree exists");
        var export=new SaveFileDialog();Check(s.SetExportDirectory(export)&&export.InitialDirectory==work.ExportDirectory,"export starts inside working folder");
        Check(File.Exists(work.Setting(ProjectFolder.Layout))&&File.Exists(work.Setting(ProjectFolder.View)),"layout and editor settings archived");
        string path=work.FilePath;var bytes=Hash(path);
        Reject(()=>ProjectFolder.Create(path,new()),"reject occupied target");
        Check(Hash(path).SequenceEqual(bytes),"collision left existing project intact");
        var chosen=Directory.CreateDirectory(Path.Combine(root,"空の作業場所")).FullName;
        var direct=ProjectFolder.Create(ProjectFolder.Location(chosen,"星の旅",false),new Song{Bpm=132});
        Check(File.Exists(Path.Combine(chosen,"星の旅.otoroom"))&&ProjectFolder.Find(chosen)==direct.FilePath,"use an empty folder directly");
        ProjectIndex.Remember(direct.FilePath,direct.Id);
        var third=ProjectFolder.Create(ProjectFolder.Location(root,"朝焼け",true),new Song{Bpm=96});
        ProjectIndex.Remember(third.FilePath,third.Id);
        ProjectIndex.Remember(path,work.Id);
        var second=new ProjectPicker{Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        second.Show();second.NameField.Text="夜のメロディ";second.FolderField.Text=root;
        Check(second.VisibleProjects==3,"restore project list and avoid duplicates");
        Snap(second,"Projects009");
        var search=Find<TextBox>(second).First(x=>x.MaxLength==256);search.Text="星の旅";Check(second.VisibleProjects==1,"filter by title");
        search.Text="空の作業場所";Check(second.VisibleProjects==1,"filter by project location");search.Clear();
        second.Width=760;second.Height=410;Snap(second,"ProjectsSmall009");second.Close();
        ProjectIndex.Remove(ProjectIndex.Read().Projects.Single(x=>x.Id==third.Id));
        Check(File.Exists(third.FilePath)&&ProjectIndex.Read().Projects.Count==2,"unlist keeps data on disk");

        var bank=TestVoice();
        s.AddSinger(bank.Ref.Id,0);
        var tuning=new NoteTuning{StartPercent=55,RateTenths=50,AttackMs=68,Fall=-31,Pitch=new([new(250,12),new(560,-16)])};
        s.Edit(()=>{s.Current.Add(0,69,96);s.Item.Notes[0].Lyric="あ";s.Item.Notes[0].Tuning=tuning;});layout("");
        string midi=Path.Combine(test,"歌 メロ.mid");
        MidiIO.Save(s.Song,midi);
        string ust=Path.Combine(test,"元の歌.ust");Ust.Save(ust,s.Item,s.Song.Bpm);
        await s.KeepOriginal(ust,default);
        var input=Path.Combine(test,"素材.wav");File.Copy("tests/fixtures/Stereo24.wav",input);
        string mp3="tests/fixtures/試験 440Hz.mp3";
        int added=await s.ImportMaterials([input,mp3,midi]);
        Check(added==3&&work.Sources.Count==4,"original MP3, WAV, MIDI and UST are collected");
        foreach(var f in work.Sources){
            string dest=Path.Combine(work.Root,"素材",ProjectFolder.Kind(f.Name),f.Name);
            Check(File.Exists(dest)&&Convert.ToHexString(Hash(dest))==f.Hash,"exact source copy "+f.Name);
        }
        var extra=Path.Combine(Directory.CreateDirectory(Path.Combine(test,"同名")).FullName,"素材.wav");
        File.Copy(Path.Combine(bank.Ref.Folder,"音.wav"),extra);
        await s.ImportMaterials([extra]);await s.ImportMaterials([extra]);
        Check(work.Sources.Count==5&&File.Exists(Path.Combine(work.Root,"素材","音声","素材 (2).wav")),"same name, different contents preserved and duplicate eliminated");
        s.SaveProject();
        Check(!s.Modified&&Hash(work.BackupFile(ProjectFolder.Previous)).SequenceEqual(bytes),"save preserves last manual version");
        Check(work.LocalVoices.Length==1&&work.Local(bank.Ref.Id)!=null,"copy selected UTAU bank");
        Check(!Directory.GetFiles(work.Root,"*.key",SearchOption.AllDirectories).Any(),"never collect credentials");
        var recoveryTarget=ProjectFolder.Create(ProjectFolder.Location(root,"復元対象",true),new Song());
        recoveryTarget.AddOriginal(midi);recoveryTarget.Write(s.Song,true);
        var manual=Song.Load(recoveryTarget.FilePath);
        var recovered=await s.LoadBackup(manual,ProjectFolder.Recovery,default);
        var resumed=recovered.LoadedFrom.RestoreTo(manual.LoadedFrom);
        resumed.Bind(recovered);
        Check(resumed.Local(bank.Ref.Id)!=null&&resumed.Sources.Count==1+recovered.AllClips.DistinctBy(c=>c.AssetKey).Count()&&resumed.FilePath==manual.LoadedFrom.FilePath,"recovery keeps new singer, MIDI and audio in main working folder");
        resumed.Write(recovered);
        Check(Song.Load(resumed.FilePath).LoadedFrom.LocalVoices.Length==1,"recovered sources survive second save");
        var old=Hash(path);
        s.Edit(()=>s.Song.Bpm=147);
        await s.BackupNow();
        var original=Song.Load(path);var auto=await s.LoadBackup(original,ProjectFolder.Recovery,default);
        Check(s.Modified&&auto.Bpm==147&&original.Bpm==112&&old.SequenceEqual(Hash(path)),"automatic recovery does not overwrite manual project");
        NoteTuning TunedVoice(Song score)=>score.Tracks.SelectMany(t=>t.Items).First(m=>m.Vocal).Notes[0].Tuning;
        Check(TunedVoice(auto)==tuning&&TunedVoice(original)==tuning,"manual pitch preserved in project and recovery");
        var last=await s.LoadBackup(original,ProjectFolder.Previous,default);
        Check(last.Tracks.Count==1&&last.Tracks[0].AllNotes.Count()==0,"restore previous manual version");
        s.SaveProject();
        Check(!work.HasRecovery&&Song.Load(path).Bpm==147,"manual save supersedes recovery");
        var branch=ProjectFolder.Create(ProjectFolder.Location(root,"曲の別バージョン",true),s.Song,work);
        Check(branch.Id!=work.Id&&branch.Sources.Count==5&&branch.LocalVoices.Length==1,"save as independent project with originals and singers");
        var before=Song.Load(branch.FilePath);
        var changed=Song.Load(branch.FilePath);changed.Bpm=162;changed.LoadedFrom.Write(changed);
        Reject(()=>before.LoadedFrom.Write(before),"detect external edit and prevent overwriting newer save");
        var legacyPath=Path.Combine(test,"0.0.8.otoroom");Song.VoiceDemo().Save(legacyPath);
        var legacy=Song.Load(legacyPath);Check(legacy.LoadedFrom==null&&legacy.Tracks[0].Item.Vocal,"legacy .otoroom unchanged");
        var fresh=Path.Combine(test,"別の場所","新しい フォルダー");Directory.CreateDirectory(Path.GetDirectoryName(fresh));
        s.New();Directory.Move(work.Root,fresh);
        var entry=ProjectIndex.Read().Projects.Single(p=>p.Id==work.Id);
        Check(!File.Exists(entry.FullPath)&&Directory.Exists(fresh),"remember missing project when moved");
        var moved=ProjectFolder.Find(fresh);
        var retainedProfile=Studio.SettingsFolder;
        VoiceLibrary.Reload();
        Check(VoiceLibrary.Get(bank.Ref.Id)==null,"no singer registered in local profile");
        var song=Song.Load(moved);var portable=song.LoadedFrom;
        Check(TunedVoice(song)==tuning,"manual tuning follows the voice to a different project path");
        Check(portable.Root==fresh&&portable.LocalVoices.Length==1&&song.Sources.Count()==3&&song.Materials.Count==4,"relocated song and samples resolve from new directory");
        using(var synth=new Synth()){
            synth.SetupExport(song,null,default);float[] data=new float[44100];synth.Read(data,0,data.Length);
            Check(synth.VoiceWarning==null&&data.Max()>.02,"relocated voice audible without registration");
        }
        s.Open(fresh);
        for(int i=0;i<500&&!s.Workspace.IsEnabled;i++)await Task.Delay(20);
        Check(s.Work?.Root==fresh&&s.Singers.Single().Id==bank.Ref.Id&&s.Audio.VoiceWarning==null,"open by folder restores UTAU UI and local bank");
        Check(ProjectIndex.Read().Projects.Single(p=>p.Id==work.Id).Folder==fresh,"rebind moved project in application index");
        s.Workspace.Activate("utau");layout("ProjectReopen009");
        var cancel=new CancellationTokenSource();cancel.Cancel();
        string aborted=ProjectFolder.Location(root,"中止した曲",true);
        Reject(()=>ProjectFolder.Create(aborted,song,null,null,cancel.Token),"creation cancellation");
        Check(!Directory.Exists(Path.GetDirectoryName(aborted)),"no orphan after cancelled creation");
        var broken=Path.Combine(test,"bad.otoroom");
        var invalid=new Song{WorkFolder=new(Guid.NewGuid(),[new("..\\secret.wav",new string('0',64))],[])};
        invalid.Save(broken);Reject(()=>Song.Load(broken),"reject external paths from project metadata");
        Check(Studio.SettingsFolder==retainedProfile,"voice import does not replace global catalogue");
        File.WriteAllText("checks/FolderProject009.txt",moved);
        File.WriteAllText("checks/ProjectProfile009.txt",Studio.SettingsFolder);
    }
}
