using static System.Math;
namespace OtoRoom;

// Ticks are score ticks per step. Dynamics and intervals repeat independently.
// A zero strength is a rest. A pumping pattern opens gradually after the beat.
internal sealed record PulsePattern(int Ticks,int[] Intervals,double[] Strength,double Open=.8,double Decay=0,bool Pump=false);

internal sealed class WavePatch(Shape a,Shape b,Shape? c=null,Shape? d=null):SoundPatch
{
    public double Attack=.005,Decay=.36,Sustain=.79,Release=.24;
    public double Bias=.4,Touch=.27,Sweep=.25,Time=.12,Motion=.25,Rate=.49,Orbit=.28;
    public double Width,Spread=6,Sub,Vib,VibRate=5.4,Pan;
    public PulsePattern? Pulse;
    internal float[][]? Custom;
    internal WaveFrame Frame(double hz)
    {
        int band=WaveTables.Band(hz*1.025);
        return new(a,b,c??a,d??b,band,Custom?[band]);
    }
    public override int Tail(double hz)=>(int)(Release*1.55*Dsp.Rate)+64;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)
        =>new WaveVoice(this,hz,velocity,hold,seed,level,Dsp.Rate*.5);
    public override NoteVoice Begin(double hz,int pitch,double velocity,int hold,uint seed,double level,int ticks)
        =>new WaveVoice(this,hz,velocity,hold,seed,level,(double)hold*Beat/Max(1,ticks));
}

