using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OtoRoom;
using static ExtendedChecks;

static partial class VocaloidSyncChecks
{
    const string Folder="checks/Studio021/";
    static JsonObject Project()=>JsonNode.Parse("""
        {"version":{"major":7,"minor":0},"masterTrack":{"tempo":129},"tracks":[
         {"type":2,"name":"メイン","parts":[{"pos":0,"duration":7680,"notes":[
          {"pos":0,"duration":420,"number":64,"velocity":84,"lyric":"あ","phoneme":"a","aiExp":{"amplitudeWhole":0.61,"pitchDriftStart":0.2},"foreign":6},
          {"pos":480,"duration":420,"number":67,"velocity":92,"lyric":"お","phoneme":"o"},
          {"pos":960,"duration":420,"number":69,"velocity":94,"lyric":"い","phoneme":"i"},
          {"pos":1440,"duration":420,"number":67,"velocity":93,"lyric":"そ","phoneme":"s o"},
          {"pos":1920,"duration":420,"number":60,"velocity":90,"lyric":"ら","phoneme":"4 a"},
          {"pos":2400,"duration":420,"number":62,"velocity":91,"lyric":"へ","phoneme":"h e"},
          {"pos":2880,"duration":420,"number":64,"velocity":90,"lyric":"い","phoneme":"i"},
          {"pos":3360,"duration":420,"number":60,"velocity":84,"lyric":"く","phoneme":"k M"}
         ]}]}]}
        """).AsObject();
    static byte[] Pack(JsonObject root,int second=0)
    {
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true)){
            void Add(string name,byte[] contents){
                var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
                entry.LastWriteTime=new DateTimeOffset(2026,1,2,3,4,second,TimeSpan.Zero);
                using var body=entry.Open();body.Write(contents);
            }
            Add("Project/sequence.json",System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()));
            Add("Project/Audio/fixture",new byte[]{9,2,3,11});
        }
        return [..BitConverter.GetBytes(3),..BitConverter.GetBytes((int)buffer.Length+6),3,0,0,0,0,0,..buffer.ToArray(),0,0,0,0,0,0,0,0];
    }
    static JsonObject Inspect(byte[] state){
        using var archive=new ZipArchive(new MemoryStream(state,14,BitConverter.ToInt32(state,4)-6,false));
        using(var payload=archive.GetEntry("Project/Audio/fixture").Open()){
            var bytes=new byte[4];payload.ReadExactly(bytes);
            if(!bytes.SequenceEqual(new byte[]{9,2,3,11}))throw new Exception("other file was modified");
        }
        using var stream=archive.GetEntry("Project/sequence.json").Open();
        return JsonNode.Parse(stream).AsObject();
    }
    static VocaloidSequence.Part Part(byte[] data)=>VocaloidSequence.TryRead(data).Parts[0];
    static JsonNode Rows(JsonObject root)=>root["tracks"][0]["parts"][0]["notes"];
    static void Offline()
    {
        LivePlaybackHeader();
        DirectPitchChecks();
        var root=Project();
        var data=Pack(root);var a=Part(data);
        Check(a.Ai&&a.Count==8&&a.Matches(a.ToNotes(384,3072),384),"V7 linked notes from a moved item");
        Check(VocaloidSequence.TryRead(data).Equivalent(VocaloidSequence.TryRead(Pack(root,2))),"ignore ZIP timestamp churn");
        Check(VocaloidKana.Sound("キャ")=="k' a"&&VocaloidKana.Sound("ん")=="N\\"&&VocaloidKana.Sound("ー","i")=="i"&&
            VocaloidKana.Sound("ふ")=="p\\ M"&&VocaloidKana.Sound("空")==null,"V7 Japanese CV, long vowel, unrecognised lyric");
        var foreign=data.ToArray();foreign[8]=4;
        var wrong=Project();wrong["version"]["major"]=8;
        var bogus=Project();Rows(bogus)[0]["number"]=200;
        Check(VocaloidSequence.TryRead(foreign)==null&&VocaloidSequence.TryRead(data[..^1])==null&&
            VocaloidSequence.TryRead(Pack(bogus))==null&&VocaloidSequence.TryRead(Pack(wrong))==null,"reject foreign, truncated, corrupt or future write formats");
        var notes=a.ToNotes(384,3072);
        notes[0].Pitch=66;notes[0].Vocaloid=notes[0].Vocaloid with{Power=78,Fine=45,Attack=42,Release=32,StartDepth=64,EndDepth=75};
        notes[1].Lyric="きょ";
        var copy=a.Write(notes,384);var actual=Inspect(copy);
        Check(Rows(actual)[0]["foreign"].GetValue<int>()==6&&Rows(actual)[0]["aiExp"]["pitchDriftStart"].GetValue<double>()==.2&&
            Rows(actual)[1]["phoneme"].GetValue<string>()=="k' o"&&Rows(actual)[0]["aiExp"]["vibratoFollowingDepth"].GetValue<double>()==.75,
            "tuning writes six controls and keeps foreign fields and embedded media");
        var micro=Project();Rows(micro)[0]["pos"]=1;Rows(micro)[0]["duration"]=419;
        var part=Part(Pack(micro));var precise=part.ToNotes(0,3072);precise[0].Velocity=104;
        var row=Rows(Inspect(part.Write(precise,0)))[0];
        Check(row["pos"].GetValue<int>()==1&&row["duration"].GetValue<int>()==419,"untouched 480 PPQ positions are exact");
        var empty=Part(part.Write([],0));Check(empty.Count==0,"clear chosen part");
        var draft=a.ToNotes(0,3072).ToArray();
        var req=new VocaloidTransfer(data,data,a.Target,draft,0,3072,false,VocaloidDirection.Auto);
        int writes=0;byte[] current=Pack(Project(),4);
        VocaloidResult Run()=>req.Exchange(()=>current,b=>{current=b;writes++;});
        Check(Run().Change==VocaloidChange.None&&writes==0,"unchanged poll does not send an echo");
        draft[0].Pitch=65;draft[0].Length=100;
        Check(Run().Change==VocaloidChange.Hold&&writes==0,"overlapping notes never enter plugin");
        draft[0].Length=84;draft[0].Lyric="空";
        Check(Run().Change==VocaloidChange.Hold&&writes==0,"unresolved pronunciation keeps draft");
        draft[0].Vocaloid=draft[0].Vocaloid with{Phoneme="s o"};
        var other=Project();other["tracks"].AsArray().Add(JsonNode.Parse("""{"type":2,"name":"ハモリ","parts":[{"pos":1920,"duration":3840}]}"""));
        current=Pack(other);
        Check(Run().Change==VocaloidChange.Sent&&writes==1&&Inspect(current)["tracks"][1]["name"].GetValue<string>()=="ハモリ"&&
            Rows(Inspect(current))[0]["phoneme"].GetValue<string>()=="s o","rebase only chosen notes over a concurrent second track");
        current=copy;
        Check(Run().Change==VocaloidChange.Conflict&&writes==1&&current==copy,"simultaneous part edits never silently overwrite");
        req=req with{Direction=VocaloidDirection.Receive};
        Check(Run().Notes[0].Pitch==66&&writes==1,"explicit host wins");
        req=req with{Direction=VocaloidDirection.Replace};
        Check(Run().Change==VocaloidChange.Sent&&writes==2&&Part(current).ToNotes(0,3072)[0].Pitch==65,"explicit draft wins");
        current=data;writes=0;
        var rollback=req.Exchange(()=>current,b=>current=++writes==1?copy:b);
        Check(rollback.Change==VocaloidChange.Hold&&current==data&&writes==2,"mismatched readback restores the previous sequence");
        var second=VocaloidSequence.TryRead(Pack(other)).Parts[1];
        var newPart=second.Write([new(){Tick=384,Length=72,Pitch=68,Lyric="わ"}],0);
        Check(Part(newPart).SameNotes(a)&&VocaloidSequence.TryRead(newPart).Parts[1].ToNotes(0,3072).Single().Tick==384,"part offsets and independent track targeting");
    }
    public static void Run(Studio s,Action<string> layout){
        Directory.CreateDirectory(Folder);
        Offline();
        var reg=VstSession.Scan("build/native/SequenceInstrument.vst3").Single();
        var boot=reg.Make().External;boot.State=Pack(Project());
        Check(!Vocaloid7.IsEditor(reg),"sequence probe has an independent VST3 class");
        var host=VstSession.StartCore(reg,boot,default,true);
        var fx=new VstRegistration(Vocaloid7.ClassId,Vocaloid7.ClassId,"VOCALOID7 VSTi","", "",new string('0',64)).Make();
        fx.External.State=host.Snapshot();
        Check(Part(fx.External.State).Count==8,"sequence host initial state");
        WhileRestoring(host);
        try{host.ApplySequence(fx.External.State,host.Revision+1);throw new Exception("stale revision accepted");}
        catch(InvalidDataException){Check(host.Healthy,"stale host revision rejected without disconnect");}
        host.Set(101,.73);
        fx.External.State=host.Snapshot();
        host.ApplySequence(fx.External.State,host.Revision);
        host.Refresh();
        Check(Math.Abs(host.Controls.First(i=>i.Id==101).Value-.73)<1e-8,"score restore keeps independent controller parameter");
        fx.External.State=host.Snapshot();
        Linked(s,layout,fx,host);
    }
    public static void Linked(Studio s,Action<string> layout,Effect fx,VstSession host){
        s.Song=new Song{Bars=8};s.SelectTrack(0);s.Seek(0);
        s.Audio.Plugins.Attach(fx,host);s.CreateVocaloid7(fx);
        s.Workspace.Activate("roll");s.SetRollTool(RollTool.Draw,false);
        s.GridTicks=24;s.LengthTicks=48;
        layout("");s.Roll.OpenVocalView();layout("");
        Check(s.EditingVocaloid&&s.Item.Notes.Count==8&&fx.External.EditTarget!=null&&!s.ItemFocus&&s.Roll.IsVisible,"new editor opens in editable mode");
        int pid=host.ProcessId;
        Effect Active()=>s.Item.Generator;
        void Settle(string title){
            var until=Environment.TickCount64+14000;
            do{
                s.PollVocaloidSync();
                if(!host.Link.Pending&&host.Link.Work==null)break;
                Pump(Task.Delay(22));
            }while(Environment.TickCount64<until);
            Check(host.Healthy&&host.Link.Work==null&&!host.Link.Pending&&s.Audio.Plugins.Get(Active())==host&&host.ProcessId==pid&&
                host.Link.Issue=="",title+"　"+host.Link.Issue);
        }
        Settle("initial bidirectional handshake");
        var roll=s.Roll;var first=s.Item.Notes[0];
        s.EditLyric(first);layout("");
        var input=Find<TextBox>(s).First(t=>t.IsVisible&&t.ToolTip is string tip&&tip.StartsWith("かなを 1 音ずつ"));
        Check(input.Text==first.Lyric&&s.Selected.Single()==first,"double-click target goes to lyric input");
        input.Text="きょ";
        var enter=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(input),Environment.TickCount,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};
        input.RaiseEvent(enter);
        Check(enter.Handled&&first.Lyric=="きょ"&&s.Selected.Single()==s.Item.Notes[1],"Enter assigns a mora and selects next");
        s.NavigateLyric(-1,input);Check(s.Selected.Single()==first,"previous lyric");
        s.Selected.Clear();s.UpdateSelection();
        var plan=s.PlanLyrics(LyricScope.Item,LyricMode.Sequence,"きらきら ひかるよ");
        Check(s.ChangeLyrics(plan).GetAwaiter().GetResult()>0&&string.Concat(s.Item.Notes.Select(n=>n.Lyric))=="きらきらひかるよ","batch lyrics use only this editor part");
        s.Selected.Clear();s.UpdateSelection();s.Roll.Focus();
        Settle("debounced lyric changes");
        var live=Part(host.Snapshot());
        Check(live.Matches(s.Item.Notes,0)&&live.Phoneme(first)=="k' i","VST3 readback including phonemes and row bindings");
        layout("Studio021/VocaloidPiano");
        var tuning=new VocaloidTuningView([first,s.Item.Notes[1]],live);
        tuning.Values[1].Text="72";tuning.Values[2].Text="63";
        Check(tuning.Valid&&tuning.Apply(first) is {Power:72,Attack:63,Fine:null},"only changed tuning controls");
        s.Edit(()=>{first.Vocaloid=tuning.Apply(first);});
        Settle("tone and expression commit");
        Check(Part(host.Snapshot()).Adjustment(first,"amplitudeWhole")==72,"normalised expression readback");
        var box=new Border{Child=new VocaloidTuningView([first],Part(host.Snapshot())),Background=UI.B(UI.Bg),Padding=new Thickness(18)};
        box.Measure(new Size(448,620));box.Arrange(new Rect(0,0,448,box.DesiredSize.Height));box.UpdateLayout();
        Smoke.Png(box,448,(int)Math.Ceiling(box.ActualHeight),"checks/Studio021/VocaloidTuning.png");
        roll.Start=0;roll.Center();layout("");
        TestPencil(s,roll,layout,Settle,host);
        var loc=roll.Cell(772,66);
        Check(loc.X<roll.ActualWidth&&roll.Press(loc),"draw linked note");
        roll.Release();var extra=s.Item.Notes.Last();
        Check(extra.Tick==768&&extra.Length==48&&extra.Pitch==66&&extra.Lyric=="あ","new note has a singable lyric");
        roll.Press(roll.Cell(778,66));roll.MoveTo(roll.Cell(802,68));roll.Release();
        Check(extra.Tick==792&&extra.Pitch==68,"drag timing and pitch");
        roll.Press(roll.Cell(839,68));roll.MoveTo(roll.Cell(863,68));roll.Release();
        Check(extra.Length==72,"drag right edge to resize");
        roll.Press(roll.VelocityCell(extra.Tick,113));roll.Release();
        Check(extra.Velocity is 112 or 113,"velocity edit");
        s.Selected=[extra];s.AssignLyrics("そ");
        Settle("consecutive gestures coalesce into the final phrase");
        Check(Part(host.Snapshot()).Matches(VocaloidTransfer.Ordered(s.Item),0),"9 notes and timing match");
        s.PreviewVocaloid();Check(s.Audio.PreviewSound==-3,"local pitch preview");s.Audio.StopPreview();
        roll.Press(roll.Cell(799,68),MouseButton.Right);roll.Release();
        Settle("right-click erase");
        Check(s.Item.Notes.Count==8&&Part(host.Snapshot()).Count==8,"erase reaches editor");
        s.Undo();Settle("undo retains the loaded session");
        Check(s.Item.Notes.Count==9&&Part(host.Snapshot()).Count==9,"undo restores the ninth note in both views");
        s.Undo(true);Settle("redo retains the loaded session");
        Check(s.Item.Notes.Count==8&&Part(host.Snapshot()).Count==8,"redo restores the deletion");

        // Start a background send and make a second edit before its UI result.
        s.Edit(()=>s.Item.Notes[2].Pitch=66);
        host.Link.Due=0;s.PollVocaloidSync();
        Check(host.Link.Work!=null,"send runs off the dispatcher");
        s.Edit(()=>s.Item.Notes[2].Pitch=70);Settle("edit during transfer is retained");
        Check(Part(host.Snapshot()).ToNotes(0,3072)[2].Pitch==70,"latest pitch wins");
        s.Audio.Playing=true;s.Edit(()=>s.Item.Notes[2].Velocity=79);
        Settle("sync during running transport");
        Check(s.Audio.Playing&&Part(host.Snapshot()).ToNotes(0,3072)[2].Velocity==79,"live velocity reaches editor without Stop");
        Active().External.DeferWhilePlaying=true;
        s.Edit(()=>s.Item.Notes[2].Velocity=73);
        host.Link.Due=0;s.PollVocaloidSync();
        Check(host.Link.Work==null&&host.Link.Pending,"running transport queues state edits");
        Check(s.FlushVst()&&host.Link.Pending,"save during playback keeps the edit queued until Stop");
        s.Audio.Pause();Settle("stop drains deferred edits");
        Check(Part(host.Snapshot()).ToNotes(0,3072)[2].Velocity==73,"deferred velocity reaches editor");
        Active().External.DeferWhilePlaying=false;
        void Remote(int pitch){
            var old=Part(host.Snapshot());
            var notes=old.ToNotes(0,3072);notes[0].Pitch=pitch;
            host.ApplySequence(old.Write(notes,0),host.Revision);
        }
        Remote(69);host.Link.Due=0;Settle("receive unsignalled host edits");
        Check(s.Item.Notes[0].Pitch==69,"editor to piano roll, last change "+host.Link.Last);
        Remote(66);s.Edit(()=>s.Item.Notes[0].Pitch=61);
        Check(!s.SyncVocaloid(Active(),host,VocaloidDirection.Auto)&&host.Link.Last==VocaloidChange.Conflict&&
            s.Item.Notes[0].Pitch==61&&Part(host.Snapshot()).ToNotes(0,3072)[0].Pitch==66,"concurrent host and piano edits held for choice");
        layout("Studio021/Conflict");
        Check(s.FlushVst()&&Active().External.DraftBase!=null,"save both sides of an unresolved conflict");
        s.Song.Save(Folder+"Conflict.otoroom");
        var restored=Song.Load(Folder+"Conflict.otoroom").Tracks[s.Index].Item;
        var transfer=VocaloidTransfer.Create(restored,null,3072,VocaloidDirection.Auto);
        var actual=restored.Generator.External.State;
        var decision=transfer.Exchange(()=>actual,_=>throw new Exception("conflicted draft sent after reload"));
        Check(decision.Change==VocaloidChange.Conflict&&restored.Notes[0].Pitch==61&&Part(actual).ToNotes(0,3072)[0].Pitch==66,
            "project reload preserves both pitches and never auto-sends stale rows");
        var selected=(transfer with{Direction=VocaloidDirection.Replace}).Exchange(()=>actual,b=>actual=b);
        Check(selected.Change==VocaloidChange.Sent&&selected.Part.ToNotes(0,3072)[0].Pitch==61&&
            selected.Part.Adjustment(selected.Part.ToNotes(0,3072)[0],"amplitudeWhole")==72,
            "local conflict recovery keeps original per-note expression");
        Check(s.SyncVocaloid(Active(),host,VocaloidDirection.Receive)&&s.Item.Notes[0].Pitch==66,"manual recovery adopts external phrase");
        Check(Active().External.DraftBase==null,"successful resolution releases the draft backup");
        var mode=s.ScoreSources().Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"自動同期"));
        mode.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        s.Edit(()=>s.Item.Notes[0].Pitch=68);
        host.Link.Due=0;s.PollVocaloidSync();
        Check(Active().External.SyncPaused&&host.Link.Work==null&&s.FlushVst()&&Part(host.Snapshot()).ToNotes(0,3072)[0].Pitch==66,"paused autosync retains a separate draft");
        Check(s.SyncVocaloid(Active(),host,VocaloidDirection.Auto)&&Part(host.Snapshot()).ToNotes(0,3072)[0].Pitch==68,"manual send while paused");
        mode.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        s.Edit(()=>s.Item.Notes[0].Pitch=64);
        Check(s.FlushVst()&&Part(host.Snapshot()).ToNotes(0,3072)[0].Pitch==64,"save drains queue without waiting for timer");
        s.Song.Save(Folder+"Roundtrip.otoroom");
        var saved=Song.Load(Folder+"Roundtrip.otoroom").Tracks[s.Index].Item;
        Check(saved.Generator.External.EditTarget==Active().External.EditTarget&&Part(saved.Generator.External.State).Matches(saved.Notes,0),
            "linked notes, target, tuning and VST state survive project roundtrip");
        s.Width=1100;s.Height=684;layout("Studio021/Compact");
        Check(roll.ActualHeight>105&&input.IsVisible&&input.ActualWidth>=75,"compact piano and lyric input remain available");
        s.Width=1440;s.Height=900;layout("");
        s.ToggleDraft();layout("");
        Check(s.SequencerNotes?.Count==8&&!s.EditingVocaloid&&!input.IsVisible,"read-only overview remains separate");
        s.ToggleDraft();layout("");
        Check(s.EditingVocaloid&&input.IsVisible&&host.Healthy,"return from overview without a second host");
        ConversionChecks(s,layout,Settle,host);
    }
}
