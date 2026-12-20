using static System.Math;
namespace OtoRoom;

// Resolve and render notes ahead of playback. The audio callback only reads
// immutable waveforms and never analyses a sample or opens a voice library.
internal sealed partial class VocalLine
{
    const int Rate=Synth.Rate;
    sealed class Event
    {
        public int Start,End,FadeIn,FadeOut;
        public float Gain,IncomingGain;
        public int GainTarget,GainDuration;
        public double IncomingPowerRatio;
        public double InCompensation,OutCompensation;
        public float[] Wave=[];
        public VocalOnset Onset;
        public VowelPath? Vowel;
        VocalSustain? hold;
        public void PrepareLoop(RenderKey key)
        {
            if(Wave.Length<key.Early+key.Curve.Duration)hold=new(Wave,key);
        }
        public Event Earlier(int frames)
        {
            var moved=(Event)MemberwiseClone();
            moved.Start-=frames;moved.End-=frames;
            return moved;
        }
        public float Sample(int position)
        {
            int age=position-Start;
            double gain=Gain;
            if(age<GainTarget){
                // A VCV pre-roll still belongs to the previous note. Move
                // velocity over the same gesture as the local power envelope.
                double x=VoiceCurve.Ease(1+(age-GainTarget)/(double)GainDuration);
                // Interpolate the product of velocity and power. Opposing
                // changes otherwise introduce an unwanted swell in the middle.
                if(IncomingPowerRatio!=1)x/=x+(1-x)*IncomingPowerRatio;
                gain=IncomingGain+(Gain-IncomingGain)*x;
            }
            if(age<FadeIn)gain*=VocalJoin.Fade(age/(double)FadeIn,InCompensation);
            if(End-position<=FadeOut)gain*=VocalJoin.Fade((End-position-1)/(double)FadeOut,OutCompensation);
            return (float)(gain*(hold==null?Wave[age]:hold.Sample(age)));
        }
    }
    internal int AuditionPressure {get;set;}
    internal (MusicItem Item,VocalLine Line)[]? Layers {get;private set;}
    readonly Event[] events;
    readonly Dictionary<Note,Event> rendered=[];
    readonly (int From,int Skipped)[] jumps=[];
    VocalLine(Event[] slice,(int From,int Skipped)[] jumps){events=slice;this.jumps=jumps;}
    internal int TimelineFrame(int frame)
    {
        int a=0,b=jumps.Length;
        while(a<b){
            int mid=(a+b)/2;
            if(jumps[mid].From<=frame)a=mid+1;else b=mid;
        }
        return a>0?frame+jumps[a-1].Skipped:frame;
    }