internal sealed class WaveVoice:NoteVoice
{
    readonly WavePatch p;
    readonly double holdTime,level,baseMix,stereo,up,down,offset,stepFrames;
    readonly WaveFrame[] waves;
    readonly double[] tuning;
    readonly int hold;
    public WaveVoice(WavePatch p,double hz,double velocity,int hold,uint seed,double level,double beatFrames)
    {
        this.p=p;this.hold=hold;holdTime=hold*Dsp.Inv;
        baseMix=p.Bias+p.Touch*(velocity-.75);
        var rng=new Rng(seed);
        offset=rng.Next()*.09;
        stereo=p.Width;
        up=Pow(2,p.Spread/1200);down=1/up;
        this.level=level/(1+p.Sub*.6);
        var pulse=p.Pulse;
        stepFrames=pulse==null?0:Max(1,beatFrames*pulse.Ticks/Beat);
        int n=pulse?.Intervals.Length??1;
        waves=new WaveFrame[n];tuning=new double[n];
        for(int i=0;i<n;i++){
            double f=hz*(pulse==null?1:Pow(2,pulse.Intervals[i]/12.0));
            while(f>18000)f*=.5;
            waves[i]=p.Frame(f);tuning[i]=f;
        }
    }
    double bendPhase,leftPhase,rightPhase;
    int head=-1,activeStep=-1,activeBand=-1;
    WaveFrame currentBand;
    TempoClock? tempo;
    int startTick,firstFrame;
    internal override void Sync(TempoClock clock,int tick)
    {
        if(p.Pulse==null)return;
        startTick=tick;firstFrame=clock.Frame(tick);tempo=clock;
    }
    // All oscillator phases are functions of note-relative time. Playback,
    // seeking into a sustained note and different buffer sizes stay aligned.
    public override void Render(float[] work,int index,int age,int count)
    {
        var pulse=p.Pulse;
        for(int i=0;i<count;i++,index+=2){
            int frame=age+i;
            double t=frame*Dsp.Inv;
            double gain=level*Envelope(frame,t,holdTime,p.Attack,p.Decay,p.Sustain,p.Release*Dsp.T60);
            if(frame>hold&&gain<1e-6&&Rig is not {ModulateEnvelope:true}){Done=true;return;}
            int part=0,sequence=0;
            double local=t;
            if(pulse!=null){
                double stepFrames=this.stepFrames;
                int step;
                double offsetFrames;
                if(tempo!=null){
                    int tick=tempo.FloorTick(firstFrame+Min(frame,hold-1));
                    step=Max(0,(tick-startTick)/pulse.Ticks);
                    int start=startTick+step*pulse.Ticks;
                    offsetFrames=tempo.Frame(start)-firstFrame;
                    stepFrames=Max(1,tempo.Frame(start+pulse.Ticks)-firstFrame-offsetFrames);
                }else{
                    step=(int)(Min(frame,hold-1)/stepFrames);offsetFrames=step*stepFrames;
                }
                double inside=frame-offsetFrames;
                double u=Min(1,(Min(frame,hold-1)-offsetFrames)/stepFrames);
                part=step%tuning.Length;
                gain*=pulse.Strength[step%pulse.Strength.Length];
                if(pulse.Pump){
                    double off=Min(1,(1-u)*stepFrames/(Dsp.Rate*.027));
                    gain*=.08+.92*Min(1,u*2.8)*off;
                }else{
                    // Leave a short ramp at both ends, even on very fast gates.
                    double rise=Min(1,u*stepFrames/(Dsp.Rate*.003));
                    double fall=Clamp((pulse.Open-u)*stepFrames/(Dsp.Rate*.011),0,1);
                    gain*=rise*fall;
                    if(pulse.Intervals.Length>1||pulse.Decay>0){local=inside*Dsp.Inv;sequence=step;}
                    if(pulse.Decay>0)gain*=Exp(-local/pulse.Decay);
                }
                if(gain==0&&Rig==null)continue;
            }
            double x=Clamp(baseMix+p.Sweep*Exp(-local/p.Time)+p.Motion*Sin(Tau*(p.Rate*t+offset)),0,1);
            double y=.5-.5*Cos(Tau*(p.Orbit*t+offset*.4));
            double phase=tuning[part]*local;
            bool moving=Rig!=null&&(Rig.ModulatePitch||IsLayer&&Rig.Spread!=null);
            double leftOsc=phase*down,rightOsc=phase*up;
            if(moving){
                double hz=Clamp(tuning[part]*PitchRatio(frame),8,17400);
                double width=IsLayer&&Rig!.Spread is {} spread?Pow(2,spread.Value(Rig.Tick(origin+frame))/1200):up;
                if(head!=frame||activeStep!=sequence){
                    bendPhase=hz*local;leftPhase=bendPhase/width;rightPhase=bendPhase*width;
                    activeStep=sequence;
                }
                phase=bendPhase;leftOsc=leftPhase;rightOsc=rightPhase;head=frame+1;
                bendPhase+=hz*Dsp.Inv;leftPhase+=hz*Dsp.Inv/width;rightPhase+=hz*Dsp.Inv*width;
                int band=WaveTables.Band(hz*1.025);
                if(activeBand!=band){currentBand=p.Frame(hz);activeBand=band;}
            }
            if(p.Vib!=0){
                double depth=Clamp((t-.09)/.24,0,1)*p.Vib*.00057762;
                double delta=tuning[part]*depth*Sin(Tau*p.VibRate*t)/(Tau*p.VibRate);
                phase+=delta;leftOsc+=delta*down;rightOsc+=delta*up;
            }
            ref readonly var table=ref (moving?ref currentBand:ref waves[part]);
            double center=table.Sample(phase,x,y);
            double l=center,r=center;
            if(stereo!=0){
                l+=stereo*(table.Sample((moving?leftOsc:phase*down)+.15,Clamp(x-.09,0,1),y)-center);
                r+=stereo*(table.Sample((moving?rightOsc:phase*up)-.13,Clamp(x+.09,0,1),y)-center);
            }
            if(p.Sub!=0){
                double low=p.Sub*Sin(PI*phase);
                l+=low;r+=low;
            }
            double pan=p.Pan==0?0:.31*Sin(Tau*(p.Pan*t-.08));
            work[index]+=(float)(l*gain*(1-pan));
            work[index+1]+=(float)(r*gain*(1+pan));
        }
    }
}

