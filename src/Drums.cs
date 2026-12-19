using static System.Math;
namespace OtoRoom;

// One drum hit: a pitched body with a pitch sweep, a second membrane mode, filtered
// noise (snares, brushes, shakers), a metallic oscillator bank (hats, cymbals, bells),
// a beater click and repeated noise bursts (claps, guiro).
sealed class Hit
{
    public double F0=60,F1=50,Sweep=.03,ToneDecay=.3,Tone=1,Ratio2,Tone2,Decay2=.1,Ratio3,Tone3,Decay3=.1;
    public double Noise,NoiseDecay=.1,NoiseHz=5000,NoiseQ=.7,NoiseAttack;public int NoiseMode;// 0 high, 1 band, 2 low
    public double Metal,MetalDecay=.1,MetalHz=8000,MetalScale=1,MetalQ=.9;
    public double Bell,BellHz=540,BellRatio=1.48,BellDecay=.2;
    public double Click,ClickHz=3500;
    public int Bursts;public double BurstGap=.011,BurstDecay=.006;
    public double Drive,Pan,Length=.6,Gain=1,Crush,Square,Vibrato,VibratoRate=12,Hold;
    // Stereo spread of cymbals and hats, as a pair of overhead microphones hears them.
    public double Width;
    public double Shell,ShellHz=361,ShellDecay=.08;
    public Hit Copy()=>(Hit)MemberwiseClone();
}

enum KitStyle{Acoustic,Chip,Dance,LoFi,Taiko,Brush,Latin,Arena,Electro,Studio,Trap,Breaks,Orchestra,Vintage,
    Funk,PowerRock,Metal,Jazz,Soul,Cajon,DeepHouse,Hard,Liquid,Dub,Glitch,Cinema}

sealed class DrumPatch(KitStyle style):SoundPatch
{
    public readonly KitStyle Style=style;
    readonly Dictionary<int,Hit> cache=[];
    public override bool OneShot=>true;
    public Hit Of(int key)
    {
        lock(cache)
        {
            if(!cache.TryGetValue(key,out var hit))cache[key]=hit=Kits.Make(Style,key);
            return hit;
        }
    }
    public override int Tail(double hz)=>0;
    public int Length(int key)=>(int)(Of(key).Length*Dsp.Rate)+32;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)=>new DrumVoice(Of(pitch),velocity,hold,seed,level);
}

