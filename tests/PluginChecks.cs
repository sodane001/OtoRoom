using OtoRoom;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using static ExtendedChecks;
using static Studio16Checks;
using static OtoRoom.Music;
using static System.Math;

static partial class Studio18Checks
{
    static void PluginAudioChecks()
    {
        // Every advertised processor must be usable as a stage. Feeding it
        // through a single-stage patch at full mix must reproduce the direct
        // processor, including delay tails across unequal callback sizes.
        var reference=new float[1986];
        var actual=new float[reference.Length];
        foreach(var info in Effects.All){
            var patch=new PluginEffect{Id="check",Name=info.Name,Stages=[new(info.Key)],
                Knobs=[new("量",info.Mix,[new(0,"mix",0,100)])]};
            var fx=patch.Create("example.reference");
            if(!fx.Valid())throw new Exception("Invalid reference stage "+info.Key);
            var direct=new EffectUnit(Effect.Create(info.Key));
            var insert=new EffectUnit(fx);
            int frame=0;
            foreach(int amount in new[]{info.Mix,100,34}){
                fx.A=amount;
                direct.Configure(Effect.Create(info.Key,amount));insert.Configure(fx);
                for(int block=0;block<19;block++){
                    int count=block%4==1?482:reference.Length;
                    for(int i=0;i<count;i++){
                        int t=frame+i/2;
                        reference[i]=actual[i]=t<Synth.Rate/2?(float)(.12*Sin(t*(i%2==0?.037:.049))+.035*Cos(t*.133)):0;
                    }
                    direct.Process(reference,count,frame);insert.Process(actual,count,frame);
                    for(int i=0;i<count;i++){
                        if(!float.IsFinite(actual[i])||Abs(reference[i]-actual[i])>2e-6)
                            throw new Exception($"Stage {info.Key} at {frame}+{i} direct={reference[i]} insert={actual[i]}");
                    }
                    frame+=count/2;
                }
            }
            insert.Clear();Array.Clear(actual);insert.Process(actual,actual.Length,0);
            if(!actual.All(float.IsFinite))throw new Exception("Invalid stage reset "+info.Key);
        }
        Check(true,$"all {Effects.All.Length} stage defaults, variable mix and delay histories match direct processing");
        var template=PluginStore.Read(PluginInstaller.Example).Package.Instruments[0];
        int played=0;
        foreach(int id in Enumerable.Range(0,Sounds.Length).Where(SynthTone.Supports)){
            var part=Instruments.Phrase(id);
            part.Item.Tone=template.Patch("example.reference") with{Blend=44};
            var song=new Song{Tracks=[part],Bpm=120,Bars=1};
            var wave=Render(song,183,until:Beat);
            if(Rms(wave)<.0001)throw new Exception("Silent synth layer "+id);
            played++;
        }
        Check(played==77,"all supported baseSound patches produce finite audio with authored harmonics");
    }

