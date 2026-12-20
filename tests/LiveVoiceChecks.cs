using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Input;
using OtoRoom;
using static ExtendedChecks;

static partial class VocaloidSyncChecks
{
    static void WhileRestoring(VstSession host)
    {
        var snapshot=host.Snapshot();
        var pcm=new float[1024];
        host.ProcessBlock(pcm,pcm.Length,0,1);
        Check(pcm[1000]>.29f&&host.Healthy,"initial audio before sequencer update");
        string name=@"Local\OtoRoomSeqTest."+host.ProcessId;
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name+".ready");
        using var done=new EventWaitHandle(false,EventResetMode.ManualReset,name+".done");
        var task=Task.Run(()=>host.ApplySequence(snapshot,host.Revision));
        try{
            Check(ready.WaitOne(1500),"hold a running sequencer state change");
            host.ProcessBlock(pcm,pcm.Length,512,1);
            Check(!task.IsCompleted&&pcm[0]>.25&&pcm[32]<pcm[0]&&pcm[^1]==0,"audio callback fades out instead of waiting on the edit");
            Array.Fill(pcm,.8f);host.ProcessBlock(pcm,pcm.Length,1024,1);
            Check(!task.IsCompleted&&pcm.All(x=>x==0)&&host.Healthy,"transport advances during a slow project restore");
        }finally{done.Set();task.GetAwaiter().GetResult();}
        host.ProcessBlock(pcm,pcm.Length,1536,1);
        Check(pcm[0]>0&&pcm[0]<.01&&pcm[170]>pcm[0]&&pcm[1022]>.29f&&host.Healthy,"vocal audio resumes smoothly at the new transport position");
        host.RenderMode(true);host.ProcessBlock(pcm,pcm.Length,2048,1);
        Check(pcm.All(x=>Math.Abs(x-.6)<.001),"offline render includes the whole block");
        host.RenderMode(false);
    }
    static void ConversionChecks(Studio s,Action<string> layout,Action<string> settle,VstSession host)
    {
        s.Roll.Focus();s.Selected.Clear();s.UpdateSelection();
        var first=s.Item.Notes[0];int count=s.Song.Tracks.Count,slot=s.Index;
        s.Edit(()=>{
            first.Vocaloid=first.Vocaloid with{Power=91,Fine=29,Attack=93,Release=17,StartDepth=12,EndDepth=87};
            first.ApplyTuning(first.Tune with{Pitch=new PitchEnvelope([new(0,-46),new(431,32),new(1000,0)])});
        });
        settle("prepare vibrato, pitch and intensity for conversion");
        Studio16Checks.ApplyConversion(s,"ToUtau");
        var transferred=s.Item.Notes[0];
        Check(s.Item.Vocal&&s.Song.Tracks.Count==count+1&&transferred.Detune==-21&&transferred.Delivery.Power==141&&
              transferred.Tune is {Pitch:not null,StartPower:93,EndPower:17,LeadingDepth:12,FollowingDepth:87}&&
              transferred.Vocaloid==null&&transferred.Lyric==first.Lyric,"all corresponding UTAU controls, no vendor row binding");
        var curve=VoiceCurve.Create(s.Item,transferred,null,null,44100);
        Check(curve.Level(.03)>curve.Level(.97)&&curve.Level(.97)>.7,"converted attack and tail are audible in UTAU");
        var undo=VoiceConversion.ToVocaloid(s.Song,transferred);
        Check(undo.Vocaloid is {Power:91,Fine:29,Attack:93,Release:17,StartDepth:12,EndDepth:87},"invert six normalised controls");
        var copy=s.Index;layout("Studio022/ConvertedUtau");
        s.Selected.Clear();s.Selected.UnionWith(s.Item.Notes.Take(2));s.UpdateSelection();
        Studio16Checks.ApplyConversion(s,"ToVocaloid");
        settle("append UTAU selection to linked V7 part");
        var read=Part(host.Snapshot());
        Check(s.Index==slot&&s.Item.Notes.Count==10&&read.Count==10&&read.Adjustment(s.Item.Notes[8],"amplitudeWhole")==91&&
            s.Item.Notes[8].Tune.Pitch!=null&&s.Song.Tracks[copy].Notes.Count==8&&s.Item.Notes[8].Tick==s.Item.Notes[7].End,
            "default appends only the selection, preserves both originals and pitch");
        s.Undo();
        Check(s.Song.Tracks[slot].Notes.Count==8,"undo conversion on existing target");
        s.SelectTrack(slot);settle("undo conversion also updates V7");
        Check(Part(host.Snapshot()).Count==8,"undo reached V7");
        var current=s.TuneScope(true);
        var plan=new AutoTuning(s.Song,s.Item,current,VoiceAdvice.Local("切なく、語尾を下げて"),100,true);
        Pump(s.CommitAutoTuning(plan));settle("AI tuning from piano roll synchronises to V7");
        var after=Part(host.Snapshot());
        Check(after.Adjustment(current[0],"amplitudeStart")==41&&after.PitchFor(0).Points.First().Cents==-46&&
             after.PitchFor(7).Points.Last().Cents==-57&&current.Select(n=>n.Lyric).SequenceEqual(after.ToNotes(0,3072).Select(n=>n.Lyric)),
             "V7 tuning preserves hand-drawn curve and lyrics while changing phrase ending");
        layout("Studio022/TunedVocaloid");
        var fx=s.Item.Generator;var patch=fx.External;var pending=s.Item.Notes;
        patch.EditTarget=null;
        s.VocaloidStateChanged(fx,[]);
        Check(patch.EditTarget==null&&s.Item.Notes==pending,"first part cannot replace an existing draft");
        s.Item.Notes=[];s.VocaloidStateChanged(fx,[]);
        settle("automatically bind the first singer in an empty editor");
        Check(s.EditingVocaloid&&patch.EditTarget!=null&&s.Item.Notes.Count==8,"a late first track opens ready for editing");
        var project=Part(host.Snapshot());var longer=project.ToNotes(0,s.Song.Limit);
        int previousEnd=s.Song.Duration;
        longer[^1].Tick=previousEnd+96;
        host.ApplySequence(project.Write(longer,0),host.Revision);host.Link.Due=0;
        settle("V7 extends the melody past the prior end");
        Check(s.Song.Duration>previousEnd&&s.Item.End==s.Song.Duration&&s.Item.Notes.Last().Tick==previousEnd+96,
            "whole-song editor grows with external notes");
    }
    static void DirectPitchChecks()
    {
        var exact=Project();var a=Rows(exact)[0];
        a["directPitches"]=JsonNode.Parse("""[{"pos":0,"value":-24.0},{"pos":4,"value":-23.1},{"pos":8,"value":-12.0}]""");
        var before=Part(Pack(exact));var held=a["directPitches"].AsArray();held.RemoveAt(1);
        Check(before.SameNotes(Part(Pack(exact))),"accept V7 coalescing sub-cent pitch before a sharp jump");
        held[1]["value"]=-14.0;
        Check(!before.SameNotes(Part(Pack(exact))),"reject a genuine pitch mismatch");
        var song=Project();
        var rows=Rows(song);
        rows[0]["directPitches"]=JsonNode.Parse("""[{"pos":0,"value":-60.0},{"pos":420,"value":"ZeroPitch"}]""");
        rows[1]["directPitches"]=JsonNode.Parse("""[{"pos":-480,"value":-360.0},{"pos":-60,"value":"ZeroPitch"},{"pos":0,"value":-15.0},{"pos":420,"value":"ZeroPitch"}]""");
        var part=Part(Pack(song));var notes=part.ToNotes(0,3072);
        Check(notes[0].Tune.Pitch.Evaluate(.93)==-60&&notes[1].Tune.Pitch.Evaluate(.5)==-15,"V7 held pitch uses own note and ignores neighbours");
        Check(part.Matches(notes,0),"an imported curve is clean");
        var legacy=notes[0].Copy();legacy.ClearTuning();legacy.Vocaloid=legacy.Vocaloid with{CurveKnown=false};
        Check(part.Matches([legacy,..notes.Skip(1)],0),"legacy curve never treated as an eraser");
        var moved=notes[0].Copy();moved.Length=72;
        var resized=Part(part.Write([moved,..notes.Skip(1)],0));
        Check(resized.PitchFor(0).Evaluate(.85)==-60,"resizing scales a drawn curve with the note");
        notes[0].ClearTuning();notes[1].Vocaloid=notes[1].Vocaloid with{Power=100,Attack=0};
        var saved=part.Write(notes,0);var edited=Rows(Inspect(saved));
        Check(edited[0]["directPitches"]==null&&edited[1]["directPitches"].AsArray().Count==2&&
            Part(saved).PitchFor(1).Evaluate(.8)==-15,"erase removes mirrors, keeps neighbour pitch");
        Check(edited[1]["aiExp"]["amplitudeWhole"].ToJsonString().Contains('.')&&
            edited[1]["aiExp"]["amplitudeStart"].ToJsonString().Contains('.'),"endpoints use real tokens accepted by VOCALOID7");
        var reduced=VocalPitch.Reduce(Enumerable.Range(0,1001).Select(i=>new PitchPoint(i,i==721?870:i%2*4)));
        Check(reduced.Points.Count<=128&&reduced.Points.Max(p=>p.Cents)==870,"curve reduction preserves brief excursions");
    }
    static void TestPencil(Studio s,PianoRoll roll,Action<string> layout,Action<string> settle,VstSession host)
    {
        Directory.CreateDirectory("checks/Studio022");
        s.SetVoicePencil(true);
        var n=s.Item.Notes[0];int t=n.Tick,p=n.Pitch;
        Check(PianoRoll.NoteLabel(72,s.Item)=="C4","V7 octave labels match the editor without transposition");
        Check(roll.Press(roll.Cell(t,p-1)),"begin direct pitch hand drawing");
        roll.MoveTo(roll.Cell(t+18,p+1));roll.MoveTo(roll.Cell(t+50,p));roll.MoveTo(roll.Cell(n.End-1,p-1));
        Check(n.Tune.Pitch==null,"stroke does not mutate the live song during capture");
        roll.Release();settle("send direct pitch while preserving note identity");
        Check(n.Tune.Pitch!=null&&Part(host.Snapshot()).PitchFor(0).Points.Any(k=>k.Cents>=96),"V7 direct pitch readback");
        layout("Studio022/PitchRoll");
        var curve=n.Tune.Pitch;
        roll.Press(roll.Cell(t+7,p+1));roll.MoveTo(roll.Cell(t+29,p));roll.CancelSelection();
        Check(n.Tune.Pitch==curve,"escape abandons an unfinished stroke");
        roll.Press(roll.Cell(t+30,p),MouseButton.Right);roll.Release();settle("erase direct pitch");
        Check(n.Tune.Pitch==null&&Part(host.Snapshot()).PitchFor(0)==null&&s.Item.Notes.Count==8,"pitch eraser retains notes");
        s.SetVoicePencil(false);
    }
    static void LivePlaybackHeader()
    {
        var song=Project();
        var rows=Rows(song).AsArray();rows.Clear();
        var pitches=new[]{72,74,76,77,76,74,72};
        foreach(int note in pitches)rows.Add(new JsonObject{["pos"]=rows.Count*480,["duration"]=480,
            ["number"]=note,["velocity"]=64,["lyric"]="あ",["phoneme"]="a"});
        var live=Pack(song);
        while(rows.Count>1)rows.RemoveAt(rows.Count-1);
        var before=Pack(song);var first=Part(before);
        var request=new VocaloidTransfer(before,before,first.Target,first.ToNotes(0,6144).ToArray(),0,6144,false,VocaloidDirection.Auto);
        foreach(float value in new[]{.98736537f,.5f,1f,0f}){
            BitConverter.TryWriteBytes(live.AsSpan(10),value);
            var latched=before.ToArray();
            BitConverter.TryWriteBytes(latched.AsSpan(10),value);
            Check(VocaloidSequence.SameSnapshot(before,latched)&&request.Exchange(()=>latched,_=>throw new Exception()).Change==VocaloidChange.None,
                "first process block does not dirty the song");
            var change=request.Melody[0].Copy();change.Pitch+=1;
            var sent=(request with{Melody=[change]}).Exchange(()=>latched,b=>latched=b);
            Check(sent.Change==VocaloidChange.Sent&&BitConverter.ToSingle(latched,10)==value,"preserve current parameter on first send");
            var update=request.Exchange(()=>live,_=>throw new Exception("Unexpected overwrite"));
            Check(update.Change==VocaloidChange.Received&&update.Notes.Select(n=>n.Pitch).SequenceEqual(pitches),
                $"first note to seven after V7 audio processing {value}");
            update.Notes[^1].Pitch++;
            var result=update.Part.Write(update.Notes,0);
            Check(result.AsSpan(8,6).SequenceEqual(live.AsSpan(8,6))&&Part(result).ToNotes(0,6144).Last().Pitch==73,
                "editing preserves the live V7 component prefix");
        }
        foreach(float value in new[]{float.NaN,float.PositiveInfinity,-1,1.2f}){
            BitConverter.TryWriteBytes(live.AsSpan(10),value);
            Check(VocaloidSequence.TryRead(live)==null,"never write unsupported component controls");
        }
    }
}