sealed class DrumVoice:NoteVoice
{
    static readonly double[] Ratios=[1,1.4471,1.6170,1.9265,2.5028,2.6637];
    readonly Hit h;readonly double vel,amp,gainL,gainR,holdT;
    readonly double[] metal=new double[6];
    Svf noise,metalBand,metalHigh,clickBand,bellBand;
    Rng rng;
    double phase,phase2,phase3,bellA,bellB,crushHold,shell;int crushCount;
    readonly Allpass[]? spreadL,spreadR;
    public DrumVoice(Hit hit,double vel,int hold,uint seed,double level)
    {
        h=hit;this.vel=vel;rng=new(seed);holdT=hold*Dsp.Inv;
        amp=level*h.Gain*(.55+.45*vel);
        (gainL,gainR)=Dsp.Pan(h.Pan);
        // Softer hits are darker.
        noise.Set(h.NoiseHz*(.7+.3*vel),h.NoiseQ);
        metalBand.Set(h.MetalHz,h.MetalQ);metalHigh.Set(h.MetalHz*.6,.7);
        clickBand.Set(h.ClickHz,.8);bellBand.Set(h.BellHz*1.6,1.4);
        for(int i=0;i<6;i++)metal[i]=(rng.Next()+1)*.5;
        if(h.Width>0)
        {
            spreadL=[new(23,.55),new(71,.5),new(137,.45)];
            spreadR=[new(31,.55),new(89,.5),new(113,.45)];
        }
    }
    public override void Render(float[] work,int index,int age,int count)
    {
        for(int n=0;n<count;n++,index+=2)
        {
            int at=age+n;double t=at*Dsp.Inv;
            if(t>h.Length){Done=true;return;}
            double choke=at>ChokeAge?Exp(-(at-ChokeAge)/(.012*Dsp.Rate)):1;
            if(choke<.001){Done=true;return;}
            double sum=0,ratio=PitchRatio(at);
            if(Rig!=null&&(at==age&&age==0||(at&15)==0)){
                noise.Set(h.NoiseHz*(.7+.3*vel)*ratio,h.NoiseQ);metalBand.Set(h.MetalHz*ratio,h.MetalQ);metalHigh.Set(h.MetalHz*.6*ratio,.7);
                clickBand.Set(h.ClickHz*ratio,.8);bellBand.Set(h.BellHz*1.6*ratio,1.4);
            }
            if(h.Tone!=0)
            {
                double f=(h.F1+(h.F0-h.F1)*Exp(-t/h.Sweep))*ratio;
                if(h.Vibrato!=0)f*=1+h.Vibrato*Sin(Tau*h.VibratoRate*t);
                phase+=f*Dsp.Inv;if(phase>1)phase-=1;
                double hold=h.Hold>0&&t<holdT?1:Exp(-Max(0,t-(h.Hold>0?holdT:0))/h.ToneDecay);
                double wave=h.Square>0?(phase<.5?1:-1)*h.Square+Sin(Tau*phase)*(1-h.Square):Sin(Tau*phase);
                sum+=wave*h.Tone*hold;
                if(h.Tone2!=0)
                {
                    phase2+=f*h.Ratio2*Dsp.Inv;if(phase2>1)phase2-=1;
                    sum+=Sin(Tau*phase2)*h.Tone2*Exp(-t/h.Decay2);
                }
                if(h.Tone3!=0)
                {
                    phase3+=f*h.Ratio3*Dsp.Inv;if(phase3>1)phase3-=1;
                    sum+=Sin(Tau*phase3)*h.Tone3*Exp(-t/h.Decay3);
                }
            }
            if(h.Shell!=0){sum+=h.Shell*Sin(Tau*h.ShellHz*(Rig==null?t:shell))*Exp(-t/h.ShellDecay);shell+=ratio*Dsp.Inv;}
            if(h.Noise!=0)
            {
                double z=rng.Next();
                if(h.Square>0)z=z>0?1:-1;
                double env=Exp(-t/h.NoiseDecay);
                if(h.NoiseAttack>0)env*=1-Exp(-t/h.NoiseAttack);
                if(h.Bursts>0)
                {
                    double burst=0;
                    for(int b=0;b<h.Bursts;b++){double s=t-b*h.BurstGap;if(s>=0)burst=Max(burst,Exp(-s/h.BurstDecay));}
                    env=t<h.Bursts*h.BurstGap?burst:Exp(-(t-(h.Bursts-1)*h.BurstGap)/h.NoiseDecay);
                }
                double v=h.NoiseMode switch{0=>noise.High(z),1=>noise.Band(z)*1.8,_=>noise.Low(z)};
                sum+=v*h.Noise*env;
            }
            if(h.Metal!=0)
            {
                double m=0;
                for(int i=0;i<6;i++)
                {
                    metal[i]+=ratio*205.3*h.MetalScale*Ratios[i]*Dsp.Inv*(1+i*.013);
                    if(metal[i]>1)metal[i]-=1;
                    m+=metal[i]<.5?1:-1;
                }
                m=metalHigh.High(metalBand.Band(m/3));
                sum+=m*h.Metal*Exp(-t/h.MetalDecay)*1.6;
            }
            if(h.Bell!=0)
            {
                bellA+=ratio*h.BellHz*Dsp.Inv;if(bellA>1)bellA-=1;
                bellB+=ratio*h.BellHz*h.BellRatio*Dsp.Inv;if(bellB>1)bellB-=1;
                double b=(bellA<.5?1:-1)+(bellB<.5?1:-1);
                sum+=bellBand.Band(b*.5)*h.Bell*Exp(-t/h.BellDecay)*1.4;
            }
            if(h.Click!=0&&t<.02)sum+=clickBand.Band(rng.Next())*h.Click*Exp(-t/.0018)*2.5;
            if(h.Drive>0)sum=Tanh(sum*(1+h.Drive))/Tanh(1+h.Drive);
            if(h.Crush>0)
            {
                if(crushCount--<=0){crushHold=Abs(sum)<1.5/h.Crush?sum:Round(sum*h.Crush)/h.Crush;crushCount=3;}
                sum=crushHold;
            }
            double fade=t>h.Length*.75?(h.Length-t)/(h.Length*.25):1;
            sum*=amp*choke*fade;
            if(at<16)sum*=at/16.0;
            double l=sum,r=sum;
            if(spreadL!=null)
            {
                double dl=sum,dr=sum;
                foreach(var f in spreadL)dl=f.Run(dl);
                foreach(var f in spreadR!)dr=f.Run(dr);
                // The all-passed part is uncorrelated with the direct part, so keep the power constant.
                double w=h.Width,norm=1/Sqrt((1-w)*(1-w)+w*w);
                l=(sum*(1-w)+dl*w)*norm;r=(sum*(1-w)+dr*w)*norm;
            }
            work[index]+=(float)(l*gainL);work[index+1]+=(float)(r*gainR);
        }
    }
}

