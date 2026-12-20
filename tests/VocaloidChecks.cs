using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using NAudio.Midi;
using OtoRoom;
using static ExtendedChecks;

static class VocaloidChecks
{
    public static void Run(Studio s,Action<string> layout,bool scan)
    {
        var catalog=new VstCatalog();
        var empty=Path.GetFullPath("checks/NoEditor");
        var clock=VstSession.Scan("build/native/ClockInstrument.vst3").Single();
        Check(Vocaloid7.Find(catalog,empty)==null,"missing editor stays unregistered");
        Check(!Vocaloid7.IsEditor(clock),"test VST3 uses an independent class id");
        try{Vocaloid7.Scan(clock.Path);throw new Exception("other instrument accepted");}
        catch(InvalidDataException e){Check(e.Message.Contains(Vocaloid7.FileName),"wrong instrument rejected");}
        try{VstSession.Scan("VOCALOID7Bridge.vst3");throw new Exception("Bridge accepted");}
        catch(InvalidDataException e){Check(e.Message.Contains("ARA"),"ARA bridge is not an instrument");}
        if(scan){
            var path=Vocaloid7.Find(catalog)??throw new Exception("VOCALOID7 VSTi is not installed");
            var entry=Vocaloid7.Scan(path);
            Check(entry.Instrument&&entry.Id==Vocaloid7.ClassId&&entry.Vendor.Contains("Yamaha"),$"installed {entry.Name} {Vocaloid7.VersionOf(path)} detected without activation or playback");
        }
        var original=s.Song.Tracks.ToArray();
        var active=s.Item;var oldNotes=active.Notes.ToList();
        var cancelled=s.ConnectVocaloid7(clock.Path,false,new CancellationToken(true));Pump(cancelled);
        Check(cancelled.Result==null&&!s.VstBusy&&s.Workspace.IsEnabled&&!s.Audio.Plugins.Catalog.Items.Any(),"cancellation unlocks the studio");
        var failed=s.ConnectVocaloid7(clock.Path,false);Pump(failed);
        Check(failed.Result==null&&s.Item==active&&s.Song.Tracks.SequenceEqual(original)&&!s.Audio.Plugins.Catalog.Items.Any(),"failed attach leaves the song and catalog untouched");
        Check(s.Shortcuts.Count(c=>c.Id.StartsWith("vocaloid7"))==4,"connect, guide, lyric input and vocal MIDI shortcuts");
        var guide=new Border{Background=UI.B(UI.Bg),Child=s.Vocaloid7GuideContent(a=>{})};
        guide.Measure(new Size(590,double.PositiveInfinity));guide.Arrange(new Rect(0,0,590,guide.DesiredSize.Height));
        guide.UpdateLayout();Smoke.Png(guide,590,(int)Math.Ceiling(guide.ActualHeight),"checks/Vocaloid7Guide.png");
        Check(Find<TextBlock>(guide).Any(t=>t.Text.Contains("VOCALOID7VSTi.vst3")),"guide includes file name");
        Melody();
        // No third-party binary is needed. Use the regular native IPC and VST3
        // protocol to observe the clock, then a synthetic song entry for UI tests.
        var host=VstSession.Start(clock,clock.Make().External);
        var patch=new VstRegistration(Vocaloid7.ClassId,Vocaloid7.ClassId,"VOCALOID7 VSTi","Yamaha Corporation","",new string('0',64)).Make();
        patch.External.State=host.Snapshot();
        s.Audio.Plugins.Attach(patch,host);
        s.Seek(3*s.Song.Bar);s.CreateVocaloid7(patch);
        Check(s.Item.WholeSong&&s.Song.Tracks.Count==original.Length+1&&s.Item.From==0&&s.Item.End==s.Song.Duration&&oldNotes.SequenceEqual(active.Notes),"full-length separate track preserves source notes");
        int count=s.Song.Tracks.Count;s.SelectPart(0,0);
        var reconnect=s.ConnectVocaloid7();Pump(reconnect);
        Check(s.Item.Generator==patch&&s.Song.Tracks.Count==count&&reconnect.Result==patch&&host.EditorOpen,"repeat connect reuses host, track, item and native editor");
        layout("Vocaloid7Properties");
        host.CloseEditor();
        var link=s.Item;
        s.Song.Tracks.RemoveRange(0,original.Length);
        s.Index=0;s.Edit(()=>{s.Song.Bars=6;s.Song.Numerator=7;s.Song.Denominator=8;s.Song.Bpm=127;});
        Check(link.Span==s.Song.Duration&&s.Song.RequiredBars==1,"editor follows shorter song and new meter");
        s.Edit(()=>s.Song.Bars=10);
        Check(link.Span==s.Song.Duration&&s.Audio.HasMonitor,"editor follows longer song");
        var samples=new float[1024];
        void Block(bool play,int position,string description){
            s.Audio.Playing=play;
            s.Audio.Read(samples,0,samples.Length);
            var state=host.Snapshot();
            double Read(int i)=>BitConverter.ToDouble(state,8+i*8);
            Check(host.Healthy&&Read(0)==(play?1:0)&&Read(1)==position&&Read(2)==s.Song.Bpm&&Read(3)==s.Song.Numerator*100+s.Song.Denominator,description);
            Check(play?samples.Min()>.01:samples.Max()<-.01,"audio reaches mixer with correct playing flag");
        }
        host.Set(101,.5);s.ReceiveTransport();
        Check(s.PositionTick==192&&s.Audio.Playing,"VST3 transport callback starts at the requested quarter note");
        host.Set(101,0);s.ReceiveTransport();
        Check(!s.Audio.Playing&&s.PositionTick==192,"VST3 transport callback stops without rewinding");
        s.Seek(205);int at=s.Song.Frame(205);
        Block(false,at,"stopped position and tempo are sent to the VST3");
        Block(false,at,"monitoring leaves transport stationary");
        Block(true,at,"play starts at selected sample");
        Block(true,at+512,"continuous VST3 playback");
        s.Audio.Pause();
        Block(false,at+1024,"pause sends stopped transport");
        s.Seek(0);s.Tempo(145);
        Block(false,0,"stopped tempo edit and rewind");
        s.Edit(()=>link.Span=s.Song.Bar);s.Edit(()=>{link.FollowSong=false;link.Span=s.Song.Bar;link.Move(s.Song.Bar);});
        s.Seek(s.Song.Bar+96);
        Block(true,s.Song.Frame(s.Song.Bar+96)-s.Song.Frame(s.Song.Bar),"moved item sends local time");
        s.Audio.Pause();s.Edit(()=>link.Mute=true);
        Array.Fill(samples,1f);s.Audio.Read(samples,0,samples.Length);
        Check(!s.Audio.HasMonitor&&samples.All(v=>v==0),"muted editor has no monitor output");
        s.Edit(()=>{link.Mute=false;link.Move(0);link.FollowSong=true;});
        int pid=host.ProcessId;
        var copy=s.Song.Copy();
        var bounce=s.RenderWithEditors(copy,editors=>Task.Run(()=>{
            Check(editors.Single().Value==host&&editors.Single().Key!=patch,"export borrows running editor, never starts another instance");
            Synth.ExportWave(copy,"checks/Clock.wav",null,default,null,editors);
        }));
        Pump(bounce);
        Check(host.Healthy&&host.ProcessId==pid&&!host.Offline&&!s.VstBusy&&s.Workspace.IsEnabled,"editor restored after offline rendering");
        Check(AudioAsset.Read("checks/Clock.wav").Peak(0,4096)>.3,"WAV uses VST3 offline mode");
        var abort=s.RenderWithEditors(copy,editors=>Task.Run(()=>{
            using var offline=new Synth();offline.SetupExport(copy,null,default,editors);
            Check(host.Offline,"VST3 enters offline mode");
            throw new OperationCanceledException();
        }));
        try{Pump(abort);throw new Exception("render cancellation ignored");}catch(OperationCanceledException){}
        Check(host.Healthy&&!host.Offline&&!s.VstBusy&&s.Workspace.IsEnabled,"cancellation restores live editor and UI");
        s.Seek(0);Block(true,0,"playback after cancelled bounce");s.Audio.Pause();
        patch.External.State=[];
        Check(!host.EditorOpen&&s.FlushVst()&&patch.External.State.Length>16,"save captures a closed view with unsignalled state");
        s.Song.Save("checks/Sequencer.otoroom");
        var saved=Song.Load("checks/Sequencer.otoroom");
        Check(saved.Tracks[0].Item.WholeSong&&saved.Tracks[0].Item.Generator.External.State.SequenceEqual(patch.External.State),"project stores editor state and length mode");
        using var missing=new Synth();missing.SetSong(saved);
        var offline=saved.Tracks[0].Item.Generator;
        Check(missing.Plugins.Problem(offline)!=null&&missing.Plugins.Get(offline)==null,"unknown plugin is kept offline");
        s.RemovePart();Check(!host.Healthy&&!s.Audio.HasMonitor,"removing the song item releases only its host");
        s.Undo();
        Check(Vocaloid7.HasEditor(s.Song)&&!s.Audio.HasMonitor,"undo keeps the data without blocking on activation");
        layout("Vocaloid7Offline");
        VocaloidSyncChecks.Run(s,layout);
    }
    static void Melody()
    {
        var song=new Song{Bpm=137,Bars=8,Numerator=7,Denominator=8};
        var t=song.Tracks[0];int at=2*song.Bar;
        t.Add(at,66,72);t.Add(at,71,36);t.Add(at+72,69,24);t.Add(at+96,70,96);
        t.Notes[0].Lyric="そ";t.Notes[1].Lyric="ら";t.Notes[2].Lyric="きょ";
        const string path="checks/歌詞と和音.mid";
        Check(VocaloidMidi.Save(path,song,t.Notes)==2,"split overlapping notes into monophonic vocal lines");
        var mid=new MidiFile(path,true);
        var lyrics=mid.Events.SelectMany(t=>t.OfType<TextEvent>()).Where(e=>e.MetaEventType==MetaEventType.Lyric).ToList();
        Check(mid.DeltaTicksPerQuarterNote==480&&mid.Tracks==3&&lyrics.Count==4&&lyrics.Min(e=>e.AbsoluteTime)==at*5L&&
            lyrics.Any(e=>e.Data.SequenceEqual(Encoding.UTF8.GetBytes("きょ"))),"SMF type 1, 480 PPQ, UTF-8 lyric events and initial rest");
        var read=MidiIO.Read(path);
        Check(read.Tracks.Count==2&&read.Bpm==137&&read.Numerator==7&&read.Denominator==8,"vocal MIDI tempo, meter and channels");
        var notes=read.Tracks.SelectMany(t=>t.AllNotes).OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToList();
        Check(notes.Select(n=>n.Lyric).SequenceEqual(new[]{"そ","ら","きょ","あ"})&&notes.Select(n=>(n.Tick,n.Pitch,n.Length)).SequenceEqual(t.Notes.Select(n=>(n.Tick,n.Pitch,n.Length))),"Japanese lyrics, placeholder, pitches and timing round trip");
        var backing=Song.VocaloidBacking();
        backing.Save("checks/ひかりのつぶ - 伴奏.otoroom");
        Check(backing.Tracks[0].Mute&&backing.Tracks.Skip(1).All(t=>!t.Mute)&&!VstRack.Effects(backing).Any(),"demo accompaniment uses muted guide voice and needs no licensed plug-in");
        var demo=Song.VoiceDemo();
        VocaloidMidi.Save("checks/ひかりのつぶ - Vocal.mid",demo,demo.Tracks[0].AllNotes);
        var copy=MidiIO.Read("checks/ひかりのつぶ - Vocal.mid");
        Check(copy.Tracks[0].AllNotes.Select(n=>n.Lyric).SequenceEqual(demo.Tracks[0].AllNotes.Select(n=>n.Lyric)),"original demo vocal MIDI round trip");
    }
}
