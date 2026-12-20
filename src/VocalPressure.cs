using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

public sealed partial class MusicItem
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int VoicePressure {get;set;}
}
public sealed partial class AudioClip
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int VoicePressure {get;set;}
}

// A stereo-linked, zero-latency vocal parallel compressor. Measure vowels
// below 4.8 kHz separately from sibilants. The expansion near the noise
// floor affects only the parallel return. Breaths and rests never open a gate.
internal sealed class VocalPressure:FxDsp
{
    internal const int Maximum=200;
    const double Split=.49545;
    double loL,loR,body,air,peak,amount,extra,protect,gain;
    internal VocalPressure(int value=0){Configure(value,76);Clear();}
    public override void Configure(double a,double b)
    {
        amount=Clamp(a*.01,0,1);extra=Clamp((a-100)*.01,0,1);protect=Clamp(b*.01,0,1);
    }
    public override void Clear(){loL=loR=body=air=peak=gain=0;}
    public override void Run(double l,double r,out double x,out double y)
    {
        if(amount==0){x=l;y=r;return;}
        loL+=Split*(l-loL);loR+=Split*(r-loR);
        double hpL=l-loL,hpR=r-loR;
        double level=.5*(loL*loL+loR*loR);
        double treble=.5*(hpL*hpL+hpR*hpR);
        body+=(level-body)*(level>body?.0045:.00029);
        air+=(treble-air)*(treble>air?.009:.00061);
        double p=Max(Abs(l),Abs(r));peak=Max(p,peak*.99948);
        double voiced=body/(body+.000031+air*1.8);
        double hiss=air/(air+body*.158+.000002);
        double parallel=2.67*voiced/(1+4.7*Sqrt(body)+1.3*peak);
        parallel*=1-hiss*.76*protect;
        gain+=(parallel-gain)*(parallel<gain?.009:.00165);
        double boost=gain*amount;
        // Above the original range add a second, level-dependent parallel
        // return. The slow vowel detector avoids amplifying a hiss after a
        // loud note. The linked peak follower leaves room for consonants.
        if(extra>0){
            double reserve=1/(1+3.2*peak*peak);
            double vocal=voiced*(1-hiss*protect);
            boost+=extra*2.45*gain*vocal*reserve;
        }
        double high=boost*(1-protect*hiss*.89);
        x=Limit(l+loL*boost+hpL*high);y=Limit(r+loR*boost+hpR*high);
    }
    static double Limit(double value)
    {
        double a=Abs(value);
        if(a<.68)return value;
        double excess=a-.68;
        return CopySign(.68+.29*excess/(.29+excess),value);
    }
    internal void Process(float[] buffer,int count)
    {
        for(int i=0;i<count;i+=2){
            Run(buffer[i],buffer[i+1],out var l,out var r);
            buffer[i]=(float)l;buffer[i+1]=(float)r;
        }
    }
}

public partial class Studio
{
    const string PressureHint="0 % で解除、100 % が従来の上限です。100〜200 % では子音とピークを抑えながら母音をさらに前に出します。";
    void PressureRow(int amount,Action<int> update,string color)=>
        Parameter(properties,new("声の音圧",0,VocalPressure.Maximum,0," %"),amount,update,color,explanation:PressureHint);
    internal void VoicePressureMenu(ContextMenu menu)
    {
        var level=new MenuItem{Header="声の音圧",InputGestureText=Item.VoicePressure+" %　▶",ToolTip=PressureHint};
        foreach(var (value,caption) in new[]{(0,"オフ"),(30,"自然に整える"),(60,"前に出す"),(85,"力強く"),(100,"従来の最大"),
            (125,"存在感を足す"),(150,"リードを強調"),(175,"厚く押し出す"),(VocalPressure.Maximum,"最大"),(-1,"数値を指定…")}){
            var row=new MenuItem{Header=caption,InputGestureText=value<0?"":(Item.VoicePressure==value?"✓　":"")+value+" %"};
            row.Click+=(_,_)=>{
                int? n=value==-1?Number("声の音圧（%）",Item.VoicePressure,0,VocalPressure.Maximum):value;
                if(n!=null&&Item.VoicePressure!=n)Edit(()=>Item.VoicePressure=n.Value,"声の音圧を調整");
            };
            level.Items.Add(row);
        }
        menu.Items.Add(level);
    }
}
