using NAudio.Wave;

namespace OtoRoom;

// Transport positions and clip offsets are stereo frames, note positions are ticks.
// The same block renderer powers the live output, sample phrases and WAV export.
public sealed partial class Synth:ISampleProvider,IDisposable
{
    public const int Rate=44100;
    const int Block=512;
    public WaveFormat WaveFormat {get;}=WaveFormat.CreateIeeeFloatWaveFormat(Rate,2);
    readonly object gate=new();
    WaveOutEvent? output;
    readonly float[] temporary=new float[Block*2];
    readonly List<Channel> tracks=[];
    Dictionary<Effect,EffectUnit> units=[];
    public readonly VstRack Plugins=new();
    public string? VoiceWarning {get;private set;}
    Dictionary<MusicItem,VocalLine> vocals=[];
    internal VocalLine? VoiceOf(MusicItem item)=>vocals.GetValueOrDefault(item);
    Channel? preview;
    int previewTime,previewFrames,previewSound=-1,clipPreviewStart=-1;
    public readonly float[] Peaks=new float[66];
    public volatile bool Playing,Loop,Click;
    bool monitorEditors,reserved;
    internal void Reserve(bool value)
    {
        lock(gate){
            if(value){Playing=false;Reset(frame,true);}
            reserved=value;
        }
    }
    public bool HasMonitor=>monitorEditors;
    public void MonitorEditors(){if(monitorEditors&&output==null)Device();}
    public float Gain=0.8f;
    TempoClock timebase=new(112,4,4);
    int frame,end,tailFrames=Rate*2;
    public int Tick {get{lock(gate)return (int)Math.Round(timebase.Tick(frame));}}
    public int PreviewSound {get{lock(gate)return preview==null?-1:previewSound;}}
    internal const int PhrasePreview=-5;
    internal int PhraseTick {get{lock(gate)return preview!=null&&previewSound==PhrasePreview?(int)Math.Round(timebase.Tick(preview.TimelineFrame(previewTime))):-1;}}
    public bool Audible {get{lock(gate)return Playing||preview!=null;}}
    int Frame(int tick)=>timebase.Frame(tick);

