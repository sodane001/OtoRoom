using static System.Math;
namespace OtoRoom;

internal enum DirectionMode { Emotion,Breath,Harmony,Humanize }
internal sealed record VoiceDirection(DirectionMode Mode,bool Whole=false,bool Remove=false,
    EmotionCurve? Curve=null,bool Across=false,VocalHumanize? Human=null,BreathOptions? Breaths=null,
    ChorusOptions? Harmony=null,bool Lead=true)
{
    internal static EmotionCurve Section(EmotionCurve source,double from,double to)=>source.Section(from,to);
}

internal sealed class DirectionPlan
{
    // These are the actual item copies used by the cache warmer and dry
    // audition. No source, global singer setting or undo state is changed here.
    internal readonly List<(MusicItem Part,Note[] Notes,int Volume,int Pan)> Before=[],After=[];
    internal readonly List<Action> Apply=[];
    internal Track[] Add=[];
    internal string Result="";
    internal bool Changed=>Apply.Count>0||Add.Length>0;
    internal int First=>After.SelectMany(a=>a.Notes).Select(n=>n.Tick).DefaultIfEmpty().Min();
}

public partial class Studio
{
    internal DirectionPlan PlanVoice(VoiceDirection d)
    {
        var groups=VoiceGroups(d.Whole);
        var plan=new DirectionPlan();
        var targets=groups.SelectMany(g=>g.Notes).Where(VocalHarmony.Melody).ToArray();
        if(groups.Length==0||targets.Length==0&&d.Mode!=DirectionMode.Breath)
            throw new InvalidOperationException("UTAU の音符を選択してください。");
        int first=targets.Select(n=>n.Tick).DefaultIfEmpty().Min(),last=targets.Select(n=>n.End).DefaultIfEmpty().Max();
        int span=Max(1,Song.FrameSpan(first,last)),frame=Song.Frame(first);
        foreach(var (m,picks) in groups)plan.Before.Add((m,picks,100,0));
        if(d.Mode==DirectionMode.Harmony){
            var opt=d.Harmony??new();
            if(opt.FollowChords&&Song.Progression is not {Length:>0})throw new InvalidOperationException("コード進行を作成するか「コード進行を使う」を外してください。");
            VoiceRef? singer=opt.Singer!=null?SingerById(opt.Singer):null;
            if(singer==VoiceLibrary.Unassigned)throw new InvalidDataException("ハモリ用の歌声音源を登録してください。");
            var chorus=VocalHarmony.Make(Song,groups,opt,singer,singer==null?null:Work?.Local(singer.Id));
            if(d.Lead)plan.After.AddRange(plan.Before);
            plan.Add=chorus.Tracks;
            foreach(var track in plan.Add)foreach(var p in track.Items)plan.After.Add((p,[..p.Notes],track.Volume,track.Pan));
            plan.Result=$"{chorus.Scale.Title}　｜　ハモリ {plan.Add.Length} トラック　・　{plan.Add.Sum(t=>t.AllNotes.Count())} 音";
            return plan;
        }
        if(!d.Remove&&d.Mode==DirectionMode.Humanize&&d.Human?.Valid()!=true)throw new InvalidDataException("揺らぎの設定を確認してください。");
        int added=0,removed=0,cut=0,skipped=0,generated=0,changed=0,dormant=0;
        foreach(var (part,picks) in groups){
            if(picks.Length==0)continue;
            var set=picks.ToHashSet();var copy=part.Copy();
            if(d.Mode==DirectionMode.Breath){
                if(!d.Whole)set=BreathPlan.WithBreaths(part.Notes,set);
                var chosenBefore=part.Notes.Where(set.Contains).ToArray();
                var allCopy=copy.Notes.ToHashSet();
                var chosenAfter=copy.Notes.Where((n,i)=>set.Contains(part.Notes[i])).ToHashSet();
                plan.Before[plan.After.Count]=(part,chosenBefore,100,0);
                var edit=BreathPlan.Make(part,Song,d.Breaths??new(),d.Whole?null:set,d.Remove);
                added+=edit.Added.Count;removed+=edit.Removed;cut+=edit.Shortened;skipped+=edit.Skipped;generated+=edit.Synthetic;
                if(edit.Changed){
                    edit.Apply(copy);
                    plan.Apply.Add(()=>edit.Apply(part));
                }
                plan.After.Add((copy,copy.Notes.Where(n=>chosenAfter.Contains(n)||!allCopy.Contains(n)).ToArray(),100,0));
                continue;
            }
            if(d.Mode==DirectionMode.Humanize&&d.Whole){
                var controls=d.Remove?null:d.Human;
                copy.Humanize=controls;
                if(part.Humanize!=controls){plan.Apply.Add(()=>part.Humanize=controls);changed++;}
            }
            var chosen=new List<Note>();
            for(int i=0;i<part.Notes.Count;i++){
                var n=part.Notes[i];if(!set.Contains(n))continue;
                var take=copy.Notes[i];chosen.Add(take);
                if(!VocalHarmony.Melody(n))continue;
                if(d.Mode==DirectionMode.Humanize){
                    // Applying to the whole item also resets local overrides.
                    var h=d.Whole||d.Remove?null:d.Human;
                    if(h==n.Humanize)continue;
                    take.Humanize=h;plan.Apply.Add(()=>n.Humanize=h);
                }else{
                    var curve=d.Remove?null:d.Curve;
                    if(curve!=null&&d.Across)curve=VoiceDirection.Section(curve,(Song.Frame(n.Tick)-frame)/(double)span,(Song.Frame(n.End)-frame)/(double)span);
                    if(curve!=null&&((n.Delivery?.Style??part.VoiceStyle)==VoiceStyle.Manual||(n.Delivery?.Strength??part.Expression)==0))dormant++;
                    if(Equals(n.Emotion,curve))continue;
                    take.Emotion=curve;plan.Apply.Add(()=>n.Emotion=curve);
                }
                changed++;
            }
            plan.After.Add((copy,[..chosen],100,0));
        }
        string action=d.Remove?"解除":"反映";
        plan.Result=d.Mode switch{
            DirectionMode.Emotion=>$"感情カーブを {changed} 音に{action}"+(dormant>0?$"　｜　自動調声オフ {dormant} 音":""),
            DirectionMode.Humanize=>"人間らしさを"+(d.Whole?"アイテム全体":changed+" 音")+"に"+action,
            _=>d.Remove?$"自動ブレスを {removed} 音解除":$"ブレス {added} 音　｜　録音 {added-generated} ・ 合成 {generated}"+(cut>0?$"　語尾調整 {cut}":"")+(skipped>0?$"　空き不足 {skipped}":"")
        };
        if(!plan.Changed)plan.Result=d.Mode==DirectionMode.Breath?
            d.Remove?"消せる自動ブレスがありません。":"息継ぎを入れられる空きがありません。対象範囲と「語尾を短くする」を確認してください。":
            "現在の設定と同じです。";
        return plan;
    }
    internal async Task<string> ApplyVoice(VoiceDirection request,CancellationToken token=default)
    {
        if(loading!=null||rendering!=null||VstBusy)return "処理が終わってからもう一度お試しください。";
        DirectionPlan plan=PlanVoice(request);
        if(!plan.Changed)return plan.Result;
        if(Audio.PreviewSound is Synth.ChorusPreview or Synth.PhrasePreview)Audio.StopPreview();
        bool done=false;
        void Apply(){
            if(plan.Add.Length>0){
                if(!PlaceTracks(plan.Add))return;
            }else{
                Checkpoint();past[^1]=past[^1] with{Selection=SelectionIndices()};
                foreach(var edit in plan.Apply)edit();
                Selected.IntersectWith(Current.AllNotes);
                Commit();RefreshVocal(true);
            }
            done=true;
            Status(plan.Result+"　｜　Ctrl+Z で元に戻す");
        }
        var copies=plan.Add.Length>0?plan.Add.SelectMany(t=>t.Items).ToList():plan.After.Select(a=>a.Part).ToList();
        if(copies.Sum(p=>p.Notes.Count)>=6)await WarmCopies(copies,Item,revision,Apply,token);
        else Apply();
        return done?plan.Result:"変更を中止しました。";
    }

