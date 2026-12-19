using static System.Math;
namespace OtoRoom;

static class ExpandedEffects
{
    static Knob Amount(string name,int value)=>new(name,0,100,value," %");
    static Knob Speed(int value)=>new("速さ",1,160,value," Hz",.1);
    static Knob Time(int value)=>new("間隔",35,1000,value," ms");
    static Knob Feedback(int value)=>new("反復",0,85,value," %");
    public static readonly EffectInfo[] All=[
        new("dualtime","3対4 ディレイ","空間","左に付点8分、右に4分の比率で反射を重ねます。間隔は右の音を基準にします。","付点 リズム 左右 dual delay",35,Time(420),Feedback(42)),
        new("duckecho","ダッキングディレイ","空間","歌や演奏の最中は反復を抑え、音の切れ目でエコーが聞こえるようにします。","ボーカル 間奏 反復 ducking delay",40,Time(320),Amount("抑える量",80)),
        new("cloud","拡散エコー","空間","反射のたびに輪郭がぼけ、霧のように広がります。鍵盤やパッドの余韻に。","幻想 残響 拡散 diffusion echo",33,Time(180),Feedback(55)),
        new("ascend","上昇エコー","空間","反復するたびに少しずつ音程が上がります。フレーズの終わりにきらめきを足せます。","上昇 倍音 ピッチ pitch delay",27,Time(260),new("上昇幅",1,12,7," 半音")),
        new("descend","下降エコー","空間","音程を下げながら暗い響きで反復し、深く沈んでいく余韻を作ります。","下降 深み ピッチ pitch delay",33,Time(310),new("下降幅",1,12,5," 半音")),

        new("hp24","24dB ハイパス","フィルター","2段のフィルターで低域を急に落とし、カット位置の響きを調整します。","低音 カット 急峻 high pass",100,new("周波数",28,12000,165," Hz"),new("共振",5,36,8,"",.1)),
        new("windoweq","帯域トリム","フィルター","下限と上限を決めて必要な帯域を残します。ギターやボーカルが重なるときに。","上下 カット バンド EQ trim",100,new("下限",20,1800,110," Hz"),new("上限",1900,20000,9300," Hz")),
        new("humfilter","ハム除去","フィルター","指定した周波数とその2倍から6倍の帯域を狭く削り、録音のうなりを軽減します。","電源 ノイズ 50 60 ハム hum",100,new("基音",40,120,50," Hz"),new("鋭さ",3,100,32)),
        new("clarity","声の明瞭度","フィルター","言葉の輪郭を持ち上げながら、低い中域のこもりをなだらかに抑えます。","ボーカル 歌詞 抜け 明瞭 presence",100,new("中心",950,7000,2800," Hz"),new("強調",0,12,4," dB")),
        new("smile","スマイル EQ","フィルター","低域と高域をそれぞれ調整します。両端を上げると中域が相対的に引っ込みます。","低音 高音 ドンシャリ tone",100,new("低域",-12,12,4," dB"),new("高域",-12,12,3," dB")),

        new("upward","アップワードコンプ","音量","小さな音だけを持ち上げます。無音に近い部分では増幅を弱めてノイズを抑えます。","弱音 余韻 ボーカル upward",85,new("しきい値",-54,-6,-22," dB"),new("最大増幅",0,18,9," dB")),
        new("sustain","余韻シェイパー","音量","音の立ち上がりを残し、後ろの伸びを強調したり短くしたりします。","ドラム テール sustain",100,new("余韻",-18,12,5," dB"),new("検出時間",10,380,85," ms")),
        new("dynbass","低域コンプ","音量","境界より低い帯域が強く鳴ったときだけ抑え、ベースやキックの音量を整えます。","低音 抑制 キック dynamic bass",100,new("境界",60,420,155," Hz"),new("しきい値",-44,-6,-26," dB")),
        new("softgate","ブレス抑制","音量","高域の成分が多い小さな音だけを滑らかに下げます。息継ぎや弦の擦れの調整に。","ノイズ 息 かすれ breath reduction",100,new("しきい値",-54,-6,-20," dB"),Amount("抑える量",66)),

        new("microshift","左右デチューン","ピッチ","左をわずかに下げ、右を上げて音像を広げます。粒の長さで質感を変えられます。","ユニゾン ダブル 広がり detune",48,new("ずれ",1,75,9," セント"),new("粒の長さ",15,120,45," ms")),
        new("twovoice","2声ハーモニー","ピッチ","原音に対して上下に2声を作り、左右に振り分けます。3度と5度を選ぶと三和音になります。","コーラス 和音 三度 harmony",51,new("左の声",-12,12,4," 半音"),new("右の声",-12,12,7," 半音")),
        new("octstack","両オクターブ","ピッチ","1オクターブ上と下の音を重ねます。低い芯と高い輝きを独立して加減できます。","上下 倍音 オルガン octave stack",44,Amount("1オクターブ下",60),Amount("1オクターブ上",45)),
        new("trill","トリル","ピッチ","原音と指定した音程を交互に滑らかに切り替え、細かな装飾を加えます。","交互 装飾 震音 trill",100,Speed(57),new("音程",-12,12,2," 半音")),

        new("crossfeed","クロスフィード","定位","反対側の音をわずかに遅らせて混ぜます。左右に離れすぎた音をヘッドホンで聴きやすくします。","ヘッドホン 距離 自然 crossfeed",100,Amount("回り込み",32),new("境界",300,4800,900," Hz")),
        new("splitpan","帯域別パン","定位","境界をはさんで低音と高音を逆方向に振ります。負の値で向きが反転します。","低音 高音 分離 split pan",100,new("境界",80,5000,680," Hz"),new("左右差",-100,100,60," %")),
        new("driftpan","ランダムパン","定位","決まった間隔で次の位置を選び、左右を滑らかに移動します。再生ごとに同じ動きになります。","ランダム 揺れ random pan",100,Speed(16),Amount("幅",84)),
        new("sideair","サイド EQ","定位","左右の差だけに高域シェルフをかけ、中央の音色を保ちながら広がりの明るさを変えます。","ステレオ M/S 空気感 side shelf",100,new("境界",500,14000,3600," Hz"),new("ゲイン",-18,15,6," dB")),

        new("stepwah","ステップワウ","揺らぎ","決まった間隔でカットオフをランダムに切り替えます。リズムに合わせた電子音に。","ランダム サンプルホールド S&H",100,Speed(40),Amount("変化幅",65)),
        new("seasick","二重ビブラート","揺らぎ","左右で周期の違う2つの揺れを重ね、ゆらめく不安定な音程を作ります。","船 水中 揺れ stereo vibrato",86,Speed(14),Amount("深さ",44)),
        new("spinphase","ステレオフェイザー","揺らぎ","左右で逆向きに位相を動かし、広い空間を回転するようなうねりを作ります。","回転 位相 広がり stereo phase",50,Speed(5),Amount("深さ",75)),
        new("vowel","母音モーフ","揺らぎ","「あ・い・う・え・お」の共鳴帯を順番になぞります。シンセに歌うような表情を。","声 フォルマント ボイス vowel morph",80,Speed(8),Amount("共鳴",75)),

        new("diode","ダイオードドライブ","歪み","正負の飽和の差を調整し、偶数倍音の豊かな歪みを作ります。直流成分は取り除きます。","非対称 偶数倍音 diode drive",75,Amount("入力",45),Amount("非対称",58)),
        new("sinefold","サインシェイパー","歪み","波形を正弦曲線で折り返します。入力を上げるとベルのような倍音が増えます。","金属 折り返し FM sine shaper",65,Amount("変形",48),Amount("明るさ",52)),
        new("slew","スルーリミッター","歪み","波形が上がる速さと下がる速さに制限をかけ、鋭い高域を丸めます。","なまり アナログ 波形 slew",100,Amount("上り制限",74),Amount("下り制限",62)),
        new("sampler","旧式サンプラー","歪み","低いサンプルレートで音を保持し、再生フィルターで粗さを調節します。","レトロ 間引き PCM sampler",90,new("周波数",800,24000,8500," Hz"),Amount("丸み",50))
    ];
    public static FxDsp? Make(string id)=>id switch{
        "dualtime" or "duckecho" or "cloud" or "ascend" or "descend"=>new EchoBankFx(id),
        "hp24" or "windoweq" or "humfilter" or "clarity" or "smile"=>new FilterBankFx(id),
        "upward" or "sustain" or "dynbass" or "softgate"=>new EnvelopeFx(id),
        "microshift" or "twovoice" or "octstack" or "trill"=>new LayersFx(id),
        "crossfeed" or "splitpan" or "driftpan" or "sideair"=>new FieldFx(id),
        "stepwah" or "seasick" or "spinphase" or "vowel"=>new MotionFx(id),
        "diode" or "sinefold" or "slew" or "sampler"=>new ShapeFx(id),
        _=>null
    };
}