static partial class Kits
{
    // General MIDI percussion map with an acoustic studio sound as the base.
    static Hit Base(int key)
    {
        switch(key)
        {
            case 35:return new(){F0=150,F1=46,Sweep=.035,ToneDecay=.32,Tone=1.2,Ratio2=1.62,Tone2=.25,Decay2=.04,Click=.45,ClickHz=3000,Noise=.08,NoiseMode=2,NoiseHz=900,NoiseDecay=.03,Length=.9};
            case 36:return new(){F0=170,F1=52,Sweep=.03,ToneDecay=.28,Tone=1.25,Ratio2=1.58,Tone2=.3,Decay2=.035,Click=.6,ClickHz=3500,Noise=.1,NoiseMode=2,NoiseHz=1200,NoiseDecay=.02,Length=.8};
            case 37:return new(){F0=520,F1=480,Sweep=.01,ToneDecay=.035,Tone=.7,Ratio2=2.3,Tone2=.4,Decay2=.02,Click=1,ClickHz=4200,Noise=.2,NoiseMode=1,NoiseHz=2500,NoiseDecay=.02,Length=.25,Gain=.8};
            case 38:case 40:return new(){F0=key==38?240:265,F1=190,Sweep=.012,ToneDecay=.08,Tone=.75,Ratio2=1.72,Tone2=.4,Decay2=.05,Noise=1.15,NoiseMode=1,NoiseHz=key==38?4800:6200,NoiseQ=.55,NoiseDecay=key==38?.17:.13,Click=.5,ClickHz=5000,Length=.75};
            case 39:return new(){Tone=0,Noise=1.5,NoiseMode=1,NoiseHz=1250,NoiseQ=1.2,NoiseDecay=.12,Bursts=4,BurstGap=.0095,BurstDecay=.0045,Length=.6,Pan=.1};
            case 41:case 43:case 45:case 47:case 48:case 50:
            {
                double hz=key switch{41=>78,43=>98,45=>118,47=>140,48=>168,_=>198};
                double pan=key switch{41=>.4,43=>.3,45=>.12,47=>-.05,48=>-.2,_=>-.32};
                return new(){F0=hz*1.45,F1=hz,Sweep=.05,ToneDecay=.38*(130/hz+.5)*.7,Tone=1,Ratio2=1.5,Tone2=.35,Decay2=.12,Ratio3=2.44,Tone3=.12,Decay3=.05,Noise=.18,NoiseMode=1,NoiseHz=1400,NoiseDecay=.05,Click=.35,ClickHz=2500,Pan=pan,Length=1.4};
            }
            case 42:return new(){Tone=0,Metal=.7,MetalDecay=.04,MetalHz=10500,MetalQ=.7,Noise=.55,NoiseHz=9500,NoiseDecay=.035,Pan=-.28,Length=.25,Gain=.72};
            case 44:return new(){Tone=0,Metal=.55,MetalDecay=.035,MetalHz=9500,MetalQ=.7,Noise=.4,NoiseHz=8500,NoiseDecay=.03,NoiseAttack=.004,Pan=-.28,Length=.2,Gain=.65};
            case 46:return new(){Tone=0,Metal=.7,MetalDecay=.42,MetalHz=10000,MetalQ=.7,Noise=.5,NoiseHz=9000,NoiseDecay=.35,Pan=-.28,Length=1.6,Gain=.66};
            case 49:case 57:return new(){Tone=0,Metal=.62,MetalDecay=1.6,MetalHz=8000,MetalScale=1.31,MetalQ=.6,Noise=.6,NoiseHz=7500,NoiseDecay=1.3,Click=.3,ClickHz=6000,Pan=key==49?-.42:.42,Length=4.5,Gain=.62};
            case 51:case 59:return new(){Tone=0,Metal=.42,MetalDecay=1.1,MetalHz=6500,MetalScale=1.65,MetalQ=1.2,Noise=.15,NoiseHz=9000,NoiseDecay=.6,Bell=.18,BellHz=1650,BellRatio=1.33,BellDecay=.5,Click=.25,ClickHz=7000,Pan=.38,Length=3.2,Gain=.55};
            case 52:return new(){Tone=0,Metal=.75,MetalDecay=1.1,MetalHz=5200,MetalScale=.92,MetalQ=.5,Noise=.6,NoiseHz=4500,NoiseDecay=.8,Drive=1.2,Pan=.5,Length=3.2,Gain=.55};
            case 53:return new(){Tone=0,Bell=.9,BellHz=1450,BellRatio=1.414,BellDecay=.6,Metal=.25,MetalDecay=.5,MetalHz=8000,MetalScale=1.7,Pan=.38,Length=2.4,Gain=.55};
            case 55:return new(){Tone=0,Metal=.62,MetalDecay=.55,MetalHz=8500,MetalScale=1.45,Noise=.5,NoiseHz=7500,NoiseDecay=.45,Pan=-.5,Length=1.8,Gain=.6};
            case 54:return new(){Tone=0,Metal=.55,MetalDecay=.16,MetalHz=10500,MetalScale=1.9,Noise=.55,NoiseHz=7000,NoiseDecay=.12,Bursts=2,BurstGap=.012,BurstDecay=.02,Pan=.35,Length=.6,Gain=.6};
            case 56:return new(){Tone=0,Bell=1.1,BellHz=560,BellRatio=1.48,BellDecay=.12,Pan=.25,Length=.7,Gain=.7};
            case 58:return new(){Tone=0,Noise=.9,NoiseMode=1,NoiseHz=3200,NoiseQ=3,NoiseDecay=.45,Bursts=14,BurstGap=.028,BurstDecay=.012,Length=1.2,Gain=.6};
            case 60:case 61:return new(){F0=key==60?520:380,F1=key==60?440:320,Sweep=.012,ToneDecay=.11,Tone=1,Ratio2=1.62,Tone2=.4,Decay2=.04,Noise=.25,NoiseMode=1,NoiseHz=2200,NoiseDecay=.02,Click=.3,Pan=key==60?.3:.22,Length=.6,Gain=.8};
            case 62:case 63:case 64:
            {
                double hz=key switch{62=>330,63=>310,_=>220};
                return new(){F0=hz*1.12,F1=hz,Sweep=.015,ToneDecay=key==62?.05:.22,Tone=1,Ratio2=1.58,Tone2=.3,Decay2=.05,Noise=key==62?.45:.25,NoiseMode=1,NoiseHz=2600,NoiseDecay=.015,Click=.4,ClickHz=3000,Pan=key==64?-.3:-.18,Length=.9,Gain=.8};
            }
            case 65:case 66:return new(){F0=key==65?640:470,F1=key==65?600:440,Sweep=.01,ToneDecay=.35,Tone=.9,Ratio2=2.21,Tone2=.45,Decay2=.25,Ratio3=3.37,Tone3=.2,Decay3=.15,Noise=.4,NoiseMode=1,NoiseHz=4000,NoiseDecay=.03,Click=.5,Pan=key==65?.35:.25,Length=1.3,Gain=.7};
            case 67:case 68:return new(){Tone=1,F0=key==67?960:720,F1=key==67?960:720,ToneDecay=.35,Ratio2=2.64,Tone2=.4,Decay2=.15,Ratio3=4.1,Tone3=.15,Decay3=.08,Click=.4,ClickHz=5000,Pan=-.35,Length=1.2,Gain=.55};
            case 69:return new(){Tone=0,Noise=.8,NoiseHz=6500,NoiseDecay=.07,NoiseAttack=.008,Pan=.4,Length=.35,Gain=.6};
            case 70:return new(){Tone=0,Noise=.85,NoiseHz=7500,NoiseDecay=.05,NoiseAttack=.006,Pan=-.4,Length=.3,Gain=.6};
            case 71:case 72:return new(){F0=2550,F1=2550,ToneDecay=key==71?.12:.6,Tone=.6,Vibrato=.03,VibratoRate=28,Noise=.15,NoiseMode=1,NoiseHz=2550,NoiseQ=3,NoiseDecay=key==71?.12:.6,Length=key==71?.4:1.4,Gain=.55};
            case 73:case 74:return new(){Tone=0,Noise=.9,NoiseMode=1,NoiseHz=3800,NoiseQ=1.5,NoiseDecay=key==73?.03:.1,Bursts=key==73?6:16,BurstGap=.012,BurstDecay=.005,Pan=-.25,Length=key==73?.35:.8,Gain=.6};
            case 75:return new(){F0=2450,F1=2450,ToneDecay=.045,Tone=1,Ratio2=2.8,Tone2=.2,Decay2=.02,Click=.4,ClickHz=5000,Pan=.3,Length=.3,Gain=.6};
            case 76:case 77:return new(){F0=key==76?1050:780,F1=key==76?1000:740,Sweep=.005,ToneDecay=.06,Tone=1,Ratio2=2.4,Tone2=.35,Decay2=.025,Click=.6,ClickHz=4000,Pan=.2,Length=.35,Gain=.65};
            case 78:case 79:return new(){F0=key==78?820:520,F1=key==78?360:780,Sweep=.06,ToneDecay=.12,Tone=1,Ratio2=2,Tone2=.3,Decay2=.08,Noise=.2,NoiseMode=1,NoiseHz=1200,NoiseDecay=.05,Pan=-.2,Length=.5,Gain=.6};
            case 80:case 81:return new(){F0=4200,F1=4200,ToneDecay=key==80?.08:1.4,Tone=.6,Ratio2=2.73,Tone2=.45,Decay2=key==80?.06:1,Ratio3=5.1,Tone3=.3,Decay3=key==80?.05:.7,Click=.2,ClickHz=8000,Pan=.45,Length=key==80?.4:3.5,Gain=.45};
            default:
                double f=80*Pow(2,(key-35)/24.0);
                return new(){F0=f*1.3,F1=f,Sweep=.02,ToneDecay=.18,Tone=1,Ratio2=1.6,Tone2=.3,Decay2=.06,Noise=.2,NoiseMode=1,NoiseHz=f*8,NoiseDecay=.03,Length=.8,Gain=.7};
        }
    }
    // Per-instrument level in dB for GM keys 35 to 81, matched to the balance of the earlier kits.
    static readonly double[] KeyTrim=[
        0.4,0.4,10.5,1.9,7.1,1.6,-4.0,10.3,-3.4,11.4,-2.8,4.6,-2.4,-1.9,-0.4,-1.4,
        7.1,-0.9,2.0,12.0,5.7,5.4,2.6,9.2,7.0,3.9,2.5,7.2,1.2,1.1,2.3,2.3,
        2.1,4.0,12.0,12.0,11.6,6.5,12.0,11.4,10.6,6.9,8.4,6.0,4.6,12.0,1.9
    ];
    static bool Kick(int k)=>k is 35 or 36;
    static bool Snare(int k)=>k is 38 or 40;
    static bool Tom(int k)=>k is 41 or 43 or 45 or 47 or 48 or 50;
    static bool Hat(int k)=>k is 42 or 44 or 46;
    static bool Cymbal(int k)=>k is 49 or 51 or 52 or 53 or 55 or 57 or 59;
    public static Hit Make(KitStyle style,int key)
    {
        var h=Base(key);
        switch(style)
        {
            case >=KitStyle.Funk:
                h=Expanded(style,key,h);break;
            case KitStyle.Studio:
                if(Kick(key)){h.ToneDecay=.2;h.Click=.8;h.ClickHz=4500;}
                if(Snare(key)){h.NoiseDecay*=.75;h.ToneDecay=.06;h.F0+=20;}
                if(Tom(key))h.ToneDecay*=.7;
                if(Cymbal(key))h.MetalDecay*=.8;
                break;
            case KitStyle.Chip:
                h.Square=1;h.Crush=7;h.Metal=0;h.Bell*=.5;h.Click=0;h.Tone2=h.Tone3=0;
                if(Kick(key)){h.F0=220;h.F1=40;h.Sweep=.04;h.ToneDecay=.12;h.Noise=0;}
                else if(Snare(key)||key==39){h.Tone=.4;h.F0=h.F1=180;h.ToneDecay=.04;h.Noise=1;h.NoiseMode=2;h.NoiseHz=9000;h.NoiseDecay=.09;h.Bursts=0;}
                else if(Hat(key)||Cymbal(key)){h.Tone=0;h.Noise=.8;h.NoiseMode=0;h.NoiseHz=9000;h.NoiseDecay=key is 42 or 44?.03:key==46?.18:.5;h.Length=Min(h.Length,1.5);}
                else{h.F1=h.F0=Max(150,h.F1);h.ToneDecay=Min(h.ToneDecay,.15);h.Noise*=.5;}
                h.Gain*=.75;
                break;
            case KitStyle.Dance:
                if(Kick(key)){h.F0=250;h.F1=50;h.Sweep=.022;h.ToneDecay=.38;h.Tone2=0;h.Click=.7;h.ClickHz=2500;h.Drive=.8;h.Noise=0;}
                if(Snare(key)){h.F0=200;h.F1=180;h.Tone=.6;h.Ratio2=1.5;h.Noise=1.1;h.NoiseMode=0;h.NoiseHz=3200;h.NoiseDecay=.16;}
                if(key==39){h.NoiseHz=1100;h.NoiseDecay=.2;}
                if(Hat(key)){h.Metal*=1.1;h.MetalHz=10500;h.Noise*=.6;}
                if(Tom(key)){h.Tone2=0;h.Tone3=0;h.Noise=.05;h.ToneDecay*=1.2;h.Sweep=.06;h.F0=h.F1*1.8;}
                break;
            case KitStyle.Electro:
            case KitStyle.Trap:
                if(Kick(key))
                {
                    bool trap=style==KitStyle.Trap;
                    h.F0=trap?190:160;h.F1=trap?43:48;h.Sweep=trap?.045:.04;h.ToneDecay=trap?1.1:.55;
                    h.Tone2=0;h.Click=.35;h.ClickHz=1800;h.Noise=0;h.Drive=trap?1.4:.4;h.Length=trap?2.4:1.4;
                }
                if(Snare(key)){h.F0=245;h.F1=180;h.Ratio2=1.85;h.Tone=.7;h.Tone2=.45;h.Noise=.85;h.NoiseMode=0;h.NoiseHz=5200;h.NoiseDecay=style==KitStyle.Trap?.11:.15;}
                if(key==39){h.NoiseHz=1050;h.NoiseQ=1.6;h.Bursts=4;h.BurstGap=.0105;h.NoiseDecay=.16;}
                if(Hat(key)){h.Noise=0;h.Metal=1;h.MetalHz=8200;h.MetalDecay=key==46?.32:style==KitStyle.Trap?.025:.045;}
                if(Cymbal(key)){h.Noise=.2;h.Metal=.9;}
                if(Tom(key)){h.Tone2=h.Tone3=0;h.Noise=0;h.Click=0;h.Sweep=.08;h.F0=h.F1*1.25;h.ToneDecay*=1.5;}
                if(key==56){h.Bell=1.2;h.BellHz=540;h.BellRatio=1.48;}
                break;
            case KitStyle.LoFi:
            case KitStyle.Breaks:
                bool lofi=style==KitStyle.LoFi;
                h.Crush=lofi?24:48;h.Drive+=lofi?.6:1.6;
                h.NoiseHz*=lofi?.55:.8;h.MetalHz*=lofi?.6:.85;h.ClickHz*=.7;
                if(Kick(key)){h.ToneDecay=lofi?.22:.18;h.Click*=1.3;}
                if(Snare(key)){h.NoiseDecay=lofi?.14:.2;h.Noise*=1.1;}
                if(Cymbal(key)){h.MetalDecay*=.6;h.NoiseDecay*=.6;h.Length*=.7;}
                h.Gain*=lofi?.95:1;
                break;
            case KitStyle.Taiko:
                if(Kick(key)){h=new(){F0=95,F1=52,Sweep=.08,ToneDecay=1.1,Tone=1.3,Ratio2=1.52,Tone2=.5,Decay2=.4,Ratio3=2.1,Tone3=.25,Decay3=.2,Noise=.35,NoiseMode=2,NoiseHz=500,NoiseDecay=.12,Click=.3,ClickHz=1200,Length=3.2};}
                else if(Snare(key)){h=new(){F0=520,F1=430,Sweep=.015,ToneDecay=.1,Tone=1,Ratio2=1.6,Tone2=.4,Decay2=.05,Noise=.4,NoiseMode=1,NoiseHz=2500,NoiseDecay=.03,Click=.7,ClickHz=4000,Length=.6};}
                else if(Tom(key)){h.F1*=.75;h.F0=h.F1*1.35;h.ToneDecay*=2.4;h.Tone2=.5;h.Noise=.3;h.NoiseMode=2;h.NoiseHz=700;h.Length=2.8;}
                else if(Hat(key)||Cymbal(key)){h=new(){Tone=0,Bell=1,BellHz=key==42?1900:1500,BellRatio=1.63,BellDecay=key is 42 or 44?.08:.7,Metal=.4,MetalHz=6000,MetalScale=1.8,MetalDecay=key is 42 or 44?.05:.5,Click=.5,ClickHz=5000,Length=key is 42 or 44?.4:2.2,Gain=.55,Pan=-.25};}
                else if(key==37||key==75){h=new(){F0=1700,F1=1700,ToneDecay=.03,Tone=.6,Click=1,ClickHz=3200,Noise=.2,NoiseMode=1,NoiseHz=3000,NoiseDecay=.015,Length=.2,Gain=.7};}
                break;
            case KitStyle.Brush:
                if(Snare(key)||key==39){h=new(){Tone=.25,F0=220,F1=200,ToneDecay=.05,Noise=1.1,NoiseMode=1,NoiseHz=5200,NoiseQ=.45,NoiseAttack=.022,NoiseDecay=.22,Length=.9,Gain=.85};}
                if(Kick(key)){h.ToneDecay=.38;h.Click=.15;h.F0=110;h.Sweep=.05;}
                if(Hat(key)){h.Metal*=.7;h.Noise*=.8;h.MetalDecay*=1.2;}
                if(Cymbal(key)){h.Click=0;h.Metal*=.8;h.MetalDecay*=1.3;h.NoiseDecay*=1.2;}
                if(Tom(key)){h.Click=0;h.Noise=.35;h.NoiseAttack=.01;}
                break;
            case KitStyle.Latin:
                if(Kick(key)){h=Base(64);h.F1=95;h.F0=110;h.ToneDecay=.4;h.Pan=0;}
                if(Snare(key)){h=Base(65);h.Pan=0;}
                if(Hat(key)&&key!=46){h=Base(70);}
                break;
            case KitStyle.Arena:
                if(Kick(key)){h.ToneDecay=.45;h.Click=.8;h.Tone=1.35;h.Length=1.6;}
                if(Snare(key)){h.NoiseDecay=.32;h.Tone=.95;h.ToneDecay=.15;h.Noise=1.25;h.Drive=.6;h.Length=1.4;}
                if(Tom(key)){h.ToneDecay*=1.6;h.Tone2=.5;h.Drive=.4;h.Length=2.2;}
                if(Cymbal(key)){h.MetalDecay*=1.3;h.NoiseDecay*=1.3;h.Length*=1.2;}
                break;
            case KitStyle.Orchestra:
                if(Kick(key)){h=new(){F0=62,F1=48,Sweep=.12,ToneDecay=1.8,Tone=1.2,Ratio2=1.48,Tone2=.5,Decay2=.6,Ratio3=2.1,Tone3=.25,Decay3=.3,Noise=.35,NoiseMode=2,NoiseHz=300,NoiseDecay=.4,NoiseAttack=.01,Length=4.5};}
                if(Snare(key)){h.NoiseHz=4200;h.NoiseDecay=.22;h.Tone=.5;h.Click=.3;}
                if(Tom(key))
                {
                    // Timpani: membrane modes close to a harmonic series.
                    double f=h.F1*.9;
                    h=new(){F0=f*1.02,F1=f,Sweep=.03,ToneDecay=2.2,Tone=1,Ratio2=1.5,Tone2=.6,Decay2=1.4,Ratio3=1.98,Tone3=.35,Decay3=.9,Noise=.25,NoiseMode=2,NoiseHz=600,NoiseDecay=.05,Click=.2,ClickHz=900,Pan=h.Pan*.5,Length=5};
                }
                if(Cymbal(key)){h.MetalDecay*=2;h.NoiseDecay*=2;h.Length=6;h.Metal*=1.1;}
                break;
            case KitStyle.Vintage:
                h.Click=0;h.Tone2*=.3;h.Tone3=0;
                if(Kick(key)){h.F0=h.F1=60;h.ToneDecay=.16;h.Noise=0;h.Tone=1.4;}
                if(Snare(key)){h.F0=h.F1=320;h.ToneDecay=.04;h.NoiseHz=3800;h.NoiseMode=0;h.NoiseDecay=.07;}
                if(Hat(key)){h.Metal=0;h.Noise=.9;h.NoiseHz=9000;h.NoiseMode=0;h.NoiseDecay=key==46?.25:.03;}
                if(Cymbal(key)){h.Metal*=.5;h.Noise=.8;h.NoiseDecay=.6;h.Length=1.6;}
                if(Tom(key)){h.Sweep=.001;h.F0=h.F1*1.5;h.ToneDecay=.12;h.Noise=0;}
                h.Gain*=.95;
                break;
        }
        if(key is >=35 and <=81)h.Gain*=Pow(10,KeyTrim[key-35]/20);
        if(style!=KitStyle.Chip)h.Width=key switch{42 or 44 or 46=>.35,49 or 52 or 55 or 57=>.6,51 or 53 or 59=>.45,_=>h.Width};
        return h;
    }
}
