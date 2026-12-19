using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

public sealed partial class Note
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool PhraseBreak {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public BreathSpace? BreathCut {get;set;}
    internal bool GeneratedBreath=>AutoBreath&&VocalBreath.Is(this);
}

// Only when the user allows shortening do we reserve the end of a note.
// Keep enough information to restore it even after a save and a later move.
public sealed record BreathSpace(int Kept,int Full)
{
    internal bool Valid()=>Kept>0&&Kept<Full&&Full<=Note.MaxSpan;
}

internal sealed record BreathOptions(int Length=235,int Power=60,int Distance=2200,
    bool Shorten=false,string? Alias=null,bool MarksOnly=false,bool Adaptive=true)
{
    internal bool Valid()=>Length is >=85 and <=620&&Power is >=20 and <=150&&Distance is >=0 and <=16000&&Alias is null or {Length:>0 and <=128};
}

internal sealed class BreathPlan
{
    readonly List<int> removed=[];
    readonly Dictionary<int,(int Length,BreathSpace? Cut)> changes=[];
    internal readonly List<Note> Added=[];
    internal int Shortened {get;private set;}
    internal int Skipped {get;private set;}
    internal int Synthetic {get;private set;}
    internal int Removed=>removed.Count;
    internal bool Changed=>Added.Count+Removed+changes.Count>0;
    internal void Apply(MusicItem item)
    {
        foreach(var (index,edit) in changes){item.Notes[index].Length=edit.Length;item.Notes[index].BreathCut=edit.Cut;}
        foreach(int i in removed.OrderDescending())item.Notes.RemoveAt(i);
        foreach(var note in Added)item.Notes.Add(note.Copy());
        if(Added.Count>0)item.Notes=item.Notes.OrderBy(n=>n.Tick).ToList();
    }
    internal static string[] Available(VoiceBank? bank)
    {
        if(bank==null)return [];
        // One entry per distinct take, with the shortest spelling preferred.
        return bank.Aliases.Where(a=>a.Length<=128&&VocalBreath.Named(a))
            .OrderBy(a=>a.Length).ThenBy(a=>a,StringComparer.Ordinal)
            .GroupBy(a=>bank.Resolve(a,60) is {} r?(r.File,r.Offset,r.Cutoff):(a,0d,0d))
            .Select(g=>g.First()).Take(64).ToArray();
    }
    // A breath inserted between two selected syllables belongs to that pair,
    // even though it was not part of the original selection. Never absorb
    // notes in the unselected gap between two Ctrl-selected passages.
    internal static HashSet<Note> WithBreaths(List<Note> notes,HashSet<Note> chosen)
    {
        if(chosen.Count==0||chosen.Count==notes.Count||!notes.Any(n=>n.GeneratedBreath))return chosen;
        HashSet<Note> set=[..chosen];
        var row=notes.OrderBy(n=>n.Tick).ToArray();
        bool prior=false;int start=0;
        for(int i=0;i<row.Length;i++){
            if(row[i].GeneratedBreath)continue;
            bool active=chosen.Contains(row[i]);
            if(prior&&active)for(int j=start;j<i;j++)set.Add(row[j]);
            start=i+1;prior=active;
        }
        return set;
    }
    static double Space(int frames,int fullMs)=>Clamp(frames/(double)VocalTake.Ms(fullMs),0,1);
    // Quiet, closely spaced words need less air than a long, accented phrase.
    // Encode the result in ordinary velocity so playback and exported UST
    // agree, and keep the user's chosen breath power as the nominal level.
    static int Energy(Note prior,Note next,int span,int duration,int rest)
    {
        double input=Clamp((prior.Velocity+next.Velocity)/190d,.45,1.12);
        double light=.73+.27*Space(duration,231);
        double following=next.Delivery?.Style switch{
            VoiceStyle.Soft or VoiceStyle.Whisper or VoiceStyle.Sad=>.84,
            VoiceStyle.Strong or VoiceStyle.Angry=>1.07,_=>1
        };
        double level=50+21*Space(span,6100)+9*Space(rest,670)+7*input;
        return Clamp((int)Round(level*light*following*(.61+.39*input)),39,94);
    }
    internal static BreathPlan Make(MusicItem item,Song song,BreathOptions options,HashSet<Note>? selected=null,bool clear=false)
    {
        if(!options.Valid()||!item.Vocal)throw new InvalidDataException("歌声アイテムとブレスの設定を確認してください。");
        var plan=new BreathPlan();var notes=item.Notes;
        if(notes.Count==0||selected is {Count:0})return plan;
        if(selected!=null)selected=WithBreaths(notes,selected);
        var subset=selected==null?null:notes.Where(selected.Contains).ToArray();
        if(subset is {Length:0})return plan;
        int from=subset?.Min(n=>n.Tick)??item.From,last=subset?.Max(n=>n.End)??item.End;
        bool In(Note n)=>selected==null||selected.Contains(n);
        var order=new List<int>();
        for(int i=0;i<notes.Count;i++){
            var n=notes[i];
            if(In(n)&&n.GeneratedBreath)plan.removed.Add(i);
            else order.Add(i);
        }
        var seq=order.OrderBy(i=>notes[i].Tick).ToArray();
        int Length(int i)=>plan.changes.TryGetValue(i,out var x)?x.Length:notes[i].Length;
        int End(int i)=>notes[i].Tick+Length(i);
        for(int i=0;i<seq.Length;i++){
            int idx=seq[i];var n=notes[idx];
            if(n.BreathCut is not {} cut||!cut.Valid()||!In(n))continue;
            if(selected!=null&&n.Tick+cut.Full>last)continue;
            int limit=i+1<seq.Length?notes[seq[i+1]].Tick:item.End;
            // Respect any later user edit or inserted material in the gap.
            bool restore=n.Length==cut.Kept&&n.Tick+cut.Full<=Min(limit,last);
            plan.changes[idx]=(restore?cut.Full:n.Length,null);
        }
        if(clear)return plan;
        var map=song.Clock;var bank=item.ResolveVoice();
        var takes=Available(bank);
        if(options.Alias!=null&&!takes.Contains(options.Alias))throw new InvalidDataException("選択した息の原音が見つかりません。");
        int GapMs(int ms)=>VocalTake.Ms(ms);
        int minimum=GapMs(79);
        int left=-1,phrase=-1,occupied=0;
        bool barrier=false,marked=false;
        int lastBreath=-GapMs(20000);
        for(int idx=0;idx<seq.Length;idx++){
            int right=seq[idx];var n=notes[right];
            if(VocalBreath.Is(n)||VocalPhrasing.Stop(n)){
                if(VocalBreath.Is(n))lastBreath=map.Frame(n.End);
                barrier=true;occupied=Max(occupied,n.End);continue;
            }
            if(VoiceCurve.Rest(n)){marked=true;continue;}
            int at=map.Frame(n.Tick);
            if(phrase<0)phrase=at;
            if(left>=0&&!barrier&&In(notes[left])&&In(n)&&occupied<=n.Tick&&!VocalPhrasing.Tie(n)){
                var prior=notes[left];
                int priorEnd=map.Frame(End(left)),gap=at-priorEnd;
                bool boundary=marked||prior.PhraseBreak;
                int run=priorEnd-phrase;
                var m=map.At(n.Tick);
                bool cadence=n.Tick==m.Start||prior.Length>=m.Pulse||prior.Lyric is "ん" or "ー";
                bool longRun=run>=GapMs(Max(3200,options.Distance))&&cadence;
                bool room=gap>=minimum+GapMs(50);
                bool each=!options.MarksOnly&&at-lastBreath>=GapMs(options.Distance);
                if(boundary||each&&(room||longRun&&options.Shorten)){
                    int pre=bank?.Resolve(n.Lyric??"あ",n.Pitch)?.Pre is {} p?GapMs((int)Clamp(p,18,145)):GapMs(54);
                    int wanted=GapMs(options.Length);
                    if(options.Adaptive){
                        // A short intake before a new syllable must leave the
                        // recorded consonant intact, especially after a rest.
                        double amount=.71+.20*Space(run,4700)+.09*Space(gap,740);
                        wanted=Max(GapMs(85),(int)Round(wanted*amount));
                    }
                    int finish=map.FloorTick(at-pre-GapMs(21));
                    int t=finish>0?map.Frame(finish):0;
                    int start=map.AtOrAfter(Max(priorEnd+GapMs(24),t-wanted));
                    int preceding=seq[idx-1];var anchor=notes[preceding];
                    if(options.Shorten&&preceding==left&&(boundary||longRun)&&t-map.Frame(start)<minimum&&prior.Crop==null){
                        int duration=priorEnd-map.Frame(prior.Tick);
                        int keep=Max(GapMs(149),(int)(duration*(boundary?.57:.65)));
                        if(keep<duration)start=map.AtOrAfter(Max(map.Frame(prior.Tick)+keep+GapMs(24),t-wanted));
                    }
                    int stopAt=End(preceding);
                    bool trim=false;
                    if(start<stopAt){
                        if(VoiceCurve.Rest(anchor)&&In(anchor)&&anchor.Crop==null){
                            start=Max(start,anchor.Tick+1);stopAt=start;trim=true;
                        }else if(options.Shorten&&preceding==left&&anchor.Crop==null&&start>prior.Tick){
                            stopAt=map.FloorTick(map.Frame(start)-GapMs(24));trim=stopAt>prior.Tick;
                            if(!trim)start=End(left);
                        }else start=stopAt;
                    }
                    if(start>=from&&finish>start&&t-map.Frame(start)>=minimum){
                        if(trim){
                            plan.changes[preceding]=(stopAt-anchor.Tick,new(stopAt-anchor.Tick,Length(preceding)));
                            if(!VoiceCurve.Rest(anchor))plan.Shortened++;
                        }
                        string name=options.Alias??(takes.Length==0?"ブレス":takes[plan.Added.Count%takes.Length]);
                        if(takes.Length==0)plan.Synthetic++;
                        plan.Added.Add(new(){Lyric=name,Tick=start,Length=finish-start,Pitch=Clamp(n.Pitch,0,127),
                            Velocity=options.Adaptive?Energy(prior,n,run,t-map.Frame(start),gap):91,AutoBreath=true,Delivery=new(Power:options.Power)});
                        phrase=at;lastBreath=t;
                    }else if(boundary||longRun)plan.Skipped++;
                }
                if(gap>GapMs(900))phrase=at;
            }else if(barrier)phrase=at;
            occupied=Max(occupied,End(right));left=right;barrier=marked=false;
        }
        return plan;
    }
}