    // Reuse the resolved takes, pitches and transitions of the actual song.
    // An audition has independent playback cursors and no insert effects.
    internal static VocalLine Audition(IEnumerable<(VocalLine Line,Note[] Notes)> parts,out int first,out int end,bool shorten=false,MusicItem[]? items=null)
    {
        var slice=new List<(Event Sound,int Group)>();
        int group=-1;
        foreach(var (line,notes) in parts){
            group++;
            foreach(var n in notes){
                if(line.rendered.TryGetValue(n,out var item))slice.Add((item,group));
                else if(line.Missing.Contains(n)||line.Warning!=null&&line.events.Length==0&&!VoiceCurve.Rest(n))
                    throw new InvalidDataException(line.Warning??"原音を確認してください。");
            }
        }
        if(slice.Count==0)throw new InvalidDataException("歌わせる音符を選択してください。");
        var sorted=slice.OrderBy(e=>e.Sound.Start).ToArray();
        var events=sorted.Select(e=>e.Sound).ToArray();
        first=events[0].Start;end=first;
        int removed=0;
        var cuts=new List<(int,int)>();
        for(int i=0;i<events.Length;i++){
            var e=events[i];
            int gap=e.Start-removed-end;
            if(shorten&&gap>Rate*.75){
                removed+=gap-Rate/5;
                cuts.Add((e.Start-removed,removed));
            }
            if(removed>0)events[i]=e.Earlier(removed);
            end=Max(end,events[i].End);
        }
        var preview=new VocalLine(events,cuts.ToArray());
        if(items is {Length:>1}&&items.Any(m=>m.VoicePressure>0)){
            // Time compression is common to all layers. Compression of the
            // audio must still use each item's own setting and detector.
            preview.Layers=Enumerable.Range(0,events.Length).GroupBy(i=>sorted[i].Group)
                .Select(g=>(items[g.Key],new VocalLine(g.Select(i=>events[i]).ToArray(),preview.jumps))).ToArray();
        }
        return preview;
    }
    int next;
    readonly List<Event> active=[];
    public string? Warning {get;}
    internal readonly HashSet<Note> Missing=[];
    internal readonly Dictionary<Note,string> Sustained=[];
    internal readonly Dictionary<Note,(VoiceCurve Curve,int Early,bool Joined)> Curves=[];
    internal static bool Vcv(VoiceAlias s)
    {
        if(s.AlternateVowel)return false;
        string key=s.MappedBody??s.Alias;
        return key.Length>2&&key[1]==' '&&"aiueon".Contains(char.ToLowerInvariant(key[0]));
    }
    internal static VoiceAlias? Take(VoiceBank bank,string lyric,int pitch,string prior,int duration)
    {
        var a=bank.Resolve(lyric,pitch,prior);
        if(a!=null&&prior!="-"&&Vcv(a)&&duration<VocalTake.Ms(142)&&bank.Resolve(lyric,pitch) is {AlternateVowel:false} single&&!Vcv(single)&&lyric is not ("ー" or "-"))
            return single;
        return a;
    }
    public VocalLine(MusicItem item,Func<int,int> clock,CancellationToken cancel=default):this(item,clock,cancel,null){}
    VocalLine(MusicItem item,Func<int,int> clock,CancellationToken cancel,TempoClock? playback)
    {
        var bank=item.ResolveVoice();
        if(bank==null&&item.Singer!=VoiceLibrary.Demo){
            events=[];Warning=item.Singer==VoiceLibrary.Unassigned.Id?"歌声アイテムの音源を選択してください。":item.SingerName+" を UTAU エディターの「音源を読み込む」から登録してください。";return;
        }
        var original=item.Notes.OrderBy(n=>n.Tick).ToArray();
        var notes=VocalReading.Resolve(original,clock);
        var timeline=VocalTiming.Plan(item,notes,clock);
        var phrasing=VocalPhrasing.Plan(item,notes,clock,timeline);
        var jobs=new List<(Event Sound,RenderKey Key,Note Note)>();
        Note? prior=null;string prev="-";int notBefore=0;
        var missing=new HashSet<string>();
        for(int idx=0;idx<notes.Length;idx++){
            cancel.ThrowIfCancellationRequested();
            var n=notes[idx];
            var written=original[idx];
            string lyric=string.IsNullOrWhiteSpace(n.Lyric)?"あ":n.Lyric.Trim();
            var when=timeline[idx];
            int at=when.Start,end=when.End,duration=end-at;
            var priorTime=idx>0?timeline[idx-1]:default;
            if(VoiceCurve.Rest(n)){
                // A recorded pre-utterance may borrow part of a rest, never
                // sing over the preceding syllable or swallow the whole pause.
                notBefore=Max(notBefore,end-duration/4);prior=null;prev="-";continue;
            }
            if(duration<=0)continue;
            bool connected=VoiceCurve.Linked(prior,n,clock);
            if(!connected)prev="-";
            TakeKey source;
            bool joined=false,sustain=false,vowel=false;
            try{
                if(n.GeneratedBreath&&(bank==null||bank.Resolve(lyric,n.Pitch)==null))
                    source=new(null,0,VocalTake.ArtificialBreath);
                else if(bank==null)source=new(null,0,VocalTake.Example(lyric,n.Pitch,prev));
                else if(Take(bank,lyric,n.Pitch,prev,duration) is {} sample){
                    source=TakeKey.From(sample,lyric);
                    bool automatic=connected&&prev!="-"&&(n.Delivery?.Style??item.VoiceStyle)!=VoiceStyle.Manual&&
                        (n.Delivery?.Strength??item.Expression??100)>0;
                    sustain=automatic&&VocalPhrasing.Tie(n);
                    vowel=automatic&&!Vcv(sample)&&source.Pre<=VocalTake.Ms(40)&&source.Overlap>=0&&
                        Kana.Hiragana(lyric) is "あ" or "い" or "う" or "え" or "お" or "ぁ" or "ぃ" or "ぅ" or "ぇ" or "ぉ" or "ん";
                    joined=connected&&(sustain||vowel||Vcv(sample));
                }else{
                    // A small tsu closes the preceding sound. Preserve explicit
                    // recordings where provided, otherwise leave its interval quiet.
                    if(Kana.Hiragana(lyric)!="っ"){missing.Add(written.Lyric??lyric);Missing.Add(written);}
                    notBefore=Max(notBefore,at+duration/2);
                    prior=null;prev="-";continue;
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
                missing.Add(written.Lyric??lyric);Missing.Add(written);notBefore=Max(notBefore,at);prior=null;prev="-";continue;
            }
            int room=prior==null?at:connected?(int)((at-priorTime.Start)*.46):Max(0,at-priorTime.End);
            room=Min(room,Max(0,at-notBefore));
            int anticipation=VocalBreath.Is(n)?0:sustain?VocalTake.Ms(135):vowel?(int)Min(VocalTake.Ms(98),duration*2L/3):source.Pre;
            int early=Min(Min(room,anticipation),Rate);
            int start=at-early,len=end-start;
            int fadeIn=Min(source.InitialLead>=0?VocalTake.Ms(source.Pre<=VocalTake.Ms(12)?23:14):145,Max(1,len/6));
            if(connected&&jobs.Count>0&&early>0){
                var last=jobs[^1].Sound;
                // Only crossfade where the sounds actually meet, with complementary
                // gains. A negative overlap is a gap before a plosive.
                int overlap=Min(early,sustain?VocalTake.Ms(32):vowel?VocalTake.Ms(29):Clamp(source.Overlap,100,VocalTake.Ms(28)));
                int cut=!sustain&&source.Overlap<0?Max(source.Overlap,-VocalTake.Ms(15)):overlap;
                last.End=Max(last.Start+1,Min(last.End,start+cut));
                last.FadeOut=Max(1,last.End>start?last.End-start:Min(230,(last.End-last.Start)/3));
                if(last.End>start)fadeIn=last.FadeOut;
            }
            var curve=VoiceCurve.Create(item,n,prior,idx+1<notes.Length?notes[idx+1]:null,duration,clock) with{
                Phrase=phrasing[idx],TimingShift=when.Shift,Wander=when.Pitch,WanderSeed=when.Seed
            };
            if(curve.FromFrames!=0||curve.ToFrames!=0)
                curve=curve with{FromFrames=curve.FromFrames!=0?priorTime.Span:0,ToFrames=curve.ToFrames!=0?timeline[idx+1].Span:0};
            if(when.Shift!=0&&curve.PitchMotion is {} motion)curve=curve with{PitchMotion=motion with{Frame=at}};
            // The first consonant may land after the beat if there is no
            // pre-roll. Start automatic pitch shaping at the audible vowel.
            int lead=VocalTake.Lead(source.Pre,early,joined,Min(VocalTake.Capacity,len));
            if(lead>early)curve=curve with{LeadFrames=lead-early};
            if(curve.Phrase.Active){
                int firstLead=curve.LeadFrames;
                if(curve.Held&&prior!=null&&Curves.TryGetValue(original[idx-1],out var earlier)){
                    firstLead=earlier.Curve.Phrase.Lead;
                    curve=curve.ContinueVibrato(earlier.Curve);
                }
                curve=curve with{Phrase=curve.Phrase with{Lead=firstLead}};
            }
            curve=curve.Centered();
            if(joined&&prior!=null&&Curves.TryGetValue(original[idx-1],out var prevDetail)){
                // The next sample already contains the preceding vowel. Start
                // at the actual outgoing pitch, including a hand-drawn bend.
                double age=(start+fadeIn*.5-priorTime.Start)/Rate;
                double pitch=100*(prior.Pitch-n.Pitch)+prevDetail.Curve.Cents(age,prevDetail.Joined);
                curve=curve with{
                    Previous=(int)Round(pitch),JoinFrames=early,
                    Tail=new VowelTail(prevDetail.Curve with{Tail=null},at-priorTime.Start)
                };
            }
            curve=curve.Land();
            Curves[written]=(curve,early,joined);
            var clip=new Event{Start=start,End=end,FadeIn=fadeIn,FadeOut=curve.ReleaseFrames(Min(550,Max(1,len/4))),Gain=.77f*n.Velocity/127};
            if(joined&&curve.Auto>0&&early>0&&jobs.Count>0&&clip.Gain!=jobs[^1].Sound.Gain){
                clip.IncomingGain=jobs[^1].Sound.Gain;
                clip.IncomingPowerRatio=(jobs[^1].Key.Curve.LocalPower??100)/(double)(curve.LocalPower??100);
                clip.GainTarget=early;
                clip.GainDuration=Max(1,(int)Round(curve.JoinLevelSeconds*Rate));
            }
            var outgoing=vowel&&jobs.Count>0?jobs[^1].Key.Take:(TakeKey?)null;
            jobs.Add((clip,new(source,curve,early,joined,sustain||vowel,outgoing),written));
            if(lyric is not ("ー" or "-"))prev=Kana.Vowel(lyric);
            else if(prev!="-")Sustained[written]="あいうえおん"["aiueon".IndexOf(prev[0])].ToString();
            prior=n;
        }
        string? problem=null;
        var options=new ParallelOptions{MaxDegreeOfParallelism=Clamp(Environment.ProcessorCount/2,1,5),CancellationToken=cancel};
        Parallel.ForEach(jobs,options,job=>{
            try{(job.Sound.Wave,job.Sound.Onset,job.Sound.Vowel)=VocalTake.Render(job.Key);}
            catch(Exception ex)when(ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException){
                Interlocked.CompareExchange(ref problem,"歌声エンジンを開けません。OtoRoom を再インストールしてください。",null);
            }
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException){
                lock(missing){missing.Add(job.Note.Lyric??"あ");Missing.Add(job.Note);}
            }
        });
        for(int i=0;i<jobs.Count;i++){
            var (current,key,note)=jobs[i];
            if(current.Wave.Length==0)continue;
            // The onset finishes before a following pre-utterance can
            // enter this note. It need not alter the neighbouring cache key.
            if(current.Onset!=default||current.Vowel!=null)
                Curves[note]=((key.Curve with{Recorded=current.Onset,Vowel=current.Vowel}).Land(),key.Early,key.Joined);
            current.PrepareLoop(key);
            rendered[note]=current;
            if(i==0||!key.Joined||key.Early<VocalTake.Ms(key.Sustain?26:48))continue;
            cancel.ThrowIfCancellationRequested();
            var last=jobs[i-1].Sound;
            int overlap=last.End-current.Start;
            if(overlap!=current.FadeIn||overlap!=last.FadeOut)continue;
            double frequency=key.Curve.Hertz((overlap*.5-key.Early)/Rate,true);
            var join=VocalJoin.Measure(last.Wave,current.Start-last.Start,current.Wave,overlap,frequency);
            current.Start+=join.Delay;
            current.FadeIn=last.FadeOut=overlap-join.Delay;
            current.InCompensation=last.OutCompensation=join.Compensation;
        }
        events=rendered.Values.OrderBy(e=>e.Start).ToArray();
        if(playback!=null&&problem==null&&missing.Count==0)
            prepared=new(item,playback,bank,jobs.Select(job=>job.Key.Take));
        Warning=problem??(missing.Count==0?null:"原音なし　"+string.Join("・",missing.Take(5))+"　｜　歌詞または音源を確認してください。");
    }
    public void Seek(int at)
    {
        next=0;active.Clear();
        while(next<events.Length&&events[next].Start<at){var e=events[next++];if(e.End>at)active.Add(e);}
    }
    public void Mix(float[] buffer,int from,int stop)
    {
        while(next<events.Length&&events[next].Start<stop)active.Add(events[next++]);
        for(int j=active.Count-1;j>=0;j--){
            var e=active[j];int first=Max(from,e.Start),last=Min(stop,e.End);
            for(int i=first;i<last;i++){
                float a=e.Sample(i);int k=(i-from)*2;buffer[k]+=a;buffer[k+1]+=a;
            }
            if(e.End<=stop)active.RemoveAt(j);
        }
    }
}
