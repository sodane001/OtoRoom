using NAudio.Wave;
namespace OtoLoom;

// Position, note edges and effect taps are all counted in stereo frames.
public sealed class Synth : ISampleProvider, IDisposable
{
    public const int Rate=44100;
    public WaveFormat WaveFormat {get;}=WaveFormat.CreateIeeeFloatWaveFormat(Rate,2);
    readonly object gate=new();
    WaveOutEvent? output;
    readonly record struct Voice(int Start,int Hold,int Tail,int Sound,int Pitch,double Omega,float Level,float L,float R,int Track,float Room,float Echo);
    readonly List<Voice> score=[],voices=[];
    readonly float[] echo=new float[Rate*2],room1=new float[1493],room2=new float[2111],room3=new float[3253];
    public readonly float[] Peaks=new float[66];
    double samplesPerTick;
    int frame,end,next,tap;
    Voice? preview;
    int previewTime;
    public volatile bool Playing,Loop,Click;
    public int Tick {get {lock(gate)return (int)(frame/samplesPerTick);}}
    public bool Audible {get {lock(gate)return Playing||preview.HasValue;}}
    public float Gain=0.8f;
    int Frame(int tick)=>(int)Math.Round(tick*samplesPerTick);
    static Voice Make(Track t,Note n,int id,int at,int length)
    {
        double pan=(t.Pan+100)*Math.PI/400;
        double hz=440*Math.Pow(2,(n.Pitch-69)/12.0);
        return new(at,length,t.Sound switch{4 or 5=>16000,0 or 7=>10000,11=>18000,_=>3800},t.Sound,n.Pitch,
            hz*Math.Tau/Rate,0.34f*t.Volume/100*n.Velocity/127,(float)Math.Cos(pan),(float)Math.Sin(pan),id,t.Reverb/100f,t.Delay/100f);
    }
    public void SetSong(Song song)
    {
        lock(gate)
        {
            int tick=samplesPerTick==0?0:Tick;
            samplesPerTick=Rate*60.0/(Beat*song.Bpm);end=Frame(song.Duration);Gain=song.Master/100f;
            score.Clear();
            bool solo=song.Tracks.Any(t=>t.Solo);
            for(int i=0;i<song.Tracks.Count;i++)
            {
                var t=song.Tracks[i];
                if(t.Mute||solo&&!t.Solo)continue;
                foreach(var n in t.Notes) score.Add(Make(t,n,i,Frame(n.Tick),Frame(n.Length)));
            }
            score.Sort((a,b)=>a.Start.CompareTo(b.Start));
            Reset(Math.Min(Frame(tick),end),false);
        }
    }
    void Reset(int position,bool flush)
    {
        frame=position;next=0;voices.Clear();
        while(next<score.Count && score[next].Start<frame)
        {
            var v=score[next++];
            if(frame-v.Start<v.Hold+v.Tail)voices.Add(v);
        }
        if(flush)
        {
            preview=null;
            Array.Clear(room1);Array.Clear(room2);Array.Clear(room3);Array.Clear(echo);Array.Clear(Peaks);
        }
    }
    public void Seek(int tick) {lock(gate) Reset(Math.Clamp(Frame(tick),0,end),true);}
    void Device()
    {
        if(output==null)
        {
            var device=new WaveOutEvent{DesiredLatency=72,NumberOfBuffers=3};
            try{device.Init(this.ToWaveProvider16());output=device;}
            catch{device.Dispose();throw;}
        }
        output.Play();
    }
    public void Play()
    {
        Device();
        lock(gate){if(frame>=end) Reset(0,true);Playing=true;}
    }
    public void Pause(bool rewind=false)
    {
        lock(gate){Playing=false;Reset(rewind?0:frame,true);}
    }
    public void Preview(Track track,int pitch,int velocity=94)
    {
        Device();
        lock(gate)
        {
            preview=Make(track,new Note{Pitch=pitch,Velocity=velocity},64,0,Rate/4);
            previewTime=0;
        }
    }
    static double Tone(in Voice v,int age)
    {
        double t=age/(double)Rate,x=age*v.Omega;
        double envelope=Math.Min(1,age/(v.Sound switch{4=>2900.0,5=>5500.0,10=>800.0,11=>16.0,_=>110.0}));
        if(age>v.Hold){double release=1.0-(age-v.Hold)/(double)v.Tail;envelope*=release*release;}
        double a=Math.Sin(x);
        double wave=v.Sound switch
        {
            0=>(a+0.43*Math.Sin(2.002*x)*Math.Exp(-2.7*t)+0.21*Math.Sin(3.008*x)+0.12*Math.Sin(4.012*x)*Math.Exp(-6*t))*Math.Exp(-1.86*t),
            1=>Math.Sin(x+1.4*Math.Sin(2*x)*Math.Exp(-5*t))*Math.Exp(-1.45*t),
            2=>(a+0.55*Math.Sin(2*x)*Math.Exp(-3*t)+0.26*Math.Sin(3*x))*Math.Exp(-4.2*t),
            3=>(Math.Tanh(1.7*a)+0.16*Math.Sin(2*x))*Math.Exp(-0.58*t),
            4=>(a+0.52*Math.Sin(2*x)+0.32*Math.Sin(3*x)+0.34*Math.Sin(1.006*x)+0.28*Math.Sin(4*x))*0.69,
            5=>(a+Math.Sin(1.004*x)+0.4*Math.Sin(1.997*x))*0.44,
            6=>Math.Tanh(2.6*Math.Sin(x+0.16*Math.Sin(33*t)))*0.8,
            7=>(a+0.58*Math.Sin(2.754*x)+0.22*Math.Sin(5.405*x))*Math.Exp(-3*t),
            8=>(a+0.5*Math.Sin(x*4.02))*Math.Exp(-9*t),
            9=>0.70*a+0.42*Math.Sin(2*x)+0.23*Math.Sin(4*x)+0.15*Math.Sin(6*x),
            10=>Math.Sin(x+0.09*Math.Sin(31*t))+0.11*Math.Sin(2*x),
            _=>Drum(v.Pitch,t,age)
        };
        return wave*envelope*v.Level;
    }
    static double Drum(int key,double t,int age)
    {
        uint r=unchecked((uint)(age*747796405+2891336453L)); r=((r>>((int)(r>>28)+4))^r)*277803737u;
        double noise=((r>>22)^r)/2147483648.0-1;
        return key switch{
            35 or 36=>1.7*Math.Sin(Math.Tau*(48*t+2.6*(1-Math.Exp(-43*t))))*Math.Exp(-11*t),
            38 or 39 or 40=> (noise*1.38+Math.Sin(1180*t)*0.62)*Math.Exp(-17*t),
            42 or 44 or 46 or 49 or 51=>(noise+0.3*Math.Sin(51200*t))*Math.Exp(-(key is 42 or 44?54:9)*t)*0.76,
            _=>Math.Sin(Math.Tau*(95+(key%24)*9)*t)*Math.Exp(-13*t)
        };
    }
    public int Read(float[] buffer,int offset,int count)
    {
        lock(gate)
        {
            Array.Clear(buffer,offset,count);
            for(int i=0;i<Peaks.Length;i++)Peaks[i]*=0.88f;
            if(!Playing && !preview.HasValue)return count;
            int beatFrames=Frame(Beat),delayFrames=Frame(72);
            for(int b=offset;b<offset+count;b+=2)
            {
                float l=0,r=0,space=0,delay=0;
                if(Playing)
                {
                    if(frame>=end && Loop)Reset(0,false);
                    if(frame>=end+Rate*2){Playing=false;Reset(0,true);break;}
                    while(next<score.Count && score[next].Start<=frame)voices.Add(score[next++]);
                    if(voices.Count>256)voices.RemoveRange(0,voices.Count-256);
                    for(int j=voices.Count-1;j>=0;j--)
                    {
                        var v=voices[j];int age=frame-v.Start;
                        if(age>=v.Hold+v.Tail){voices.RemoveAt(j);continue;}
                        float sample=(float)Tone(v,age);
                        l+=v.L*sample;r+=v.R*sample;
                        Peaks[v.Track]=Math.Max(Peaks[v.Track],Math.Abs(sample));
                        space+=sample*v.Room;delay+=sample*v.Echo;
                    }
                    if(Click && frame<end && frame%beatFrames<1600)
                    {
                        int a=frame%beatFrames;
                        float c=(float)(0.26*Math.Sin(a*(frame/beatFrames%4==0?0.23:0.16))*Math.Exp(-a/320.0));
                        l+=c;r+=c;
                    }
                    frame++;
                }
                if(preview is Voice p)
                {
                    float v=(float)Tone(p,previewTime++);
                    l+=v*p.L;r+=v*p.R;
                    if(previewTime>=p.Hold+p.Tail)preview=null;
                }
                int d=tap%delayFrames,u=tap%room1.Length,v2=tap%room2.Length,w=tap%room3.Length;
                float tail=echo[d],a1=room1[u],a2=room2[v2],a3=room3[w];
                echo[d]=delay+tail*0.38f;
                room1[u]=space+a2*0.66f;room2[v2]=space-a3*0.63f;room3[w]=space+a1*0.71f;
                tap=tap==int.MaxValue?0:tap+1;
                l=MathF.Tanh((l+tail*0.48f+(a1+a3)*0.21f)*Gain*1.32f);
                r=MathF.Tanh((r+tail*0.48f+(a2+a3)*0.21f)*Gain*1.32f);
                buffer[b]=l;buffer[b+1]=r;
                Peaks[64]=Math.Max(Peaks[64],Math.Abs(l));Peaks[65]=Math.Max(Peaks[65],Math.Abs(r));
            }
            return count;
        }
    }
    public static void Export(Song song,string path,IProgress<int>? progress=null,CancellationToken cancel=default)
    {
        using var synth=new Synth();
        synth.SetSong(song);synth.Playing=true;
        Atomic(path,tmp=>{
            using var wav=new WaveFileWriter(tmp,new WaveFormat(Rate,16,2));
            int length=synth.end+Rate*2,reported=-1;
            var samples=new float[8192];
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
    public void Dispose(){output?.Dispose();output=null;}
}
