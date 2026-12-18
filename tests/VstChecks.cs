using OtoRoom;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

static class VstChecks
{
    const string V3="build/native/RoomTrim.vst3",V2="build/native/RoomDrive.dll";
    static void Test(bool pass,string name){if(!pass)throw new Exception(name);Console.WriteLine("OK   "+name);}
    static void Reject<T>(Action action,string name) where T:Exception
    {
        try{action();throw new Exception(name);}catch(T){Console.WriteLine("OK   "+name);}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr prev,string cls,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    static float[] Tone(VstSession host,double mix=1)
    {
        var data=Enumerable.Range(0,1024).Select(i=>i%2==0?.4f:.2f).ToArray();
        host.ProcessBlock(data,data.Length,0,mix);return data;
    }
    static float[] Mix(Song song,VstCatalog catalog)
    {
        using var audio=new Synth();
        audio.Plugins.Catalog=catalog;
        audio.SetSong(song);audio.Playing=true;var samples=new float[18848];
        audio.Read(samples,0,samples.Length);return samples;
    }
    static void Native(VstRegistration info)
    {
        var patch=info.Make().External;
        using(var host=VstSession.Start(info,patch))
        {
            Test(host.Healthy&&host.Native&&host.OpenEditor(false)&&host.EditorOpen,info.Name+" real native editor attached (hidden)");
            var child=FindWindowEx(host.EditorHandle,0,"Static",info.Name);
            Test(child!=0&&GetWindowThreadProcessId(child,out int pid)!=0&&pid==host.ProcessId,info.Name+" editor child owned by its isolated host");
            float wet=Tone(host)[0];int before=host.Revision;
            SendMessage(child,0x0201,1,128|(98<<16));SendMessage(child,0x0202,0,128|(98<<16));
            host.Refresh();
            Test(host.Revision>before&&Math.Abs(host.Controls[0].Value-.25)<.005,info.Name+" native action updates controller");
            host.Reset();
            Test(Math.Abs(Tone(host)[0]-wet)>0.001,info.Name+" native edit drives audio");
            patch.State=host.Snapshot();
            host.CloseEditor();
            Test(!host.EditorOpen&&host.OpenEditor(false),info.Name+" close and reopen editor");
        }
        using var again=VstSession.Start(info,patch);
        Test(Math.Abs(again.Controls[0].Value-.25)<.005,info.Name+" restores native state");
    }
    public static void Core()
    {
        var reg=VstSession.Scan(V3);
        Test(reg.Count==2&&reg.All(r=>r.Format=="VST3")&&reg.Select(r=>r.Id).Distinct().Count()==2,"VST3 multi-class scan");
        var trim=reg.Single(r=>r.Name=="Room Trim");
        var drive=VstSession.Scan(V2).Single();reg.Add(drive);
        Test(drive.Format=="VST2"&&drive.Name=="Room Drive","Windows x64 VST2 scan");
        string bundle="checks/互換 テスト/RoomTrim.vst3";
        string folder=Path.Combine(bundle,"Contents","x86_64-win");
        Directory.CreateDirectory(folder);File.Copy(V3,Path.Combine(folder,"RoomTrim.vst3"),true);
        Test(VstSession.Scan(bundle).Select(e=>e.Id).SequenceEqual(reg.Take(2).Select(e=>e.Id)),"VST3 bundle with spaces and Unicode");
        File.WriteAllText("checks/invalid.dll","not a PE");
        Reject<InvalidDataException>(()=>VstSession.Scan("checks/invalid.dll"),"reject invalid DLL before load");
        Reject<InvalidDataException>(()=>VstSession.Start(trim with{Hash=new string('0',64)},trim.Make().External),"reject changed VST binary");
        var catalog=new VstCatalog();foreach(var item in reg)catalog.Add(item);
        catalog.Save("checks/catalog.json");catalog=VstCatalog.Read("checks/catalog.json");
        Test(catalog.Items.Count()==3&&catalog.Find(trim.Id)==trim,"persistent effect catalog");
        var fx=trim.Make();
        using(var host=VstSession.Start(trim,fx.External)){
            Test(!host.Native&&!host.OpenEditor(false)&&host.Controls.Length==4&&host.Controls[0].Title.Contains("ゲイン")&&host.Controls[3].Steps==1,"generated panel has VST3 labels, defaults and switches");
            Test(Math.Abs(Tone(host)[0]-.4)<.0001,"unity DSP");
            host.Set(101,.25);host.Refresh();
            Test(host.Controls[0].Value==.25&&host.Controls[0].Caption.StartsWith("50"),"controller refresh with plugin unit");
            Test(Math.Abs(Tone(host)[0]-.2)<.0001&&Math.Abs(Tone(host,.5)[1]-.15)<.0001,"50% trim and partial wet mix");
            host.Set(104,1);Test(Math.Abs(Tone(host)[0]+.2)<.0001,"discrete polarity inversion");
            host.Set(104,0);fx.External.State=host.Snapshot();
        }
        using(var restored=VstSession.Start(trim,fx.External))
            Test(restored.Controls[0].Value==.25&&Math.Abs(Tone(restored)[0]-.2)<.0001,"state restore before audio starts");
        Native(reg.Single(i=>i.Name=="Room Air"));Native(drive);
        var song=new Song{Bars=1};var track=song.Tracks[0];track.Add(0,69,96);
        var dry=Mix(song,catalog);
        track.Effects.Add(fx);
        song.Save("checks/VstTrack.otoroom");
        var reload=Song.Load("checks/VstTrack.otoroom");var wet=Mix(reload,catalog);
        Test(!File.ReadAllText("checks/VstTrack.otoroom").Contains("RoomTrim.vst3")&&wet.Max()>0&&wet.Max()<dry.Max()*.6,"track VST patch roundtrip without a module path");
        Test(Mix(reload,new VstCatalog()).SequenceEqual(dry),"unregistered effect bypassed on playback");
        Reject<InvalidOperationException>(()=>Synth.Export(reload,"checks/Missing.wav",catalog:new()),"missing effect prevents silent export errors");
        fx.Enabled=false;Test(Mix(song,catalog).SequenceEqual(dry),"disabled effect transparent");
        Synth.Export(song,"checks/Dry.wav",catalog:new());
        Synth.Export(reload,"checks/Wet.wav",catalog:catalog);
        Test(new FileInfo("checks/Wet.wav").Length==new FileInfo("checks/Dry.wav").Length&&!File.ReadAllBytes("checks/Wet.wav").SequenceEqual(File.ReadAllBytes("checks/Dry.wav")),"VST processed offline WAV");
        track.Effects.Clear();track.Notes.Clear();var clip=AudioClip.Create(AudioAsset.Read("tests/fixtures/試験 440Hz.mp3"),"test");
        track.Clips.Add(clip);
        dry=Mix(song,catalog);fx.Enabled=true;clip.Effects.Add(fx);song.Save("checks/VstClip.otoroom");
        var readClip=Song.Load("checks/VstClip.otoroom");wet=Mix(readClip,catalog);
        Test(wet.Max()>0&&wet.Max()<dry.Max()*.6,"MP3 clip VST rack processes embedded audio");
        using var isolated=VstSession.Start(trim,fx.External);
        using var child=Process.GetProcessById(isolated.ProcessId);
        Test(child.MainModule.FileName==Path.Combine(AppContext.BaseDirectory,"OtoRoom.VstHost.exe"),"test host is private copy");
        child.Kill();child.WaitForExit(2000);
        Test(!isolated.Healthy&&Tone(isolated)[0]==.4f&&isolated.Fault!=null,"host failure keeps source audio intact");
    }
    public static void Sdk(string directory)
    {
        foreach(var name in new[]{"adelay","again"})
        {
            var plugins=VstSession.Scan(Path.Combine(directory,name+".vst3"));
            foreach(var info in plugins)
            {
                Console.WriteLine("SDK  "+info.Name+" by "+info.Vendor);
                var patch=info.Make().External;
                using(var host=VstSession.Start(info,patch)){
                    Console.WriteLine("     "+string.Join(" | ",host.Controls.Select(p=>p.Title+" "+p.Caption)));
                    Test(host.Healthy&&host.Controls.Length>0,info.Name+" initialization");
                    if(host.Native)Test(host.OpenEditor(false)&&host.EditorOpen,info.Name+" native IPlugView attached");
                    else Test(!host.OpenEditor(false),info.Name+" generated UI");
                    var ctrl=host.Controls.First(c=>c.Steps==0);
                    float wet=Tone(host)[0];
                    host.Set(ctrl.Id,.3);host.Refresh();
                    var after=Tone(host);
                    Test(host.Healthy&&after.All(float.IsFinite),info.Name+" DSP");
                    if(name=="again")Test(Math.Abs(wet-after[0])>.001,info.Name+" changed gain");
                    patch.State=host.Snapshot();host.CloseEditor();
                }
                using var restore=VstSession.Start(info,patch);
                Test(Math.Abs(restore.Controls.First(c=>c.Steps==0).Value-.3)<.002,info.Name+" state loaded");
            }
        }
    }
    public static void UI(Studio studio,Action<string> layout)
    {
        var prior=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(studio.Dispatcher));
        void Pump(Func<bool> until)
        {
            long limit=Environment.TickCount64+30000;
            while(!until()){
                if(Environment.TickCount64>limit)throw new TimeoutException();
                studio.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);Thread.Sleep(2);
            }
        }
        T Result<T>(Task<T> task){Pump(()=>task.IsCompleted);return task.GetAwaiter().GetResult();}
        ContextMenu Menu(string name)=>(ContextMenu)typeof(Studio).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(studio,null);
        void Open(string name){
            var sub=Menu("ToolbarMenu").Items.OfType<MenuItem>().Single(m=>m.HasItems);
            var item=sub.Items.OfType<MenuItem>().Single(m=>m.Header as string==name);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,item));
            Pump(()=>!studio.VstBusy);layout("");
        }
        try{
            var dock=studio.Workspace;
            int original=studio.Chain.Count;
            Test(Menu("Files").Items.OfType<MenuItem>().Any(m=>m.Header as string=="VSTエフェクトを読み込む…"),"File > load VST effects");
            Test(Menu("Files").Items.OfType<MenuItem>().Any(m=>m.Header as string=="VST3フォルダーを読み込む…"),"File > load VST3 bundle");
            Test(Result(studio.RegisterVst([V2,V3,V2]))==3&&studio.Chain.Count==original&&dock.IsCurrent("vst"),"multi-select registration without changing song");
            layout("VstLibrary");
            foreach(var menuName in new[]{"ToolbarMenu","Files"}){
                var popup=Menu(menuName);
                popup.Measure(new Size(500,620));popup.Arrange(new Rect(popup.DesiredSize));popup.UpdateLayout();
                if(popup.ActualWidth>0&&popup.ActualHeight>0)
                    Smoke.Png(popup,(int)Math.Ceiling(popup.ActualWidth),(int)Math.Ceiling(popup.ActualHeight),"checks/"+menuName+".png");
            }
            Open("Room Trim");
            var fx=studio.Chain.Last();var host=studio.Audio.Plugins.Get(fx);
            Test(fx.External?.Name=="Room Trim"&&host!=null&&!host.Native&&dock.IsCurrent("vst"),"Tools > VST > name opens generated controls");
            layout("VstParameters");
            Open("Room Trim");Test(studio.Chain.Count==original+1&&host==studio.Audio.Plugins.Get(fx),"reopen without unwanted stacking");
            var number=InteractionChecks.All<Button>(dock).First(b=>b.ToolTip is string hint&&hint.Contains("クリックで数値入力"));
            InteractionChecks.InDialog(studio,number,dlg=>{
                var input=InteractionChecks.All<TextBox>(dlg).Single();
                Test(input.Text.StartsWith("100"),"generated editor uses plug-in units");
                input.Text="205";
                var ok=InteractionChecks.All<Button>(dlg).Single(b=>b.IsDefault);
                Test(!ok.IsEnabled,"invalid VST values cannot be applied");
                input.Text="５０";Test(ok.IsEnabled,"full-width input in native units");dlg.DialogResult=true;
            });
            Test(host.Controls[0].Value==.25,"commit generated control");
            studio.Undo();layout("");
            Test(studio.Audio.Plugins.Get(studio.Chain.Last()).Controls[0].Value==.5,"undo plug-in parameter");
            studio.Undo(true);layout("");
            Test(studio.Audio.Plugins.Get(studio.Chain.Last()).Controls[0].Value==.25,"redo plug-in parameter");
            var toggle=InteractionChecks.All<Button>(dock).First(b=>b.ToolTip is string hint&&hint.Contains("クリックで切り替え"));
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,toggle));
            Test(studio.Audio.Plugins.Get(studio.Chain.Last()).Controls.Last().Value==1,"generated two-state button");
            studio.Undo();layout("");
            var reg=studio.Audio.Plugins.Catalog.Items.Single(e=>e.Name=="Room Trim");
            var next=Result(studio.UseVst(reg,true));
            Test(next!=null&&studio.Chain.Count==original+2&&studio.Audio.Plugins.Get(next).Controls[0].Value==.5,"explicit separate VST instance");
            Open("Room Air");var air=studio.Audio.Plugins.Get(studio.Chain.Last());
            Test(air is {Native:true,EditorOpen:true}&&dock.IsCurrent("fx"),"Tools > VST > Room Air native VST3");
            studio.Edit(()=>studio.Current.Add(72,70,48));studio.Undo();
            Test(studio.Audio.Plugins.Get(studio.Chain.Last())==air&&air.EditorOpen,"note undo leaves unchanged VST instance and editor active");
            air.CloseEditor();Open("Room Air");
            Test(air.EditorOpen&&studio.Chain.Count==original+3,"reopen same editor");
            Open("Room Drive");
            Test(studio.Audio.Plugins.Get(studio.Chain.Last()) is {Native:true,EditorOpen:true},"Tools > VST > Room Drive native VST2");
            layout("VstRack");
            for(int i=0;i<8&&studio.Chain.Count>original;i++)studio.Undo();
            Test(studio.Chain.Count==original&&studio.Audio.Plugins.Sessions.Count==0,"remove VST and release child hosts");
            dock.Restore();layout("");
            studio.Song.Save("checks/VstBefore.otoroom");
            var clean=new Song{Bars=1};clean.Tracks[0].Effects.Add(reg.Make());
            clean.Save("checks/VstOpen.otoroom");
            studio.Open("checks/VstOpen.otoroom");Pump(()=>!studio.VstBusy);
            Test(studio.Song.Bars==1&&studio.Audio.Plugins.Get(studio.Chain.Single()) is {Healthy:true},"open a saved song with background VST initialization");
            studio.Open("checks/VstBefore.otoroom");Pump(()=>!studio.VstBusy);
            Test(studio.Audio.Plugins.Sessions.Count==0&&studio.Song.Bars==16,"release prior project's hosts");
            studio.New(true);layout("");
        }finally{SynchronizationContext.SetSynchronizationContext(prior);}
    }
}