// Maintain separate histories for each channel. On a timing change, crossfade
// between two fixed taps instead of pitching the delay contents up or down.
sealed class EchoBankFx(string id):FxDsp
{
    readonly DelayLine left=new(Rate+2),right=new(Rate+2);
    readonly Shifter? upL=id is "ascend" or "descend"?new():null,upR=id is "ascend" or "descend"?new():null;
    readonly Diffuser[] space=id=="cloud"?[new(419,.64),new(877,.68),new(1129,.58),new(463,.64),new(811,.68),new(1231,.58)]:[];
    int from,to,target;
    double blend,feedback,env,amount,lpL,lpR,damping;
    public override void Configure(double a,double b)
    {
        target=(int)Round(Rate*.001*a);
        if(to==0)to=from=target;
        amount=b*.01;feedback=id=="duckecho"?.48:upL!=null?.52:amount;
        damping=id=="descend"?.24:id=="cloud"?.35:.73;
        if(upL!=null){double semis=id=="ascend"?b:-b;upL.Set(semis,42);upR!.Set(semis,42);}
    }
    public override void Clear()
    {
        left.Clear();right.Clear();upL?.Clear();upR?.Clear();foreach(var d in space)d.Clear();
        blend=env=lpL=lpR=0;to=from=target;
    }
    int Tap(int n)=>id=="dualtime"?n*3/4-1:n-1;
    public override void Run(double l,double r,out double x,out double y)
    {
        if(to==from&&target!=to){to=target;blend=0;}
        x=left.Read(Tap(to));y=right.Read(to-1);
        if(to!=from){
            x=x*blend+(1-blend)*left.Read(Tap(from));y=y*blend+(1-blend)*right.Read(from-1);
            if((blend+=125d/Rate)>=1)from=to;
        }
        if(upL!=null){x=upL.Run(x);y=upR!.Run(y);}
        if(space.Length>0){
            for(int i=0;i<3;i++){x=space[i].Run(x);y=space[i+3].Run(y);}
            (x,y)=(.88*x+.12*y,.88*y+.12*x);
        }
        lpL+=damping*(x-lpL);lpR+=damping*(y-lpR);
        left.Write(l+feedback*Tanh(lpL));right.Write(r+feedback*Tanh(lpR));
        if(id=="duckecho"){
            double v=Max(Abs(l),Abs(r));env+=(v>env?.012:.00018)*(v-env);
            double g=1-amount*env/(env+.019);x*=g;y*=g;
        }
    }
}

