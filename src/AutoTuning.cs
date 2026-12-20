using static System.Math;

namespace OtoRoom;

internal sealed class AutoTuning
{
    internal readonly MusicItem Item;
    internal readonly Note[] Original,Result;
    internal readonly VoiceAdvice Advice;
    internal readonly int Preserved;
    readonly Dictionary<Note,Note> changes=[];
    internal int Count=>changes.Count;
    internal string Summary=>$"声量 {Advice.Power}　　立ち上がり {Advice.Attack}　　語尾 {Advice.Release}　　ビブラート {Advice.Vibrato}";
    internal AutoTuning(Song song,MusicItem item,Note[] targets,VoiceAdvice advice,int intensity,bool keepPitch)
    {
        if(intensity is <1 or >100)throw new ArgumentOutOfRangeException(nameof(intensity));
        Item=item;Original=targets;Advice=advice;
        if(targets.Length==0)throw new InvalidOperationException("歌声の音符を選択してください。");
        bool yamaha=Vocaloid7.IsEditor(item.Generator);
        if(!item.Vocal&&!yamaha)throw new InvalidOperationException("UTAU または VOCALOID7 の歌声を選んでください。");
        var patch=item.Generator?.External;
        var part=patch==null?null:VocaloidSequence.TryRead(patch.DraftBase??patch.State)?.Find(patch.EditTarget);
        if(yamaha&&patch?.EditTarget is {Ai:false})throw new InvalidOperationException("VOCALOID:AI のパートまたは未接続の下書きを選んでください。");
        Result=new Note[targets.Length];
        double mix=intensity*.01;
        int Lerp(int from,double to)=>(int)Round(from+(to-from)*mix,MidpointRounding.AwayFromZero);
        int Level(int from,double to)=>Clamp(Lerp(from,to),0,100);
        int start=targets[0].Tick,span=Max(1,targets[^1].Tick-start);
        var preset=VocalDelivery.Of(advice.Style);
        for(int i=0;i<targets.Length;i++){
            var n=targets[i];
            var next=Result[i]=n.Copy();
            double position=targets.Length==1?.5:(n.Tick-start)/(double)span;
            double seconds=song.FrameSpan(n.Tick,n.End)/(double)Synth.Rate;
            bool end=n.PhraseBreak||i==targets.Length-1||targets[i+1].Tick-n.End>Beat/5;
            bool opening=i==0||targets[i-1].PhraseBreak||n.Tick-targets[i-1].End>Beat/5;
            double duration=VoiceCurve.Ease((seconds-.15)/.49);
            double power=advice.Power+advice.Crescendo*(position-.5)+(opening?3:0);
            double attack=advice.Attack+(opening?4:-2),release=advice.Release+(end?-4:2);
            double vibrato=advice.Vibrato*(.32+.68*duration)*(end?1:.86);
            var tune=n.Tune;
            bool preserve=keepPitch&&(tune.Pitch!=null||n.Slide!=0||tune.Fall.HasValue&&tune.Fall!=0);
            if(preserve)Preserved++;
            else{
                int scoop=Lerp(0,advice.Scoop*(opening?1:.48)*Min(1,seconds/.16));
                int fall=Lerp(0,advice.Fall*(end?1:.16)*Min(1,seconds/.23));
                int land=Clamp((int)Round(90/Max(.02,seconds)),45,384);
                int tail=1000-Clamp((int)Round(125/Max(.02,seconds)),56,370);
                PitchEnvelope? pitch=scoop==0&&fall==0?null:new([new(0,scoop),new(land/2,(int)Round(scoop*.37)),new(land,0),
                    new(tail,0),new((tail+1000)/2,(int)Round(fall*.35)),new(1000,fall)]);
                tune=tune with{Pitch=pitch};
                if(!yamaha){next.Slide=0;tune=tune with{NoScoop=true,Fall=0};}
            }
            if(yamaha){
                var original=VoiceConversion.Controls(n,part);
                next.Vocaloid=(n.Vocaloid??new()) with{
                    Power=Level(original.Power!.Value,power),Attack=Level(original.Attack!.Value,attack),
                    Release=Level(original.Release!.Value,release),StartDepth=Level(original.StartDepth!.Value,vibrato*.27),
                    EndDepth=Level(original.EndDepth!.Value,vibrato),CurveKnown=true};
            }else{
                int volume=Clamp(Lerp(n.Delivery?.Power??100,power+50),20,150);
                next.Delivery=preset with{Strength=Clamp(Lerp(n.Delivery?.Strength??item.Expression??100,preset.Strength??100),0,150),Power=volume};
                next.Vibrato=Clamp(Lerp(n.Vibrato,vibrato*.49),0,200);
                tune=tune with{StartPower=Level(tune.StartPower??50,attack),EndPower=Level(tune.EndPower??50,release),
                    LeadingDepth=null,FollowingDepth=null,StartPercent=next.Vibrato==0?null:end?41:55,Straight=next.Vibrato==0};
            }
            next.ApplyTuning(tune);
            if(next.Vocaloid!=n.Vocaloid||next.Tuning!=n.Tuning||next.Vibrato!=n.Vibrato||next.Slide!=n.Slide||next.Delivery!=n.Delivery)
                changes.Add(n,next);
        }
    }
    internal void Set(Note original,Note destination)
    {
        if(!changes.TryGetValue(original,out var n))return;
        destination.Vocaloid=n.Vocaloid;destination.Tuning=n.Tuning;
        destination.Vibrato=n.Vibrato;destination.Slide=n.Slide;destination.Delivery=n.Delivery;
    }
}

