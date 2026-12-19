namespace OtoRoom;

// Synthesis settings for each entry of Instruments.All, in the same order.
static class Patches
{
    static (double,double,double) P(double hz,double db,double q)=>(hz,db,q);

    static ModalPatch Piano(double decay=6,double bright=2.2,double rolloff=.95,double hammer=.22,double hammerHz=1900,double detune=1.4,double b=.00038,double gain=1)=>new()
    {
        B=b,Count=48,Rolloff=rolloff,Strike=1/7.3,Decay=decay,DecayPow=.75,KeyDecay=.8,Bright=bright,
        Strings=2,Detune=detune,Second=3.4,SecondLevel=.75,Hammer=hammer,HammerHz=hammerHz,HammerDecay=.007,
        Release=.11,Spread=.5,Stereo=.6,Board=.3,Body=[P(95,2.5,1.1),P(230,1.5,1.3),P(3200,-1.5,.8)],Gain=gain
    };
    static ModalPatch Tine(double pickup=.6,double trem=.25,double bell=.22,double gain=1)=>new()
    {
        Ratios=[1,2,3,4,5.4,7.1,9.3],Amps=[1,.42,.14,.07,bell,bell*.6,bell*.25],Decays=[3.6,1.7,1.1,.7,.09,.05,.035],
        KeyDecay=.6,Bright=1.7,Pickup=pickup,Trem=trem,TremRate=4.6,AutoPan=true,Hammer=.05,HammerHz=2500,
        Release=.16,Spread=.25,Body=[P(180,2,1)],Gain=gain
    };
    static AnalogPatch Bowed(double cutoff,(double,double,double)[] body,double vib=18,double rate=5.6,double a=.12,double r=.22,int unison=1,double spread=0,double noise=.05,double gain=1)=>new()
    {
        Oscs=[new(W.Saw)],Filter=1,Cutoff=cutoff,KeyTrack=.45,Res=.75,EnvOct=.7,FA=a*1.6,FD=.6,FS=.65,VelOct=1.5,
        A=a,D=1.2,S=.92,R=r,VibRate=rate,VibCents=vib,VibDelay=.22,Noise=noise,NoiseHz=3400,NoiseQ=.6,NoiseSync=.75,
        Unison=unison,Spread=spread,Width=unison>1?.8:.15,Section=true,Body=body,PitchCents=-9,PitchTime=.07,Drift=unison>1?0:2,Gain=gain
    };
    static readonly (double,double,double)[] Violin=[P(290,4,2.2),P(470,3,2.5),P(1100,-2,1.5),P(2700,6,1.4),P(4500,-3,1.2)];
    static readonly (double,double,double)[] Viola=[P(230,4,2),P(400,3,2.4),P(1000,-2,1.5),P(2300,5,1.4),P(4000,-4,1.2)];
    static readonly (double,double,double)[] Cello=[P(105,4,2),P(210,4,2.2),P(600,-2,1.4),P(1500,5,1.4),P(3200,-4,1)];
    static readonly (double,double,double)[] Bass=[P(68,5,2),P(140,3,2),P(500,2,1.5),P(1200,-4,1)];
    static AnalogPatch Brass(double cutoff,double env=1.8,(double,double,double)[]? body=null,double scoop=55,double a=.025,double r=.1,double drive=.8,int unison=1,double spread=0,double gain=1)=>new()
    {
        Oscs=[new(W.Saw)],Filter=2,Cutoff=cutoff,KeyTrack=.75,Res=.8,EnvOct=env,FA=a*1.4,FD=.35,FS=.55,VelOct=1.5,
        A=a,D=.7,S=.9,R=r,PitchCents=-scoop,PitchTime=.035,VibCents=9,VibRate=5.3,VibDelay=.4,Drive=drive,
        Body=body??[P(1200,4,1.3),P(2600,3,1.5)],Noise=.025,NoiseHz=1800,NoiseSync=.6,Section=true,Unison=unison,Spread=spread,Width=unison>1?.7:0,Drift=1.5,Gain=gain
    };
    static AnalogPatch Reed(Osc[] oscs,double cutoff,(double,double,double)[] body,double vib=12,double noise=.04,double drive=0,double scoop=20,double a=.035,double r=.09,double gain=1)=>new()
    {
        Oscs=oscs,Filter=1,Cutoff=cutoff,KeyTrack=.55,Res=.7,EnvOct=.8,FA=.04,FD=.4,FS=.65,VelOct=1.3,
        A=a,D=.8,S=.92,R=r,VibCents=vib,VibRate=5.2,VibDelay=.35,Noise=noise,NoiseHz=2200,NoiseQ=.7,NoiseSync=.5,Drive=drive,
        Body=body,PitchCents=-scoop,PitchTime=.04,Drift=1.5,Gain=gain
    };
    static AnalogPatch Flute(double noise=.12,double chiff=.3,double vib=12,double second=.22,double third=.07,double scoop=0,double a=.05,double r=.1,double cutoff=6000,(double,double,double)[]? body=null,double gain=1)=>new()
    {
        Oscs=[new(W.Sine),new(W.Sine,2,0,second),new(W.Sine,3,0,third),new(W.Sine,4,0,third*.4)],
        Noise=noise,NoiseHz=600,NoiseTrack=1,NoiseQ=1.4,NoiseSync=.35,VelHarm=1.2,Chiff=chiff,ChiffDecay=.035,ChiffHz=2800,
        Filter=1,Cutoff=cutoff,KeyTrack=.2,VelOct=.6,A=a,D=.6,S=.92,R=r,VibCents=vib,VibRate=5,VibDelay=.3,
        PitchCents=-scoop,PitchTime=.08,Body=body??[],Drift=2,Gain=gain
    };
    static AnalogPatch Organ(double[] bars,double click=.2,double rotary=.3,double drive=0,double percussion=0,double gain=1)
    {
        double[] ratios=[.5,1.5,1,2,3,4,5,6,8];
        var oscs=new List<Osc>();
        for(int i=0;i<bars.Length;i++)if(bars[i]>0)oscs.Add(new(W.Sine,ratios[i],i*.6,bars[i]/8));
        if(percussion>0)oscs.Add(new(W.Sine,3,0,percussion,.5,.22));
        return new(){Oscs=[..oscs],Chiff=click,ChiffDecay=.004,ChiffHz=2500,A=.004,D=1,S=1,R=.045,Rotary=rotary,RotaryRate=6.6,Drive=drive,Filter=1,Cutoff=9000,KeyTrack=0,Gain=gain};
    }
    static AnalogPatch Pad(Osc[] oscs,double cutoff,int unison=4,double spread=14,double a=1,double r=1.5,int filter=2,double res=.8,double env=.8,double lfo=0,double lfoRate=.15,double width=.9,double gain=1)=>new()
    {
        Oscs=oscs,Unison=unison,Spread=spread,Width=width,Filter=filter,Cutoff=cutoff,KeyTrack=.35,Res=res,EnvOct=env,FA=a*1.5,FD=2,FS=.6,
        A=a,D=2,S=.9,R=r,LfoOct=lfo,LfoRate=lfoRate,VelOct=.5,Drift=2,Gain=gain
    };
    static AnalogPatch Choir((double,double,double)[] vowel,int unison=5,double spread=12,double a=.45,double r=.7,double vib=14,double gain=1)=>new()
    {
        Oscs=[new(W.Saw),new(W.Square,1,0,.4,.3)],Unison=unison,Spread=spread,Width=.85,Section=true,Formants=true,Body=vowel,
        Noise=.05,NoiseHz=3000,NoiseQ=.5,A=a,D=2,S=.95,R=r,VibCents=vib,VibRate=5.1,VibDelay=.2,Drift=3,Gain=gain
    };
    static readonly (double,double,double)[] Ah=[P(800,0,6),P(1200,-4,8),P(2600,-14,10),P(3300,-18,10)];
    static readonly (double,double,double)[] Oo=[P(330,0,5),P(750,-9,7),P(2400,-22,9)];
    static readonly (double,double,double)[] Male=[P(450,0,6),P(850,-6,7),P(2450,-18,9),P(3000,-22,10)];
    static readonly (double,double,double)[] Female=[P(880,0,6),P(1250,-5,8),P(2850,-14,10),P(3600,-18,10)];
    static readonly (double,double,double)[] Steel=[P(110,5,1.3),P(220,3,1.5),P(2600,3,1.1),P(5200,-3,1)];
    static readonly (double,double,double)[] Nylon=[P(100,5,1.2),P(210,4,1.5),P(1500,-2,1),P(3200,-4,.8)];

