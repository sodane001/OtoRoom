using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using NAudio.Wave;
using NAudio.Midi;
using OtoRoom;
using static OtoRoom.Music;

static class ExtendedChecks
{
    public static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("OK   "+label);}
    public static void Pump(Task task)
    {
        var frame=new DispatcherFrame();var current=Dispatcher.CurrentDispatcher;
        task.ContinueWith(_=>current.BeginInvoke(()=>frame.Continue=false),TaskScheduler.Default);
        Dispatcher.PushFrame(frame);task.GetAwaiter().GetResult();
    }
    public static IEnumerable<T> Find<T>(DependencyObject root)
    {
        if(root is T item)yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var v in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return v;
    }
    internal static VoiceBank TestVoice()
    {
        var dir="checks/テスト用音声";
        Directory.CreateDirectory(dir);
        File.WriteAllText(dir+"/character.txt","name=試験ボイス\r\n",Kana.Japanese);
        File.WriteAllText(dir+"/prefix.map","A4\t\t強\r\n",Kana.Japanese);
        File.WriteAllText(dir+"/oto.ini","音.wav=あ,12,63,-545,36,10\r\n音.wav=- あ強,20,32,7,24,6\r\n音.wav=a い,10,70,10,32,15\r\n音.wav=う,12,63,-545,36,10\r\n音.wav=み,12,63,-545,36,10\r\n音.wav=く,12,63,-545,36,10",Kana.Japanese);
        using(var wave=new WaveFileWriter(dir+"/音.wav",new WaveFormat(44100,16,1))){
            for(int i=0;i<44100;i++){double x=Math.Tau*220*i/44100;wave.WriteSample((float)(.54*Math.Sin(x)+.21*Math.Sin(2*x)));}
        }
        var b=VoiceBank.Open(dir);VoiceLibrary.Register(b,false);
        Check(b.Ref.Name=="試験ボイス"&&b.Resolve("あ",69).Alias=="- あ強"&&b.Resolve("い",62,"a").Alias=="a い"&&b.Resolve("あ",58).Cutoff==-545,"CP932 oto.ini, prefix.map and VCV aliases");
        Check(Kana.Split("きょうはいいてんき").Length==8&&Kana.Vowel("テ")=="e","mora and kana");
        return b;
    }
    static float[] Render(Song song)
    {
        using var synth=new Synth();synth.SetSong(song);synth.Playing=true;
        var audio=new float[44100*2];synth.Read(audio,0,audio.Length);return audio;
    }
    public static void Instrument(string directory)
    {
        var entries=VstSession.Scan(Path.Combine(directory,"note-expression-synth.vst3"));
        foreach(var e in entries)Console.WriteLine(e.Name+" "+e.Key);
        var r=entries.First(e=>e.Instrument);
        var patch=r.Make();var song=new Song{Bpm=120,Bars=2};
        var t=song.Tracks[0];t.Item.Generator=patch;t.Item.Tick=96;t.Item.Span=384;t.Add(128,64,240,112);t.Add(176,71,192,95);
        using var play=new Synth();play.Plugins.Catalog.Add(r);
        play.SetSong(song);Check(play.Plugins.Get(patch)!=null,"Steinberg VST3i initialized "+play.Plugins.Problem(patch));
        var host=play.Plugins.Get(patch);
        Check(host.OpenEditor(false)&&host.EditorHandle!=IntPtr.Zero,"native instrument editor");host.CloseEditor();
        play.Playing=true;var samples=new float[2*44100*3];play.Read(samples,0,samples.Length);
        Console.WriteLine("Peak "+samples.Max()+" "+host.Fault);
        Check(samples.Take(song.Frame(128)*2).All(x=>x==0)&&samples.Max()>.0001,"instrument uses local time and receives note events");
        play.Seek(200);Array.Clear(samples);play.Read(samples,0,44100);Check(samples.Max()>.0001,"seek retriggers held chord");
        play.Plugins.Capture(patch);song.Save("checks/Instrument.otoroom");var copy=Song.Load("checks/Instrument.otoroom");
        Check(copy.Tracks[0].Item.Generator.External.State.Length>0,"VST3 instrument state persists");
        Synth.Export(copy,"checks/Instrument.wav",catalog:play.Plugins.Catalog.Copy());
        Check(AudioAsset.Read("checks/Instrument.wav").Peak(0,100000)>.0001,"render VST3 instrument WAV");
    }
    public static void Run(Studio s,Action<string> layout)
    {
        s.OpenVoiceDemo();layout("VoiceDemo");
        Check(s.Score.StaffCount==6&&s.Current.Notes.Count==48&&s.Item.Vocal&&s.Audio.VoiceWarning==null,"singing demo with two different keyboard items");
        s.Song.Save("checks/ひかりのつぶ.otoroom");
        Synth.Export(s.Song,"checks/ひかりのつぶ.wav");
        Check(AudioAsset.Read("checks/ひかりのつぶ.wav").Peak(0,100000)>.01,"singing project renders");
        s.Workspace.Activate("score");s.Score.Scale(0);layout("VoiceScore");
        s.Workspace.Restore();
        var bank=TestVoice();
        s.New();s.AddSinger(bank.Ref.Id);
        var track=s.Current;var part=s.Item;
        s.Edit(()=>{track.Add(0,69,90);track.Add(96,72,92);track.Add(204,71,86);});
        Check(s.AssignLyrics("あいあ")==3&&part.Notes[1].Lyric=="い"&&s.Audio.VoiceWarning==null,"assign lyrics to shared part");
        layout("Singing");
        var voice=Render(s.Song);
        var crossings=Enumerable.Range(4410,13230).Count(i=>voice[i*2]<0&&voice[i*2+2]>=0)/.3;
        Console.WriteLine("Pitch "+crossings);
        Check(voice.Max()>.06&&Math.Abs(crossings-440)<12,"UTAU source 220 Hz shifted to A4");
        foreach(int keyNumber in new[]{54,57,60,64,67,72}){
            var transposed=s.Song.Copy();transposed.Tracks[0].Items[0].Notes[0].Pitch=keyNumber;
            var data=Render(transposed);
            double hz=440*Math.Pow(2,(keyNumber-69)/12.0);
            double Energy(double f){
                double left=0,right=0;
                for(int i=4410;i<17640;i++){double a=Math.Tau*f*i/44100;left+=data[2*i]*Math.Cos(a);right+=data[2*i]*Math.Sin(a);}
                return Math.Sqrt(left*left+right*right);
            }
            Check(Energy(hz)>5*Math.Max(Energy(hz*.95),Energy(hz*1.05)),"stable resampling "+KeyName(keyNumber));
        }
        s.Edit(()=>{part.Notes[0].Vibrato=88;part.Notes[0].Slide=-153;part.Notes[0].Detune=30;});
        Check(!voice.SequenceEqual(Render(s.Song)),"vibrato/slide affect audio");
        Ust.Save("checks/roundtrip.ust",part,124);var again=Ust.Load("checks/roundtrip.ust",bank.Ref,out var tempo);
        Check(tempo==124&&again.Notes[1].Lyric=="い"&&again.Notes[2].Tick==204&&again.Notes[0].Vibrato==88&&again.Notes[0].Slide==-153,"UST timing, rests, lyrics and tuning");
        s.Workspace.Place("utau","roll","上");s.Workspace.Activate("roll");layout("");
        s.VocalRoll.Center();s.Roll.Center();s.SetRollTool(RollTool.Select);layout("");
        s.VocalRoll.Press(s.VocalRoll.Cell(100,72));s.VocalRoll.Release();
        Check(s.Selected.Single()==part.Notes[1],"UTAU editor selects shared note");
        s.AssignLyrics("あ");s.Roll.Press(s.Roll.Cell(208,71));s.Roll.Release();s.AssignLyrics("あ");layout("SingingLinked");
        Check(s.Selected.Single()==part.Notes[2]&&s.Item.Notes.All(n=>n.Lyric=="あ"),"edits stay synchronized between two piano rolls");
        s.Song.Save("checks/voice.otoroom");var loaded=Song.Load("checks/voice.otoroom");
        Check(Render(loaded).SequenceEqual(Render(s.Song)),"voice project retains waveform");
        s.Selected.Clear();s.AssignLyrics("あ い う");s.UpdateSelection();layout("");
        Check(Render(s.Song).Max()>.03,"third vowel uses the selected registered bank");
        s.Workspace.Restore();s.NewPart(11,0);track.Add(0,42,18);track.Add(60,45,22);track.Add(96,38,26);
        s.Commit();s.Roll.Center();layout("Kit");
        Check(track.Items.Count==2&&track.Items[0].Vocal&&s.Item.Drums&&KeyName(42,true).Contains("ハイハット")&&KeyName(45,true).Contains("タム"),"GM drum labels and item isolation");
        s.InsertEffect(0);s.Workspace.Activate("fxpanel");layout("Knobs");
        foreach(var key in new[]{"low","peak","notch","radio","swap","comp","chorus","clip","lowshelf","lp24","dj","plate","pitch","stutter","rotary","amp","monobass","reverse","cathedral","air","freqshift","swell","dist"}){
            s.InsertEffect(Array.FindIndex(Effects.All,e=>e.Key==key));s.ChooseEffect(s.Chain.Last());layout("Panel-"+key);
            Check(Find<Dial>(s).Count()==(s.SelectedEffect.Info.B==null?2:3),"effect panel "+key);
            s.Edit(()=>s.Chain.RemoveAt(s.Chain.Count-1));
        }
        s.ChooseEffect(s.Chain.First());layout("");
        var dial=Find<Dial>(s).First();int value=dial.Value;
        dial.Apply(value==dial.Spec.High?value-1:value+1);dial.Finish();layout("");
        Check(s.Chain.Count==1&&s.Item.Effects[0]==s.SelectedEffect&&track.Items[0].Effects.Count==0,"knobs edit only the selected item");
        s.MovePart(0,Whole,true);var extra=s.Item;s.ApplySound(83,false);s.Edit(()=>{extra.Pan=-45;extra.Gain=80;track.CustomColor="#D1A841";});
        Check(track.Items.Count==3&&!extra.Drums&&track.Items[1].Drums&&extra.Effects[0]!=track.Items[1].Effects[0],"cloned item gets independent effect chain and instrument");
        s.Seek(Whole+Beat);s.SplitPart();Check(track.Items.Count==4&&track.Item.From==Whole+Beat,"split item into two");
        s.Workspace.Activate("score");s.Workspace.Activate("track");s.Seek(0);layout("AllParts");
        Check(s.Score.StaffCount==3,"score groups by layer and instrument");
        var midi=new MidiEventCollection(1,480);midi.AddTrack();
        midi.AddEvent(new PatchChangeEvent(0,1,0),0);midi.AddEvent(new PatchChangeEvent(475,1,33),0);
        foreach(int time in new[]{0,480,960,1440}){
            var ev=new NoteOnEvent(time,1,64,99,240);
            midi.AddEvent(ev,0);midi.AddEvent(ev.OffEvent,0);
        }
        var drum=new NoteOnEvent(120,10,42,91,30);
        midi.AddEvent(drum,0);midi.AddEvent(drum.OffEvent,0);
        midi.PrepareForExport();MidiFile.Export("checks/patches.mid",midi);
        var imported=MidiIO.Read("checks/patches.mid");
        Check(imported.Tracks.Count==2&&imported.Tracks[0].Items.Count==2&&imported.Tracks[0].Items[1].Notes.Count==3&&
            imported.Tracks[0].Items[0].Sound!=imported.Tracks[0].Items[1].Sound&&imported.Tracks[1].Item.Drums,"MIDI program change, channel 10 percussion and timing");
        var sampleSong=new Song{Bpm=160};sampleSong.Tracks[0].Add(0,60,96);MidiIO.Save(sampleSong,"checks/asset.mid");
        var task=s.ImportMaterials(["checks/asset.mid","tests/fixtures/Stereo24.wav","tests/fixtures/試験 440Hz.mp3"]);Pump(task);
        Check(task.Result==3&&s.Song.Materials.Count==3&&s.Current.Clips.Count==0,"material bin accepts MIDI WAV MP3 without forcing placement");
        Check(s.PlaceMaterial(0,0,0)&&s.PlaceMaterial(1,0,0)&&s.PlaceMaterial(2,0,0)&&s.Current.Clips.Count==2,"material placement overlaps audio and music");
        s.Song.Save("checks/Placed.otoroom");var project=Song.Load("checks/Placed.otoroom");layout("MediaAndNotes");
        Check(project.Materials.Count==3&&project.Tracks[0].Items.Count==5&&project.Tracks[0].Tint=="#D1A841","material and track color roundtrip");
        s.Workspace.Activate("actions");s.Workspace.Activate("mix");layout("Production");
        s.OpenSettings();layout("Options");
        var guide=new System.Windows.Controls.Border{Background=UI.B(UI.Bg),Child=s.VocalGuideContent(a=>{})};
        guide.Measure(new Size(545,double.PositiveInfinity));guide.Arrange(new Rect(0,0,545,guide.DesiredSize.Height));
        guide.UpdateLayout();Smoke.Png(guide,545,(int)Math.Ceiling(guide.ActualHeight),"checks/VocalGuide.png");
        s.SelectPart(0,1,false,false);
        var target=s.Item;int chain=s.Chain.Count;var before=target.Notes.ToArray();
        var plug=s.TryKeys("build/native/RoomKeys.vst3");Pump(plug);
        var patch=plug.Result;var host=patch==null?null:s.Audio.Plugins.Get(patch);
        Check(patch!=null&&target.Generator==patch&&patch.External.Instrument&&host is {Native:true}&&host.EditorHandle!=IntPtr.Zero,"Room Keys native instrument and guide workflow");
        Check(s.Chain.Count==chain&&s.Item==target&&before.SequenceEqual(target.Notes)&&target.Notes.Count>0,"instrument retains notes, selection and item effects");
        host.CloseEditor();host.Refresh();s.CommitControl(patch,host,host.Controls.First(),.734);layout("RoomKeys");
        Check(Math.Abs(host.Controls.First().Value-.734)<.001,"edit VST3i parameters");
        var example=new Song();example.Tracks[0].Item.Generator=patch.Copy();example.Tracks[0].Add(0,64,190);
        example.Save("checks/RoomKeys.otoroom");var reopened=Song.Load("checks/RoomKeys.otoroom");
        using var synth=new Synth();synth.Plugins.Catalog=s.Audio.Plugins.Catalog.Copy();synth.SetSong(reopened);
        var restored=synth.Plugins.Get(reopened.Tracks[0].Item.Generator);restored.Refresh();
        Check(Math.Abs(restored.Controls.First().Value-.734)<.001,"reopen VST3i parameter state");
        synth.Playing=true;var buffer=new float[44100];synth.Read(buffer,0,buffer.Length);
        Check(buffer.Max()>.01,"Room Keys receives notes and renders");
        s.Audio.Plugins.Catalog.Save("checks/keys-catalog.json");
        synth.Seek(0);synth.Playing=true;var continuous=new float[buffer.Length];
        synth.Read(continuous,0,8192);synth.SetSong(reopened);synth.Read(continuous,8192,continuous.Length-8192);
        Check(buffer.SequenceEqual(continuous),"VST3i sustain remains sample-identical after a UI refresh");
    }
}
