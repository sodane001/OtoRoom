using System.Text.Json.Serialization;
using static System.Math;
namespace OtoLoom;

public sealed record Knob(string Name,int Low,int High,int Initial,string Unit="",double Scale=1)
{
    public string Display(int value)=>(value*Scale).ToString("0.##")+Unit;
}
public sealed record EffectInfo(string Key,string Name,string Category,string Description,string Tags,int Mix,Knob A,Knob? B=null);

public sealed class Effect
{
    public string Kind {get;set;}="room";
    public bool Enabled {get;set;}=true;
    public int Mix {get;set;}
    public int A {get;set;}
    public int B {get;set;}
    public string Labels {get;set;}="";
    public bool Folded {get;set;}
    [JsonIgnore] public EffectInfo Info=>Effects.ByKey[Kind];
    public Effect Copy()=>(Effect)MemberwiseClone();
    public bool Valid()=>Kind!=null && Effects.ByKey.TryGetValue(Kind,out var spec) && Labels is {Length:<=100}
        && Mix is >=0 and <=100 && A>=spec.A.Low && A<=spec.A.High && (spec.B==null||B>=spec.B.Low&&B<=spec.B.High);
    public static Effect Create(string key,int? mix=null)
    {
        var info=Effects.ByKey[key];
        return new(){Kind=key,Mix=mix??info.Mix,A=info.A.Initial,B=info.B?.Initial??0};
    }
}
public static class Effects
{
    static Knob Speed(int rate=12)=>new("速さ",1,160,rate," Hz",.1);
    static Knob Percent(string label,int initial)=>new(label,0,100,initial," %");
    static Knob Level(int gain)=>new("ゲイン",-18,18,gain," dB");
    static Knob Freq(int hz)=>new("周波数",35,18000,hz," Hz");
    public static readonly EffectInfo[] All=[
        new("room","リバーブ","空間","部屋に響く自然な余韻を加えます。","残響 部屋 reverb",25,Percent("残響の長さ",48),Percent("明るさ",64)),
        new("hall","ホール","空間","広いホールの長い残響を加えます。","残響 広がり hall",32,Percent("残響の長さ",70),Percent("明るさ",47)),
        new("delay","ディレイ","空間","設定した間隔で音を繰り返します。","反復 エコー delay",30,new("間隔",25,1000,350," ms"),new("反復",0,88,35," %")),
        new("ping","ピンポンディレイ","空間","左右を行き来するエコーを作ります。","反復 左右 ping pong",32,new("間隔",30,900,260," ms"),new("反復",0,88,43," %")),
        new("slap","ショートエコー","空間","短い反射音で奥行きを付けます。","ダブリング ボーカル slapback",38,new("間隔",12,170,86," ms"),Percent("左右差",28)),
        new("low","ローパス","フィルター","高い周波数を抑えて音を丸くします。","高域 カット LPF",100,Freq(1200),new("共振",5,60,8,"",.1)),
        new("high","ハイパス","フィルター","低い周波数を抑えて音を軽くします。","低域 カット HPF",100,Freq(360),new("共振",5,60,7,"",.1)),
        new("band","バンドパス","フィルター","中心周波数の付近だけを残します。","中域 電話 BPF",90,Freq(1450),new("共振",3,60,8,"",.1)),
        new("peak","ピーキング EQ","フィルター","狙った帯域を強調または抑制します。","イコライザー 中域 EQ",100,Freq(900),Level(5)),
        new("bass","低音調整","フィルター","低音域の量を調整します。","ベース ブースト EQ",100,new("境界",40,500,175," Hz"),Level(5)),
        new("treble","高音調整","フィルター","高音域の量を調整します。","高域 明るさ EQ",100,new("境界",800,16000,3400," Hz"),Level(6)),
        new("comp","コンプレッサー","音量","大きな音を圧縮し音量差を整えます。","ダイナミクス 圧縮 compressor",100,new("しきい値",-50,0,-20," dB"),new("比率",2,20,4," : 1")),
        new("limit","リミッター","音量","設定した音量の上限を超えないようにします。","ピーク 抑制 limiter",100,new("上限",-36,0,-6," dB"),new("復帰時間",10,600,120," ms")),
        new("gate","ノイズゲート","音量","しきい値より静かな部分の音量を下げます。","無音 ノイズ gate",100,new("しきい値",-70,-4,-32," dB"),new("余韻",8,500,75," ms")),
        new("gain","音量調整","音量","エフェクトの前後で音量を変更します。","ゲイン 増幅 gain",100,Level(3)),
        new("chorus","コーラス","揺らぎ","わずかにずれた音を重ね厚みを出します。","広がり 厚み chorus",42,Speed(9),Percent("深さ",52)),
        new("flange","フランジャー","揺らぎ","短い遅延を変化させてうねりを作ります。","うねり 金属 flanger",55,Speed(4),Percent("深さ",67)),
        new("vibrato","ビブラート","揺らぎ","周期的に音程を揺らします。","ピッチ 揺れ vibrato",100,Speed(52),Percent("深さ",34)),
        new("trem","トレモロ","揺らぎ","音量を周期的に変化させます。","振幅 リズム tremolo",100,Speed(48),Percent("深さ",75)),
        new("pan","オートパン","定位","音を周期的に左右へ振ります。","左右 移動 auto pan",100,Speed(8),Percent("幅",86)),
        new("width","ステレオ幅","定位","中央と左右のバランスを調整します。","モノラル 広がり stereo",100,new("幅",0,200,150," %")),
        new("swap","左右反転","定位","左と右のチャンネルを入れ替えます。","反転 ステレオ swap",100,Percent("反転量",100)),
        new("drive","オーバードライブ","歪み","柔らかい飽和で倍音を増やします。","ギター 歪み drive",56,Percent("歪み",53),Percent("出力",57)),
        new("crush","ビットクラッシャー","歪み","粗い解像度のレトロな質感に変えます。","ゲーム ローファイ bitcrusher",80,new("量子化",2,16,6," bit"),new("間引き",1,64,7," 倍")),
        new("ring","リングモジュレーター","歪み","信号を変調して金属的な響きにします。","ロボット 電子 ring",64,new("周波数",12,2000,110," Hz"),Percent("深さ",100))
    ];
    public static readonly Dictionary<string,EffectInfo> ByKey=All.ToDictionary(e=>e.Key);
}