    public static readonly SoundPatch[] All=[
        /*0 グランドピアノ*/Piano(),
        /*1 エレピ*/Tine(.5,.22,.18),
        /*2 ナイロンギター*/new PluckPatch{Board=0.3,Decay=2.8,Damp=.4,Pick=.18,ExcBright=.3,Soft=.3,PostLp=5000,Release=.12,Body=Nylon},
        /*3 エレキベース*/new PluckPatch{Decay=3.6,KeyDecay=.35,Damp=.4,Pick=.24,ExcBright=.25,Soft=.7,Release=.07,Body=[P(55,5,.7),P(700,2,1),P(2500,-4,.8)],PostLp=2000,Gain=1.1},
        /*4 ストリングス*/Bowed(2800,[P(300,3,1),P(1000,-1,1),P(2600,3,1.2)],vib:10,rate:5.2,a:.35,r:.55,unison:5,spread:12,noise:.03),
        /*5 ウォームパッド*/Pad([new(W.Saw),new(W.Square,.5,3,.5,.4)],950,unison:3,spread:9,a:1.1,r:1.4,env:1.1),
        /*6 シンセリード*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,7,.7)],Unison=2,Spread=6,Width=.3,Filter=2,Cutoff=2300,KeyTrack=.6,Res=1.5,EnvOct=1.8,FA=.004,FD=.3,FS=.45,VelOct=1,A=.004,D=.5,S=.88,R=.12,VibCents=16,VibRate=5.6,VibDelay=.35,Drive=1.4},
        /*7 ベル*/new ModalPatch{Ratios=[.5,1,1.183,1.506,2,2.514,2.662,3.011,4.166,5.433],Amps=[.5,.8,.55,.35,1,.35,.3,.2,.15,.08],Decays=[9,6,4.5,3.5,4,2.2,2,1.4,.9,.6],KeyDecay=.5,Bright=1.2,Hammer=.12,HammerHz=5000,Release=1.4,Spread=.3,Strings=2,Detune=1.2,Second=1.3},
        /*8 マリンバ*/new ModalPatch{Ratios=[1,3.93,9.2],Amps=[1,.28,.08],Decays=[1.1,.22,.07],KeyDecay=.9,Bright=1.3,Hammer=.18,HammerHz=1200,HammerDecay=.006,Release=.5,Spread=.4,Body=[P(200,1.5,1)]},
        /*9 オルガン*/Organ([8,8,8,0,0,0,0,0,0],click:.18,rotary:.35),
        /*10 フルート*/Flute(),
        /*11 ドラムキット*/new DrumPatch(KitStyle.Acoustic),
        /*12 フェルトピアノ*/Piano(decay:5,bright:.9,rolloff:1.55,hammer:.45,hammerHz:550,detune:1.1,gain:1.1),
        /*13 ブライトピアノ*/Piano(decay:4.6,bright:2.8,rolloff:.62,hammer:.35,hammerHz:3200,detune:1.8),
        /*14 FM エレピ*/new FmPatch{Ops=[new(1,1,1.1,1.1,1,2.6,1.2),new(1,14,2.4,.05,.45,.9,1.5),new(1,1.002,.3,0,.25,4)],A=.002,D=3,S=0,R=.7,Trem=.12,TremRate=4.8,Width=.4},
        /*15 チェンバロ*/new PluckPatch{Board=0.2,Decay=4,Damp=.08,PostLp=7500,Pick=.08,ExcBright=.95,Release=.18,Strings=2,Ratio2=2,Level2=.45,Width=.3,Body=[P(220,4,1.2),P(1200,3,1),P(4200,3,1)]},
        /*16 パイプオルガン*/new AnalogPatch{Oscs=[new(W.Sine,.5,0,.5),new(W.Sine),new(W.Tri,1,1.5,.5),new(W.Sine,2,0,.4),new(W.Sine,3,0,.2),new(W.Sine,4,0,.25),new(W.Square,1,-1.2,.12,.5)],Unison=2,Spread=2.5,Width=.6,Chiff=.18,ChiffDecay=.06,ChiffHz=1800,Noise=.012,NoiseHz=1500,Filter=1,Cutoff=5000,KeyTrack=.3,A=.07,D=1,S=1,R=.32},
        /*17 アコーディオン*/new AnalogPatch{Oscs=[new(W.Square,1,-7,1,.28),new(W.Square,1,7,1,.32),new(W.Saw,2,0,.25)],Width=.3,Filter=1,Cutoff=3400,KeyTrack=.4,Body=[P(1200,5,1.5),P(2800,4,2)],A=.03,D=.6,S=.95,R=.07,Trem=.06,TremRate=4,Noise=.02},
        /*18 スチールギター*/new PluckPatch{Board=0.3,Decay=3.8,Damp=.15,Pick=.13,ExcBright=.6,PostLp=7500,Release=.15,Body=Steel},
        /*19 クリーンギター*/new PluckPatch{Decay=3.4,Damp=.2,Pick=.2,ExcBright=.6,Release=.08,Body=[P(3200,4,2),P(120,2,1)],PostLp=6500},
        /*20 ミュートギター*/new PluckPatch{Decay=.28,KeyDecay=.2,Damp=.42,Pick=.12,ExcBright=.6,Release=.03,Body=[P(250,3,1),P(2400,3,1.5)],PostLp=3600},
        /*21 ドライブギター*/new PluckPatch{Decay=6,Damp=.16,Pick=.12,ExcBright=.7,Release=.1,Drive=7,Body=[P(120,4,1),P(800,-4,1.2)],PostHp=90,PostLp=4600,Gain=.85},
        /*22 ウクレレ*/new PluckPatch{Board=0.25,Decay=1.6,Damp=.3,Pick=.2,ExcBright=.45,PostLp=6000,Soft=.2,Release=.12,Body=[P(320,5,1.5),P(640,3,1.5),P(2500,2,1)]},
        /*23 ウッドベース*/new PluckPatch{Board=0.2,Decay=2.2,KeyDecay=.35,Damp=.45,Pick=.3,ExcBright=.3,Soft=.85,Release=.15,Pop=.2,PopHz=900,PostLp=2500,Body=[P(90,6,1.5),P(180,3,1.5),P(1000,-3,1)],Gain=1.15},
        /*24 スラップベース*/new PluckPatch{Decay=2.8,KeyDecay=.35,Damp=.1,Pick=.07,ExcBright=1,Release=.05,Pop=.45,PopHz=2500,PostLp=6000,Body=[P(70,3,1),P(450,-4,1),P(2500,5,1.2)]},
        /*25 サブベース*/new AnalogPatch{Oscs=[new(W.Sine),new(W.Tri,1,0,.15)],A=.008,D=1,S=1,R=.09,Drive=.6,Gain=1.15},
        /*26 アシッドベース*/new AnalogPatch{Oscs=[new(W.Saw)],Filter=2,Cutoff=260,KeyTrack=.35,Res=7,EnvOct=4,FA=.002,FD=.16,FS=0,VelOct=1.6,A=.002,D=.5,S=.85,R=.05,Drive=2},
        /*27 バイオリン*/Bowed(4600,Violin,vib:22,rate:5.9),
        /*28 チェロ*/Bowed(2600,Cello,vib:18,rate:5.3,a:.14,r:.28),
        /*29 ピチカート*/new PluckPatch{Decay=.7,KeyDecay=.4,Damp=.4,Pick=.3,ExcBright=.3,PostLp=4500,Soft=.45,Release=.2,Body=Violin},
        /*30 ハープ*/new PluckPatch{Board=0.25,Decay=5,KeyDecay=.55,Damp=.35,PostLp=5000,Pick=.45,ExcBright=.4,Soft=.35,Release=3.5,Body=[P(180,3,1),P(900,2,1),P(3500,-3,1)]},
        /*31 琴*/new PluckPatch{Board=0.25,Decay=3.5,Damp=.18,PostLp=6500,Pick=.12,ExcBright=.85,Release=1.6,Slide=-30,SlideTime=.05,Body=[P(300,4,1.2),P(1100,3,1.5),P(3000,2,1)]},
        /*32 三味線*/new PluckPatch{Board=0.15,Decay=1.7,Damp=.14,Pick=.06,ExcBright=.8,Buzz=.2,Pop=.35,PostLp=6000,PopHz=1800,Release=.25,Body=[P(420,5,1.2),P(1800,4,1.5)]},
        /*33 尺八*/Flute(noise:.38,chiff:.4,vib:24,second:.3,third:.12,scoop:40,a:.11,r:.18,cutoff:3200),
        /*34 クラリネット*/Reed([new(W.Square,1,0,1,.5),new(W.Saw,1,0,.12)],2200,[P(1500,3,1.5),P(3000,-3,1)],vib:4,noise:.03),
        /*35 オーボエ*/Reed([new(W.Saw)],5200,[P(1100,8,2.5),P(3000,5,2),P(180,-6,.8)],vib:14),
        /*36 サックス*/Reed([new(W.Saw),new(W.Square,1,3,.4,.42)],2500,[P(550,3,1.5),P(1500,6,1.6),P(3000,3,1.5)],vib:15,noise:.06,drive:1.2,scoop:25),
        /*37 トランペット*/Brass(1450,1.8,scoop:60),
        /*38 ホルン*/Brass(680,.9,[P(380,4,1.5),P(750,3,1.5)],scoop:25,a:.07,r:.22,drive:.3),
        /*39 オカリナ*/Flute(noise:.1,chiff:.22,vib:10,second:.06,third:.02,a:.04,cutoff:4000),
        /*40 オルゴール*/new ModalPatch{Ratios=[1,6.27,17.55],Amps=[1,.3,.08],Decays=[2.6,.35,.1],KeyDecay=.6,Bright=.8,Hammer=.1,HammerHz=6000,HammerDecay=.003,Release=2,Spread=.3},
        /*41 ビブラフォン*/new ModalPatch{Ratios=[1,3.98,9.9],Amps=[1,.12,.04],Decays=[6,.9,.25],KeyDecay=.6,Bright=1.3,Trem=.42,TremRate=5.6,Hammer=.08,HammerHz=2000,Release=.45,Spread=.4},
        /*42 カリンバ*/new ModalPatch{Ratios=[1,5.8,15.2],Amps=[1,.35,.12],Decays=[1.8,.25,.08],KeyDecay=.6,Bright=1.1,Hammer=.2,HammerHz=2500,HammerDecay=.004,Release=1.5,Body=[P(350,3,1.2)]},
        /*43 スチールドラム*/new ModalPatch{Ratios=[1,2.003,3.01,4.02,1.012],Amps=[1,.6,.32,.15,.25],Decays=[1.4,1,.7,.4,1.6],KeyDecay=.5,Bright=1.2,Hammer=.2,HammerHz=1200,Release=.6,Spread=.3},
        /*44 矩形波リード*/new AnalogPatch{Oscs=[new(W.Square)],A=.002,D=1,S=1,R=.03,VibCents=10,VibRate=6,VibDelay=.3,Filter=1,Cutoff=12000,KeyTrack=0},
        /*45 ノコギリ波リード*/new AnalogPatch{Oscs=[new(W.Saw)],Unison=2,Spread=7,Width=.4,Filter=2,Cutoff=4800,KeyTrack=.4,Res=1,EnvOct=1,FD=.3,FS=.6,A=.003,D=.5,S=.95,R=.08,Drive=1},
        /*46 三角波*/new AnalogPatch{Oscs=[new(W.Tri)],A=.003,D=1,S=1,R=.05,VibCents=6,VibRate=5.5,VibDelay=.4},
        /*47 シンセプラック*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,5,.6)],Unison=2,Spread=7,Width=.5,Filter=2,Cutoff=380,KeyTrack=.5,Res=1.5,EnvOct=4,FA=.001,FD=.14,FS=0,VelOct=1,A=.001,D=.35,S=0,R=.25},
        /*48 スーパーソウ*/new AnalogPatch{Oscs=[new(W.Saw)],Unison=7,Spread=28,Width=1,Filter=1,Cutoff=7500,KeyTrack=.2,A=.01,D=1,S=1,R=.3,Gain=1.1},
        /*49 クワイア*/Choir(Ah),
        /*50 グラスパッド*/Pad([new(W.Tri),new(W.Sine,2,0,.45),new(W.Sine,4.01,0,.25,.5,1.8)],9000,unison:3,spread:7,a:.35,r:2,filter:1,env:0),
        /*51 スペースパッド*/Pad([new(W.Saw),new(W.Saw,2,4,.3)],620,unison:4,spread:18,a:1.6,r:2.6,res:1.6,lfo:1.4,lfoRate:.11,width:1),
        /*52 レトロドラム*/new DrumPatch(KitStyle.Chip),
        /*53 ダンスドラム*/new DrumPatch(KitStyle.Dance),
        /*54 ローファイドラム*/new DrumPatch(KitStyle.LoFi),
        /*55 和太鼓セット*/new DrumPatch(KitStyle.Taiko),
        /*56 クラビネット*/new PluckPatch{Decay=1.4,Damp=.06,PostLp=5000,Pick=.05,ExcBright=.95,Release=.025,Drive=.6,Body=[P(160,-6,.8),P(1500,5,1.4)],PostHp=120},
        /*57 チェレスタ*/new ModalPatch{Ratios=[1,4.02,10.1],Amps=[1,.12,.04],Decays=[2.2,.3,.1],KeyDecay=.6,Bright=1,Hammer=.1,HammerHz=4000,HammerDecay=.004,Release=.4,Spread=.3,Body=[P(500,2,1)]},
        /*58 ハーモニカ*/new AnalogPatch{Oscs=[new(W.Square,1,0,1,.25),new(W.Saw,1,4,.3)],Filter=1,Cutoff=3400,KeyTrack=.35,EnvOct=.7,FA=.05,FD=.4,FS=.7,VelOct=1.2,Body=[P(1000,5,1.5),P(2200,4,1.8)],Noise=.05,NoiseHz=2500,A=.03,D=.6,S=.92,R=.08,Trem=.12,TremRate=5.5,Drive=.8,PitchCents=-30,PitchTime=.05},
        /*59 マンドリン*/new PluckPatch{Board=0.25,Decay=1.4,Damp=.13,PostLp=7000,Pick=.1,ExcBright=.8,Release=.1,Strings=2,Detune=2.5,Level2=1,Width=.35,Body=[P(380,4,1.5),P(900,3,1.5),P(3000,3,1.2)]},
        /*60 バンジョー*/new PluckPatch{Board=0.15,Decay=.9,KeyDecay=.3,Damp=.08,Pick=.07,ExcBright=.8,PostLp=7000,Release=.1,Pop=.3,PopHz=3000,Body=[P(520,6,2),P(2500,5,1.4),P(150,-5,.8)]},
        /*61 ジャズギター*/new PluckPatch{Decay=3,Damp=.4,Pick=.3,ExcBright=.4,Soft=.2,Release=.08,Body=[P(150,3,1),P(700,2,1.2)],PostLp=2300},
        /*62 フレットレスベース*/new PluckPatch{Decay=3.2,KeyDecay=.35,Damp=.3,Pick=.22,ExcBright=.5,Soft=.55,Release=.08,Buzz=.06,Slide=-25,SlideTime=.06,VibCents=8,VibRate=5,VibDelay=.4,Body=[P(90,3,1),P(800,3,1.5)],PostLp=3500,Gain=1.1},
        /*63 ピックベース*/new PluckPatch{Decay=3,KeyDecay=.35,Damp=.15,Pick=.08,ExcBright=.9,Release=.05,Drive=.6,Body=[P(100,3,1),P(1200,4,1.5)],PostLp=5000},
        /*64 ビオラ*/Bowed(3600,Viola,vib:19,rate:5.6),
        /*65 コントラバス*/Bowed(1500,Bass,vib:14,rate:4.9,a:.2,r:.3,noise:.04,gain:1.1),
        /*66 トレモロ弦楽合奏*/WithTrem(Bowed(2800,[P(300,3,1),P(2600,3,1.2)],vib:8,a:.15,r:.4,unison:5,spread:12,noise:.05),.55,13),
        /*67 ピッコロ*/Flute(noise:.08,chiff:.25,vib:13,second:.12,third:.03,cutoff:9000),
        /*68 ファゴット*/Reed([new(W.Saw)],1800,[P(440,6,2),P(1200,4,1.8)],vib:8,noise:.03,a:.05,r:.1),
        /*69 トロンボーン*/Brass(880,1.6,[P(500,3,1.3),P(1200,3,1.5)],scoop:45,a:.04,r:.15),
        /*70 チューバ*/Brass(430,1.2,[P(230,3,1.3)],scoop:30,a:.06,r:.2,drive:.5,gain:1.1),
        /*71 ソプラノサックス*/Reed([new(W.Saw),new(W.Square,1,3,.3,.45)],3200,[P(1800,6,1.6),P(3500,3,1.5)],vib:16,noise:.05,drive:.8),
        /*72 シロフォン*/new ModalPatch{Ratios=[1,3.01,6.1],Amps=[1,.4,.12],Decays=[.5,.15,.06],KeyDecay=.8,Bright=1.2,Hammer=.3,HammerHz=3500,HammerDecay=.003,Release=.3,Spread=.4},
        /*73 チューブラーベル*/new ModalPatch{Ratios=[1,2.01,2.76,4.1,5.4],Amps=[1,.5,.35,.25,.15],Decays=[7,4,3.5,2,1.5],KeyDecay=.4,Bright=1,Hammer=.15,HammerHz=5000,HammerDecay=.004,Release=3,Strings=2,Detune=.8,Second=1.2},
        /*74 篠笛*/Flute(noise:.2,chiff:.32,vib:12,second:.18,third:.06,scoop:20,a:.04,cutoff:7000,body:[P(2000,3,1)]),
        /*75 シタール*/new PluckPatch{Board=0.2,Decay=4.5,Damp=.15,Pick=.1,ExcBright=.7,Buzz=.3,PostLp=6500,Release=1,Strings=2,Ratio2=2,Level2=.25,Width=.3,Body=[P(250,3,1),P(1500,4,1.5)]},
        /*76 パルスリード*/new AnalogPatch{Oscs=[new(W.Square,1,0,1,.5)],PwmRate=3,PwmDepth=.7,Filter=1,Cutoff=6000,KeyTrack=.3,A=.003,D=1,S=1,R=.1,VibCents=8,VibRate=5.8,VibDelay=.35},
        /*77 スイープパッド*/Pad([new(W.Saw),new(W.Square,1,5,.5,.45)],320,unison:4,spread:14,a:1,r:2,res:2.6,lfo:3,lfoRate:.12),
        /*78 ブラシドラム*/new DrumPatch(KitStyle.Brush),
        /*79 ラテンパーカッション*/new DrumPatch(KitStyle.Latin),
        /*80 アップライトピアノ*/Piano(decay:4.2,bright:1.8,rolloff:1,hammer:.3,hammerHz:1600,detune:2.4,b:.0006),
        /*81 ホンキートンク*/Piano(decay:4,bright:2,rolloff:.85,hammer:.3,hammerHz:2200,detune:11,b:.0005),
        /*82 リードオルガン*/new AnalogPatch{Oscs=[new(W.Square,1,0,1,.2),new(W.Saw,1,-2,.4)],Filter=1,Cutoff=2800,KeyTrack=.4,Body=[P(1000,3,1.3),P(2100,2,1.5)],A=.08,D=1,S=1,R=.1,Noise=.02,NoiseHz=1800,Trem=.05,TremRate=3.5},
        /*83 バンドネオン*/new AnalogPatch{Oscs=[new(W.Square,1,-3,1,.3),new(W.Square,2,3,.45,.35)],Width=.3,Filter=1,Cutoff=3000,KeyTrack=.4,Body=[P(700,4,1.4),P(2000,4,1.6)],A=.045,D=.6,S=.92,R=.08,Trem=.05,TremRate=3},
        /*84 十二弦ギター*/new PluckPatch{Board=0.3,Decay=3.5,Damp=.13,PostLp=7500,Pick=.13,ExcBright=.8,Release=.15,Strings=2,Ratio2=2,Detune=3,Level2=.6,Width=.4,Body=Steel},
        /*85 ハワイアンギター*/new PluckPatch{Decay=4.5,Damp=.18,Pick=.18,ExcBright=.6,Release=.4,Slide=-120,SlideTime=.09,VibCents=22,VibRate=5.2,VibDelay=.2,Body=[P(140,3,1),P(2800,3,1.5)],PostLp=6000},
        /*86 ファズベース*/new PluckPatch{Decay=3.5,KeyDecay=.35,Damp=.2,Pick=.15,ExcBright=.7,Release=.06,Drive=9,PostLp=2600,Body=[P(100,3,1)],Gain=.8},
        /*87 シンセブラス*/new AnalogPatch{Oscs=[new(W.Saw)],Unison=3,Spread=10,Width=.6,Filter=2,Cutoff=520,KeyTrack=.55,Res=1.1,EnvOct=2.6,FA=.06,FD=.5,FS=.5,VelOct=1,A=.04,D=.6,S=.9,R=.2},
        /*88 チップアルペジオ*/new AnalogPatch{Oscs=[new(W.Square,1,0,1,.25)],Arp=[0,4,7],ArpRate=19,A=.002,D=1,S=1,R=.03,Gain=.9},
        /*89 ガラスの雫*/new FmPatch{Ops=[new(1,2.618,2.8,.11,1,1.2),new(3.01,1,.6,.05,.25,.25)],A=.001,D=1.5,S=0,R=3,PitchCents=-120,PitchTime=.006,Width=.5},
        /*90 二胡*/Bowed(4800,[P(800,5,2),P(2200,5,2),P(250,-4,1)],vib:30,rate:6,a:.1,r:.2,noise:.06),
        /*91 ダルシマー*/new PluckPatch{Board=0.25,Decay=3,Damp=.22,PostLp=7000,Pick=.15,ExcBright=.7,Soft=.3,Release=2,Strings=2,Detune=3,Level2=1,Width=.3,Body=[P(300,3,1),P(1000,2,1)]},
        /*92 パンフルート*/Flute(noise:.26,chiff:.5,vib:8,second:.05,third:.2,a:.05,cutoff:5000),
        /*93 バリトンサックス*/Reed([new(W.Saw),new(W.Square,1,3,.4,.42)],1350,[P(300,4,1.5),P(900,5,1.6)],vib:12,noise:.06,drive:1.5,scoop:25,gain:1.1),
        /*94 笙*/new AnalogPatch{Oscs=[new(W.Square,1,-2,1,.35),new(W.Saw,1,2,.5),new(W.Square,2,0,.3,.3)],Width=.4,Filter=1,Cutoff=4200,KeyTrack=.3,Body=[P(1200,4,1.5),P(2800,3,1.5)],A=.5,D=2,S=1,R=.4,Trem=.04,TremRate=2.2,Noise=.02},
        /*95 風鈴*/new ModalPatch{Ratios=[1,2.32,4.25,6.63],Amps=[1,.5,.3,.15],Decays=[4,2.5,1.5,.9],KeyDecay=.3,Bright=.9,Hammer=.1,HammerHz=7000,HammerDecay=.002,Release=3,Spread=.5,Strings=2,Detune=1.5,Second=1.1},
        /*96 銀河パッド*/Pad([new(W.Saw),new(W.Tri,2,0,.5),new(W.Sine,4,0,.15)],1500,unison:6,spread:22,a:2,r:3,lfo:1.2,lfoRate:.23,width:1),
        /*97 ボイスパッド*/Choir(Oo,unison:4,spread:9,a:.6,r:1),
        /*98 アリーナドラム*/new DrumPatch(KitStyle.Arena),
        /*99 エレクトロキット*/new DrumPatch(KitStyle.Electro),
        // Entries below extend the original bank of 100.
        /*100 ビンテージエレピ*/Tine(1.3,.35,.3,gain:.95),
        /*101 リードエレピ*/new ModalPatch{Ratios=[1,2,3,4,5,6.3],Amps=[1,.55,.35,.18,.1,.08],Decays=[2.4,1.2,.8,.5,.3,.06],KeyDecay=.6,Bright=1.9,Pickup=1,Trem=.3,TremRate=5.6,Hammer=.06,HammerHz=2200,Release=.12,Spread=.2},
        /*102 トイピアノ*/new ModalPatch{Ratios=[1,3.6,9.2,2.01],Amps=[1,.4,.2,.12],Decays=[.9,.3,.1,.4],KeyDecay=.5,Bright=1,Hammer=.35,HammerHz=3000,HammerDecay=.004,Release=.4,Spread=.3},
        /*103 ジャズオルガン*/Organ([8,8,8,0,0,0,0,0,0],click:.25,rotary:.5,drive:.4,percussion:.6),
        /*104 ロックオルガン*/Organ([8,8,8,8,6,6,4,4,8],click:.3,rotary:.7,drive:3,gain:.9),
        /*105 ミュゼット*/new AnalogPatch{Oscs=[new(W.Square,1,-13,1,.28),new(W.Square,1,0,1,.3),new(W.Square,1,13,1,.32)],Width=.5,Filter=1,Cutoff=3400,KeyTrack=.4,Body=[P(1200,5,1.5),P(2800,4,2)],A=.03,D=.6,S=.95,R=.07,Trem=.07,TremRate=4},
        /*106 クラビコード*/new PluckPatch{Decay=1.5,Damp=.2,Pick=.1,ExcBright=.6,Release=.05,Strings=2,Detune=1.5,Level2=1,VibCents=7,VibRate=5,VibDelay=.3,Body=[P(400,3,1.2),P(1600,3,1.5)],Gain=.9},
        /*107 ポリシンセキー*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,6,.6,.4)],Unison=2,Spread=8,Width=.6,Filter=2,Cutoff=850,KeyTrack=.5,Res=1.1,EnvOct=2.6,FA=.002,FD=.45,FS=.3,VelOct=1,A=.002,D=.8,S=.45,R=.3},
        /*108 ローファイキー*/new ModalPatch{Ratios=[1,2,3,4,7.1],Amps=[1,.35,.12,.05,.1],Decays=[2.8,1.3,.9,.6,.05],KeyDecay=.6,Bright=1.3,Pickup=.8,Lowpass=2400,Trem=.18,TremRate=3.8,AutoPan=true,Hammer=.08,HammerHz=1500,Release=.15},
        /*109 パームミュートギター*/new PluckPatch{Decay=.35,KeyDecay=.2,Damp=.3,Pick=.12,ExcBright=.7,Release=.04,Drive=8,Body=[P(110,5,1),P(800,-4,1.2)],PostHp=80,PostLp=4200,Gain=.85},
        /*110 オーバードライブギター*/new PluckPatch{Decay=5,Damp=.18,Pick=.14,ExcBright=.65,Release=.1,Drive=3,Body=[P(130,3,1),P(1800,3,1.2)],PostHp=90,PostLp=5200,Gain=.9},
        /*111 ファンクカッティング*/new PluckPatch{Decay=.6,KeyDecay=.2,Damp=.1,Pick=.1,ExcBright=.9,Release=.02,Body=[P(2000,5,1.6),P(250,-3,1)],PostLp=5500},
        /*112 リゾネーターギター*/new PluckPatch{Board=0.2,Decay=3,Damp=.13,PostLp=7000,Pick=.12,ExcBright=.8,Release=.3,Body=[P(1000,7,4),P(2200,6,4),P(150,-3,1)]},
        /*113 ブズーキ*/new PluckPatch{Board=0.25,Decay=2.5,Damp=.12,PostLp=7000,Pick=.1,ExcBright=.85,Release=.2,Strings=2,Ratio2=2,Level2=.7,Detune=2,Width=.35,Body=[P(400,4,1.4),P(1500,4,1.5)]},
        /*114 ウード*/new PluckPatch{Board=0.3,Decay=1.6,Damp=.3,Pick=.15,ExcBright=.55,Soft=.2,Release=.2,Strings=2,Detune=2,Level2=1,Width=.2,Body=[P(120,5,1.2),P(300,4,1.4),P(2000,-2,1)]},
        /*115 バラライカ*/new PluckPatch{Board=0.25,Decay=1.2,Damp=.13,PostLp=7000,Pick=.1,ExcBright=.85,Release=.15,Body=[P(500,6,2.5),P(1800,3,1.5)]},
        /*116 ギターハーモニクス*/new ModalPatch{Ratios=[1,2,3],Amps=[1,.1,.03],Decays=[2.6,1,.5],KeyDecay=.4,Bright=.5,Hammer=.05,HammerHz=3000,HammerDecay=.003,Release=1.2,Spread=.2},
        /*117 アナログベース*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,.5,0,.6)],Filter=2,Cutoff=240,KeyTrack=.5,Res=1.3,EnvOct=2.2,FA=.002,FD=.22,FS=.3,VelOct=1.2,A=.002,D=.6,S=.9,R=.07,Drive=1.2},
        /*118 リースベース*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,1,17)],Unison=2,Spread=10,Width=.35,Filter=2,Cutoff=650,KeyTrack=.4,Res=1.2,LfoOct=.7,LfoRate=.45,A=.005,D=1,S=1,R=.1,Drive=2},
        /*119 FMベース*/new FmPatch{Ops=[new(1,1,3,.25,1,0,1.2),new(.5,0,0,0,.6,0)],A=.002,D=1.2,S=.6,R=.08},
        /*120 808ベース*/new AnalogPatch{Oscs=[new(W.Sine)],PitchCents=800,PitchTime=.012,A=.001,D=1.4,S=.25,R=.12,Drive=2.4,Gain=1.15},
        /*121 ウォブルベース*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,.5,0,.7)],Filter=2,Cutoff=330,KeyTrack=.3,Res=3,LfoOct=3.2,LfoRate=3,A=.004,D=1,S=1,R=.08,Drive=2},
        /*122 パルスベース*/new AnalogPatch{Oscs=[new(W.Square,1,0,1,.3),new(W.Sine,.5,0,.6)],Filter=2,Cutoff=1100,KeyTrack=.4,EnvOct=1.5,FD=.2,FS=.4,A=.002,D=.5,S=.9,R=.06},
        /*123 室内弦楽*/Bowed(3400,[P(290,4,2),P(2700,4,1.4)],vib:15,rate:5.6,a:.2,r:.35,unison:3,spread:8,noise:.045),
        /*124 スピッカート弦楽*/WithEnv(Bowed(3200,[P(300,3,1),P(2600,4,1.2)],vib:0,a:.008,r:.09,unison:4,spread:10,noise:.08),.12,0),
        /*125 レガート弦楽*/Bowed(1900,[P(280,3,1),P(2400,2,1.2)],vib:9,rate:5,a:.8,r:1.1,unison:5,spread:10,noise:.02),
        /*126 シンセストリングス*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,2,3,.35)],Unison=6,Spread=20,Width=1,Filter=1,Cutoff=3200,KeyTrack=.3,A=.25,D=1,S=1,R=.8,Rotary=.1,RotaryRate=.6,Drift=2},
        /*127 チェロアンサンブル*/Bowed(2200,Cello,vib:12,rate:5.2,a:.25,r:.4,unison:4,spread:9,noise:.03),
        /*128 ハーディガーディ*/WithTrem(Bowed(4200,[P(600,6,2),P(1800,6,2)],vib:6,a:.08,r:.15,noise:.08),.15,18,drive:1.8),
        /*129 ブラスセクション*/Brass(1300,2,scoop:40,unison:4,spread:12),
        /*130 ミュートトランペット*/Brass(3800,1,[P(1600,10,3),P(3500,6,2),P(150,-8,.8)],scoop:30,drive:.4),
        /*131 フリューゲルホルン*/Brass(820,1.2,[P(500,3,1.4),P(1100,2,1.5)],scoop:35,a:.05,r:.15,drive:.2),
        /*132 テナーサックス*/Reed([new(W.Saw),new(W.Square,1,3,.4,.42)],1800,[P(700,5,1.5),P(1600,5,1.6)],vib:14,noise:.08,drive:1.5,scoop:30),
        /*133 リコーダー*/Flute(noise:.05,chiff:.45,vib:4,second:.2,third:.12,a:.03,cutoff:5000),
        /*134 イングリッシュホルン*/Reed([new(W.Saw)],3400,[P(900,8,2.5),P(2300,5,2),P(150,-6,.8)],vib:12),
        /*135 ティンホイッスル*/Flute(noise:.1,chiff:.5,vib:16,second:.2,third:.05,scoop:30,a:.03,cutoff:8000),
        /*136 バグパイプ*/Reed([new(W.Saw),new(W.Square,1,0,.5,.3)],4500,[P(1200,8,2),P(2500,6,2)],vib:0,noise:.03,drive:2,scoop:0,a:.02,r:.05,gain:.9),
        /*137 アルトフルート*/Flute(noise:.16,chiff:.25,vib:11,second:.15,third:.04,a:.07,cutoff:3500),
        /*138 グロッケンシュピール*/new ModalPatch{Ratios=[1,2.76,5.4,8.93],Amps=[1,.25,.1,.05],Decays=[3,1,.5,.25],KeyDecay=.4,Bright=1.1,Hammer=.2,HammerHz=7000,HammerDecay=.002,Release=1.2,Spread=.4},
        /*139 ティンパニ*/new ModalPatch{Ratios=[1,1.5,1.98,2.44,2.94],Amps=[1,.8,.5,.3,.2],Decays=[2.5,1.8,1.2,.8,.5],KeyDecay=.3,Bright=1.4,Hammer=.6,HammerHz=400,HammerDecay=.02,Release=1.5,Body=[P(80,3,1)]},
        /*140 ハンドパン*/new ModalPatch{Ratios=[1,2.005,3.01,.998],Amps=[1,.5,.35,.3],Decays=[3.5,2.5,1.5,4],KeyDecay=.4,Bright=1,Hammer=.22,HammerHz=800,HammerDecay=.006,Release=2.5,Spread=.3},
        /*141 ガムラン*/new ModalPatch{Ratios=[1,2.65,4.8],Amps=[1,.3,.15],Decays=[4,1.2,.6],KeyDecay=.4,Bright=1.2,Strings=2,Detune=9,Second=1.1,Hammer=.2,HammerHz=2500,HammerDecay=.004,Release=1.5,Spread=.3},
        /*142 シンギングボウル*/new ModalPatch{Ratios=[1,2.71,5.15,8.1],Amps=[1,.6,.3,.12],Decays=[12,8,5,2.5],KeyDecay=.3,Bright=.8,Strings=2,Detune=2.5,Second=1.05,Hammer=.06,HammerHz=900,Release=4,Attack=.006},
        /*143 クロタル*/new ModalPatch{Ratios=[1,2.32,4.2],Amps=[1,.3,.15],Decays=[5,3,1.5],KeyDecay=.3,Bright=1,Hammer=.1,HammerHz=8000,HammerDecay=.002,Release=2.5,Spread=.3},
        /*144 琵琶*/new PluckPatch{Board=0.2,Decay=2,Damp=.13,Pick=.1,ExcBright=.75,Buzz=.2,PostLp=6000,Pop=.5,PopHz=1500,Release=.3,Body=[P(200,4,1.2),P(900,4,1.5)]},
        /*145 龍笛*/Flute(noise:.24,chiff:.35,vib:20,second:.25,third:.1,scoop:60,a:.06,cutoff:7500,body:[P(2500,4,1.2)]),
        /*146 胡弓*/Bowed(3800,[P(600,5,2),P(1800,4,2),P(220,-3,1)],vib:26,rate:5.5,a:.1,r:.22,noise:.06),
        /*147 篳篥*/Reed([new(W.Saw),new(W.Square,1,0,.4,.4)],5000,[P(1000,8,2),P(2800,6,2)],vib:0,noise:.05,drive:2,scoop:80,gain:.9),
        /*148 アナログリード*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,-8,.8,.5)],Filter=2,Cutoff=1600,KeyTrack=.7,Res=2,EnvOct=2.2,FA=.003,FD=.25,FS=.5,VelOct=1,A=.003,D=.5,S=.9,R=.1,VibCents=14,VibRate=5.4,VibDelay=.3,Drive=1.6,Drift=3},
        /*149 ソフトリード*/new AnalogPatch{Oscs=[new(W.Sine),new(W.Tri,1,3,.4),new(W.Sine,2,0,.15)],A=.02,D=1,S=1,R=.15,VibCents=14,VibRate=5.2,VibDelay=.3,Noise=.02,NoiseHz=3000},
        /*150 シンクリード*/new AnalogPatch{Oscs=[new(W.Sync,1,0,1,2.6),new(W.Saw,1,5,.3)],Filter=2,Cutoff=5200,KeyTrack=.3,Res=1,A=.003,D=1,S=1,R=.1,VibCents=10,VibRate=5.6,VibDelay=.35,Drive=1},
        /*151 FMリード*/new FmPatch{Ops=[new(1,1,1.6,0,1,0,1),new(2,1,.6,.3,.3,0)],A=.01,D=1,S=1,R=.12,VibCents=14,VibRate=5.5,VibDelay=.3},
        /*152 フューチャーベースコード*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,4,.6,.4)],Unison=5,Spread=22,Width=1,Filter=2,Cutoff=1300,KeyTrack=.4,Res=1.1,EnvOct=2,FA=.005,FD=.35,FS=.45,A=.008,D=.6,S=.7,R=.25},
        /*153 ワウリード*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,0,.5,.5)],Filter=2,Cutoff=900,KeyTrack=.6,Res=3.5,LfoOct=1.6,LfoRate=4,A=.005,D=1,S=1,R=.1,Drive=1.2,VibCents=8,VibDelay=.4},
        /*154 チップベース*/new AnalogPatch{Oscs=[new(W.Tri)],Steps=8,A=.001,D=1,S=1,R=.02,Gain=.95},
        /*155 ブリップ*/new AnalogPatch{Oscs=[new(W.Sine),new(W.Tri,2,0,.2)],PitchCents=1200,PitchTime=.006,A=.001,D=.07,S=0,R=.06},
        /*156 アナログパッド*/Pad([new(W.Saw),new(W.Saw,1,7,.8)],1200,unison:3,spread:12,a:.8,r:1.3,env:1.2),
        /*157 ボウドパッド*/WithBody(Pad([new(W.Saw)],2400,unison:5,spread:14,a:1.4,r:1.8,filter:1,env:.6,lfo:.3,lfoRate:.2),[P(300,3,1),P(2600,4,1.3)]),
        /*158 ダークドローン*/Pad([new(W.Saw),new(W.Sine,.5,0,.8)],300,unison:4,spread:16,a:2.5,r:4,res:1.2,lfo:1,lfoRate:.07),
        /*159 ハローパッド*/WithBody(Pad([new(W.Tri),new(W.Saw,1,0,.35),new(W.Sine,2,0,.3)],4000,unison:3,spread:9,a:1,r:2,filter:1,env:0),[P(500,4,1.5),P(1500,3,1.5)]),
        /*160 ブレスパッド*/new AnalogPatch{Oscs=[new(W.Sine),new(W.Sine,2,0,.2)],Unison=3,Spread=8,Width=.9,Noise=.7,NoiseHz=1800,NoiseQ=.5,Body=[P(700,4,2),P(1800,3,2)],A=1,D=2,S=.9,R=1.6,Drift=2},
        /*161 シマーパッド*/Pad([new(W.Saw),new(W.Sine,2,0,.45),new(W.Sine,4,0,.3)],5200,unison:5,spread:15,a:1,r:2.5,filter:1,env:.4),
        /*162 男声合唱*/Choir(Male,unison:6,spread:10,a:.5,r:.8,vib:10,gain:1.1),
        /*163 女声合唱*/Choir(Female,unison:6,spread:12,a:.45,r:.8,vib:15),
        /*164 ボイスリード*/Choir(Ah,unison:1,spread:0,a:.08,r:.25,vib:32),
        /*165 ライザー*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,1,15)],Unison=4,Spread=20,Width=1,Noise=.6,NoiseToFilter=true,NoiseHz=4000,NoiseQ=.4,Filter=2,Cutoff=200,KeyTrack=0,Res=2,EnvOct=5.5,FA=3,FD=5,FS=1,Rise=700,A=2,D=5,S=1,R=.4,Gain=.9},
        /*166 ダウンリフター*/new AnalogPatch{Oscs=[new(W.Saw)],Unison=3,Spread=20,Width=1,Noise=.6,NoiseToFilter=true,NoiseHz=4000,NoiseQ=.4,Filter=2,Cutoff=9000,KeyTrack=0,Res=1.5,EnvOct=-5,FA=.001,FD=10,FS=0,Rise=-900,A=.01,D=1.4,S=0,R=.5,Gain=.9},
        /*167 インパクト*/new AnalogPatch{Oscs=[new(W.Sine),new(W.Noise,1,0,.6)],PitchCents=2400,PitchTime=.05,Filter=1,Cutoff=3000,KeyTrack=0,EnvOct=1.5,FA=.001,FD=.2,FS=0,A=.001,D=.9,S=0,R=.8,Drive=3},
        /*168 風*/new AnalogPatch{Oscs=[],Noise=1,NoiseToFilter=true,NoiseHz=1200,NoiseQ=.3,Filter=3,Cutoff=900,KeyTrack=.5,Res=4,LfoOct=1.3,LfoRate=.17,A=1,D=2,S=1,R=1.5,Width=1,Drift=0},
        /*169 波の音*/new AnalogPatch{Oscs=[],Noise=1,NoiseToFilter=true,NoiseHz=1500,NoiseQ=.3,Filter=1,Cutoff=1200,KeyTrack=0,LfoOct=1.6,LfoRate=.11,Trem=.85,TremRate=.11,A=1.2,D=2,S=1,R=2},
        /*170 レーザー*/new AnalogPatch{Oscs=[new(W.Square,1,0,1,.5),new(W.Saw,1.01,0,.4)],PitchCents=3000,PitchTime=.06,A=.001,D=.35,S=0,R=.1,Filter=1,Cutoff=7000,KeyTrack=0},
        /*171 スタジオキット*/new DrumPatch(KitStyle.Studio),
        /*172 トラップキット*/new DrumPatch(KitStyle.Trap),
        /*173 ブレイクビーツキット*/new DrumPatch(KitStyle.Breaks),
        /*174 オーケストラ打楽器*/new DrumPatch(KitStyle.Orchestra),
        /*175 ビンテージリズムボックス*/new DrumPatch(KitStyle.Vintage),
        /*176 エレクトリックグランド*/Tweak(Piano(decay:4.5,bright:2.4,rolloff:.8,hammer:.18,hammerHz:2400,detune:2.2,b:.0004),p=>{p.Pickup=.35;p.Board=0;p.Body=[P(250,-3,1),P(1800,3,1)];}),
        /*177 ステージピアノ*/Tweak(Piano(decay:5.2,bright:2.7,rolloff:.75,hammer:.3,hammerHz:2800,detune:1.1),p=>p.Stereo=.75),
        /*178 鍵盤ハーモニカ*/Reed([new(W.Square,1,0,1,.5),new(W.Saw,1,4,.3)],2600,[P(1100,4,1.4),P(2400,3,1.5)],vib:0,noise:.07,scoop:10,a:.02,r:.06),
        /*179 ハーモニウム*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,2,2,.3,.5),new(W.Saw,.5,-3,.4)],Filter=1,Cutoff=2200,KeyTrack=.4,Body=[P(800,3,1.2),P(2000,3,1.5)],Noise=.02,NoiseHz=2000,A=.06,D=1,S=1,R=.12,Trem=.04,TremRate=4.5},
        /*180 サーフギター*/new PluckPatch{Decay=3.6,Damp=.15,Pick=.1,ExcBright=.8,Release=.25,VibCents=12,VibRate=6,VibDelay=.05,Body=[P(1500,4,1.4),P(3200,3,1.5)],PostLp=7000,PostHp=120},
        /*181 三線*/new PluckPatch{Board=.2,Decay=1.4,Damp=.18,Pick=.08,ExcBright=.75,Buzz=.08,Pop=.25,PopHz=1400,PostLp=5500,Release=.2,Body=[P(350,5,1.4),P(1200,3,1.5)]},
        /*182 大正琴*/new PluckPatch{Board=.15,Decay=2.6,Damp=.1,Pick=.08,ExcBright=.9,Strings=2,Detune=4,Level2=.9,Width=.3,Buzz=.05,PostLp=8000,Release=.4,Body=[P(500,4,1.4),P(2500,4,1.5)]},
        /*183 コラ*/new PluckPatch{Board=.3,Decay=3,KeyDecay=.5,Damp=.3,Pick=.3,ExcBright=.5,Soft=.25,Buzz=.04,PostLp=5500,Release=1.2,Body=[P(140,4,1),P(420,3,1.3),P(1600,2,1.5)]},
        /*184 サントゥール*/new PluckPatch{Board=.25,Decay=3.5,Damp=.14,Pick=.12,ExcBright=.85,Soft=.1,Strings=2,Detune=3.5,Level2=1,Width=.35,Pop=.15,PopHz=2500,PostLp=8000,Release=2.5,Body=[P(350,3,1.2),P(1200,3,1.5)]},
        /*185 バラフォン*/new ModalPatch{Ratios=[1,3.9,9.5],Amps=[1,.3,.1],Decays=[.8,.2,.06],KeyDecay=.9,Bright=1.3,Hammer=.25,HammerHz=900,HammerDecay=.006,Pickup=.5,Release=.4,Spread=.4,Body=[P(180,4,1.2),P(380,3,2)]},
        /*186 ハンドベル*/new ModalPatch{Ratios=[1,2.4,3,4.5,5.95],Amps=[1,.3,.32,.12,.08],Decays=[5,2,3,1,.6],KeyDecay=.4,Bright=.8,Strings=2,Detune=.8,Second=1.2,Hammer=.05,HammerHz=3000,HammerDecay=.003,Release=1.5,Spread=.3},
        /*187 ムビラ*/new ModalPatch{Ratios=[1,5.9,12.1],Amps=[1,.25,.08],Decays=[2.2,.4,.12],KeyDecay=.55,Bright=1,Hammer=.12,HammerHz=2200,HammerDecay=.004,Pickup=.7,Release=.6,Spread=.35,Body=[P(250,4,1.5)]},
        /*188 ケーナ*/Flute(noise:.3,chiff:.4,vib:18,second:.22,third:.1,scoop:35,a:.06,cutoff:5500,body:[P(1800,3,1.3)]),
        /*189 バスクラリネット*/Reed([new(W.Square,1,0,1,.5),new(W.Saw,1,0,.15)],1400,[P(500,4,1.3),P(1500,3,1.5)],vib:6,noise:.05,scoop:10,a:.05,r:.12),
        /*190 ホルンセクション*/Brass(700,1.3,[P(400,3,1.3),P(1000,2,1.4)],scoop:30,a:.06,r:.2,drive:.3,unison:4,spread:10),
        /*191 トロンボーンセクション*/Brass(950,2,[P(500,3,1.3),P(1300,4,1.4)],scoop:45,a:.04,r:.15,drive:.8,unison:3,spread:9),
        /*192 ディジュリドゥ*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,0,.5,.3)],Filter=1,Cutoff=500,KeyTrack=0,Res=2.5,LfoOct=1.2,LfoRate=.8,Formants=true,Body=[P(300,0,5),P(1100,-6,7),P(2200,-12,8)],Noise=.03,NoiseHz=700,NoiseQ=1.5,NoiseSync=.7,A=.15,D=1,S=1,R=.3,Drift=4},
        /*193 ファットベース*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,1,-9,.8),new(W.Sine,.5,0,.7)],Filter=2,Cutoff=420,KeyTrack=.5,Res=1.1,EnvOct=2.4,FA=.002,FD=.28,FS=.35,VelOct=1.2,A=.002,D=.8,S=.9,R=.08,Drive=1.8},
        /*194 トランスリード*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,2,4,.3)],Unison=7,Spread=24,Width=.9,Filter=2,Cutoff=3200,KeyTrack=.4,Res=1.2,EnvOct=1.2,FD=.4,FS=.6,A=.004,D=.5,S=.85,R=.25,VibCents=8,VibDelay=.5},
        /*195 プラックベル*/new FmPatch{Ops=[new(1,3.5,2.2,.18,1,1.4),new(2,1,.8,.1,.25,.4)],A=.001,D=1.6,S=0,R=.8,Width=.6},
        /*196 ベルパッド*/new AnalogPatch{Oscs=[new(W.Sine),new(W.Sine,2.76,0,.22,.5,2.5),new(W.Sine,5.4,0,.1,.5,1.2),new(W.Tri,1,6,.5)],Unison=3,Spread=9,Width=.9,Filter=1,Cutoff=6000,KeyTrack=.3,A=.004,D=3,S=.6,R=2.2,Drift=2},
        /*197 PWM パッド*/Tweak(Pad([new(W.Square,1,0,1,.5),new(W.Square,1,5,.8,.5)],1800,unison:3,spread:10,a:.7,r:1.4),p=>{p.PwmRate=.35;p.PwmDepth=.5;}),
        /*198 雨音*/new AnalogPatch{Oscs=[],Noise=1,NoiseToFilter=true,NoiseHz=2600,NoiseQ=.3,Filter=1,Cutoff=5200,KeyTrack=0,Res=.5,LfoOct=.5,LfoRate=.23,Trem=.12,TremRate=7,A=.8,D=2,S=1,R=1.5,Width=1},
        /*199 サイレン*/new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,0,.5,.5)],Filter=1,Cutoff=2500,KeyTrack=0,VibCents=500,VibRate=.45,VibDelay=0,A=.3,D=1,S=1,R=.6},
        ..SynthBank.Entries.Select(e=>e.Patch),
        ..DrumExpansion.All.Select(e=>new DrumPatch(e.Style))
    ];
    // Loudness trims: each audition phrase matches the RMS level of the previous engine (entries 0-99)
    // or the median of its category (later entries), so existing mixes keep their balance.
    static readonly double[] Trim=[
        1.737,1.428,4.731,2.138,1.012,1.660,1.035,0.861,0.624,1.531,1.396,0.741,0.901,2.660,1.012,5.070,
        2.240,0.912,5.957,4.678,7.499,1.995,5.249,1.531,4.169,1.000,0.776,1.012,1.084,3.162,4.265,7.245,
        10.116,1.584,0.945,1.188,1.216,0.891,0.966,1.072,0.732,0.923,0.575,0.891,0.785,0.804,1.244,1.136,
        0.823,2.755,1.161,2.754,0.785,0.767,0.453,0.394,2.661,0.891,0.842,5.957,4.169,4.787,4.365,3.631,
        0.955,1.134,0.955,1.122,1.136,0.795,1.122,1.096,1.012,0.653,1.096,15.488,0.842,1.428,0.576,0.602,
        1.659,1.514,1.202,0.891,6.457,4.955,2.660,1.059,0.955,0.742,1.273,5.188,1.274,1.136,2.318,0.660,
        4.365,2.692,0.507,0.549,1.397,1.697,1.446,1.175,0.966,1.047,8.413,1.288,1.303,3.507,1.758,6.839,
        4.623,6.095,6.309,8.810,0.822,1.023,0.913,1.496,0.676,0.922,1.096,1.161,2.114,2.344,1.906,1.202,
        0.977,0.977,1.259,1.035,1.216,1.303,1.148,1.216,1.244,1.216,0.733,0.624,0.596,0.653,0.562,0.581,
        19.724,1.230,1.012,1.096,0.861,1.699,0.967,1.216,1.334,1.718,1.161,3.467,1.800,1.429,4.518,1.514,
        1.012,1.840,2.852,2.399,6.918,2.188,2.692,1.047,5.013,1.462,1.950,0.880,0.312,0.536,0.306,1.023,
        2.187,2.066,0.684,1.274,4.365,19.054,12.735,11.886,6.918,0.966,0.645,0.822,1.259,0.813,1.047,0.989,
        4.121,0.972,1.514,1.365,1.175,1.012,1.110,3.162,
        // 200–255: leads, basses, plucks, keys, pads, bells/FX, synced patterns
        1.706,1.433,1.729,1.437,1.437,0.859,1.077,1.765,
        1.780,1.319,1.372,2.204,0.883,1.832,2.372,1.186,
        1.752,1.737,1.673,1.698,1.808,1.303,2.492,1.780,
        1.192,1.122,1.349,1.041,1.499,1.454,1.366,1.709,
        1.329,0.862,1.064,1.589,1.003,0.946,1.586,1.159,
        1.232,1.441,1.696,1.764,2.217,1.572,2.406,2.509,
        2.227,2.864,2.310,2.840,3.040,1.957,2.213,1.320,
        // 256–267: match loudness against the same audition bar.
        1.270,.674,.846,.931,1.086,1.310,.814,.470,1.034,.647,1.218,.492
    ];
    static Patches()
    {
        WaveTables.Prepare();
        for(int i=0;i<All.Length&&i<Trim.Length;i++)All[i].Gain*=Trim[i];
    }
    static T Tweak<T>(T p,Action<T> change){change(p);return p;}
    static AnalogPatch WithTrem(AnalogPatch p,double depth,double rate,double drive=0){p.Trem=depth;p.TremRate=rate;if(drive>0)p.Drive=drive;return p;}
    static AnalogPatch WithEnv(AnalogPatch p,double decay,double sustain){p.D=decay;p.S=sustain;return p;}
    static AnalogPatch WithBody(AnalogPatch p,(double,double,double)[] body){p.Body=body;return p;}
}
