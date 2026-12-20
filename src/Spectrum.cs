using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

public sealed record VisualStyle(int Mode=1,int Palette=0,int Sensitivity=105,int Smoothing=54,int Density=72,
    bool Glow=true,bool Particles=true,bool ShowTitle=true,bool Progress=true,bool Sections=false,
    string Title="",string Artist="",string? Color=null,FilmLyrics? Lyrics=null)
{
    internal static readonly string[] Modes=["スペクトラム","光のリング","ステレオ波形","粒子の帯","波の稜線","ステレオスコープ","上下ミラー","星の軌道",
        "夜の街","ネオン街道","花万華鏡","光のトンネル","流星雨","音の蝶","ドットメーター","渦巻銀河","レコード","光のカーテン"];
    internal static readonly (string Name,string A,string B,string C,string Base,string Center)[] Palettes=[
        ("オーロラ","#67F8DB","#3DD6FF","#BC92FF","#060B18","#123B54"),
        ("夕映え","#FFD989","#FF9379","#F95AA0","#1C0B24","#6D293E"),
        ("深海","#4D68FF","#64C8FE","#65FAE5","#040817","#123A66"),
        ("桜","#FFD1DF","#FF8CB8","#C89AF4","#150D20","#633455"),
        ("ライム","#FFE789","#BEEF55","#34EC94","#080F12","#164539"),
        ("氷晶","#FCFCFF","#E0EDFF","#88B9FF","#071529","#1F354D"),
        ("モノクロ","#FFFFFF","#D0D0D0","#EAEAEA","#020202","#2A2A2A"),
        ("紫電","#A4ACFF","#9667FF","#FD82E3","#0E0523","#382268"),
        ("焚き火","#FFEAA3","#FF9C3F","#FF4F32","#170A0A","#632216"),
        ("水辺","#65FFF5","#9DC3FF","#FFC5D1","#081C2F","#225E7A"),
        ("シティライト","#73FFF3","#F4D3FF","#FF79B1","#060C24","#392965"),
        ("サンセット","#FFF08B","#FF776A","#D84CFF","#110B2C","#6A234E"),
        ("藤の花","#FFF3FF","#C6A3FF","#7C83FA","#100D29","#342777"),
        ("ミント","#B2FFF1","#2EE7B3","#7DA4FF","#03141A","#10404A"),
        ("月明かり","#FCF2CF","#94C0FF","#627BFA","#05091C","#162B53"),
        ("孔雀","#73FFDE","#4EE4FF","#D779FF","#040B23","#204B65"),
        ("信号灯","#8EFFC0","#FFE44B","#FF514C","#0D131B","#282A37"),
        ("銀河","#FFEFD4","#FA9EFF","#679BFF","#070419","#34204F"),
        ("琥珀","#FFE0AF","#EFAA69","#B5774F","#150F0C","#473525"),
        ("北極光","#9DFFF8","#66FAAA","#9A82FF","#05131E","#0E3C48")
    ];
    internal bool Valid()=>Mode>=0&&Mode<Modes.Length&&Palette>=0&&Palette<Palettes.Length&&
        Sensitivity is >=10 and <=300&&Smoothing is >=0 and <=100&&Density is >=12 and <=160&&
        Title is {Length:<=100}&&Artist is {Length:<=100}&&(Color==null||Song.ValidColor(Color))&&(Lyrics?.Valid()??true);
}
public sealed partial class Song
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public VisualStyle? Visuals{get;set;}
}

