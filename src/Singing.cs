using static System.Math;
namespace OtoRoom;

// Resolve and render notes ahead of playback. The audio callback only reads
// immutable waveforms and never analyses a sample or opens a voice library.
internal sealed class VocalLine
{
    const int Rate=Synth.Rate;
    sealed class Event
    {
        public int Start,End,FadeIn,FadeOut;
        public float Gain;
        public float[] Wave=[];
        public float Sample(int position)
        {
            int age=position-Start;
            double gain=Gain;
            if(age<FadeIn)gain*=VoiceCurve.Ease(age/(double)FadeIn);
            if(End-position<=FadeOut)gain*=VoiceCurve.Ease((End-position-1)/(double)FadeOut);
            // Long held vowels use a crossfaded loop, keeping memory independent
            // of the length of a single sustained note.
            const int loop=Rate*2,blend=Rate/20;
            if(age>=Wave.Length)age=Wave.Length-loop+(age-Wave.Length)%loop;
            double sample=Wave[age];
            if(Wave.Length<End-Start&&age>Wave.Length-blend){
                double cross=VoiceCurve.Ease((age-Wave.Length+blend)/(double)blend);
                sample+=(Wave[age-loop]-sample)*cross;
            }
            return (float)(gain*sample);
        }
    }
    readonly Event[] events;
    readonly Dictionary<Note,Event> rendered=[];
    VocalLine(Event[] slice)=>events=slice;