sealed class FilterBankFx(string id):FxDsp
{
    readonly Biquad[] left=new Biquad[id=="humfilter"?6:2],right=new Biquad[id=="humfilter"?6:2];
    public override void Configure(double a,double b)
    {
        for(int i=0;i<left.Length;i++){
            var c=id switch{
                "hp24"=>Biquad.High(a,i==0?.541:b*.1),
                "windoweq"=>i==0?Biquad.High(a):Biquad.Low(b),
                "humfilter"=>Biquad.Notch(a*(i+1),b),
                "clarity"=>i==0?Biquad.Peak(a,b,.92):Biquad.Peak(Clamp(a/7,200,600),-.64*b,.84),
                _=>i==0?Biquad.Shelf(175,a,false):Biquad.Shelf(5100,b,true)
            };
            left[i]=c.Keep(left[i]);right[i]=c.Keep(right[i]);
        }
    }
    public System.Numerics.Complex Response(System.Numerics.Complex z)
    {
        var h=System.Numerics.Complex.One;foreach(var f in left)h*=f.Response(z);return h;
    }
    public override void Clear(){for(int i=0;i<left.Length;i++){left[i].Reset();right[i].Reset();}}
    public override void Run(double l,double r,out double x,out double y)
    {
        x=l;y=r;for(int i=0;i<left.Length;i++){x=left[i].Run(x);y=right[i].Run(y);}
    }
}