// One stereo FFT for both channels. With L+iR as input, the sum of powers
// at k and N-k yields the stereo energy, even for opposite-phase material.
internal sealed class SpectrumFrame
{
    internal const int Size=4096,Bands=112;
    readonly double[] re=new double[Size],im=new double[Size],window=new double[Size],power=new double[Size/2];
    readonly int[] rev=new int[Size];
    readonly double[] sin=new double[Size/2],cos=new double[Size/2];
    internal double[] Values{get;}=new double[Bands];
    internal double[] Caps{get;}=new double[Bands];
    internal float[] Audio{get;}=new float[Size*2];
    internal double Bass{get;private set;}
    internal double Level{get;private set;}
    internal double Pulse{get;private set;}
    internal double Time{get;private set;}
    internal double Left{get;private set;}
    internal double Right{get;private set;}
    internal double Width{get;private set;}
    double floor;
    internal SpectrumFrame()
    {
        for(int i=0;i<Size;i++){
            window[i]=.5-.5*Cos(2*PI*i/(Size-1));
            rev[i]=rev[i>>1]>>1|((i&1)*(Size/2));
            if(i>=Size/2)continue;
            sin[i]=-Sin(i*2*PI/Size);cos[i]=Cos(i*2*PI/Size);
        }
    }
    internal void Clear()
    {
        Array.Clear(Audio);Array.Clear(Values);Array.Clear(Caps);
        Bass=Level=Pulse=Time=Left=Right=Width=floor=0;
    }
    // Publish the display state, not the FFT workspace. Only one analyzer
    // advances the rolling history, regardless of the number of painters.
    internal void CopyDisplayTo(SpectrumFrame other)
    {
        Audio.CopyTo(other.Audio,0);Values.CopyTo(other.Values,0);Caps.CopyTo(other.Caps,0);
        other.Bass=Bass;other.Level=Level;other.Pulse=Pulse;other.Time=Time;
        other.Left=Left;other.Right=Right;other.Width=Width;
    }
    internal void Feed(float[] data,int count)
    {
        if(count<0||count>data.Length||(count&1)!=0)throw new ArgumentOutOfRangeException(nameof(count));
        int n=Min(Audio.Length,count);
        Array.Copy(Audio,n,Audio,0,Audio.Length-n);Array.Copy(data,count-n,Audio,Audio.Length-n,n);
    }
    internal static double Frequency(double i)=>32*Pow(16500d/32,i/(Bands-1));
    internal double Band(double fraction)
    {
        double k=Clamp(fraction,0,1)*(Bands-1);int i=(int)k;
        return Values[i]+(k-i)*(Values[Min(i+1,Bands-1)]-Values[i]);
    }
    internal void Analyze(VisualStyle style,double seconds,double dt)
    {
        dt=Clamp(dt,1d/180,.2);Time=seconds;
        double l2=0,r2=0,side=0;
        for(int i=0;i<Size;i++){
            double l=Audio[2*i],r=Audio[2*i+1];
            int j=rev[i];re[j]=l*window[i];im[j]=r*window[i];
            if(i<Size-1536)continue;
            l2+=l*l;r2+=r*r;side+=(l-r)*(l-r);
        }
        for(int half=1;half<Size;half*=2){
            int jump=2*half,stride=Size/jump;
            for(int i=0;i<Size;i+=jump)
                for(int a=i,k=0;a<i+half;a++,k+=stride){
                    int b=a+half;
                    double real=re[b]*cos[k]-im[b]*sin[k],imag=re[b]*sin[k]+im[b]*cos[k];
                    re[b]=re[a]-real;im[b]=im[a]-imag;
                    re[a]+=real;im[a]+=imag;
                }
        }
        for(int i=1;i<Size/2;i++){
            int m=Size-i;
            power[i]=(re[i]*re[i]+im[i]*im[i]+re[m]*re[m]+im[m]*im[m])*(4d/(Size*Size));
        }
        double gain=style.Sensitivity*.01;
        double attack=1-Exp(-dt/(.007+.00035*style.Smoothing)),release=1-Exp(-dt/(.032+.0036*style.Smoothing));
        double Smooth(double prev,double next)=>prev+(next-prev)*(next>prev?attack:release);
        double bass=0;
        for(int i=0;i<Bands;i++){
            double hz=Frequency(i),pos=hz*Size/Synth.Rate;
            int a=Clamp((int)Floor(Frequency(i-.7)*Size/Synth.Rate),1,Size/2-2);
            int b=Clamp((int)Ceiling(Frequency(i+.7)*Size/Synth.Rate),a+1,Size/2-1);
            double value=0;
            if(b-a<=2){
                int k=(int)pos;value=power[k]+(pos-k)*(power[k+1]-power[k]);
            }else{
                for(int k=a;k<=b;k++)value=Max(value,power[k]);
            }
            double mag=Sqrt(Max(0,value))*gain;
            // Moderate tilt keeps percussion and upper harmonics readable.
            double db=20*Log10(1e-8+mag)+2.1*Log2(hz/320);
            double level=Clamp((db+70)/62,0,1);
            level=level*(.44+.56*level);
            Values[i]=Smooth(Values[i],level);
            Caps[i]=Max(Values[i],Caps[i]-dt*.31);
            if(hz<170)bass=Max(bass,mag);
        }
        Left=Smooth(Left,Min(1,Sqrt(l2/1536)*3.4*gain));Right=Smooth(Right,Min(1,Sqrt(r2/1536)*3.4*gain));
        Level=(Left+Right)*.5;
        Width=Smooth(Width,Clamp(Sqrt(side/(.000001+l2+r2))*.71,0,1));
        Bass=Smooth(Bass,Min(1,bass*4.6));
        floor+=(Bass-floor)*(1-Exp(-dt/.34));
        Pulse=Max(Pulse*Exp(-dt/.19),Clamp((Bass-floor)*1.85,0,1));
    }
    internal void Illustration(VisualStyle style)
    {
        // A still layout preview only. These samples never enter the mixer.
        Clear();
        for(int i=0;i<Size;i++){
            double t=i/(double)Synth.Rate;
            double v=.14*Sin(t*2*PI*65.41)+.085*Sin(t*2*PI*392)+.065*Sin(t*2*PI*523);
            for(int k=1;k<=34;k++)v+=.024*Sin(2*PI*t*(80+k*k*7.9)+k)/Sqrt(k);
            Audio[2*i]=(float)v;Audio[2*i+1]=(float)(v*.87+.072*Sin(t*2*PI*440));
        }
        Analyze(style,6.25,.2);
    }
}