    sealed partial class Channel
    {
        readonly Voice[] events;
        readonly VocalLine? singer;
        readonly VocalPressure? vocalPressure;
        readonly VstInstrument? generator;
        public VstInstrument? Generator=>generator;
        public bool IsVocal=>singer!=null;
        public int TimelineFrame(int frame)=>singer?.TimelineFrame(frame)??frame;
        readonly List<Sounding> active=[];
        readonly (AudioClip Clip,int At,EffectUnit[] Rack,MixMotion? Motion,PitchPlayback? Vocal,VocalPressure? Pressure)[] clips;
        readonly MixMotion? motion;
        readonly float trackGain;
        readonly float[] clipBuffer=new float[Block*2];
        readonly EffectUnit[] effects;
        readonly float left,right,volume;
        readonly int mediaTail;
        int next;
        internal void KeepReaders(Dictionary<IMotion,MixMotion> keep)
        {
            motion?.KeepReader(keep);
            foreach(var clip in clips)clip.Motion?.KeepReader(keep);
        }
        public int Index {get;}
        public MusicItem? Owner {get;}
        public void Retune(SoundPatch patch)
        {
            for(int i=0;i<events.Length;i++)events[i]=events[i].WithPatch(patch);
            foreach(var voice in active){
                voice.V=voice.V.WithPatch(patch);
                if(voice.Dsp is {} previous)voice.Dsp=new VoiceBlend(previous is VoiceBlend blend?blend.Current:previous,Start(voice.V));
            }
        }
        public Channel(int id,Track t,Func<int,int> clock,Func<List<Effect>,EffectUnit[]> makeRack,MusicItem? part=null,bool media=false,VocalLine? vocal=null,int clipTail=Rate*2,VstSession? vst=null,Dictionary<VstSession,VstInstrument>? continuing=null,TempoClock? timing=null,Dictionary<IMotion,MixMotion>? readers=null)
        {
            Index=id;mediaTail=clipTail;
            part??=t.Item;singer=vocal;
            if(vocal!=null&&(part.VoicePressure>0||vocal.AuditionPressure>0))vocalPressure=new(part.VoicePressure>0?part.VoicePressure:vocal.AuditionPressure);
            if(vst!=null)generator=continuing?.GetValueOrDefault(vst) is {} prior&&prior.Reuse(part,clock)?prior:new(vst,part,clock);
            double pan=(Math.Clamp(t.Pan+(media?0:part.Pan),-100,100)+100)*Math.PI/400;
            left=(float)Math.Cos(pan);
            right=(float)Math.Sin(pan);volume=t.Volume/100f*(media?1:part.Gain/100f);
            trackGain=t.Volume/100f;
            if(!media)motion=MixMotion.Create(part,timing,part.From,t.Pan,readers?.GetValueOrDefault(part));
            EffectUnit[] Rack(List<Effect> chain,int start){
                var rack=makeRack(chain);
                if(timing!=null){
                    int index=0;
                    foreach(var e in chain)if(e.Enabled&&e.Audible)rack[index++].Automate(e,timing,start);
                }
                return rack;
            }
            effects=media?[]:Rack(part.Effects,part.From);
            if(media||part.Vocal||part.Generator!=null)events=[];
            else{
                Owner=part;
                var patch=MotionPatch.Create(part,timing);
                events=part.Notes.Select(n=>Make(part.Sound,n,clock(n.Tick),timing?.HasTempo==true?clock(n.End)-clock(n.Tick):clock(n.Length),patch,timing)).OrderBy(v=>v.Start).ToArray();
            }
            clips=media?t.Clips.Where(c=>!c.Mute).Select(c=>{
                var move=MixMotion.Create(c,timing,c.Tick,prior:readers?.GetValueOrDefault(c));
                var copy=c.Copy();if(move!=null)copy.Gain=100;
                return (copy,clock(c.Tick),Rack(c.Effects,c.Tick),move,move?.FilePitch==null?copy.PreparePitch():null,c.VoicePressure>0?new VocalPressure(c.VoicePressure):null);
            }).OrderBy(c=>c.Item2).ToArray():[];
        }
        public Channel(List<MusicItem> parts,int bpm,TempoClock? score=null)
        {
            Index=64;left=right=.707f;volume=.75f;clips=[];effects=[];
            int first=parts.SelectMany(m=>m.Notes).Min(n=>n.Tick);
            int Time(int ticks)=>(int)Math.Round(ticks*Rate*60.0/(bpm*Beat));
            events=parts.SelectMany(m=>{
                var patch=DesignedPatch.For(m);
                return m.Notes.Select(n=>score==null?Make(m.Sound,n,Time(n.Tick-first),Time(n.Length),patch):
                    Make(m.Sound,n,score.Frame(n.Tick)-score.Frame(first),score.Frame(n.End)-score.Frame(n.Tick),patch,score));
            }).OrderBy(v=>v.Start).ToArray();
        }
        // Keep cymbal tails and open hats across a loop or a live grid edit.
        public void TakeOver(Channel previous,int position)
        {
            active.AddRange(previous.active);
            while(next<events.Length&&events[next].Start<position)next++;
        }
        public void WrapBeat(int frames)
        {
            next=0;
            foreach(var hit in active)hit.V=hit.V with{Start=hit.V.Start-frames,End=hit.V.End-frames};
        }
        void CloseHats(in Voice nextHit)
        {
            // Preview channels can play more than one patch. Check each
            // incoming hit, as in the original playback articulation.
            if(nextHit.Pitch is not (42 or 44)||Patches.All[nextHit.Sound] is not DrumPatch)return;
            foreach(var hit in active){
                if(hit.V.Pitch!=46||hit.V.Sound!=nextHit.Sound||hit.V.Start>=nextHit.Start)continue;
                var dsp=hit.Dsp??=Start(hit.V);
                dsp.ChokeAge=Math.Min(dsp.ChokeAge,nextHit.Start-hit.V.Start);
            }
        }
        public void Seek(int at,bool flush)
        {
            active.Clear();next=0;singer?.Seek(at);if(flush)generator?.Reset();
            while(next<events.Length&&events[next].Start<at)
            {
                var v=events[next++];
                CloseHats(v);
                if(v.End>at)active.Add(new(v));
            }
            if(flush)
            {
                motion?.Clear();
                foreach(var fx in effects)fx.Clear();
                vocalPressure?.Clear();
                foreach(var clip in clips){clip.Pressure?.Clear();clip.Motion?.Clear();foreach(var fx in clip.Rack)fx.Clear();}
            }
        }
        public float Monitor(float[] work,float[] dest,int offset,int position,int length)
        {
            if(generator is not {Sequencer:true})return 0;
            Array.Clear(work,0,length*2);
            generator.Monitor(work,position,length);
            return Output(work,dest,offset,position,length*2);
        }
        public float Mix(float[] work,float[] dest,int offset,int position,int length,int auditionEnd=0,int clipStart=-1)
        {
            if(Choir!=null){
                float max=0;
                foreach(var voice in Choir)max=Math.Max(max,voice.Mix(work,dest,offset,position,length,auditionEnd));
                return max;
            }
            int stop=position+length,count=length*2;
            while(next<events.Length&&events[next].Start<stop)
            {
                var v=events[next++];
                CloseHats(v);
                active.Add(new(v));
            }
            if(active.Count>256)active.RemoveRange(0,active.Count-256);
            if(active.Count==0&&clips.Length==0&&effects.Length==0&&singer==null&&generator==null)return 0;
            Array.Clear(work,0,count);singer?.Mix(work,position,stop);vocalPressure?.Process(work,count);generator?.Mix(work,position,stop);
            for(int j=active.Count-1;j>=0;j--)
            {
                var s=active[j];var v=s.V;
                int from=Math.Max(position,v.Start),to=Math.Min(stop,v.End);
                if(to>from)
                {
                    s.Dsp??=Start(v);
                    if(!s.Dsp.Done)s.Dsp.Render(work,(from-position)*2,from-v.Start,to-from);
                    if(s.Dsp is VoiceBlend {Complete:true} mix)s.Dsp=mix.Current;
                }
                if(v.End<=stop||s.Dsp?.Done==true)active.RemoveAt(j);
            }
            foreach(var (clip,at,rack,move,pitchReader,pressure) in clips)
            {
                if(at>=stop)break;
                int finish=at+clip.Frames,tail=rack.Length==0?0:mediaTail;
                if(finish+tail<=position)continue;
                int first=Math.Max(at,position),n=Math.Max(0,Math.Min(finish,stop)-first);
                if(rack.Length==0&&clip.Pan==0&&move==null&&pressure==null)
                    clip.Source.Mix(clip,work,(first-position)*2,first-at,n,pitchReader);
                else
                {
                    int processed=(Math.Min(finish+tail,stop)-first)*2;
                    Array.Clear(clipBuffer,0,processed);
                    if(n>0){
                        if(move?.FilePitch is {} reader)reader.Mix(clip,clipBuffer,first,first-at,n);
                        else clip.Source.Mix(clip,clipBuffer,0,first-at,n,pitchReader);
                    }
                    move?.Before(clipBuffer,processed,first,true);
                    // Apply static or automated clip gain before compression.
                    // A neutral pan lane must not change the detector level.
                    pressure?.Process(clipBuffer,n*2);
                    foreach(var fx in rack)fx.Process(clipBuffer,processed,first);
                    for(int j=0,k=2*(first-position);j<processed;j+=2,k+=2){
                        float balance=(float)(move?.Pan(first+j/2)??clip.Pan)/100f;
                        work[k]+=clipBuffer[j]*Math.Min(1f,1-balance);
                        work[k+1]+=clipBuffer[j+1]*Math.Min(1f,1+balance);
                    }
                }
            }
            // Fade only the audition bus. The song can keep playing underneath it.
            if(clipStart>=0){
                const int edge=Rate/200;
                for(int j=0;j<length;j++){
                    int distance=Math.Min(position+j-clipStart,auditionEnd-1-position-j);
                    if(distance>=edge)continue;
                    float gain=distance/(float)edge;
                    work[2*j]*=gain;work[2*j+1]*=gain;
                }
            }else if(auditionEnd>0){
                const int fade=Rate/20;
                for(int j=Math.Max(0,auditionEnd-fade-position);j<length;j++){
                    float level=(auditionEnd-position-j-1)/(float)fade;
                    work[2*j]*=level;work[2*j+1]*=level;
                }
            }
            return Output(work,dest,offset,position,count);
        }
        float Output(float[] work,float[] dest,int offset,int position,int count)
        {
            if(motion!=null)motion.Before(work,count,position);
            else for(int i=0;i<count;i+=2){work[i]*=left;work[i+1]*=right;}
            foreach(var fx in effects)fx.Process(work,count,position);
            float peak=0;
            for(int i=0;i<count;i+=2)
            {
                float v=motion!=null?trackGain*motion.Level(position+i/2):volume;
                float l=work[i]*v,r=work[i+1]*v;
                dest[offset+i]+=l;dest[offset+i+1]+=r;
                peak=Math.Max(peak,Math.Max(Math.Abs(l),Math.Abs(r)));
            }
            return peak;
        }
    }