    // Reuse the resolved takes, pitches and transitions of the actual song.
    // An audition has independent playback cursors and no insert effects.
    internal static VocalLine Audition(IEnumerable<(VocalLine Line,Note[] Notes)> parts,out int first,out int end)
    {
        var slice=new List<Event>();
        foreach(var (line,notes) in parts){
            foreach(var n in notes){
                if(line.rendered.TryGetValue(n,out var item))slice.Add(item);
                else if(line.Missing.Contains(n)||line.Warning!=null&&line.events.Length==0&&!VoiceCurve.Rest(n))
                    throw new InvalidDataException(line.Warning??"原音を確認してください。");
            }
        }
        if(slice.Count==0)throw new InvalidDataException("歌わせる音符を選択してください。");
        first=slice.Min(e=>e.Start);end=slice.Max(e=>e.End);
        return new(slice.OrderBy(e=>e.Start).ToArray());
    }
    int next;
    readonly List<Event> active=[];
    public string? Warning {get;}
    internal readonly HashSet<Note> Missing=[];
    internal readonly Dictionary<Note,(VoiceCurve Curve,int Early,bool Joined)> Curves=[];
    internal static bool Vcv(VoiceAlias s)=>s.Alias.Length>2&&s.Alias[1]==' '&&"aiueon".Contains(char.ToLowerInvariant(s.Alias[0]));
    internal static VoiceAlias? Take(VoiceBank bank,string lyric,int pitch,string prior,int duration)
    {
        var a=bank.Resolve(lyric,pitch,prior);
        if(a!=null&&prior!="-"&&Vcv(a)&&duration<VocalTake.Ms(142)&&bank.Resolve(lyric,pitch) is {} single&&!Vcv(single)&&lyric is not ("ー" or "-"))
            return single;
        return a;
    }
    public VocalLine(MusicItem item,Func<int,int> clock,CancellationToken cancel=default)
    {
        var bank=item.ResolveVoice();
        if(bank==null&&item.Singer!=VoiceLibrary.Demo){
            events=[];Warning=item.Singer==VoiceLibrary.Unassigned.Id?"歌声アイテムの音源を選択してください。":item.SingerName+" を UTAU エディターの「音源を読み込む」から登録してください。";return;
        }
        Note[] notes=item.Notes.OrderBy(n=>n.Tick).ToArray();
        var jobs=new List<(Event Sound,RenderKey Key,Note Note)>();
        Note? prior=null;string prev="-";
        var missing=new HashSet<string>();
        for(int idx=0;idx<notes.Length;idx++){
            cancel.ThrowIfCancellationRequested();
            var n=notes[idx];
            string lyric=string.IsNullOrWhiteSpace(n.Lyric)?"あ":n.Lyric.Trim();
            if(VoiceCurve.Rest(n)){prior=null;prev="-";continue;}
            int at=clock(n.Tick),end=clock(n.End),duration=end-at;
            if(duration<=0)continue;
            bool connected=VoiceCurve.Linked(prior,n,clock);
            if(!connected)prev="-";
            TakeKey source;
            bool joined=false;
            try{
                if(bank==null)source=new(null,0,VocalTake.Example(lyric,n.Pitch,prev));
                else if(Take(bank,lyric,n.Pitch,prev,duration) is {} sample){
                    source=TakeKey.From(sample);joined=connected&&Vcv(sample);
                }else{
                    // A small tsu closes the preceding sound. Preserve explicit
                    // recordings where provided, otherwise leave its interval quiet.
                    if(Kana.Hiragana(lyric)!="っ"){missing.Add(lyric);Missing.Add(n);}
                    prior=null;continue;
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
                missing.Add(lyric);Missing.Add(n);prior=null;continue;
            }
            int room=prior==null?at:connected?(int)((at-clock(prior.Tick))*.46):Max(0,at-clock(prior.End));
            int early=Min(Min(room,source.Pre),Rate);
            int start=at-early,len=end-start;
            int fadeIn=Min(145,Max(1,len/6));
            if(connected&&jobs.Count>0&&early>0){
                var last=jobs[^1].Sound;
                // Only crossfade where the sounds actually meet, with complementary
                // gains. A negative overlap is a gap before a plosive.
                int overlap=Min(early,Clamp(source.Overlap,100,VocalTake.Ms(28)));
                int cut=source.Overlap<0?Max(source.Overlap,-VocalTake.Ms(15)):overlap;
                last.End=Max(last.Start+1,Min(last.End,start+cut));
                last.FadeOut=Max(1,last.End>start?last.End-start:Min(230,(last.End-last.Start)/3));
                if(last.End>start)fadeIn=last.FadeOut;
            }
            var curve=VoiceCurve.Create(item,n,prior,idx+1<notes.Length?notes[idx+1]:null,duration,clock);
            // The first consonant may land after the beat if there is no
            // pre-roll. Start automatic pitch shaping at the audible vowel.
            int lead=VocalTake.Lead(source.Pre,early,joined,Min(VocalTake.Capacity,len));
            if(lead>early)curve=curve with{LeadFrames=lead-early};
            if(joined&&prior!=null&&Curves.TryGetValue(prior,out var prevDetail)){
                // The next sample already contains the preceding vowel. Start
                // at the actual outgoing pitch, including a hand-drawn bend.
                double age=(start+fadeIn*.5-clock(prior.Tick))/Rate;
                double pitch=100*(prior.Pitch-n.Pitch)+prevDetail.Curve.Cents(age,prevDetail.Joined);
                curve=curve with{
                    Previous=(int)Round(pitch),JoinFrames=early,
                    Tail=new VowelTail(prevDetail.Curve with{Tail=null},at-clock(prior.Tick))
                };
            }
            Curves[n]=(curve,early,joined);
            var clip=new Event{Start=start,End=end,FadeIn=fadeIn,FadeOut=Min(550,Max(1,len/4)),Gain=.77f*n.Velocity/127};
            jobs.Add((clip,new(source,curve,early,joined),n));
            if(lyric is not ("ー" or "-"))prev=Kana.Vowel(lyric);
            prior=n;
        }
        string? problem=null;
        var options=new ParallelOptions{MaxDegreeOfParallelism=Clamp(Environment.ProcessorCount/2,1,5),CancellationToken=cancel};
        Parallel.ForEach(jobs,options,job=>{
            try{job.Sound.Wave=VocalTake.Render(job.Key);}
            catch(Exception ex)when(ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException){
                Interlocked.CompareExchange(ref problem,"歌声エンジンを開けません。OtoRoom を再インストールしてください。",null);
            }
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException){
                lock(missing){missing.Add(job.Note.Lyric??"あ");Missing.Add(job.Note);}
            }
        });
        foreach(var job in jobs)if(job.Sound.Wave.Length>0)rendered[job.Note]=job.Sound;
        events=rendered.Values.OrderBy(e=>e.Start).ToArray();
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
