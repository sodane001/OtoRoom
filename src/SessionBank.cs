namespace OtoRoom;

static partial class Patches
{
    // Appended after the 0.0.16 orchestra. The persisted ID is the index
    // in the full bank. Keep construction lazy during metadata lookups.
    internal static class SessionBank
    {
        internal const int Start=352;
        static EnsembleBank.Slot Sound(string category,string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>
            new(new Instrument(name,program,category,tags+" 新楽器 0.0.17",key){Detail=detail},make);
        internal static readonly EnsembleBank.Slot[] All=[
            Sound("鍵盤","サロンピアノ",0,60,"小型 ピアノ ワルツ salon","小ぶりな響板の中域と短めの余韻。細かな和音を刻む伴奏に向きます。",
                ()=>Tweak(Piano(4.22,1.61,.98,.21,2210,2.95,.00063),p=>{p.Spread=.22;p.Release=.087;p.Board=.64;p.Strike=.174;p.Body=[P(168,3.8,2),P(640,2,1.3),P(4400,-4,1)];})),
            Sound("鍵盤","ウナコルダ",0,55,"ピアノ 弱音 ソロ una corda","一本の弦を浅く打つイメージ。静かな立ち上がりから澄んだ基音が伸びます。",
                ()=>Tweak(Piano(8.45,.63,1.35,.08,1060,.6,.00014),p=>{p.Strings=1;p.Board=.2;p.Lowpass=3700;p.Strike=.213;p.Attack=.009;p.Release=.36;})),
            Sound("鍵盤","ピアネット",2,64,"ミニピアノ 古い モノラル pianette","高音の倍音がわずかに伸びた小型ピアノ。短い装飾音がよく通ります。",
                ()=>Tweak(Piano(2.06,1.7,.79,.37,3450,6.8,.0014),p=>{p.Strings=2;p.Spread=.05;p.Stereo=.07;p.HammerDecay=.014;p.Body=[P(390,4.6,2),P(1360,3.1,1.3)];})),
            Sound("鍵盤","スーツケースエレピ",4,55,"EP ジャズ トレモロ suitcase","中低域のふくらみと左右に揺れる余韻。柔らかいコードに向くエレピです。",
                ()=>Tweak(Tine(.83,.44,.13),p=>{p.TremRate=3.57;p.Release=.31;p.Hammer=.092;p.Body=[P(155,4,1.2),P(790,1.8,1),P(3000,-2,.9)];})),
            Sound("鍵盤","ベルタイン",5,60,"EP FM アタック bell tine","強く弾くほど澄んだ打音が飛び出し、遅れて丸い倍音が残ります。",
                ()=>new FmPatch{Ops=[new(1,2,1.31,.18,.86,3.1),new(3,9.97,3.28,.046,.32,.33),new(1.997,4,.31,.48,.33,1.06)],LimitSpectrum=true,Width=3.4,Trem=.09,TremRate=5.1,R=.21}),
            Sound("鍵盤","シアターオルガン",18,55,"劇場 ロータリー organ theatre","低い管と細い高音を重ね、回転感を強くした華やかなオルガン。",
                ()=>Tweak(Organ([7,3,8,5,2,6,3,1,4],.13,.67,.41,.14),p=>{p.RotaryRate=5.42;p.A=.018;p.R=.16;p.Unison=2;p.Spread=5.7;p.Width=.7;})),
            Sound("鍵盤","ポルタティフ",19,67,"中世 小型パイプオルガン 古楽 portative","一列の細い笛をふいごで鳴らす素朴な音色。単旋律にも合います。",
                ()=>Tweak(Organ([0,0,8,3,1,0,1,0,0],.025,0),p=>{p.Noise=.073;p.NoiseHz=1890;p.A=.042;p.R=.075;p.PitchCents=-18;p.PitchTime=.035;p.Drift=4;})),

            Sound("ギター","ボサノバギター",24,52,"ナイロン 指弾き ボサノヴァ bossa","柔らかい指先と低い胴鳴り。短く切った和音にも芯が残ります。",
                ()=>new PluckPatch{Board=.65,Decay=2.86,Damp=.42,Pick=.3,Soft=.56,ExcBright=.25,Pop=.035,PopHz=1400,PostLp=4720,Release=.08,Body=Nylon}),
            Sound("ギター","ジプシージャズギター",25,55,"スチール スイング ピック gypsy jazz","硬いピックが中高域を弾く短いアタック。速いフレーズを際立たせます。",
                ()=>new PluckPatch{Board=.54,Decay=1.92,Damp=.26,Pick=.093,ExcBright=.88,Pop=.14,PopHz=2690,Buzz=.046,PostHp=130,PostLp=7190,Release=.063,Body=[P(270,4.2,1.4),P(1820,4.9,1.1)]}),
            Sound("ギター","ドリームクリーン",27,57,"エレキ 広い 左右 dream pop","ゆっくりうなる二本の弦を広く配置。アルペジオの隙間を余韻でつなぎます。",
                ()=>new PluckPatch{Strings=2,Detune=4.4,Width=.99,Decay=6.33,Damp=.29,Pick=.29,Soft=.51,Drive=.17,ExcBright=.39,Release=.63,PostHp=112,PostLp=6280,Body=[P(375,-2,1.4),P(1800,3.2,1.1)]}),
            Sound("ギター","ガレージリフ",30,45,"エレキ 歪み ロック garage riff","低い弦のざらつきと中域が張り出す短い歪み。リフを前に出します。",
                ()=>new PluckPatch{Strings=2,Detune=8.2,Width=.68,Decay=2.46,Damp=.26,Pick=.13,Drive=2.1,Buzz=.093,Pop=.16,PostHp=81,PostLp=3870,Release=.072,Body=[P(210,3.4,1),P(981,4,1.6),P(2380,2,1.2)]}),
            Sound("ギター","コルドバ・ハーモニクス",31,64,"ナイロン 倍音 ハーモニクス harmonics","低次の倍音だけが長く続き、触れた弦から鐘のような音が浮かびます。",
                ()=>new ModalPatch{Ratios=[1,2.001,3.003,4.01,6.02],Amps=[1,.21,.08,.05,.03],Decays=[3.93,1.26,.49,.16,.12],Hammer=.043,HammerHz=2290,HammerDecay=.006,Board=.38,Release=.39,Body=Nylon}),
            Sound("ギター","テナーウクレレ",24,60,"ハワイ ナイロン ukulele tenor","小さな胴に張った太めの弦。軽快なリズムの下に温かな低音を添えます。",
                ()=>new PluckPatch{Board=.79,Decay=1.79,Damp=.42,Pick=.18,Soft=.33,ExcBright=.56,Pop=.07,PostHp=158,PostLp=6910,Release=.15,Body=[P(323,4.2,2),P(577,3.2,1.6)]}),

            Sound("ベース","サムベース",33,36,"親指 ファンク 指弾き thumb","親指で弾く太い基音と小さな打音。歌の隙間を短い低音で埋めます。",
                ()=>new PluckPatch{Decay=2.03,Damp=.59,Pick=.27,Soft=.54,Pop=.155,PopHz=1160,PostLp=2360,Drive=.36,Release=.061,Body=[P(94,4.3,1.3),P(625,2.5,1.4)]}),
            Sound("ベース","アコースティックベース",32,36,"木製 胴鳴り 弦 acoustic bass","大きな木の胴の余韻が残る、アコースティックな低音弦です。",
                ()=>new PluckPatch{Board=.83,Decay=3.84,Damp=.43,Pick=.23,Soft=.28,Buzz=.032,ExcBright=.4,Pop=.04,PostLp=4200,Release=.2,Body=[P(82,5,2.1),P(150,3.8,1.5),P(436,1.4,2.4)]}),
            Sound("ベース","オクターブピック",34,36,"ピック 8弦 オクターブ eight string","弦を弾く瞬間だけ一段高い倍音が立ち、速い低音の輪郭を補います。",
                ()=>new ModalPatch{Ratios=[1,2,2.009,3.01,4.012,6.019,8.07,11.2],Amps=[1,.35,.58,.17,.39,.18,.1,.07],Decays=[2.2,1.6,.73,.84,.61,.33,.16,.12],Pickup=.7,Hammer=.24,HammerHz=2800,Release=.074,Body=Bass}),
            Sound("ベース","ダブベース",38,36,"サブ 低音 レゲエ dub","わずかな落下感のあとに丸い低音だけが残る、深いベースです。",
                ()=>new AnalogPatch{Oscs=[new(W.Sine),new(W.Tri,1,.3,.53),new(W.Square,2,-1,.17,.37,.083)],Filter=2,Cutoff=198,Res=.8,KeyTrack=.59,EnvOct=1.9,FA=.008,FD=.12,FS=.02,A=.011,D=.37,S=.66,R=.21,Drive=.58,PitchCents=115,PitchTime=.024}),

            Sound("弦楽器","バイオリン・フラジオレット",40,72,"倍音 透明 弓 violin harmonic","軽く触れた弦から出る澄んだ高音。細かな弓の息遣いと浅い揺れを添えます。",
                ()=>Tweak(Bowed(4450,Violin,7,5.6,.18,.21,noise:.061),p=>{p.Oscs=[new(W.Sine),new(W.Tri,2,-1,.26),new(W.Sine,3,0,.08)];p.NoiseHz=5720;p.PitchCents=-6;})),
            Sound("弦楽器","コル・レーニョ",45,55,"弓 木 打撃 col legno","弓の木の部分で弦を打つような乾いた音。短い反復に使えます。",
                ()=>new ModalPatch{Ratios=[1,2,3.01,4.04,5.11,6.22,8.37],Amps=[1,.72,.43,.4,.25,.19,.2],Decays=[.38,.27,.11,.09,.08,.053,.044],Hammer=.84,HammerDecay=.011,HammerHz=3630,Release=.057,Board=.68,Body=Viola}),
            Sound("弦楽器","チェロ・テヌート",42,48,"弦 低音 弓 tenuto","弓圧を保って長く伸びる太いチェロ。中低音の対旋律を支えます。",
                ()=>Tweak(Bowed(2520,Cello,12,4.52,.067,.27,noise:.053),p=>{p.S=.99;p.Drive=.23;p.VibDelay=.31;p.PitchCents=-12;p.Oscs=[new(W.Saw),new(W.Tri,1,-1,.52)];})),
            Sound("弦楽器","コントラバス・セクション",48,36,"低音 弦楽合奏 ダブルベース basses","低い弓の擦れと各奏者のゆらぎが重なる重厚な低弦の合奏。",
                ()=>Tweak(Bowed(1580,Bass,7,4.2,.106,.34,4,8.6,.092),p=>{p.Width=.54;p.NoiseHz=1720;p.Drift=1.8;p.PitchCents=-26;p.PitchTime=.062;})),
            Sound("弦楽器","ハープ・エトゥフェ",46,60,"ハープ 消音 短音 étouffé","手のひらで余韻を切る奏法を模した、歯切れのよいハープ。",
                ()=>new PluckPatch{Board=.68,Decay=.82,Damp=.48,Pick=.16,Soft=.37,ExcBright=.42,Pop=.044,PostLp=5710,Release=.054,Body=[P(145,4,1.1),P(330,2.7,1.2),P(2950,2,1)]}),

            Sound("管楽器","フルート・タンギング",73,72,"木管 短音 息 flute staccato","舌で区切った瞬間の息と短い減衰。繰り返す高音をくっきり聴かせます。",
                ()=>Tweak(Flute(.19,.58,3,.29,.134,17,.014,.043,7280),p=>{p.ChiffDecay=.019;p.D=.124;p.S=.23;p.NoiseHz=1250;})),
            Sound("管楽器","アルトリコーダー",74,65,"縦笛 木管 古楽 alto recorder","低い息の成分と素直な基音がなじむ、落ち着いた笛の音です。",
                ()=>Tweak(Flute(.081,.25,2,.115,.11,6,.037,.088,4180,[P(860,2,1.1),P(2530,-2,2)]),p=>{p.Drift=.75;p.NoiseHz=870;p.VibDelay=.72;})),
            Sound("管楽器","バロックオーボエ",68,62,"木管 ダブルリード 古楽 hautboy","軽い発音と柔らかい鼻音が特徴。細かな装飾音も聞き取りやすい音色です。",
                ()=>Reed([new(W.Saw),new(W.Square,1,.33,.39,.21)],2750,[P(548,2.6,1.1),P(1030,6,2.9),P(2020,3.2,1.8),P(4400,-4,1)],9,.063,.17,13,.035,.116)),
            Sound("管楽器","クラリネット・シャリュモー",71,53,"木管 低音 奇数倍音 chalumeau","厚みのある低音域を想定。奇数倍音を中心にした丸い響きです。",
                ()=>Reed([new(W.Square),new(W.Sine,1,0,.57),new(W.Sine,3,0,.32)],1830,[P(320,3,1.4),P(880,2,1.9),P(1870,-3,1.3)],5,.047,.23,9,.05,.14)),
            Sound("管楽器","サックスセクション",65,57,"ビッグバンド サクソフォン 合奏 sax section","少しずつ音程の違うリードを左右に並べた、厚みのある合奏です。",
                ()=>Tweak(Reed([new(W.Saw),new(W.Square,1,.2,.25,.38)],3210,[P(390,3.1,1.3),P(1040,4.2,2.1),P(2750,3.4,1.7)],14,.075,.54,42,.039,.128),p=>{p.Unison=4;p.Section=true;p.Width=.78;p.Spread=13;p.Drift=2.2;})),
            Sound("管楽器","ハーマンミュート",59,65,"トランペット ジャズ 弱音器 harmon mute","細い金属の共鳴を強調したトランペット。小さなフレーズでもよく通ります。",
                ()=>Tweak(Brass(2260,.83,[P(420,-5,1.5),P(1260,6,3.1),P(2270,6,3.7),P(4020,-4,1.2)],58,.021,.081,.61),p=>{p.VibCents=16;p.PitchTime=.078;p.Noise=.063;})),
            Sound("管楽器","ワーグナーチューバ",60,48,"金管 ホルン 低音 wagner tuba","ホルンの丸みを持つ低い金管。緩やかに開く音が和声を支えます。",
                ()=>Tweak(Brass(710,1.61,[P(175,3.7,1.2),P(438,4.9,1.2),P(1460,-3,2)],32,.096,.29,.51),p=>{p.Oscs=[new(W.Saw),new(W.Tri,1,-1,.74)];p.VibCents=6;p.PitchTime=.102;})),
            Sound("管楽器","ファンファーレ隊",61,60,"トランペット ブラス 華やか fanfare","明るいアタックから素早く落ち着く金管隊。短い和音を重ねると華やかです。",
                ()=>Tweak(Brass(2210,1.96,[P(960,4.2,1.4),P(3400,4.1,1.6)],71,.014,.095,1.1,4,9),p=>{p.Chiff=.12;p.ChiffHz=3200;p.FD=.161;p.FS=.19;p.S=.65;p.D=.17;})),

            Sound("和楽器","箏・爪弾き",107,60,"十三絃 琴 箏 つまびき koto","爪が弦に当たる硬い音と、木の胴からゆっくり広がる響き。",
                ()=>new PluckPatch{Board=.74,Decay=3.88,Damp=.31,Pick=.086,ExcBright=.79,Pop=.235,PopHz=3720,PostLp=7490,Buzz=.024,Release=.41,Body=[P(168,3,1),P(564,3.4,1.2),P(2580,2.3,1.8)]}),
            Sound("和楽器","高麗笛",77,74,"雅楽 横笛 高音 komabue","息の音をまとった高い横笛。やや低い位置から音がすっと立ち上がります。",
                ()=>Tweak(Flute(.24,.47,19,.36,.23,54,.029,.11,7750,[P(1570,3.2,2),P(3190,3.1,2)]),p=>{p.VibRate=6.3;p.PitchTime=.064;p.NoiseHz=1340;p.VibDelay=.17;})),
            Sound("和楽器","鉦鼓",112,67,"雅楽 しょうこ 金属 gong","撥で叩いた瞬間の硬い響きが、細かな金属のうなりに変わります。",
                ()=>new ModalPatch{Ratios=[1,1.021,1.62,2.35,2.41,3.72,5.69,8.29],Amps=[.84,.67,.29,.58,.38,.36,.16,.1],Decays=[1.54,1.32,.84,.69,.57,.29,.21,.11],Hammer=.47,HammerHz=4400,Release=.27,Spread=.46}),
            Sound("民族楽器","リュート",24,55,"古楽 複弦 撥弦 lute","重なり合う複弦と小さな胴鳴り。歯切れのよい分散和音に向きます。",
                ()=>new PluckPatch{Strings=2,Detune=5.9,Width=.32,Board=.65,Decay=1.98,Damp=.38,Pick=.215,Soft=.34,ExcBright=.53,Pop=.068,PostHp=94,PostLp=4600,Release=.17,Body=[P(218,3,1.7),P(430,4.3,1.2),P(1260,1.3,1)]}),
            Sound("民族楽器","ニッケルハルパ",110,60,"スウェーデン 鍵盤 弓 弦 nyckelharpa","硬めの弓の音の後ろで共鳴弦を思わせる細い響きが続きます。",
                ()=>Tweak(Bowed(3120,[P(262,4,2.1),P(612,3.8,1.5),P(1480,4,2.7),P(3630,2,1.4)],5,5,.039,.47,2,3.8,.12),p=>{p.Oscs=[new(W.Saw),new(W.Sine,2,.6,.38),new(W.Sine,3,-2,.14)];p.Chiff=.097;p.Width=.43;})),
            Sound("民族楽器","ネイ",75,62,"中東 縦笛 息 ney","かすれた息が先行し、やや遅れて声のような揺れが生まれる縦笛です。",
                ()=>Tweak(Flute(.41,.58,26,.24,.164,81,.081,.22,4220,[P(765,3.8,2.1),P(2450,2,1)]),p=>{p.VibRate=4.38;p.NoiseHz=840;p.PitchTime=.116;p.VibDelay=.22;})),

            Sound("打楽器","ローズウッドマリンバ",12,60,"木琴 木 管 共鳴 marimba","丸いマレットと共鳴管の低い響き。優しい旋律にも軽い刻みにも使えます。",
                ()=>new ModalPatch{Ratios=[1,4,9.99,17.31,24.04],Amps=[1,.29,.19,.1,.05],Decays=[1.55,.32,.145,.064,.031],Hammer=.16,HammerHz=1290,HammerDecay=.009,Board=.46,Release=.19,Body=[P(273,2.9,1.2)]}),
            Sound("打楽器","チェレスタ・ミスト",8,67,"金属 鍵盤 オルゴール celesta","ベルの打音と微かにうなる長い余韻。高い音を控えめに重ねると効果的です。",
                ()=>new ModalPatch{Ratios=[1,1.003,2.99,5.43,8.11,11.55],Amps=[1,.58,.31,.13,.11,.05],Decays=[2.98,2.4,.58,.23,.16,.09],Hammer=.13,HammerHz=1880,Spread=.7,Release=.34,Board=.21}),
            Sound("打楽器","ヴィブラフォン・スロー",11,60,"鉄琴 モーター ゆらぎ slow vibes","ゆっくり回る共鳴管の揺れが、長い和音の中で左右に動きます。",
                ()=>new ModalPatch{Ratios=[1,3.994,9.93,16.73],Amps=[1,.28,.114,.057],Decays=[5.4,1.14,.46,.19],Trem=.44,TremRate=2.67,AutoPan=true,Hammer=.14,HammerHz=2100,Release=.42,Board=.19}),
            Sound("打楽器","ビン鐘",14,67,"ガラス 短い ボトル bottle","空き瓶を軽く叩いたような細い輪郭と澄んだ響き。跳ねるフレーズに。",
                ()=>new ModalPatch{Ratios=[1,1.71,2.78,4.17,7.54],Amps=[1,.29,.2,.22,.09],Decays=[.91,.32,.126,.069,.042],Hammer=.38,HammerHz=3360,HammerDecay=.008,Release=.13}),
            Sound("打楽器","ブレーキドラム",116,55,"金属 工業 打撃 metal clang","分厚い鉄の塊を打つような鋭いアタックと濁った低い残響です。",
                ()=>new ModalPatch{Ratios=[1,1.27,1.33,1.816,2.59,3.34,4.39,6.56,10.14,14.13],Amps=[.9,.76,.45,.66,.3,.36,.32,.31,.25,.2],Decays=[.95,.74,.61,.49,.39,.33,.26,.24,.14,.096],Hammer=.78,HammerHz=5140,Pickup=.28,Release=.15}),
            Sound("打楽器","スリットドラム",115,55,"木製 民族 ウッドブロック log drum","切れ込みの入った木を叩く中空の響き。低音のリズムにも向きます。",
                ()=>new ModalPatch{Ratios=[1,2.48,3.61,5.86,8.3],Amps=[1,.48,.28,.34,.17],Decays=[.61,.19,.08,.061,.03],Hammer=.49,HammerHz=1540,HammerDecay=.013,Board=.56,Release=.105,Body=[P(212,3.3,1),P(860,3,1.4)]}),

            Sound("パッド","月のコーラス",91,55,"合唱 ウ 声 女性 choir","こもった母音に高い息を重ねた合唱。静かな和声を包む音です。",
                ()=>Tweak(Choir([P(365,0,5.2),P(960,-7,7.1),P(2470,-17,8),P(3700,-20,9)],4,8.8,.57,1.28,8),p=>{p.Noise=.08;p.NoiseHz=4130;p.Width=.92;})),
            Sound("パッド","水面のハーモニクス",88,60,"透明 水滴 倍音 ripple","細かな高い倍音が水滴のように消え、柔らかい波の音が残ります。",
                ()=>Pad([new(W.Sine),new(W.Tri,2,.8,.23),new(W.Sine,4,-4,.44,Decay:.77),new(W.Sine,7,1,.38,Decay:.38)],3300,4,6.1,.115,1.28,env:-.62,lfo:.88,lfoRate:.39)),
            Sound("パッド","深海オルガン",89,48,"深い 低音 パイプ deep","低い管の層がうねり、高い管が遠くで鳴るような奥行きを作ります。",
                ()=>Tweak(Pad([new(W.Sine,.5,0,.66),new(W.Tri),new(W.Sine,3,-2,.33),new(W.Square,4,1,.16)],824,3,6.6,.77,1.65,env:1,lfo:1.37,lfoRate:.19),p=>{p.Rotary=.18;p.RotaryRate=1.36;})),
            Sound("パッド","薄明の弦",92,55,"映画 弦 暗い dawn strings","霞んだ低弦から高い弦へと音の重心が移る、長い和音向けの音色。",
                ()=>Tweak(Pad([new(W.Saw),new(W.Tri,.5,0,.7),new(W.Saw,2,-2,.45)],532,5,16,.68,1.61,env:2.9,lfo:.41,lfoRate:.28),p=>{p.FA=1.62;p.FD=2.3;p.FS=.52;p.Noise=.042;p.NoiseHz=2870;p.Body=Viola;})),
            Sound("パッド","木霊の笛",94,60,"笛 息 森 ethnic flute","遠くの笛が折り重なるように、微妙な揺れと息が広がるパッドです。",
                ()=>Tweak(Flute(.21,.075,9,.32,.063,23,.334,1.17,3810),p=>{p.Unison=4;p.Width=.94;p.Spread=9;p.Section=true;p.LfoRate=.49;p.LfoOct=.68;p.Drift=3.4;})),
            Sound("パッド","オーロラグラス",99,60,"ガラス 光 幻想 aurora","高い倍音にゆっくり光が移るような音色。曲の終わりに長い余韻が残ります。",
                ()=>Pad([new(W.Sine),new(W.Tri,2,-1,.24),new(W.Sine,3,4,.38),new(W.Sine,5,-2,.26),new(W.Sine,8,0,.21)],1630,5,10,.46,1.89,res:1.6,env:1.66,lfo:1.25,lfoRate:.23))
        ];
        internal static SoundPatch Create(int i)
        {
            var voice=All[i].Make();
            if(i<Trims.Length)voice.Gain*=Trims[i];
            return voice;
        }
        // Stereo phrase measurements keep peaks below the output ceiling.
        static readonly double[] Trims=[
            1.219,0.782,1.404,0.786,0.853,1.035,0.844,2.145,5.303,2.021,2.099,1.103,
            3.784,2.309,4.126,1.040,1.100,0.834,1.500,0.733,0.668,5.735,1.579,0.790,
            0.934,0.689,0.677,0.744,0.790,0.719,4.858,0.654,0.958,3.631,0.766,0.882,
            0.895,0.891,0.746,1.026,1.247,1.255,1.160,0.867,1.220,0.966,0.652,0.841
        ];
    }
}
