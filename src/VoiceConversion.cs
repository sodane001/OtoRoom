using static System.Math;
namespace OtoRoom;

// Convert the editable data, never the voice bank or the VST archive.
// Both engines use absolute OtoRoom ticks and normalized direct-pitch curves.
// The six performance controls use a musical approximation around neutral.
internal static class VoiceConversion
{
    internal static Note[] Source(IEnumerable<Note> melody)=>melody
        .Where(n=>!VoiceCurve.Rest(n)&&!n.GeneratedBreath&&!VocalBreath.Is(n))
        .OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();

    static Note CopyTone(Note n)=>new(){Tick=n.Tick,Pitch=n.Pitch,Flat=n.Flat,Length=n.Length,Velocity=n.Velocity,
        Lyric=string.IsNullOrWhiteSpace(n.Lyric)?"あ":n.Lyric};

    internal static VocaloidNote Controls(Note n,VocaloidSequence.Part? part)
    {
        var data=n.Vocaloid??new();
        int Level(int? pending,string key)=>pending??part?.Adjustment(n,key)??50;
        return data with{
            Fine=Level(data.Fine,"pitchFine"),Power=Level(data.Power,"amplitudeWhole"),
            Attack=Level(data.Attack,"amplitudeStart"),Release=Level(data.Release,"amplitudeEnd"),
            StartDepth=Level(data.StartDepth,"vibratoLeadingDepth"),EndDepth=Level(data.EndDepth,"vibratoFollowingDepth")
        };
    }

    internal static Note ToUtau(Note source,VocaloidSequence.Part? part,bool expression=true)
    {
        var n=CopyTone(source);
        if(!expression)return n;
        var pitch=source.Tune.Pitch;
        if(pitch==null&&part!=null&&source.Vocaloid is {Row:>0,CurveKnown:false} legacy&&
            legacy.Row<=part.Count&&legacy.Source==part.Target.Stamp[..16])pitch=part.PitchFor(legacy.Row-1);
        var info=Controls(source,part);
        n.Detune=info.Fine!.Value-50;
        if(info.Power!=50)n.Delivery=new(Power:50+info.Power!.Value);
        int? Trim(int? value)=>value==50?null:value;
        bool straight=info.StartDepth==0&&info.EndDepth==0;
        n.ApplyTuning(new(){Pitch=pitch,StartPower=Trim(info.Attack),EndPower=Trim(info.Release),
            LeadingDepth=straight?null:Trim(info.StartDepth),FollowingDepth=straight?null:Trim(info.EndDepth),
            NoScoop=pitch!=null,Straight=straight});
        return n;
    }

    internal static Note ToVocaloid(Song song,Note source,bool ai=true,bool expression=true)
    {
        var n=CopyTone(source);
        string? alias=null;
        // Preserve a VCV lyric as text, phoneticise only its singing syllable.
        if(n.Lyric!.Contains(' '))alias=VocaloidKana.Sound(n.Lyric.Split(' ',StringSplitOptions.RemoveEmptyEntries)[^1]);
        var data=new VocaloidNote(Phoneme:alias,CurveKnown:true);
        n.Vocaloid=data;
        if(!expression)return n;
        int fine=ai?Clamp(source.Detune,-50,50):0;
        if(ai){
            int? Level(int value)=>value==50?null:Clamp(value,0,100);
            int? Depth(int? value,bool early){
                if(source.Vibrato>0){
                    double amount=source.Vibrato*(value??50)/25d;
                    if(early&&source.Tune.StartPercent>=50)amount=0;
                    return Level((int)Round(amount));
                }
                return source.Tune.Straight?0:value;
            }
            n.Vocaloid=data with{Fine=Level(fine+50),Power=Level((source.Delivery?.Power??100)-50),
                Attack=source.Tune.StartPower,Release=source.Tune.EndPower,
                StartDepth=Depth(source.Tune.LeadingDepth,true),EndDepth=Depth(source.Tune.FollowingDepth,false)};
        }
        var curve=source.Tune.Pitch;
        // Larger offsets and explicit scoops/releases have no equivalent
        // knob. Bake only the requested motions (no bank-dependent voicing).
        if(fine!=source.Detune||source.Slide!=0||source.Tune.Fall is not (null or 0)){
            double seconds=Max(.001,song.FrameSpan(source.Tick,source.End)/(double)Synth.Rate);
            double attack=Min(seconds*.285,.06);
            if(source.Tune.AttackMs.HasValue)attack=source.Tune.AttackMs.Value*.001;
            var at=Enumerable.Range(0,65).Select(i=>i*1000/64).Concat(curve?.Points.Select(p=>p.At)??[]);
            curve=VocalPitch.Reduce(at.Select(i=>{
                double t=i*.001;
                double slide=source.Slide*(source.Tune.AttackMs==null?Exp(-t*seconds/.034):1-VoiceCurve.Ease(t*seconds/attack));
                double fall=(source.Tune.Fall??0)*VoiceCurve.Ease(1-(1-t)*seconds/Min(.145,seconds*.33));
                return new PitchPoint(i,(int)Round((curve?.Evaluate(t)??0)+source.Detune-fine+slide+fall));
            }));
        }
        if(curve!=null)n.ApplyTuning(new(){Pitch=curve});
        return n;
    }

    internal static Note[] Place(Note[] source,IReadOnlyList<Note> existing,int minimum,int limit,bool append,bool align)
    {
        if(source.Length==0)throw new InvalidDataException("休符・ブレスを除いた歌声の音符を選んでください。");
        int left=append&&existing.Count>0?Max(minimum,existing.Max(n=>n.End)):minimum;
        int shift=(align?left:Max(source[0].Tick,left))-source[0].Tick;
        var copy=new List<Note>(source.Length);
        int end=left;
        foreach(var note in source){
            var next=note.Copy();next.Tick+=shift;
            if(next.Tick<end)throw new InvalidDataException("音符が重なっています。単旋律になるように音を選んでください。");
            if(next.End>limit)throw new InvalidDataException("変換先に収まりません。位置を合わせるか、音符を減らしてください。");
            end=next.End;copy.Add(next);
        }
        return [..copy];
    }
}
