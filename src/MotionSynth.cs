using static System.Math;
namespace OtoRoom;

// Dynamic pitch belongs to the oscillator, before filters and release tails.
// The same score-time sampler drives the second oscillator and main voice.
sealed class MotionPatch:SoundPatch
{
    readonly TempoClock map;
    readonly int from;
    readonly SoundPatch basis;
    readonly WavePatch? layer;
    readonly MotionLane? pitch,fine,octave,attack,decay,sustain,release;
    internal readonly MotionLane? Spread,Blend,Level,Drive,Cutoff,Resonance,Rate,Depth;
    internal readonly SynthTone Tone;
    internal readonly int Filter;
    internal readonly bool ModulatePitch,ModulateEnvelope;
    internal DrumPatch? Drums=>basis as DrumPatch;
    internal double Tick(int frame)=>Motion.LocalTick(map,frame,from);
    internal static SoundPatch Create(MusicItem m,TempoClock? timing)
    {
        if(timing!=null&&m.Automation?.Any(l=>l.Enabled&&(l.Key=="Pitch"||SynthTone.Supports(m.Sound)&&Motion.Synth.ContainsKey(l.Key)))==true)
            return new MotionPatch(m,timing);
        return DesignedPatch.For(m);
    }
    MotionPatch(MusicItem m,TempoClock timing)
    {
        basis=Patches.All[m.Sound];map=timing;from=m.From;
        var lanes=m.Automation;pitch=lanes.Active("Pitch");
        Tone=SynthTone.Original;ModulatePitch=pitch!=null;
        if(!SynthTone.Supports(m.Sound))return;
        Tone=m.Tone??SynthTone.Original;
        fine=lanes.Active("Fine");octave=lanes.Active("Octave");
        ModulatePitch|=fine!=null||octave!=null||Tone.Octave!=0||Tone.Fine!=0;
        attack=lanes.Active("Attack");decay=lanes.Active("Decay");sustain=lanes.Active("Sustain");release=lanes.Active("Release");
        ModulateEnvelope=attack!=null||decay!=null||sustain!=null||release!=null;
        Spread=lanes.Active("Spread");Blend=lanes.Active("Blend");Drive=lanes.Active("Drive");Level=lanes.Active("Volume");
        Cutoff=lanes.Active("Cutoff");Resonance=lanes.Active("Resonance");Rate=lanes.Active("Rate");Depth=lanes.Active("Depth");
        Filter=Tone.Filter==0&&(Cutoff!=null||Resonance!=null||Rate!=null||Depth!=null)?1:Tone.Filter;
        basis=basis.CopyForTone();
        var (a,d,s,r)=Tone.Envelope(basis);
        switch(basis){
            case AnalogPatch v:(v.A,v.D,v.S,v.R)=(a,d,s,r);break;
            case FmPatch v:(v.A,v.D,v.S,v.R)=(a,d,s,r);v.LimitSpectrum=true;break;
            case WavePatch v:(v.Attack,v.Decay,v.Sustain,v.Release)=(a,d,s,r);break;
            case GrainPatch v:(v.Attack,v.Decay,v.Sustain,v.Release)=(a,d,s,r);break;
        }
        if(Tone.Blend>0||Blend!=null||Spread!=null){
            var shape=(Shape)Tone.Wave;
            layer=new(shape,shape){Spread=Tone.Spread,Width=Tone.Spread==0&&Spread==null?0:.46,Attack=a,Decay=d,Sustain=s,Release=r,
                Motion=0,Sweep=0,Touch=0,Pulse=(basis as WavePatch)?.Pulse,Custom=WaveTables.Custom(Tone.Harmonics)};
        }
    }
    internal double Multiplier(int frame)
    {
        if(!ModulatePitch)return 1;
        double tick=Tick(frame);
        return Pow(2,(octave?.Value(tick)??Tone.Octave)+((fine?.Value(tick)??Tone.Fine)+(pitch?.Value(tick)??0))/1200);
    }
    internal double Envelope(int frame,double time,double hold,double a,double d,double s,double r)
    {
        double tick=Tick(frame);
        if(attack!=null)a=attack.Value(tick)*.001;
        if(decay!=null)d=decay.Value(tick)*.001;
        if(sustain!=null)s=sustain.Value(tick)*.01;
        if(release!=null)r=release.Value(tick)*.001*Dsp.T60;
        return Dsp.Adsr(time,hold,a,d,s,r);
    }
    public override int Tail(double hz)=>Max(Max(basis.Tail(hz),layer?.Tail(hz)??0),
        release==null?0:(int)(release.Points.Max(p=>p.Value)*.00155*Dsp.Rate))+4096;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)
        =>Begin(hz,pitch,velocity,hold,seed,level,Max(1,(int)Round(hold*Beat*2d/Dsp.Rate)));
    public override NoteVoice Begin(double hz,int pitch,double velocity,int hold,uint seed,double level,int ticks)
    {
        var original=basis is PluckPatch pluck?
            new PluckVoice(pluck,hz,velocity,hold,seed,level*basis.Gain,true):
            basis.Begin(hz,pitch,velocity,hold,seed,level*basis.Gain,ticks);
        original.Rig=this;
        if(layer==null&&Filter==0&&Level==null&&Drive==null&&Tone.Drive==0&&Tone.Volume==0)return original;
        var osc=layer?.Begin(hz,pitch,velocity,hold,seed,level*1.38,ticks);
        if(osc!=null){osc.Rig=this;osc.IsLayer=true;}
        return new MotionToneVoice(this,original,osc);
    }
}
sealed class MotionToneVoice(MotionPatch profile,NoteVoice source,NoteVoice? layer):NoteVoice
{
    readonly float[] dry=new float[1024],wave=new float[1024];
    int first,last=-1;
    double lfo;
    Svf l,r;
    internal override void Schedule(int start){first=start;source.Schedule(start);layer?.Schedule(start);}
    internal override void Sync(TempoClock clock,int tick){source.Sync(clock,tick);layer?.Sync(clock,tick);}
    double Filter(ref Svf f,double x)=>profile.Filter switch{1=>f.Low(x),2=>f.High(x),3=>f.Band(x),4=>f.Notch(x),_=>x};
    public override void Render(float[] work,int index,int age,int count)
    {
        var tone=profile.Tone;
        Array.Clear(dry,0,count*2);if(!source.Done)source.Render(dry,0,age,count);
        if(layer!=null){Array.Clear(wave,0,count*2);if(!layer.Done)layer.Render(wave,0,age,count);}
        for(int j=0;j<count;j++,index+=2){
            int at=age+j;double tick=profile.Tick(first+at);
            double mix=(profile.Blend?.Value(tick)??(tone.Blend==0&&profile.Spread!=null?45:tone.Blend))*.01;
            double a=dry[j*2]+(wave[j*2]-dry[j*2])*mix,b=dry[j*2+1]+(wave[j*2+1]-dry[j*2+1])*mix;
            if(profile.Filter!=0){
                if(at!=last||(at&7)==0){
                    double depth=profile.Depth?.Value(tick)??(tone.Depth==0&&profile.Rate!=null?35:tone.Depth);
                    double rate=(profile.Rate?.Value(tick)??tone.Rate)*.1;
                    if(at!=last)lfo=Tau*rate*at*Dsp.Inv;
                    double cut=(profile.Cutoff?.Value(tick)??tone.Cutoff)*Pow(2,.032*depth*Sin(lfo));
                    double q=.56+5.7*Pow((profile.Resonance?.Value(tick)??tone.Resonance)*.01,2);
                    l.Set(cut,q);r.Set(cut,q);
                    lfo+=Tau*rate*Dsp.Inv*(8-(at&7));
                }
                a=Filter(ref l,a);b=Filter(ref r,b);
            }
            last=at+1;
            double gain=Pow(10,(profile.Level?.Value(tick)??tone.Volume)*.05);
            double amount=profile.Drive?.Value(tick)??tone.Drive;
            if(amount>0){
                double drive=1+amount*.09,trim=.25/Sqrt(drive),blend=Min(amount,1);
                a+=(Tanh(4*a*drive)*trim-a)*blend;b+=(Tanh(4*b*drive)*trim-b)*blend;
            }
            work[index]+=(float)(a*gain);work[index+1]+=(float)(b*gain);
        }
        // Keep the filter running to the scheduled tail boundary. Testing a block peak here
        // could discard different samples depending on the size requested by the audio device.
    }
}