    static void Packages(Studio s,Action<string> view)
    {
        PluginCatalog.Verify();
        string dir=Studio.SettingsFolder;
        Directory.CreateDirectory(dir);
        var sample=PluginStore.Read(PluginInstaller.Example);
        var pack=sample.Package;
        Check(pack.Instruments.Length==2&&pack.Windows.Length==1&&pack.Effects.Length==1&&
            PluginStore.Read(Path.Combine(PluginInstaller.Samples,"FirstStep.otoroomp")).Package.Windows.Length==1,"parse both distributed .otoroomp examples");
        string test=Path.Combine(dir,"検証 用.OTOROOMP");
        string original=File.ReadAllText(PluginInstaller.Example);
        var snippets=System.Text.RegularExpressions.Regex.Matches(File.ReadAllText("plugins/README.md").ReplaceLineEndings("\n"),
            @"```json\n([\s\S]+?)\n```").Select(m=>JsonNode.Parse(m.Groups[1].Value)).ToArray();
        Check(snippets.Length==3&&JsonNode.DeepEquals(snippets[0],JsonNode.Parse(File.ReadAllText(Path.Combine(PluginInstaller.Samples,"FirstStep.otoroomp")))),
            "developer manual starts with the exact working mini-player");
        var exercise=snippets[0];
        exercise["instruments"]=new JsonArray(snippets[1]);exercise["effects"]=new JsonArray(snippets[2]);
        File.WriteAllText(test,exercise.ToJsonString());
        Check(PluginStore.Read(test).Package.Effects.Single().Knobs.Length==1,"manual snippets combine to a valid .otoroomp file");
        void Invalid(string why,Action<JsonNode> change)
        {
            var json=JsonNode.Parse(original);change(json);
            File.WriteAllText(test,json.ToJsonString());
            Reject(()=>PluginStore.Read(test),why);
        }
        Invalid("missing format version",n=>n.AsObject().Remove("formatVersion"));
        Invalid("unknown format version",n=>n["formatVersion"]=2);
        Invalid("path as package id",n=>n["id"]="../escape");
        Invalid("no script entry point",n=>n["exec"]="demo.exe");
        Invalid("no embedded markup instructions",n=>n["windows"][0]["controls"][0]["type"]="xaml");
        Invalid("null control",n=>n["windows"][0]["controls"][0]=null);
        Invalid("null contribution collection",n=>n["windows"]=null);
        Invalid("null array element",n=>n["effects"][0]=null);
        Invalid("cross-section duplicate id",n=>n["effects"][0]["id"]="bell");
        Invalid("invalid sample rate field",n=>n["instruments"][1]["tone"]["rate"]=0);
        Invalid("non-synth base",n=>n["instruments"][1]["baseSound"]=0);
        Invalid("null tone",n=>n["instruments"][0]["tone"]=null);
        Invalid("no song-only credit in plugin",n=>n["instruments"][0]["tone"]["plugin"]=null);
        Invalid("null instead of numeric option",n=>n["effects"][0]["stages"][1]["a"]=null);
        Invalid("zero fundamental",n=>n["instruments"][0]["tone"]["harmonics"][0]=0);
        Invalid("unknown action",n=>n["windows"][0]["controls"][3]["target"]="missing");
        Invalid("no file or shell commands",n=>n["windows"][0]["controls"][10]["target"]="shell");
        Invalid("bad DSP parameter",n=>n["effects"][0]["stages"][0]["b"]=101);
        Invalid("recursive effects disallowed",n=>n["effects"][0]["stages"][1]["kind"]="otoroomp");
        Invalid("external VST stage disallowed",n=>n["effects"][0]["stages"][1]["kind"]="vst");
        Invalid("reject repeated mapping",n=>n["effects"][0]["knobs"][0]["links"][0]["param"]="b");
        Invalid("reject mapping beyond parameter maximum",n=>n["effects"][0]["knobs"][0]["links"][0]["to"]=2000);
        Invalid("null stage",n=>n["effects"][0]["stages"][0]=null);
        Invalid("invalid nested fields",n=>n["effects"][0]["knobs"][0]["links"][0]["from"]=null);
        Invalid("bad version",n=>n["version"]="1");
        Invalid("empty extension",n=>{n["instruments"]=new JsonArray();n["windows"]=new JsonArray();n["effects"]=new JsonArray();});
        File.WriteAllBytes(test,new byte[PluginStore.MaxBytes+1]);Reject(()=>PluginStore.Read(test),"file size bound");
        File.WriteAllText(test,"{\"name\":\"Duplicate\","+original[1..]);Reject(()=>PluginStore.Read(test),"duplicate property");
        File.WriteAllText(test,original,new UTF8Encoding(true));
        Check(PluginStore.Read(test).Package.Id==pack.Id,"UTF-8 BOM and uppercase extension");
        Reject(()=>PluginStore.Read("tests/fixtures/Legacy-0.0.2.otoloom"),"reject project file as plugin");
        Check(!PluginChanges.Notify(true),"no plugin editor listening before startup");
        using var firstEditor=PluginChanges.Listen();
        using var secondEditor=PluginChanges.Listen();
        Check(firstEditor!=null&&secondEditor!=null&&PluginStore.Install(sample,shellOpen:true)&&
            firstEditor.Read()==true&&secondEditor.Read()==true&&firstEditor.Read()==null&&secondEditor.Read()==null,
            "shell registration signals every open editor exactly once");
        Reject(()=>PluginStore.Install(sample),"reject unconfirmed replacement");
        var disk=PluginStore.Location(pack.Id);
        Check(File.ReadAllText(disk)==original,"exact verified bytes copied to profile");
        var prior=PluginStore.Find(pack.Id);
        File.WriteAllText(disk,original.Replace("Glass Garden","Glass Garden II"));
        Reject(()=>PluginStore.Change(prior,true),"same-version change prevents stale removal");
        Reject(()=>PluginStore.Install(sample,prior),"same-version change prevents stale replacement");
        PluginStore.Install(sample,PluginStore.Find(pack.Id));
        Check(firstEditor.Read()==false&&secondEditor.Read()==false,"internal update refreshes other editors without opening the manager");
        File.WriteAllText(Path.Combine(PluginStore.Root,"pack.broken.otoroomp"),"{");
        Check(PluginStore.Load() is {Installed.Length:1,Warnings.Length:1},"broken neighbor isolated");
        File.Delete(Path.Combine(PluginStore.Root,"pack.broken.otoroomp"));
        var broken=Enumerable.Range(0,80).Select(i=>PluginStore.Location("broken."+i)).ToArray();
        foreach(var path in broken)File.WriteAllText(path,"{");
        var manyBroken=PluginStore.Load();
        Check(manyBroken.Installed.Single().Package.Id==pack.Id&&manyBroken.Warnings.Length==65,
            "limit warning rows without masking a valid plugin or using registration slots");
        foreach(var path in broken)File.Delete(path);
        Reset(s,new Song{Bpm=126,Bars=2});
        s.Current.Add(0,60,120);s.Current.Add(140,67,90);s.Commit();
        var initial=Render(s.Song);
        s.ReloadPlugins(true);view("PluginManager");
        string tab=pack.Windows[0].ToolId(pack.Id);
        Check(s.Workspace.All.Any(t=>t.Id==tab)&&!s.Workspace.Visible(tab)&&!s.Modified,"plugin tool registered without modifying song");
        var instrument=s.SoundBrowser.Matching("プラグイン 硝子").Single();
        var echo=s.FxBrowser.Matching("otoroomp エコー").Single();
        Check(s.SoundBrowser.Matching("example.glass-garden").Count()==2&&instrument.Index==Sounds.Length&&echo.Index==Effects.All.Length,"library search, category and append-only built-in IDs");
        s.OpenSounds();var search=Find<TextBox>(s.SoundBrowser).Single();search.Text="otoroomp";view("PluginSounds");
        s.Workspace.Activate(tab);view("PluginWindow");
        var pane=(PluginPane)((ToolViewport)s.Workspace.All.Single(t=>t.Id==tab).Body).Content;
        void Click(string key){Press(Find<Button>(pane).Single(b=>b.Tag as string==key));view("");}
        Click("preview.bell");
        var audition=new float[8192];s.Audio.Read(audition,0,audition.Length);
        Check(s.Audio.PreviewSound==instrument.Index&&Rms(audition)>.001,"audition plugin sound from panel");
        Click("preview.bell");Check(s.Audio.PreviewSound==-1,"stop preview");
        Click("instrument.bell");
        Check(s.Item.Instrument=="硝子の鍵盤"&&s.Item.Tone?.Harmonics?.Length==11&&s.Item.Notes.Count==2&&s.Modified,"apply authored additive instrument without losing notes");
        var dry=Render(s.Song);
        Check(Rms(dry)>.005&&!dry.SequenceEqual(initial)&&dry.SequenceEqual(Render(s.Song,93)),"custom waveform rendered independent of block size");
        var changed=s.Song.Copy();changed.Tracks[0].Item.Tone=changed.Tracks[0].Item.Tone with{Harmonics=[100]};
        Check(!dry.SequenceEqual(Render(changed)),"authored partial amplitudes affect samples");
        var pitch=s.Item;
        pitch.Automation=[new("Pitch",[new(0,0),new(120,140)])];
        Check(!dry.SequenceEqual(Render(s.Song))&&Render(s.Song,89).SequenceEqual(Render(s.Song)),"custom wave retains pitch automation");
        pitch.Automation=null;
        Click("effect.dew");
        var fx=s.Chain.Single();
        Check(fx.Info.Name=="朝露エコー"&&fx.Valid()&&fx.Info.A.Name=="距離"&&fx.Info.B.Name=="揺れ","routed effect is one editable insert");
        var wet=Render(s.Song);
        Check(!wet.SequenceEqual(dry)&&wet.SequenceEqual(Render(s.Song,91)),"effect macros render independent of callback size");
        fx.Mix=0;Check(dry.SequenceEqual(Render(s.Song)),"dry effect bypass");
        fx.Mix=78;fx.A=92;Check(!wet.SequenceEqual(Render(s.Song)),"macro moves multiple targets");
        fx.SetLane("A",new("A",[new(0,32),new(223,83)]));fx.SetLane("Mix",new("Mix",[new(0,0),new(137,99)]));
        var moving=Render(s.Song);
        Check(fx.Valid()&&!moving.SequenceEqual(wet)&&moving.SequenceEqual(Render(s.Song,113)),"automation, mix and absolute time alignment");
        s.Workspace.Activate(tab);view("");Click("tool.fxpanel");view("PluginEffect");
        Check(s.Workspace.IsCurrent("fxpanel"),"panel opens standard tools");
        var chain=s.CapturePreset(PresetKind.Chain,"朝露",true);
        var preset=PresetFiles.Save(chain);Check(PresetFiles.Load(preset).Chain.Single().Program.Valid(),"authored effect in chain preset");
        var songFile=Path.Combine(dir,"試奏.otoroom");
        s.Song.Save(songFile);
        Check(Render(Song.Load(songFile)).SequenceEqual(moving),"plugin program and knobs round trip");
        s.Workspace.Activate(tab);view("");Click("newInstrument.mist");
        Check(s.Item.Instrument=="朝もやパッド"&&s.Current.Items.Count==2,"add plugin instrument as a new part");
        s.Undo();Check(s.Current.Items.Count==1&&s.Item.Instrument=="硝子の鍵盤","undo plugin insertion");
        s.Workspace.Activate(tab);view("");Click("command.playPause");Check(s.Audio.Playing,"play from custom window");
        Click("command.stop");Check(!s.Audio.Playing&&s.PositionTick==0,"stop from custom window");
        s.Workspace.Float(tab);view("");
        var layout=s.Workspace.CaptureLayout();
        Check(s.Workspace.Floating(tab),"custom tool can detach");
        var parent=Window.GetWindow(pane);parent.Height=675;parent.Width=468;parent.UpdateLayout();
        var contents=(FrameworkElement)parent.Content;
        Smoke.Png(contents,(int)contents.ActualWidth,(int)contents.ActualHeight,Output+"Floating.png");
        Check(Find<Button>(s.PluginPanel).Any(b=>b.ToolTip as string=="戻す　硝子の演奏室"),"manager follows the detached state");
        File.WriteAllText(test,original.Replace("硝子の演奏室","演奏室・改訂版").Replace("硝子の鍵盤","鍵盤・改訂版"));
        PluginStore.Install(PluginStore.Read(test),PluginStore.Find(pack.Id));
        s.ReloadPlugins();view("");
        Check(s.Workspace.Floating(tab)&&parent.Title.Contains("演奏室・改訂版")&&
            s.SoundBrowser.Matching("鍵盤・改訂版").Single().Id==instrument.Id&&s.Item.Instrument=="硝子の鍵盤",
            "same-ID refresh updates detached title, keeps stable library key and preserves the existing song");
        Check(Render(s.Song).SequenceEqual(moving),"existing song audio is frozen across a live package update");
        PluginStore.Install(sample,PluginStore.Find(pack.Id));s.ReloadPlugins();view("");
        var stable=PluginStore.Find(pack.Id);
        PluginStore.Change(stable,false);s.ReloadPlugins();
        Check(!s.Workspace.All.Any(t=>t.Id==tab)&&!s.Workspace.Floating(tab)&&!s.SoundBrowser.Extensions.Any()&&!s.FxBrowser.Extensions.Any(),"disable removes windows and both libraries");
        var migrated=s.Workspace.ParseLayout(layout);
        Check(migrated.Root.Find(tab)==null&&!migrated.Hidden.Contains(tab)&&migrated.Floating.All(w=>!w.Tabs.Contains(tab)),"layout portable to machine without installed plugin");
        var next=original.Replace("\"1.0.0\"","\"1.0.1\"");File.WriteAllText(test,next);
        Reject(()=>PluginStore.Install(PluginStore.Read(test),stable),"concurrent disable invalidates earlier confirmation");
        PluginStore.Install(PluginStore.Read(test),PluginStore.Find(pack.Id));s.ReloadPlugins();
        Check(s.RoomPlugins.Installed.Single() is {Enabled:false,Package.Version:"1.0.1"},"update preserves disabled state");
        PluginStore.Change(PluginStore.Find(pack.Id),false);s.ReloadPlugins();s.Workspace.ApplyLayout(s.Workspace.ParseLayout(layout));view("");
        Check(s.Workspace.Floating(tab),"re-enable and restore detached tab");
        PluginStore.Change(PluginStore.Find(pack.Id),true);s.ReloadPlugins();
        Check(File.Exists(test)&&!File.Exists(disk)&&Render(Song.Load(songFile)).SequenceEqual(moving),"uninstall leaves source and saved audio unchanged");
        var tampered=JsonNode.Parse(File.ReadAllText(songFile));
        tampered["Tracks"][0]["Items"][0]["Effects"][0]["Program"]["Definition"]["Stages"][1]["Kind"]="vst";
        File.WriteAllText(Path.Combine(dir,"bad.otoroom"),tampered.ToJsonString());
        Reject(()=>Song.Load(Path.Combine(dir,"bad.otoroom")),"untrusted project cannot bypass package validation");
        string tiny=File.ReadAllText(Path.Combine(PluginInstaller.Samples,"FirstStep.otoroomp"));
        for(int i=0;i<PluginStore.MaxCount;i++){
            string id="example.test-"+i;
            File.WriteAllText(PluginStore.Location(id,i%2==0),tiny.Replace("example.first-step",id));
        }
        var full=PluginStore.Load();
        Check(full.Installed.Length==64&&full.Active.Count()==32&&full.Warnings.Length==0,"enabled and disabled packages share capacity");
        Reject(()=>PluginStore.Install(sample),"refuse registration over the per-profile limit");
        foreach(var entry in full.Installed)PluginStore.Change(entry,true);
        search.Text="";Reset(s,new Song());
    }
}