    // A dial can change on every pointer event. Keep the playing channels,
    // singer preparation, delay buffers and plug-in instances intact.
    public void UpdateEffect(Song song,Effect effect)
    {
        if(!effect.Enabled)return;
        lock(gate){
            if(units.TryGetValue(effect,out var unit)){unit.Configure(effect);return;}
        }
        if(effect.Mix>0)SetSong(song);
    }

    public void SetSong(Song song,CancellationToken token=default)
    {
        var sung=new Dictionary<MusicItem,VocalLine>();
        bool solo=song.Tracks.Any(t=>t.Solo);
        foreach(var t in song.Tracks.Where(t=>!t.Mute&&(!solo||t.Solo)&&t.Volume>0))
            foreach(var part in t.Items.Where(m=>m.Vocal&&!m.Mute&&m.Audible&&m.Notes.Count>0))
                sung[part]=VocalLine.ForPlayback(part,song,vocals.GetValueOrDefault(part),token);
        vocals=sung;
        VoiceWarning=sung.Values.Select(v=>v.Warning).FirstOrDefault(w=>w!=null);
        Plugins.Prepare(song,token);
        lock(gate)
        {
            double tick=timebase.Tick(frame);
            timebase=song.Clock;
            end=Frame(song.Duration);Gain=song.Master/100f;SetMaster(song.Mastering);
            var nextUnits=new Dictionary<Effect,EffectUnit>();
            EffectUnit[] Rack(List<Effect> chain)=>chain.Where(e=>e.Enabled&&e.Audible).Select(e=>{
                    if(units.TryGetValue(e,out var u))u.Configure(e);
                    else u=new EffectUnit(e);
                    u.External=Plugins.Get(e);nextUnits[e]=u;return u;
                }).ToArray();
            var continuing=new Dictionary<VstSession,VstInstrument>();
            var readers=new Dictionary<IMotion,MixMotion>(ReferenceEqualityComparer.Instance);
            foreach(var old in tracks){
                if(old.Generator is {} g)continuing[g.Session]=g;
                old.KeepReaders(readers);
            }
            tracks.Clear();
            for(int i=0;i<song.Tracks.Count;i++)
            {
                var t=song.Tracks[i];
                if(t.Mute||solo&&!t.Solo||t.Volume==0)continue;
                foreach(var part in t.Items.Where(m=>!m.Mute&&m.Audible&&(m.Notes.Count>0||m.Generator!=null)))
                    tracks.Add(new Channel(i,t,Frame,Rack,part,vocal:sung.GetValueOrDefault(part),vst:part.Generator is {Enabled:true} fx?Plugins.Get(fx):null,continuing:continuing,timing:timebase,readers:readers));
                if(t.Clips.Count>0)tracks.Add(new Channel(i,t,Frame,Rack,media:true,clipTail:tailFrames,timing:timebase,readers:readers));
            }
            monitorEditors=!Plugins.Offline&&tracks.Any(t=>t.Generator is {Sequencer:true});
            foreach(var old in continuing.Values)
                if(old.Sequencer&&!tracks.Any(t=>ReferenceEquals(t.Generator,old)))old.Stop(frame);
            units=nextUnits;
            int resume=(int)Math.Round(timebase.Sample(tick));
            Reset(recording?resume:Math.Min(resume,end),false);
        }
        Plugins.Prune(song);
    }
    void Reset(int position,bool flush)
    {
        frame=position;
        foreach(var t in tracks)t.Seek(position,flush);
        if(flush){countLength=countFrame=0;startOnCount=recording=false;preview=null;designTarget=null;Array.Clear(Peaks);masterBus?.Clear();tapHead=0;Array.Clear(monitorTap);reductionDb=0;}
    }
    public void Seek(int tick){lock(gate) Reset(Math.Clamp(Frame(tick),0,end),true);}
    void Device()
    {
        if(output==null)
        {
            var device=new WaveOutEvent{DesiredLatency=78,NumberOfBuffers=3};
            try{device.Init(this.ToWaveProvider16());output=device;}
            catch{device.Dispose();throw;}
        }
        output.Play();
    }
    public void Play()
    {
        Device();
        lock(gate){preview=null;designTarget=null;if(frame>=end)Reset(0,true);Playing=true;}
    }
    public void Pause(bool rewind=false)
    {
        lock(gate){Playing=false;Reset(rewind?0:frame,true);}
    }
    public void StopPreview(){lock(gate){preview=null;designTarget=null;}}
    static int PreviewFrames(int ticks,int bpm)=>(int)Math.Round((double)ticks*Rate*60/(bpm*Beat));
    void StartPreview(Track t,int samples,int sound,bool live,int bpm=120)
    {
        if(Capturing)return;
        int Clock(int tick)=>PreviewFrames(tick,bpm);
        if(t.Item.Vocal){
            if(Playing)Pause();else StopPreview();
        }
        var sung=t.Item.Vocal?new VocalLine(t.Item,Clock):null;
        if(sound==BankPreview&&sung?.Warning is {} warning)throw new InvalidDataException(warning);
        if(live)Device();
        lock(gate)
        {
            preview=new Channel(64,t,Clock,chain=>chain.Where(e=>e.Enabled).Select(e=>new EffectUnit(e,Plugins.Get(e))).ToArray(),media:t.Clips.Count>0,vocal:sung,vst:t.Item.Generator is {Enabled:true} fx?Plugins.Get(fx):null);
            designTarget=null;previewTime=0;previewFrames=samples;previewSound=sound;
        }
    }
    public void Preview(Track track,int pitch,int velocity=94,bool live=true,Note? source=null)
    {
        var sample=new Track{Sound=track.Sound,Volume=track.Volume,Pan=track.Pan,Effects=track.Effects};
        sample.Item.Gain=track.Item.Gain;sample.Item.Pan=track.Item.Pan;sample.Item.Tone=track.Item.Tone;
        sample.Add(0,pitch,Beat/2,velocity);
        if(Vocaloid7.IsEditor(track.Item.Generator))return;
        if(track.Item.Generator!=null)sample.Item.Generator=track.Item.Generator;
        if(track.Item.Vocal){
            sample.Item.VoicePressure=track.Item.VoicePressure;
            sample.Item.VoiceStyle=track.Item.VoiceStyle;sample.Item.Expression=track.Item.Expression;sample.Item.Humanize=track.Item.Humanize;
            sample.Item.Singer=track.Item.Singer;sample.Item.SingerName=track.Item.SingerName;sample.Item.ProjectVoice=track.Item.ProjectVoice;
            var n=sample.Notes[0];n.Lyric=source?.Lyric??"あ";n.Length=Beat;n.Vibrato=source?.Vibrato??0;n.Slide=source?.Slide??0;n.Detune=source?.Detune??0;n.Tuning=source?.Tuning;n.Delivery=source?.Delivery;n.Emotion=source?.Emotion;n.Humanize=source?.Humanize;n.AutoBreath=source?.AutoBreath==true;
            if(source!=null&&(source.LongVowel||VocalPhrasing.Tie(source))&&VoiceOf(track.Item)?.Sustained.TryGetValue(source,out var vowel)==true)
                n.Lyric=vowel;
        }
        int tempo=!track.Item.Vocal&&track.Item.Generator==null&&SynthBank.Synced(track.Sound)?
            timebase.Tempo(Tick):120;
        StartPreview(sample,Math.Max(Rate,PreviewFrames(Beat/2,tempo)+Rate/4),-1,live,tempo);
    }
    // Preview the chosen notes dry, without the track's insert effects,
    // overlapping items, metronome, or the VOCALOID monitor. Leave transport time intact.
    internal void AuditionPhrase(Song song,(MusicItem Item,Note[] Notes)[] parts,bool live=true)
    {
        if(parts.Length==0||Capturing)return;
        Pause();
        var line=VocalLine.Audition(parts.Select(p=>(VoiceOf(p.Item)??new VocalLine(p.Item,song.Frame),p.Notes)),
            out int first,out int endFrame,items:parts.Select(p=>p.Item).ToArray());
        AuditionPrepared(song,parts[0].Item,line,first,endFrame,live);
    }
    internal void AuditionPrepared(Song song,MusicItem part,VocalLine line,int first,int endFrame,bool live)
    {
        if(Capturing)return;
        var channel=new Channel(64,new Track{Volume=100},song.Frame,_=>[],part,vocal:line);
        if(line.Layers!=null)channel.Choir=line.Layers.Select(x=>new Channel(64,new Track{Volume=100},song.Frame,_=>[],x.Item,vocal:x.Line)).ToArray();
        if(live)Device();
        lock(gate){
            designTarget=null;preview=channel;previewTime=first;previewFrames=endFrame;
            previewSound=PhrasePreview;
        }
    }
    internal const int BankPreview=-4;
    public void AuditionVoice(VoiceRef voice,bool live=true,VoiceBank? local=null)
    {
        var bank=local??VoiceLibrary.Get(voice.Id);
        if(bank==null&&voice.Id!=VoiceLibrary.Demo)throw new InvalidDataException("保存した音源を開けません。もう一度読み込んでください。");
        var track=new Track{Volume=88};
        track.Item.Singer=voice.Id;track.Item.SingerName=voice.Name;track.Item.ProjectVoice=local;
        string[] vowels=["あ","い","う","え","お"];
        int[] pitches=[60,62,64,67,64];
        for(int i=0;i<pitches.Length;i++){
            string lyric=vowels[i];int pitch=pitches[i];
            if(bank!=null&&bank.Resolve(lyric,pitch)==null)lyric=bank.Resolve("あ",pitch)!=null?"あ":
                bank.Aliases.FirstOrDefault(a=>a is not ("R" or "r" or "休"))??throw new InvalidDataException("試聴できる原音がありません。");
            track.Add(i*60,pitch,i==4?110:60,100);track.Notes[^1].Lyric=lyric;
        }
        StartPreview(track,Rate*2,BankPreview,live);
    }
    public void Audition(int sound,bool live=true,int bpm=120)
    {
        if(PreviewSound==sound){StopPreview();return;}
        int tempo=SynthBank.Synced(sound)?Math.Clamp(bpm,30,300):120;
        StartPreview(Instruments.Phrase(sound),PreviewFrames(4*Beat,tempo)+Rate/2,sound,live,tempo);
    }
    public void AuditionScore(List<MusicItem> parts,int bpm,bool live=true)=>AuditionScore(parts,bpm,live,null);
    internal void TryMidi(MediaItem entry,bool live)=>AuditionScore(entry.Parts,entry.Bpm,live,entry.Timing?.Map(entry.Bpm));
    internal void AuditionScore(List<MusicItem> parts,int bpm,bool live,TempoClock? map)
    {
        if(Capturing)return;
        if(PreviewSound==-3){StopPreview();return;}
        if(live)Device();
        lock(gate){designTarget=null;preview=new Channel(parts,Math.Clamp(bpm,30,300),map);previewTime=0;previewFrames=Rate*10;previewSound=-3;}
    }
    public void AuditionClip(AudioClip clip,bool live=true,int start=0,int? length=null)
    {
        if(Capturing)return;
        int frames=length??(clip.Frames-start);
        if(start<0||frames<=0||start>clip.Frames-frames)throw new ArgumentOutOfRangeException(nameof(start));
        if(live)Device();
        lock(gate){
            // Stay in absolute score time, even for a reversed selection after
            // a tempo change. The preview never moves the project playhead.
            var clock=timebase;
            var track=new Track{Clips=[clip],Volume=86};
            var next=new Channel(64,track,clock.Frame,chain=>chain.Where(e=>e.Enabled&&e.Audible)
                .Select(e=>new EffectUnit(e,Plugins.Get(e))).ToArray(),media:true,timing:clock);
            previewTime=clock.Frame(clip.Tick)+start;
            int tail=length==null&&clip.Effects.Count>0?Rate*2:0;
            previewFrames=previewTime+Math.Min(Rate*10,frames+tail);
            clipPreviewStart=length.HasValue?previewTime:-1;
            designTarget=null;preview=next;previewSound=-2;
        }
    }
    void Metronome(float[] buffer,int offset,int frames)
    {
        int low=Math.Max(0,timebase.FloorTick(frame-1600));
        var bar=timebase.At(low);int tick=bar.BeatAt(low);
        while(tick>=0){
            int at=Frame(tick);
            if(at>=(recording?recordEnd:end)||at>=frame+frames)break;
            int first=Math.Max(at,frame),to=Math.Min(frame+frames,at+1600);
            double tone=tick==bar.Start?.23:.16;
            for(int t=first;t<to;t++){
                int age=t-at,i=offset+(t-frame)*2;
                float c=(float)(.26*Math.Sin(age*tone)*Math.Exp(-age/320.0));
                buffer[i]+=c;buffer[i+1]+=c;
            }
            tick=Math.Min(tick+bar.Pulse,bar.End);
            if(tick==bar.End)bar=timebase.At(tick);
        }
    }
    int ReadAudio(float[] buffer,int offset,int count)
    {
        lock(gate)
        {
            Array.Clear(buffer,offset,count);
            if(reserved)return count;
            for(int i=0;i<Peaks.Length;i++)Peaks[i]*=.87f;
            int until=offset+(count&~1);
            while(offset<until&&(Playing||preview!=null||monitorEditors||countFrame<countLength))
            {
                int length=Math.Min(Block,(until-offset)/2);
                if(countFrame<countLength){
                    length=Math.Min(length,countLength-countFrame);
                    CountIn(buffer,offset,length);offset+=length*2;continue;
                }
                if(preview!=null&&previewSound==BeatPreview)length=Math.Min(length,previewFrames-previewTime);
                if(Playing)
                {
                    if(Loop&&!recording&&frame>=end)Reset(0,false);
                    int stop=recording?recordEnd:end+(Loop?0:tailFrames);
                    if(frame>=stop){Playing=false;if(!recording)Reset(0,true);continue;}
                    length=Math.Min(length,stop-frame);
                    length=Math.Min(length,timebase.NextBoundary(frame)-frame);
                    if(!recording||playBacking&&frame<end+tailFrames)
                    foreach(var track in tracks)
                    {
                        float peak=track.Mix(temporary,buffer,offset,frame,length);
                        Peaks[track.Index]=Math.Max(Peaks[track.Index],peak);
                    }
                    if(Click)Metronome(buffer,offset,length);
                    frame+=length;
                }
                else if(!recording&&monitorEditors&&preview?.IsVocal!=true){
                    foreach(var track in tracks){
                        float peak=track.Monitor(temporary,buffer,offset,frame,length);
                        Peaks[track.Index]=Math.Max(Peaks[track.Index],peak);
                    }
                }
                if(preview!=null)
                {
                    int n=Math.Min(length,previewFrames-previewTime);
                    int start=previewSound==-2?clipPreviewStart:-1;
                    bool fade=start>=0||previewSound>=Sounds.Length||SynthBank.Contains(previewSound)||previewSound is HarmonyPreview or DesignPreview or BandPreview or ChorusPreview;
                    preview.Mix(temporary,buffer,offset,previewTime,n,fade?previewFrames:0,start);
                    previewTime+=n;
                    if(previewTime>=previewFrames){
                        if(previewSound==BeatPreview){preview.WrapBeat(previewFrames);previewTime=0;}
                        else{preview=null;designTarget=null;}
                    }
                }
                bool mastered=masterBus!=null&&(Playing||preview==null);
                if(mastered)masterBus!.Process(buffer,offset,length*2,Gain*1.32f);
                for(int i=offset;i<offset+length*2;i++)
                {
                    float v=mastered?buffer[i]:MathF.Tanh(buffer[i]*Gain*1.32f);
                    buffer[i]=float.IsFinite(v)?v:0;
                    Peaks[64+((i-offset)&1)]=Math.Max(Peaks[64+((i-offset)&1)],Math.Abs(buffer[i]));
                }
                MonitorSamples(buffer,offset,length*2);
                offset+=length*2;
            }
            return count;
        }
    }
    internal void SetupExport(Song song,VstCatalog? catalog,CancellationToken cancel,IReadOnlyDictionary<Effect,VstSession>? editors=null,int tail=Rate*2)
    {
        tailFrames=tail;
        Plugins.Offline=true;Plugins.Borrow(editors);
        Plugins.Catalog=catalog??VstCatalog.Read(VstCatalog.Config);
        SetSong(song,cancel);
        if(VoiceWarning!=null)throw new InvalidOperationException(VoiceWarning);
        foreach(var fx in VstRack.Effects(song).Where(f=>f.Enabled&&f.Audible))
            if(Plugins.Problem(fx) is string problem)throw new InvalidOperationException(fx.Info.Name+"　"+problem+"　無効にすると処理を省いて書き出せます。");
        Playing=true;
    }
    public static void Export(Song song,string path,IProgress<int>? progress=null,CancellationToken cancel=default,VstCatalog? catalog=null)
        =>ExportWave(song,path,progress,cancel,catalog,null);
    internal static void ExportWave(Song song,string path,IProgress<int>? progress,CancellationToken cancel,VstCatalog? catalog,IReadOnlyDictionary<Effect,VstSession>? editors)
    {
        using var synth=new Synth();
        synth.SetupExport(song,catalog,cancel,editors);
        WriteWave(synth,synth.end+Rate*2,path,progress,cancel);
    }
    public static void SampleFile(int sound,string path)
    {
        using var synth=new Synth();synth.Audition(sound,false);
        WriteWave(synth,synth.previewFrames,path,null,default);
    }
    static void WriteWave(Synth synth,int length,string path,IProgress<int>? progress,CancellationToken cancel)
    {
        if((long)length*4+100>=uint.MaxValue)throw new InvalidDataException("WAV の上限 4 GB を超えます。曲を短くしてください。");
        Atomic(path,tmp=>{
            using var wav=new WaveFileWriter(tmp,new WaveFormat(Rate,16,2));
            var samples=new float[8192];int reported=-1;
            for(int pos=0;pos<length;pos+=4096)
            {
                cancel.ThrowIfCancellationRequested();
                int n=Math.Min(length-pos,4096)*2;
                synth.Read(samples,0,n);wav.WriteSamples(samples,0,n);
                int pct=(int)(pos*100L/length);
                if(pct!=reported){progress?.Report(pct);reported=pct;}
            }
        });
    }
    public void Dispose(){output?.Dispose();output=null;Plugins.Dispose();}
}