public partial class Studio
{
    bool CanAutoTune=>CanDrawPitch&&Item.Notes.Count>0&&Item.Generator?.External?.EditTarget is not {Ai:false};
    internal Note[] TuneScope(bool whole)=>!CanAutoTune?[]:VoiceConversion.Source(whole?Item.Notes:Item.Notes.Where(Selected.Contains));
    internal async Task<int> CommitAutoTuning(AutoTuning plan,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        if(VstBusy||loading!=null||rendering!=null||Recorder.Active||plan.Item!=Item||!CanAutoTune||
            !Item.Notes.ToHashSet().IsSupersetOf(plan.Original))throw new InvalidOperationException("編集対象が変わりました。もう一度音符を選んでください。");
        if(plan.Count==0){Status("すでに同じ調声が設定されています。");return 0;}
        Audio.StopPreview();
        void Apply(){
            Checkpoint("歌声を自動調声");past[^1]=past[^1] with{Selection=SelectionIndices()};
            foreach(var note in plan.Original)plan.Set(note,note);
            Commit();RefreshVocal(true);
            Status($"自動調声　｜　{plan.Advice.Name}　・　{plan.Count} 音を変更　・　手描きなどのピッチ {plan.Preserved} 音を保護");
        }
        if(Item.Vocal&&plan.Count>=8&&!testing){if(!await WarmNotes(plan.Original,plan.Set,Apply,token))return 0;}
        else Apply();
        return plan.Count;
    }
    internal Task<string> AuditionTuning(AutoTuning plan,bool edited,CancellationToken token)
    {
        if(plan.Item!=Item||!Item.Vocal||Recorder.Active)return Task.FromResult("UTAU の歌声を選択してください。");
        var copy=Item.Copy();var set=plan.Original.ToHashSet();var notes=new List<Note>();
        for(int i=0;i<Item.Notes.Count;i++)if(set.Contains(Item.Notes[i])){
            var n=copy.Notes[i];if(edited)plan.Set(Item.Notes[i],n);notes.Add(n);
        }
        if(copy.ResolveVoice()==null)return Task.FromResult("試聴するには UTAU 音源を指定してください。");
        return AuditionVoiceCopies([(copy,[..notes],100,0)],edited?plan.Advice.Name:"変更前の歌声",token);
    }
}