sealed class EnvelopeFx(string id):FxDsp
{
    double level,slow,lpL,lpR,boost,threshold,fall,split,change;
    public override void Clear()=>level=slow=lpL=lpR=change=0;
    public override void Configure(double a,double b)
    {
        threshold=Pow(10,(id=="dynbass"?b:a)*.05);
        boost=id=="upward"?Pow(10,b*.05)-1:id=="sustain"?threshold-1:b*.01;
        split=1-Exp(-Tau*(id=="dynbass"?a:2800)/Rate);
        fall=1-Exp(-1000/(Rate*Max(1,b)));
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double signal=Max(Abs(l),Abs(r));
        if(id is "dynbass" or "softgate"){
            lpL+=split*(l-lpL);lpR+=split*(r-lpR);
            if(id=="dynbass")signal=Max(Abs(lpL),Abs(lpR));
        }
        level+=(signal>level?.037:.0014)*(signal-level);
        double target;
        switch(id){
            case "upward":
                target=Min(boost,Max(0,Sqrt(threshold/(level+.00001))-1))*level/(level+.002);break;
            case "sustain":
                slow+=fall*(level-slow);target=boost*Clamp(slow/(level+.0002),0,1);break;
            case "dynbass":
                target=level>threshold?Pow(threshold/level,.74)-1:0;break;
            default:
                slow+=.005*(Max(Abs(l-lpL),Abs(r-lpR))-slow);
                double brightness=Clamp(slow/(level+.0002)*1.6,0,1);
                target=-boost*brightness*Clamp(1-level/threshold,0,1);break;
        }
        change+=(Abs(target)>Abs(change)?.006:.00054)*(target-change);
        x=l+change*(id=="dynbass"?lpL:l);y=r+change*(id=="dynbass"?lpR:r);
    }
}

sealed class LayersFx(string id):FxDsp
{
    readonly Shifter left=new(),right=new();
    readonly Shifter? downR=id=="octstack"?new():null,upL=id=="octstack"?new():null;
    double phase,speed,low,high;
    public override void Clear(){phase=0;left.Clear();right.Clear();downR?.Clear();upL?.Clear();}
    public override void Configure(double a,double b)
    {
        switch(id){
            case "microshift":left.Set(-a*.01,b);right.Set(a*.01,b);break;
            case "twovoice":left.Set(a,50);right.Set(b,50);break;
            case "octstack":
                low=a*.01;high=b*.01;left.Set(-12,64);right.Set(12,45);downR!.Set(-12,64);upL!.Set(12,45);break;
            default:speed=a*.1/Rate;left.Set(b,27);right.Set(b,27);break;
        }
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(id=="twovoice"){(l,r)=(.7*l+.3*r,.7*r+.3*l);}
        x=left.Run(l);y=right.Run(r);
        if(id=="octstack"){x=x*low+upL!.Run(l)*high;y=y*high+downR!.Run(r)*low;}
        if(id=="trill"){
            phase+=speed;if(phase>=1)phase--;
            double amount=Clamp(.5-3*Sin(phase*Tau),0,1);
            x=l+(x-l)*amount;y=r+(y-r)*amount;
        }
    }
}

sealed class FieldFx(string id):FxDsp
{
    readonly DelayLine left=new(48),right=new(48);
    Biquad side;
    double lpL,lpR,split,amount,speed,phase,prev,next;
    uint seed;
    public override void Configure(double a,double b)
    {
        if(id=="sideair")side=Biquad.Shelf(a,b,true).Keep(side);
        split=1-Exp(-Tau*(id=="crossfeed"?b:a)/Rate);
        amount=(id=="crossfeed"?a:b)*.01;speed=a*.1/Rate;
        if(seed==0)Clear();
    }
    public override void Clear(){
        left.Clear();right.Clear();side.Reset();lpL=lpR=phase=prev=0;next=-.75;seed=77021;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        switch(id){
            case "sideair":
                double mid=(l+r)*.5,diff=side.Run((l-r)*.5);x=mid+diff;y=mid-diff;break;
            case "driftpan":
                phase+=speed;
                if(phase>=1){
                    phase--;prev=next;seed=unchecked(seed*1664525+1013904223);next=seed/2147483648.0-1;
                }
                double pan=amount*(prev+(next-prev)*phase*phase*(3-2*phase));x=l*Sqrt(1-pan);y=r*Sqrt(1+pan);break;
            default:
                lpL+=split*(l-lpL);lpR+=split*(r-lpR);
                if(id=="crossfeed"){
                    left.Write(lpL);right.Write(lpR);
                    x=l+(right.Read(Rate/1800)-lpL)*.5*amount;y=r+(left.Read(Rate/1800)-lpR)*.5*amount;
                }else{
                    x=l+amount*(2*lpL-l);y=r+amount*(r-2*lpR);
                }
                break;
        }
    }
}