    internal async Task<string> AuditionVoicePlan(VoiceDirection request,bool edited,CancellationToken token)
    {
        if(Recorder?.Active==true)return "録音を終了してから試聴してください。";
        var plan=PlanVoice(request);
        if(edited&&!plan.Changed&&request.Mode==DirectionMode.Breath)return plan.Result;
        var acts=edited?plan.After:plan.Before;
        return await AuditionVoiceCopies(acts,edited?plan.Result:"変更前の歌声",token);
    }
    async Task<string> AuditionVoiceCopies(List<(MusicItem Part,Note[] Notes,int Volume,int Pan)> acts,string description,CancellationToken token)
    {
        var song=Song;long stamp=revision;
        // Work on private copies of the selected material. Preserve the first
        // neighbour on each edge for the same pronunciation as normal playback.
        var all=acts.SelectMany(a=>a.Notes).ToArray();
        if(all.Length==0)return "試聴する音符がありません。";
        int start=all.Min(n=>n.Tick);
        int end=Min(all.Max(n=>n.End),song.Clock.AtOrAfter(song.Frame(start)+Synth.Rate*36d));
        var preview=new List<(MusicItem Part,Note[] Notes,int Volume,int Pan)>();
        foreach(var (original,notes,volume,pan) in acts){
            var selected=notes.ToHashSet();var copy=original.Copy();
            var chosen=copy.Notes.Where((n,i)=>n.Tick<end&&selected.Contains(original.Notes[i])).ToArray();
            if(chosen.Length==0)continue;
            int lower=Max(0,chosen.Min(n=>n.Tick)-Beat*4);
            copy.Notes.RemoveAll(n=>n.End<lower||n.Tick>end+Beat*2);
            // Preserve the timing reference of the variation and pitch lanes.
            if(copy.Span==0){copy.Tick=original.From;copy.Span=original.End-original.From;}
            copy.Gain=100;copy.Pan=0;
            preview.Add((copy,chosen,volume,pan));
        }
        Audio.Pause();
        var map=song.Clock;
        var take=await Task.Run(()=>{
            int earliest=int.MaxValue,latest=0;
            var lines=new List<(VocalLine,int,int)>();
            foreach(var (part,notes,volume,pan) in preview){
                token.ThrowIfCancellationRequested();
                var line=new VocalLine(part,map.Frame,token);
                if(!notes.Any(n=>line.Curves.ContainsKey(n)||line.Missing.Contains(n))&&line.Warning==null)continue;
                var cut=VocalLine.Audition([(line,notes)],out int first,out int last);
                earliest=Min(first,earliest);latest=Max(last,latest);
                cut.AuditionPressure=part.VoicePressure;
                lines.Add((cut,volume,pan));
            }
            return (lines,earliest,latest);
        },token);
        token.ThrowIfCancellationRequested();
        if(song!=Song||stamp!=revision||take.lines.Count==0)return "試聴できる音符を選択してください。";
        Audio.AuditionChorus(song,take.lines,take.earliest,Min(take.latest,map.Frame(end)),!testing);
        return "試聴中　｜　"+description;
    }
}

public sealed partial class Synth
{
    internal int ChorusTick {get{lock(gate)return preview!=null&&previewSound==ChorusPreview?(int)Round(timebase.Tick(previewTime)):-1;}}
}