// A unit belongs to a single effect instance on a single channel. Stereo delay lines
// and filter history survive live slider changes and are cleared on seek.
internal sealed class EffectUnit
{
    const int Rate=Synth.Rate;
    readonly string kind;
    readonly float[] ring;
    double zL,zR,z2L,z2R,b0,b1,b2,a1,a2;
    int cursor;
    double level,phase,envelope=1,holdL,holdR;
    double a,b,wet,coefficient,threshold;
    readonly int[] taps=new int[4];
    readonly double[] comb=new double[4];
    public EffectUnit(Effect e)
    {
        kind=e.Kind;
        ring=new float[kind switch{
            "room" or "hall"=>32768, "delay" or "ping"=>2*(Rate+1),
            "slap"=>Rate/2, "chorus" or "flange" or "vibrato"=>4096, _=>0
        }];
        Configure(e);
    }

    public void Clear()
    {
        Array.Clear(ring);Array.Clear(comb);
        zL=zR=z2L=z2R=holdL=holdR=level=phase=0;cursor=0;envelope=1;
    }
    public void Configure(Effect e)
    {
        a=e.A;b=e.B;wet=e.Mix*.01;
        switch(kind)
        {
            case "room":case "hall":
                double mult=kind=="room"?1:2.12;
                taps[0]=(int)(1117*mult);taps[1]=(int)(1367*mult);taps[2]=(int)(1583*mult);taps[3]=(int)(1867*mult);
                coefficient=.37+.0053*a;
                break;
            case "low":case "high":case "band":case "peak":
                double w=Tau*a/Rate,cos=Cos(w),alpha=Sin(w)/(2*(kind=="peak"?1:b*.1)),amplitude=Pow(10,b/40);
                double a0=1+alpha;
                a1=-2*cos;a2=1-alpha;
                if(kind=="low"){b0=b2=(1-cos)/2;b1=1-cos;}
                if(kind=="high"){b0=b2=(1+cos)/2;b1=-1-cos;}
                if(kind=="band"){b0=alpha;b1=0;b2=-alpha;}
                if(kind=="peak"){b0=1+alpha*amplitude;b1=a1;b2=1-alpha*amplitude;a0=1+alpha/amplitude;a2=1-alpha/amplitude;}
                b0/=a0;b1/=a0;b2/=a0;a1/=a0;a2/=a0;
                break;
            case "bass":case "treble":
                coefficient=1-Exp(-Tau*a/Rate);threshold=Pow(10,b/20)-1;break;
            case "gain":case "comp":case "limit":case "gate":
                threshold=Pow(10,a/20);coefficient=1-Exp(-1000.0/(Rate*Max(1,b)));break;
            case "crush":coefficient=Pow(2,a-1);break;
        }
    }
    double Tap(double delay,int channel)
    {
        double point=cursor-delay;
        if(point<0)point+=ring.Length/2;
        int k=(int)point;
        int i=k*2+channel;
        double f=point-k;
        return ring[i]*(1-f)+ring[(i+2)%ring.Length]*f;
    }
    public void Process(float[] data,int count)
    {
        if(wet==0)return;
        for(int i=0;i<count;i+=2)
        {
            double l=data[i],r=data[i+1],x=l,y=r;
            switch(kind)
            {
                case "room":case "hall":
                    double sum=(l+r)*.5;
                    for(int j=0;j<4;j++)
                    {
                        int at=cursor%taps[j]+j*4096;
                        comb[j]+=(ring[at]-comb[j])*(.1+.0089*b);
                        ring[at]=(float)(sum+comb[j]*coefficient);
                    }
                    x=l*.7+(comb[0]+comb[2]-comb[3])*.5;
                    y=r*.7+(comb[1]+comb[3]-comb[0])*.5;
                    cursor=cursor==int.MaxValue?0:cursor+1;
                    break;
                case "delay":case "ping":case "slap":
                    int frames=ring.Length/2,dt=(int)(Rate*a/1000);
                    int p=(cursor+frames-dt)%frames;
                    int q=kind=="slap"?(cursor+frames-dt-(int)(b*8))%frames:p;
                    double dl=ring[2*p],dr=ring[2*q+1],f=kind=="slap"?0:b*.01;
                    ring[2*cursor]=(float)(kind=="ping"?(l+r)*.5+dr*f:l+dl*f);
                    ring[2*cursor+1]=(float)(kind=="ping"?dl*f:r+dr*f);
                    cursor=(cursor+1)%frames;
                    x=l*.67+dl;y=r*.67+dr;break;
                case "low":case "high":case "band":case "peak":
                    x=b0*l+zL;zL=b1*l-a1*x+z2L;z2L=b2*l-a2*x;
                    y=b0*r+zR;zR=b1*r-a1*y+z2R;z2R=b2*r-a2*y;break;
                case "bass":case "treble":
                    zL+=(l-zL)*coefficient;zR+=(r-zR)*coefficient;
                    x+=threshold*(kind=="bass"?zL:l-zL);y+=threshold*(kind=="bass"?zR:r-zR);break;
                case "comp":case "limit":case "gate":
                    double sample=Max(Abs(l),Abs(r));
                    level=Max(sample,level*.9992);
                    double target=kind switch{
                        "limit"=>sample>threshold?threshold/sample:1,
                        "gate"=>level>=threshold?1:0,
                        _=>level>threshold?Pow(threshold/level,1-1/b):1
                    };
                    envelope+=(target-envelope)*(kind switch{
                        "limit" when target<envelope=>1,
                        "gate" when target>envelope=>.014,
                        "comp"=>target<envelope?.008:.0004,
                        _=>coefficient
                    });
                    x*=envelope;y*=envelope;break;
                case "gain":x*=threshold;y*=threshold;break;
                case "chorus":case "flange":case "vibrato":
                    int offset=kind=="chorus"?740:kind=="flange"?110:260;
                    double depth=(kind=="chorus"?4:kind=="flange"?.96:.74)*b;
                    x=Tap(offset+depth*Sin(phase),0);
                    y=Tap(offset+depth*Sin(phase+(kind=="vibrato"?0:1.57)),1);
                    ring[2*cursor]=(float)(l+(kind=="flange"?x*.39:0));
                    ring[2*cursor+1]=(float)(r+(kind=="flange"?y*.39:0));
                    cursor=(cursor+1)%(ring.Length/2);phase+=a*.1*Tau/Rate;break;
                case "trem":case "pan":case "ring":
                    double mod=Sin(phase);phase+=a*(kind=="ring"?1:.1)*Tau/Rate;
                    if(kind=="pan"){x*=Sqrt(1-mod*b*.01);y*=Sqrt(1+mod*b*.01);}
                    else{double gain=1-(1-mod)*b*(kind=="ring"?.01:.005);x*=gain;y*=gain;}
                    break;
                case "width":case "swap":
                    double side=(l-r)*.5*(kind=="width"?a*.01:1-a*.02);
                    x=(l+r)*.5+side;y=(l+r)*.5-side;break;
                case "drive":
                    x=Tanh(l*(1+a*.17))*b*.01;y=Tanh(r*(1+a*.17))*b*.01;break;
                case "crush":
                    if(cursor==0){holdL=Round(l*coefficient)/coefficient;holdR=Round(r*coefficient)/coefficient;}
                    if(++cursor>=b)cursor=0;x=holdL;y=holdR;break;
            }
            if(phase>Tau)phase-=Tau;
            data[i]=(float)Clamp(l+(x-l)*wet,-8,8);data[i+1]=(float)Clamp(r+(y-r)*wet,-8,8);
        }
    }
}