sealed class MotionFx(string id):FxDsp
{
    readonly DelayLine? left=id=="seasick"?new(2300):null,right=id=="seasick"?new(2300):null;
    readonly Biquad[] lq=new Biquad[4],rq=new Biquad[4];
    static readonly int[] first=[800,300,370,540,500,800],second=[1200,2270,1220,1890,810,1200],third=[2620,2900,2360,2540,2420,2620];
    double phase,phase2,speed,depth,freq,target;
    uint seed;
    int counter;
    public override void Configure(double a,double b)
    {
        speed=a*.1/Rate;depth=b*.01;if(seed==0)Clear();
    }
    public override void Clear(){
        left?.Clear();right?.Clear();phase=phase2=0;counter=0;freq=target=.26;seed=120734;
        for(int i=0;i<4;i++){lq[i].Reset();rq[i].Reset();}
    }
    // Update smooth coefficients every 16 frames. Keep histories for click-free sweeps.
    void Sweep()
    {
        void Set(int i,Biquad a,Biquad b){lq[i]=a.Keep(lq[i]);rq[i]=b.Keep(rq[i]);}
        if(id=="stepwah"){
            freq+=.08*(target-freq);double hz=900*Pow(2,(freq-.42)*8*depth);
            var q=Biquad.Low(hz,1.8);Set(0,q,q);return;
        }
        if(id=="spinphase"){
            double t=depth*Sin(phase*Tau);
            for(int i=0;i<4;i++){
                double hz=200*Pow(2,i);Set(i,Biquad.AllPass(hz*Pow(2,t*2.4),.75),Biquad.AllPass(hz*Pow(2,-t*2.4),.75));
            }
            return;
        }
        int k=(int)(phase*5);double f=.5-.5*Cos(PI*(phase*5-k));
        void Vowel(int i,int[] hz,double sharpness){
            var q=Biquad.Band(hz[k]+(hz[k+1]-hz[k])*f,sharpness);Set(i,q,q);
        }
        Vowel(0,first,5);Vowel(1,second,8);Vowel(2,third,9);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=speed;
        if(phase>=1){phase--;seed=unchecked(seed*1664525+1013904223);target=seed/4294967296.0;}
        if(id=="seasick"){
            left!.Write(l);right!.Write(r);phase2+=speed*1.415;if(phase2>=1)phase2--;
            double shift=Rate*.003*depth;
            x=left.ReadCubic(3+shift*(1.4+Sin(phase*Tau)+.37*Cos(phase2*Tau)));
            y=right.ReadCubic(3+shift*(1.4+Sin(phase2*Tau)+.37*Cos(phase*Tau)));return;
        }
        if((counter++&15)==0)Sweep();
        if(id=="vowel"){
            double a=lq[0].Run(l)*1.5+lq[1].Run(l)+lq[2].Run(l)*.6;
            double b=rq[0].Run(r)*1.5+rq[1].Run(r)+rq[2].Run(r)*.6;
            x=l+(a-l)*depth;y=r+(b-r)*depth;return;
        }
        x=lq[0].Run(l);y=rq[0].Run(r);
        if(id=="spinphase")for(int i=1;i<4;i++){x=lq[i].Run(x);y=rq[i].Run(y);}
    }
}

sealed class ShapeFx(string id):FxDsp
{
    double gain,offset,bias,coefficient,lpL,lpR,phase,heldL,heldR,up,down;
    public override void Configure(double a,double b)
    {
        switch(id){
            case "diode":
                gain=1+14*a*.01;bias=b*.014;offset=Tanh(bias);coefficient=1-Exp(-Tau*22/Rate);break;
            case "sinefold":
                gain=1+22*a*.01;coefficient=1-Exp(-Tau*(900+155*b)/Rate);break;
            case "slew":up=Pow(10,-a*.032);down=Pow(10,-b*.032);break;
            default:gain=a/Rate;coefficient=1-Exp(-Tau*Min(19000,a*Pow(2,2-b*.04))/Rate);break;
        }
    }
    public override void Clear()=>lpL=lpR=heldL=heldR=phase=0;
    public override void Run(double l,double r,out double x,out double y)
    {
        switch(id){
            case "diode":
                x=(Tanh(l*gain+bias)-offset)*.63;y=(Tanh(r*gain+bias)-offset)*.63;
                lpL+=coefficient*(x-lpL);lpR+=coefficient*(y-lpR);x-=lpL;y-=lpR;return;
            case "slew":
                lpL+=Clamp(l-lpL,-down,up);lpR+=Clamp(r-lpR,-down,up);x=lpL;y=lpR;return;
            case "sinefold":
                heldL=.43*Sin(l*gain);heldR=.43*Sin(r*gain);break;
            default:
                phase+=gain;if(phase>=1){phase--;heldL=l;heldR=r;}break;
        }
        lpL+=coefficient*(heldL-lpL);lpR+=coefficient*(heldR-lpR);x=lpL;y=lpR;
    }
}
