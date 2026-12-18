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
    Channel? preview;
    int previewTime,previewFrames,previewSound=-1;
    public readonly float[] Peaks=new float[66];
    public volatile bool Playing,Loop,Click;
    public float Gain=0.8f;
    double samplesPerTick=Rate*60.0/(Beat*112);
    int frame,end,pulse=Beat,numerator=4;
    public int Tick {get{lock(gate)return (int)Math.Round(frame/samplesPerTick);}}
    public int PreviewSound {get{lock(gate)return preview==null?-1:previewSound;}}
    public bool Audible {get{lock(gate)return Playing||preview!=null;}}
    int Frame(int tick)=>(int)Math.Round(tick*samplesPerTick);

    sealed class Channel
    {
        readonly Voice[] events;
        readonly List<Voice> active=[];
        readonly (AudioClip Clip,int At,EffectUnit[] Rack)[] clips;
        readonly float[] clipBuffer=new float[Block*2];
        readonly EffectUnit[] effects;
        readonly float left,right,volume;
        int next;
        public int Index {get;}
        public Channel(int id,Track t,Func<int,int> clock,Func<List<Effect>,EffectUnit[]> makeRack)
        {
            Index=id;
            double pan=(t.Pan+100)*Math.PI/400;
            left=(float)Math.Cos(pan);
            right=(float)Math.Sin(pan);volume=t.Volume/100f;
            effects=makeRack(t.Effects);
            events=t.Notes.Select(n=>Make(t.Sound,n,clock(n.Tick),clock(n.Length))).OrderBy(v=>v.Start).ToArray();
            clips=t.Clips.Select(c=>(c.Copy(),clock(c.Tick),makeRack(c.Effects))).OrderBy(c=>c.Item2).ToArray();
        }
        public void Seek(int at,bool flush)
        {
            active.Clear();next=0;
            while(next<events.Length&&events[next].Start<at)
            {
                var v=events[next++];
                if(v.End>at)active.Add(v);
            }
            if(flush)
            {
                foreach(var fx in effects)fx.Clear();
                foreach(var clip in clips)foreach(var fx in clip.Rack)fx.Clear();
            }
        }
        public float Mix(float[] work,float[] dest,int offset,int position,int length)
        {
            int stop=position+length,count=length*2;
            while(next<events.Length&&events[next].Start<stop)active.Add(events[next++]);
            if(active.Count>256)active.RemoveRange(0,active.Count-256);
            if(active.Count==0&&clips.Length==0&&effects.Length==0)return 0;
            Array.Clear(work,0,count);
            for(int j=active.Count-1;j>=0;j--)
            {
                var v=active[j];
                int from=Math.Max(position,v.Start),to=Math.Min(stop,v.End);
                for(int t=from,i=(from-position)*2;t<to;t++,i+=2)
                {
                    float a=Tone(v,t-v.Start);
                    work[i]+=a;work[i+1]+=a;
                }
                if(v.End<=stop)active.RemoveAt(j);
            }
            foreach(var (clip,at,rack) in clips)
            {
                if(at>=stop)break;
                int finish=at+clip.Frames,tail=rack.Length==0?0:Rate*2;
                if(finish+tail<=position)continue;
                int first=Math.Max(at,position),n=Math.Max(0,Math.Min(finish,stop)-first);
                if(rack.Length==0)
                    clip.Source.Mix(clip,work,(first-position)*2,first-at,n);
                else
                {
                    int processed=(Math.Min(finish+tail,stop)-first)*2;
                    Array.Clear(clipBuffer,0,processed);
                    if(n>0)clip.Source.Mix(clip,clipBuffer,0,first-at,n);
                    foreach(var fx in rack)fx.Process(clipBuffer,processed,first);
                    for(int j=0,k=2*(first-position);j<processed;j++,k++)work[k]+=clipBuffer[j];
                }
            }
            for(int i=0;i<count;i+=2){work[i]*=left;work[i+1]*=right;}
            foreach(var fx in effects)fx.Process(work,count,position);
            float peak=0;
            for(int i=0;i<count;i+=2)
            {
                float l=work[i]*volume,r=work[i+1]*volume;
                dest[offset+i]+=l;dest[offset+i+1]+=r;
                peak=Math.Max(peak,Math.Max(Math.Abs(l),Math.Abs(r)));
            }
            return peak;
        }
    }

    public void SetSong(Song song,CancellationToken token=default)
    {
        Plugins.Prepare(song,token);
        lock(gate)
        {
            double tick=frame/samplesPerTick;
            samplesPerTick=song.FramesPerTick;
            end=Frame(song.Duration);Gain=song.Master/100f;
            pulse=song.Pulse;numerator=song.Numerator;
            bool solo=song.Tracks.Any(t=>t.Solo);
            var nextUnits=new Dictionary<Effect,EffectUnit>();
            EffectUnit[] Rack(List<Effect> chain)=>chain.Where(e=>e.Enabled&&e.Mix!=0).Select(e=>{
                    if(units.TryGetValue(e,out var u))u.Configure(e);
                    else u=new EffectUnit(e);
                    u.External=Plugins.Get(e);nextUnits[e]=u;return u;
                }).ToArray();
            tracks.Clear();
            for(int i=0;i<song.Tracks.Count;i++)
            {
                var t=song.Tracks[i];
                if(t.Mute||solo&&!t.Solo||t.Volume==0||t.Notes.Count+t.Clips.Count==0)continue;
                tracks.Add(new Channel(i,t,Frame,Rack));
            }
            units=nextUnits;
            Reset(Math.Min((int)Math.Round(tick*samplesPerTick),end),false);
        }
        Plugins.Prune(song);
    }
    void Reset(int position,bool flush)
    {
        frame=position;
        foreach(var t in tracks)t.Seek(position,flush);
        if(flush){preview=null;Array.Clear(Peaks);}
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
        lock(gate){preview=null;if(frame>=end)Reset(0,true);Playing=true;}
    }
    public void Pause(bool rewind=false)
    {
        lock(gate){Playing=false;Reset(rewind?0:frame,true);}
    }
    public void StopPreview(){lock(gate)preview=null;}
    static int DemoClock(int ticks)=>(int)Math.Round(ticks*Rate*.5/Beat);
    void StartPreview(Track t,int samples,int sound,bool live)
    {
        if(live)Device();
        lock(gate)
        {
            preview=new Channel(64,t,DemoClock,chain=>chain.Where(e=>e.Enabled).Select(e=>new EffectUnit(e,Plugins.Get(e))).ToArray());
            previewTime=0;previewFrames=samples;previewSound=sound;
        }
    }
    public void Preview(Track track,int pitch,int velocity=94,bool live=true)
    {
        var sample=new Track{Sound=track.Sound,Volume=track.Volume,Pan=track.Pan,Effects=track.Effects};
        sample.Add(0,pitch,Beat/2,velocity);
        StartPreview(sample,Rate,-1,live);
    }
    public void Audition(int sound,bool live=true)
    {
        if(PreviewSound==sound){StopPreview();return;}
        StartPreview(Instruments.Phrase(sound),Rate*5/2,sound,live);
    }
    public void AuditionClip(AudioClip clip,bool live=true)
    {
        var c=clip.Copy();c.Tick=0;c.Effects=clip.Effects;
        StartPreview(new Track{Clips=[c],Volume=86},Math.Min(Rate*10,c.Frames+(c.Effects.Count==0?0:Rate*2)),-2,live);
    }
    void Metronome(float[] buffer,int offset,int frames)
    {
        double period=pulse*samplesPerTick;
        int index=Math.Max(0,(int)(frame/period)-1);
        for(;index*period<frame+frames+.5;index++)
        {
            int at=(int)Math.Round(index*period);
            if(at>=end)break;
            int first=Math.Max(at,frame),to=Math.Min(frame+frames,at+1600);
            for(int t=first;t<to;t++)
            {
                int age=t-at,i=offset+(t-frame)*2;
                float c=(float)(.26*Math.Sin(age*(index%numerator==0?.23:.16))*Math.Exp(-age/320.0));
                buffer[i]+=c;buffer[i+1]+=c;
            }
        }
    }
    public int Read(float[] buffer,int offset,int count)
    {
        lock(gate)
        {
            Array.Clear(buffer,offset,count);
            for(int i=0;i<Peaks.Length;i++)Peaks[i]*=.87f;
            int until=offset+(count&~1);
            while(offset<until&&(Playing||preview!=null))
            {
                int length=Math.Min(Block,(until-offset)/2);
                if(Playing)
                {
                    if(Loop&&frame>=end)Reset(0,false);
                    int stop=end+(Loop?0:Rate*2);
                    if(frame>=stop){Playing=false;Reset(0,true);continue;}
                    length=Math.Min(length,stop-frame);
                    foreach(var track in tracks)
                    {
                        float peak=track.Mix(temporary,buffer,offset,frame,length);
                        Peaks[track.Index]=Math.Max(Peaks[track.Index],peak);
                    }
                    if(Click)Metronome(buffer,offset,length);
                    frame+=length;
                }
                if(preview!=null)
                {
                    int n=Math.Min(length,previewFrames-previewTime);
                    preview.Mix(temporary,buffer,offset,previewTime,n);
                    previewTime+=n;
                    if(previewTime>=previewFrames)preview=null;
                }
                for(int i=offset;i<offset+length*2;i++)
                {
                    float v=MathF.Tanh(buffer[i]*Gain*1.32f);
                    buffer[i]=float.IsFinite(v)?v:0;
                    Peaks[64+((i-offset)&1)]=Math.Max(Peaks[64+((i-offset)&1)],Math.Abs(buffer[i]));
                }
                offset+=length*2;
            }
            return count;
        }
    }
    public static void Export(Song song,string path,IProgress<int>? progress=null,CancellationToken cancel=default,VstCatalog? catalog=null)
    {
        using var synth=new Synth();
        synth.Plugins.Offline=true;
        synth.Plugins.Catalog=catalog??VstCatalog.Read(VstCatalog.Config);
        synth.SetSong(song,cancel);
        foreach(var fx in VstRack.Effects(song).Where(f=>f.Enabled&&f.Mix>0))
            if(synth.Plugins.Problem(fx) is string problem)throw new InvalidOperationException(fx.Info.Name+"　"+problem+"　無効にすると処理を省いて書き出せます。");
        synth.Playing=true;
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