// Granular synthesis over the band-limited cycles. Each grain has its own
// read offset, pitch, stereo position and Hann window. The note seed and
// grain number alone determine these choices, including after seeking.
internal sealed class GrainPatch(Shape source,Shape end):SoundPatch
{
    public readonly Shape Source=source,End=end;
    public double Milliseconds=145,Scatter=12,Width=.7,Scan=.4,Anchor=.35,Attack=.32,Decay=.8,Sustain=.87,Release=1.5;
    public int[] Intervals=[0];
    public override int Tail(double hz)=>(int)(Release*1.55*Dsp.Rate)+64;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)
        =>new GrainVoice(this,hz,velocity,hold,seed,level);
}

internal sealed class GrainVoice:NoteVoice
{
    const int Count=4;
    struct Grain
    {
        internal int Start;
        internal double Rate,Offset,X,L,R;
        internal float[] A,B;
    }
    readonly Grain[] grains=new Grain[Count];
    readonly GrainPatch p;
    readonly int hop;
    readonly double hz,holdTime,level,velocity;
    readonly uint seed;
    int last=int.MinValue;double anchorPhase;bool started;
    public GrainVoice(GrainPatch p,double hz,double velocity,int hold,uint seed,double level)
    {
        this.p=p;this.hz=hz;this.velocity=velocity;this.seed=seed;this.level=level;
        holdTime=hold*Dsp.Inv;
        hop=Max(64,(int)Round(p.Milliseconds*.001*Dsp.Rate/Count));
    }
    void Spawn(int id)
    {
        var rng=new Rng(unchecked(seed+(uint)id*1000003u));
        ref var g=ref grains[id&(Count-1)];
        g.Start=id*hop;
        int position=(id%p.Intervals.Length+p.Intervals.Length)%p.Intervals.Length;
        double f=hz*Pow(2,(p.Intervals[position]+rng.Next()*p.Scatter*.01)/12)*PitchRatio(Max(0,g.Start+hop*Count/2));
        while(f>18000)f*=.5;
        int band=WaveTables.Band(f);
        g.A=WaveTables.Wave(p.Source,band);g.B=WaveTables.Wave(p.End,band);
        g.Rate=f*Dsp.Inv;g.Offset=rng.Next()*.48;
        g.X=Clamp(.37+.34*Sin(Tau*p.Scan*g.Start*Dsp.Inv)+rng.Next()*.18+velocity*.17,0,1);
        (g.L,g.R)=Dsp.Pan(rng.Next()*p.Width);
    }
    public override void Render(float[] work,int index,int age,int count)
    {
        double angle=Tau/(hop*Count);
        for(int i=0;i<count;i++,index+=2){
            int frame=age+i,id=frame/hop;
            if(id!=last){
                if(id!=last+1)for(int j=id-Count+1;j<id;j++)Spawn(j);
                Spawn(id);last=id;
            }
            double t=frame*Dsp.Inv;
            double gain=level*Envelope(frame,t,holdTime,p.Attack,p.Decay,p.Sustain,p.Release*Dsp.T60);
            if(t>holdTime&&gain<1e-6&&Rig is not {ModulateEnvelope:true}){Done=true;return;}
            double phaseAnchor=t*hz;
            if(Rig is {ModulatePitch:true}){
                double f=hz*PitchRatio(frame);
                if(!started){anchorPhase=t*f;started=true;}
                phaseAnchor=anchorPhase;anchorPhase+=f*Dsp.Inv;
            }
            double l=p.Anchor*Sin(Tau*phaseAnchor),r=l;
            for(int j=0;j<Count;j++){
                ref readonly var g=ref grains[j];
                int elapsed=frame-g.Start;
                double phase=g.Offset+elapsed*g.Rate;
                double value=WaveTables.At(g.A,phase);
                double sample=(value+g.X*(WaveTables.At(g.B,phase)-value))*(1-Cos(elapsed*angle))*.36;
                l+=sample*g.L;r+=sample*g.R;
            }
            work[index]+=(float)(l*gain);
            work[index+1]+=(float)(r*gain);
        }
    }
}
