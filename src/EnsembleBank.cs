namespace OtoRoom;

static partial class Patches
{
    // IDs 268..351. Factories defer all synthesis initialization until the
    // parent bank is constructed. A menu lookup alone needs only metadata.
    internal static class EnsembleBank
    {
        internal const int Start=268;
        internal sealed record Slot(Instrument Info,Func<SoundPatch> Make);
        static Slot Tone(string category,string name,int program,int key,string tags,string detail,Func<SoundPatch> factory)=>
            new(new Instrument(name,program,category,tags+" 新楽器 0.0.16",key){Detail=detail},factory);
        static Slot Key(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("鍵盤",name,program,key,tags,detail,make);
        static Slot Gtr(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("ギター",name,program,key,tags,detail,make);
        static Slot Low(string name,int program,string tags,string detail,Func<SoundPatch> make)=>Tone("ベース",name,program,36,tags,detail,make);
        static Slot Str(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("弦楽器",name,program,key,tags,detail,make);
        static Slot Air(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("管楽器",name,program,key,tags,detail,make);
        static Slot Wa(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("和楽器",name,program,key,tags,detail,make);
        static Slot Folk(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("民族楽器",name,program,key,tags,detail,make);
        static Slot Hit(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("打楽器",name,program,key,tags,detail,make);
        static Slot Bed(string name,int program,int key,string tags,string detail,Func<SoundPatch> make)=>Tone("パッド",name,program,key,tags,detail,make);

        internal static readonly Slot[] All=[
            // Piano string dispersion, hammer hardness, tine pickups and organ registrations.
            Key("コンサートグランド",0,60,"ピアノ 生音 ホール concert","三本の弦のうなりがゆっくり開く、広い余韻と輪郭のあるピアノ。",
                ()=>Tweak(Piano(8.2,1.75,.89,.24,2450,1.73,.00025),p=>{p.Strings=3;p.Second=1.8;p.Board=.52;p.Release=.18;p.Spread=.72;})),
            Key("夜想ピアノ",0,55,"ピアノ 夜 柔らかい ballad","近くでそっと弾くようなタッチ。中低域を残し高い倍音を抑えます。",
                ()=>Tweak(Piano(7.1,.85,1.42,.24,830,.8,.00022),p=>{p.Lowpass=3200;p.Board=.55;p.Release=.24;p.Attack=.004;})),
            Key("タックピアノ",3,60,"ピアノ 金属 ラグタイム tack","硬い打音の直後に短く明るい弦の響き。跳ねたリズムに向きます。",
                ()=>Tweak(Piano(2.81,1.1,.72,.64,4900,4.4,.00088),p=>{p.Strike=.096;p.HammerDecay=.012;p.Second=1.14;p.Release=.065;})),
            Key("フォルテピアノ",0,60,"古楽 ピアノ 木製 fortepiano","細い弦と小さな響板。高音ほどすばやく減衰する古楽器風の音。",
                ()=>Tweak(Piano(3.2,1.32,1.13,.36,1760,1.5,.00055),p=>{p.Second=1.1;p.KeyDecay=1.3;p.Release=.075;p.Strike=.23;p.Spread=.25;})),
            Key("プリペアドピアノ",2,55,"打撃 現代音楽 ピアノ prepared","弦を押さえた短い低音と、音程から少し外れた金属の余韻が混ざります。",
                ()=>new ModalPatch{Ratios=[1,1.44,1.999,2.18,3.71,5.007,7.92,12.4],Amps=[1,.22,.6,.46,.26,.34,.28,.1],Decays=[.98,.34,.8,.24,.32,.65,.3,.07],Hammer=.52,HammerHz=2980,HammerDecay=.009,Pickup=.27,Release=.11,Board=.32}),
            Key("コーラスエレピ",4,60,"EP 柔らかい ステレオ chorus","左右の金属片がわずかに異なる速さで響く、丸いエレクトリックピアノ。",
                ()=>Tweak(Tine(.32,.16,.12),p=>{p.Strings=2;p.Detune=4.5;p.Second=1.25;p.Stereo=.93;p.TremRate=2.73;p.Release=.24;})),
            Key("グラスエレピ",5,64,"EP 透明 FM glass","速度を上げるとガラスのような高い倍音が強くなる電気ピアノ。",
                ()=>new FmPatch{Ops=[new(1,1,1.17,.32,.84,2.1),new(2,6.99,2.7,.074,.21,.64),new(4.01,1,.34,.33,.13,.55)],LimitSpectrum=true,Width=2,Trem=.07,TremRate=3.4,R=.35}),
            Key("ワウクラビ",7,55,"ファンク 鍵盤 ワウ clavinet","低域から開いてすぐに閉じるフィルターでリズムに抑揚を付けます。",
                ()=>new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,2,1,.54,.18)],A=.001,D=.14,S=.13,R=.055,Filter=2,Cutoff=580,Res=2.4,EnvOct=2.53,FA=.048,FD=.114,FS=.08,KeyTrack=.69,VelOct=1,Chiff=.21,ChiffDecay=.008,Drive=.28}),
            Key("チャペルオルガン",19,55,"教会 パイプオルガン hymn","低い管を薄く加えた柔らかなフルート管。聖歌や静かな間奏に。",
                ()=>Tweak(Organ([3,0,8,4,1,3,0,1,0],.058,0),p=>{p.A=.058;p.R=.38;p.Unison=2;p.Spread=3;p.Width=.76;p.Noise=.023;})),
            Key("トランジスターオルガン",18,60,"60年代 オルガン garage","短い立ち上がりと明るいリード音。和音を細かく刻む奏法に。",
                ()=>new AnalogPatch{Oscs=[new(W.Square,1,0,1,.42),new(W.Square,2,0,.52,.46),new(W.Square,4,1,.25,.33)],VibCents=15,VibRate=6.3,VibDelay=0,A=.003,R=.043,Filter=1,Cutoff=4280,KeyTrack=.16,Drive=.27}),
            Key("ゴスペルオルガン",17,55,"ソウル 回転スピーカー gospel","低いドローバーと強めの回転感。右手のフレーズに打音が乗ります。",
                ()=>Tweak(Organ([8,5,8,6,8,1,0,0,4],.3,.64,.45,.48),p=>{p.RotaryRate=5.7;p.R=.11;})),
            Key("イタリアンアコーディオン",21,60,"リード 蛇腹 タンゴ accordion","広くずらした三枚のリードで、伸ばすほどに揺れがわかる音色です。",
                ()=>Tweak(Reed([new(W.Saw),new(W.Square,2,0,.4,.43)],3500,[P(430,3,1.6),P(1210,5,2),P(2840,1.7,2)],8,.054,.05,7,.037,.14),
                    p=>{p.Unison=3;p.Spread=11.2;p.Width=.65;p.Trem=.12;p.TremRate=4.1;})),

            // String length, pick position, bridge, pickup and cabinet vary independently.
            Gtr("フィンガースタイル",25,52,"アコギ 指弾き folk finger","爪の成分を少しだけ残した指弾き。アルペジオの隣り合う音が自然に重なります。",
                ()=>new PluckPatch{Board=.49,Decay=4.25,Damp=.36,Pick=.23,ExcBright=.46,Soft=.32,PostLp=6800,Release=.32,Pop=.025,Body=Steel}),
            Gtr("フラメンコギター",24,52,"ガット ナイロン スペイン flamenco","ブリッジに近い弾弦位置と弦のざらつき。素早いストロークに。",
                ()=>new PluckPatch{Board=.39,Decay=2.15,Damp=.27,Pick=.113,ExcBright=.79,Soft=.23,Pop=.09,PopHz=3260,Buzz=.032,PostLp=7350,Release=.085,Body=Nylon}),
            Gtr("バリトンギター",27,45,"深い 低音 クリーン baritone","長い弦と低い胴鳴り。ベースとの間を埋める旋律やリフに向きます。",
                ()=>new PluckPatch{Decay=4.61,Damp=.39,Pick=.28,ExcBright=.43,Soft=.45,Drive=.34,PostLp=3690,Release=.17,Body=[P(143,3,1.6),P(297,2,1),P(2100,2,1.9)]}),
            Gtr("セミアコギター",26,55,"ジャズ ソウル 木胴 semi hollow","丸い高音と前に出る中域を合わせたジャズ向けのエレキギター。",
                ()=>new PluckPatch{Board=.29,Decay=3.48,Damp=.48,Pick=.18,ExcBright=.24,Soft=.52,Drive=.39,PostLp=3210,Release=.1,Body=[P(230,4.3,1.3),P(650,2.5,1.6),P(3600,-3,1)]}),
            Gtr("カントリートワング",27,55,"エレキ カントリー twang","鋭いアタックから細く伸びる明るい音。高い弦のフレーズを強調します。",
                ()=>new PluckPatch{Decay=3.9,Damp=.17,Pick=.083,ExcBright=.89,Soft=.06,Drive=.28,Pop=.1,PopHz=3990,PostHp=110,PostLp=7450,Release=.09,Body=[P(2650,5,1.8),P(4400,3,2)]}),
            Gtr("ステレオクリーン",27,55,"エレキ コーラス 透明 clean","左右でわずかに調弦を変えた二本のクリーンギター。広いコードに。",
                ()=>new PluckPatch{Strings=2,Detune=7.8,Width=.94,Decay=4.4,Damp=.25,Pick=.17,ExcBright=.58,Soft=.15,PostHp=95,PostLp=5600,Release=.28,Body=Steel}),
            Gtr("ブルースリード",29,55,"エレキ 歪み ブルース bend","弦を少し下から押し上げ、ロングトーンにゆっくりした揺れを加えます。",
                ()=>new PluckPatch{Decay=5.4,Damp=.18,Pick=.168,ExcBright=.65,Drive=2.64,PostLp=3970,Release=.13,Slide=-52,SlideTime=.09,VibCents=26,VibRate=5.4,VibDelay=.2,Body=[P(800,3.4,1.1)]}),
            Gtr("ダブルトラックリフ",30,48,"ロック エレキ 重い rock","左右に開いた二本の歪んだギター。パワーコードや刻むリフに。",
                ()=>new PluckPatch{Strings=2,Detune=4.7,Width=.91,Decay=2.5,Damp=.17,Pick=.11,ExcBright=.9,Buzz=.1,Drive=4.1,PostHp=85,PostLp=4850,Release=.079,Body=[P(133,4,.8),P(510,-3,1),P(2300,3,1.1)]}),
            Gtr("スライドギター",26,57,"カントリー ブルース slide","なめらかに音程をすくい上げ、金属的な高音が長く響きます。",
                ()=>new PluckPatch{Decay=6.2,Damp=.18,Pick=.19,ExcBright=.69,Drive=.42,Slide=-116,SlideTime=.112,VibCents=18,VibRate=4.6,Release=.31,Body=Steel}),
            Gtr("ギタレレ",24,60,"小型 ナイロン アコースティック guitalele","小さな木の胴と高めの開放弦を意識した、粒立ちの良い短い音。",
                ()=>new PluckPatch{Board=.47,Decay=1.94,Damp=.43,Pick=.238,ExcBright=.44,Soft=.32,Pop=.035,PostLp=5700,Release=.12,Body=[P(224,4,1.7),P(480,2,2.4),P(3200,-2,1.4)]}),

            Low("ロック指弾きベース",33,"指弾き エレキ ロック precision","太い中低域と短い立ち上がり。ギターの多い曲でも音程を追いやすいベース。",
                ()=>new PluckPatch{Decay=3.25,KeyDecay=.32,Damp=.39,Pick=.197,ExcBright=.31,Soft=.48,Drive=.36,Release=.086,PostLp=2680,Body=[P(113,4,1.1),P(480,2.6,1.3)]}),
            Low("ブリッジベース",33,"エレキ ジャズ 硬い bridge","ブリッジ近くを指で弾いたような、鼻にかかる高めの倍音を残します。",
                ()=>new PluckPatch{Decay=3.72,Damp=.26,Pick=.074,ExcBright=.55,Soft=.29,Pop=.06,Drive=.24,PostLp=3750,Release=.06,Body=[P(86,3.2,.77),P(930,4.3,1.4)]}),
            Low("フラットワウンド",33,"ソウル 指弾き ビンテージ flatwound","巻き弦の角を取った低い響き。控えめなアタックで歌を支えます。",
                ()=>new PluckPatch{Decay=2.4,Damp=.63,Pick=.286,ExcBright=.09,Soft=.92,PostLp=1160,Drive=.18,Release=.082,Body=[P(85,5,.9)]}),
            Low("ミュートピックベース",34,"短い ロック パンク pick","低い弦を押さえて短く切ります。速い八分音符でも低音が残りにくい設定。",
                ()=>new PluckPatch{Decay=.84,KeyDecay=.2,Damp=.52,Pick=.13,ExcBright=.55,Pop=.16,PopHz=1860,PostLp=3600,Drive=.38,Release=.044,Body=[P(94,3.2,.93)]}),
            Low("ロカビリーベース",32,"スラップ 木胴 ウッドベース slap","弦を指板に当てた強い打音と、木の箱が鳴る短い余韻を組み合わせます。",
                ()=>new PluckPatch{Board=.52,Decay=1.61,Damp=.49,Pick=.19,ExcBright=.34,Soft=.58,Pop=.225,PopHz=2170,Buzz=.049,Release=.079,PostLp=3980,Body=[P(78,4.7,1),P(216,3,1.3)]}),
            Low("ドライブサブ",38,"シンセ 低音 歪み sub drive","サイン波の安定した基音に飽和した倍音を足し、小さなスピーカーでも輪郭を残します。",
                ()=>new AnalogPatch{Oscs=[new(W.Sine),new(W.Saw,1,.4,.32),new(W.Sine,2,0,.28)],Filter=2,Cutoff=390,KeyTrack=.65,EnvOct=1.13,VelOct=.6,FA=.003,FD=.16,FS=.14,Drive=1.3,A=.004,D=.31,S=.76,R=.16,PitchCents=48,PitchTime=.018}),
            Low("スクエアワウベース",39,"シンセ ファンク ワウ rubber","強い打鍵で共鳴が開いてから基音に戻る、弾力のある短いシンセベース。",
                ()=>new AnalogPatch{Oscs=[new(W.Square,1,0,.83,.28),new(W.Tri,.5,0,.45)],A=.002,D=.32,S=.35,R=.084,Filter=2,Cutoff=520,Res=1.62,EnvOct=2.44,VelOct=1.23,FA=.004,FD=.1,FS=.04,Drive=.66}),
            Low("シネマベース",38,"劇伴 低音 ステレオ drone","低音の芯の上を複数の弦が横切る、長い音価で広がる劇伴向けの音色。",
                ()=>Tweak(Pad([new(W.Tri),new(W.Saw,2,.6,.54),new(W.Sine,1,-2,.83)],670,3,5.8,.082,.48,lfo:.46,lfoRate:.36),p=>{p.Drive=.43;p.S=.87;})),
            // Solo articulations, string sections and chamber instruments.
            Str("バイオリン・ドルチェ",40,67,"独奏 甘い 弓 violin dolce","発音をやや遅くし、弓を返す瞬間の擦れと深めのビブラートを残します。",
                ()=>Tweak(Bowed(2350,Violin,23,5.1,.148,.29,noise:.062),p=>{p.PitchCents=-21;p.PitchTime=.105;p.VibDelay=.34;})),
            Str("バイオリン・スタッカート",40,67,"独奏 短音 弓 staccato","強い弓圧で素早く立ち上がり、手を離すとすぐに止まる歯切れのよい独奏。",
                ()=>Tweak(Bowed(3660,Violin,4,5.6,.013,.054,noise:.105),p=>{p.Chiff=.16;p.ChiffHz=2550;p.D=.093;p.S=.21;p.FD=.09;p.FS=.16;})),
            Str("フィドル",110,64,"アイリッシュ 民謡 fiddle","開放弦を弾くような硬い倍音と軽いしゃくり。軽快な舞曲に合います。",
                ()=>Tweak(Bowed(4110,[P(320,3,2),P(540,4,2),P(1550,2,1.3),P(3330,5,1.9)],8,6.2,.026,.088,noise:.092),
                    p=>{p.PitchCents=-32;p.PitchTime=.039;p.Drive=.26;})),
            Str("ビオラ・カンタービレ",41,57,"弦 中音 深い cantabile","丸い中音のあとから揺れが立ち上がる、歌うようなソロビオラ。",
                ()=>Tweak(Bowed(2090,Viola,25,4.83,.122,.37,noise:.07),p=>{p.Oscs=[new(W.Saw),new(W.Tri,1,.9,.47)];p.VibDelay=.19;})),
            Str("チェロ・ポルタメント",42,48,"低音 滑らか 弦 portamento","弓の動きに合わせて低めの音から滑り込み、音の終わりに余韻を残します。",
                ()=>Tweak(Bowed(1950,Cello,18,4.8,.093,.4,noise:.079),p=>{p.PitchCents=-79;p.PitchTime=.085;p.VibDelay=.44;})),
            Str("チェロ・ピチカート",45,48,"指弾き 弦 弾く cello pizz","太い弦を指で引き、胴の中低域を短く響かせるチェロのピチカート。",
                ()=>new PluckPatch{Board=.6,Decay=1.35,Damp=.57,Pick=.24,ExcBright=.21,Soft=.73,Buzz=.036,Pop=.087,PopHz=1260,Release=.18,PostLp=3800,Body=Cello}),
            Str("弦楽四重奏",48,60,"室内楽 少人数 quartet","弦の重なりを左右に浅く配置。細かな内声まで聞き分けやすい少人数の響き。",
                ()=>Tweak(Bowed(3020,[P(170,2.3,1),P(438,2.9,2),P(2300,2.4,1.4)],11,5.25,.097,.32,4,6.2,.043),
                    p=>{p.Width=.61;p.Drift=1.1;})),
            Str("弱音器付きストリングス",49,55,"映画 弱奏 ミュート sordino","尖った高域を抑え、弱い弓圧で柔らかく膨らむ和音を作ります。",
                ()=>Tweak(Bowed(1130,[P(230,3.4,1.2),P(870,-1.5,1),P(2400,-6,1)],8,5.1,.48,.72,5,9.6,.02),p=>{p.VelOct=.47;p.Width=.96;p.EnvOct=.34;})),
            Str("マルカート弦楽",48,55,"劇伴 強奏 刻み marcato","高い弓圧のアクセントから急に力を抜く、力強い刻み向けの合奏。",
                ()=>Tweak(Bowed(3760,[P(160,4,1.2),P(330,2,1.4),P(2500,5,1.2)],7,5.8,.024,.14,4,10,.12),
                    p=>{p.D=.18;p.S=.51;p.FD=.11;p.FS=.17;p.Chiff=.25;p.ChiffHz=1800;p.NoiseSync=.95;})),
            Str("ケルティックハープ",46,60,"小型ハープ 民族 celtic harp","高い弦ほど短く減衰します。速い分散和音で木の胴の響きがつながります。",
                ()=>new PluckPatch{Board=.58,Decay=4.04,Damp=.35,Pick=.225,ExcBright=.48,Soft=.38,Pop=.052,Release=.68,PostLp=6840,Body=[P(155,3,1.3),P(398,2,1.1),P(3400,-2.1,.9)]}),

            // Wind transients and formants are tuned for each register.
            Air("バスフルート",73,48,"木管 低音 息 bass flute","低い基音に息の成分を多めに混ぜ、落ち着いた長い旋律に向けた音色。",
                ()=>Flute(.24,.37,10,.27,.118,11,.078,.16,3490,[P(185,4,1.2),P(740,2.1,1.5),P(2800,-4,1)])),
            Air("木管フルート",73,64,"木製 古楽 バロック traverso","木の管に息を当てた短い雑音と丸い中域。室内楽の旋律に。",
                ()=>Flute(.15,.21,8,.134,.089,15,.043,.117,4040,[P(450,2,1.8),P(905,3,2),P(2160,-2.1,1.2)])),
            Air("ソプラニーノリコーダー",74,76,"高音 木管 笛 sopranino","強めの息で高い音へ素早く立ち上がる小さい笛。装飾音に向きます。",
                ()=>Flute(.045,.17,3,.078,.19,8,.015,.055,7900,[P(2220,2,1),P(4520,2.7,1.2)])),
            Air("バセットホルン",71,53,"木管 リード 古典 basset","奇数倍音を主体にした、クラリネットより暗く落ち着いた中低域。",
                ()=>Reed([new(W.Square),new(W.Sine,1,0,.62)],1780,[P(260,3,1.1),P(930,2.6,2),P(2750,-4,1.7)],6,.054,.14,18,.061,.164)),
            Air("コントラファゴット",70,36,"ダブルリード 低音 木管 contrabassoon","震えるリードと低い共鳴。低音楽器のフレーズを太く縁取ります。",
                ()=>Reed([new(W.Saw),new(W.Square,1,.8,.62,.26)],1220,[P(128,4.5,1.1),P(442,6,1.6),P(1110,4,2),P(2600,-5,1)],7,.09,.72,32,.073,.176)),
            Air("オーボエ・ダモーレ",68,60,"古楽 木管 ダブルリード oboe d'amore","低めのリードと穏やかなビブラートで、オーボエの鋭さを抑えました。",
                ()=>Reed([new(W.Saw),new(W.Square,1,-2,.45,.2)],2470,[P(520,2,2.4),P(1150,5,2.1),P(1820,4,1.6),P(3250,-3.3,1)],14,.046,.31,16,.067,.144)),
            Air("アルトサックス・ブレス",65,60,"息 ジャズ リード breathy alto","息の音が近くに聞こえるアルト。ゆっくり下から入る音程が特徴です。",
                ()=>Tweak(Reed([new(W.Saw),new(W.Tri,1,3,.67)],2230,[P(390,2.8,1.2),P(840,4.5,1.5),P(2150,4.8,1.9)],21,.135,.38,61,.047,.148),
                    p=>{p.NoiseHz=3380;p.VibDelay=.23;p.PitchTime=.082;p.NoiseSync=.22;})),
            Air("テナーサックス・グロウル",66,55,"ブルース ロック sax growl","リードに荒い息と細かな音量の揺れを加えた力強いテナー。",
                ()=>Tweak(Reed([new(W.Saw),new(W.Square,2,.3,.43,.24)],3240,[P(340,4,1.1),P(1040,4,1.4),P(2550,3.6,1.3)],16,.15,1.21,29,.028,.122),
                    p=>{p.TremRate=31.8;p.Trem=.21;p.NoiseSync=.9;})),
            Air("ピッコロトランペット",56,72,"金管 古楽 高音 piccolo trumpet","すぐに立ち上がる高い倍音で、ファンファーレや対旋律が際立ちます。",
                ()=>Brass(2980,1.33,[P(1880,4,1.3),P(3620,5,1.6)],29,.019,.081,.69)),
            Air("コルネット",56,60,"金管 ブラスバンド cornet","トランペットより丸みのある立ち上がり。小編成の金管の主旋律に。",
                ()=>Brass(1640,1.47,[P(710,3.4,1.5),P(1400,3,1.4),P(2600,-2,1.3)],41,.038,.14,.57)),
            Air("カップミュート",59,62,"金管 ジャズ 弱音器 cup mute","中域を強めて金属の響きを閉じ込めたような、短く切れる音色。",
                ()=>Brass(1270,1.98,[P(464,-4,1.5),P(1280,7,2.7),P(2200,4.3,3),P(3540,-6,1.2)],23,.026,.077,.98)),
            Air("ユーフォニアム",58,48,"吹奏楽 金管 低音 euphonium","低音から中音にかけて太く歌う、柔らかい金管のソロ向け。",
                ()=>Brass(980,1.27,[P(197,4,1.4),P(517,3,1.2),P(1020,2,2),P(2750,-4,1)],63,.069,.21,.45)),
            Air("バストロンボーン",57,43,"金管 低音 重厚 bass trombone","音の頭に金属的なざらつきが出てから、厚い中低域が続きます。",
                ()=>Tweak(Brass(1660,1.83,[P(148,5,1.3),P(527,2.6,1.5),P(1550,4.5,1.3)],69,.048,.13,1.25),p=>{p.Noise=.074;p.FD=.199;p.FS=.34;})),
            Air("シネマティックブラス",61,50,"金管 合奏 ファンファーレ cinema","複数の低い金管を広げた迫力のある和音。長く伸ばすと高域が開きます。",
                ()=>Tweak(Brass(1430,1.72,[P(220,4,1.4),P(870,2,1.5),P(2120,4.2,1.2)],79,.094,.49,1.1,5,10.3),
                    p=>{p.Oscs=[new(W.Saw),new(W.Saw,2,.5,.33)];p.Width=.84;p.FA=.24;p.FS=.82;})),
            // Regional strings and winds, struck idiophones and vocal colours.
            Wa("十七絃",107,46,"箏 琴 低音 邦楽 和風","太い低弦を爪で弾く打音と、木の胴の低い響きを組み合わせます。",
                ()=>new PluckPatch{Board=.57,Decay=3.94,Damp=.31,Pick=.12,ExcBright=.78,Soft=.38,Pop=.16,PopHz=2180,Slide=13,SlideTime=.08,Release=.36,Body=[P(132,3.2,1.5),P(520,3,1),P(2400,2,1.2)]}),
            Wa("津軽三味線",106,55,"バチ 民謡 さわり 和風","太い弦を叩く強いばち音と、短く残るさわりの響き。速い連打にも。",
                ()=>new PluckPatch{Board=.37,Decay=1.74,Damp=.24,Pick=.084,ExcBright=.98,Soft=.29,Pop=.33,PopHz=2760,Buzz=.076,Drive=.41,Release=.1,Body=[P(250,3.4,1.9),P(830,3.8,1.3),P(3450,3.2,1.55)]}),
            Wa("長唄三味線",106,60,"歌舞伎 細棹 和風","細い弦を軽く弾いた高いアタック。短い装飾や唄の合間の一節に。",
                ()=>new PluckPatch{Board=.23,Decay=1.21,Damp=.3,Pick=.107,ExcBright=.85,Soft=.22,Pop=.16,PopHz=4040,Buzz=.053,PostHp=200,Release=.068,Body=[P(448,4,2),P(1470,2.4,1.7),P(3140,2,1.2)]}),
            Wa("能管",77,72,"能楽 横笛 和風 笛","息の鋭い立ち上がりに、不安定に揺れる高い倍音を加えた横笛。",
                ()=>Tweak(Flute(.245,.46,28,.41,.19,64,.037,.122,8620,[P(2330,5,2.2),P(4270,3.2,1.54)]),p=>{p.VibRate=6.4;p.VibDelay=.1;p.Drift=6.7;})),
            Wa("低音尺八",77,50,"竹笛 息 和風 民謡","竹の管の低い響きに、長い息と深い音程の揺れを加えます。",
                ()=>Tweak(Flute(.38,.55,21,.37,.074,74,.074,.31,3740,[P(250,3.6,1.4),P(1390,2.1,2)]),p=>{p.PitchTime=.137;p.VibRate=4.31;p.ChiffDecay=.063;p.Drift=4.7;})),
            Wa("祭り笛",72,74,"祭囃子 横笛 和風 祭り","息を切る短い奏法で、太鼓の高い打音にも埋もれにくい笛の音。",
                ()=>Flute(.11,.31,11,.31,.16,24,.012,.082,8370,[P(1680,2.8,1.9),P(3370,2,1.1)])),
            Wa("明珍火箸",112,74,"風鈴 金属 涼しい 和風","二本の細い鉄が触れ合うような透明な高音。同時に鳴る倍音がゆっくり減衰します。",
                ()=>new ModalPatch{Ratios=[1,2.752,5.409,8.924,13.26],Amps=[1,.35,.29,.17,.06],Decays=[5.2,3.6,2.9,1.8,.74],Hammer=.093,HammerHz=6700,Release=1.41,Strings=2,Detune=2.36,Second=1.32,Stereo=.84,Spread=.48}),
            Wa("寺の鐘",14,43,"梵鐘 鐘 和風 寺院","低くゆっくりうなる金属音。強い打音のあとに長い余韻を残します。",
                ()=>new ModalPatch{Ratios=[.5,1,1.46,1.962,2.31,2.75,3.6,4.24,5.79,7.15],Amps=[.49,1,.47,.65,.28,.34,.31,.17,.18,.11],Decays=[7.2,7,3.7,4.8,2.1,1.7,1.35,1.1,.71,.32],Attack=.008,Hammer=.48,HammerHz=650,HammerDecay=.028,KeyDecay=.2,Strings=2,Detune=3.1,Second=1.16,Release=1.57,Board=.19}),

            Folk("チャランゴ",25,67,"アンデス 複弦 弦楽器 charango","二本ずつ張った高い弦を左右に広げ、細かいストロークで粒を揃えます。",
                ()=>new PluckPatch{Board=.37,Strings=2,Detune=6.2,Width=.59,Decay=2.13,Damp=.27,Pick=.136,ExcBright=.78,Soft=.25,Pop=.098,Release=.114,Body=[P(410,3.4,1.4),P(1150,2.6,1.6)]}),
            Folk("カヌーン",15,60,"中東 箏 弦楽器 qanun","複数の金属弦をはじく明るい音。半音を含む細かな旋律に向きます。",
                ()=>new ModalPatch{Count=32,B=.00023,Rolloff=.88,Strike=.093,Strings=3,Second=1.28,Detune=3.8,Bright=1.1,Decay=3.65,DecayPow=.81,Hammer=.18,HammerHz=3690,Release=.32,Stereo=.72,Board=.42}),
            Folk("グジェン",107,55,"古箏 中国 弦楽器 guzheng","爪でつまんだ直後の鋭い音と、弦を押し込む控えめな音程の変化を表現します。",
                ()=>new PluckPatch{Board=.48,Decay=4.18,Damp=.32,Pick=.147,ExcBright=.72,Soft=.27,Pop=.128,PopHz=3250,Slide=-42,SlideTime=.093,VibCents=16,VibRate=4.93,Release=.51,Body=[P(248,3,1.5),P(1290,2.4,1.2)]}),
            Folk("ドゥドゥク",69,50,"アルメニア ダブルリード duduk","柔らかい息と、低い鼻音のような共鳴を残すダブルリードの音色。",
                ()=>Tweak(Reed([new(W.Saw),new(W.Square,1,.4,.76,.4)],1350,[P(387,3.7,1.3),P(704,6,1.95),P(1800,-3,1.2)],27,.104,.09,48,.091,.23),p=>{p.VibRate=4.4;p.Drift=4;p.NoiseHz=1300;})),
            Folk("バンスリー",75,60,"インド 竹笛 bansuri","息を多めに含んだ竹笛。下から入る長い音に揺れを加えます。",
                ()=>Tweak(Flute(.204,.184,17,.16,.1,86,.068,.167,4180,[P(870,2.5,1.24)]),p=>{p.PitchTime=.114;p.VibRate=4.68;p.Drift=4.5;})),
            Folk("アンデスのサンポーニャ",75,62,"パンパイプ 竹笛 zampoña","複数の竹筒に同時に息を入れたような揺れ。山の広がりを感じる旋律に。",
                ()=>Tweak(Flute(.31,.51,5,.11,.054,31,.053,.14,4240),p=>{p.Unison=3;p.Spread=10;p.Width=.71;p.NoiseTrack=.92;p.ChiffDecay=.047;})),

            Hit("バスマリンバ",12,43,"木琴 低音 鍵盤打楽器 bass marimba","低い木の板と共鳴管の深い基音。キックほど短くない低音のリズムに。",
                ()=>new ModalPatch{Ratios=[1,3.98,9.72,15.9],Amps=[1,.29,.123,.055],Decays=[1.32,.37,.11,.075],Bright=1.45,KeyDecay=.64,Hammer=.218,HammerHz=710,HammerDecay=.008,Board=.21,Release=.48,Body=[P(122,4,1.3)]}),
            Hit("モーターオフ・ビブラフォン",11,60,"鉄琴 マレット ジャズ straight vibes","回転による揺れを止め、和音で真っすぐ伸びる鉄琴の残響を作ります。",
                ()=>new ModalPatch{Ratios=[1,4.014,9.98,16.27],Amps=[1,.255,.125,.063],Decays=[4.6,1.21,.49,.26],Hammer=.09,HammerHz=2880,Spread=.58,Release=.172,Pickup=.105,Strings=2,Detune=.42,Second=1.07}),
            Hit("ガラスマリンバ",10,67,"透明 ガラス 鍵盤打楽器 glass","薄いガラス板に木のばちを当てるような硬質な響き。上に抜ける短い倍音が特徴です。",
                ()=>new ModalPatch{Ratios=[1,2.61,5.38,8.51,13.25],Amps=[1,.42,.184,.117,.081],Decays=[2.26,1.91,.43,.21,.08],Hammer=.177,HammerHz=4200,HammerDecay=.005,Bright=.98,Release=.39,Spread=.65}),
            Hit("バンブーマリンバ",12,60,"竹 木琴 乾いた bamboo","竹の空洞が鳴る乾いた打撃音。軽く転がるような細かな旋律に。",
                ()=>new ModalPatch{Ratios=[1,3.26,6.37,10.12],Amps=[1,.247,.132,.063],Decays=[.63,.13,.084,.055],Hammer=.36,HammerHz=1430,HammerDecay=.008,Release=.115,Board=.32,Body=[P(782,3.9,1.46)]}),
            Hit("アゴゴベル",113,69,"金属 ラテン カーニバル agogo","小ぶりな金属の胴を強くたたく乾いた音。音程を変えた掛け合いに向きます。",
                ()=>new ModalPatch{Ratios=[1,1.515,2.37,3.25,4.46,5.73],Amps=[1,.77,.43,.25,.17,.11],Decays=[.54,.39,.24,.17,.13,.085],Hammer=.37,HammerHz=3210,HammerDecay=.004,Attack=.0007,Release=.16,Pickup=.21}),
            Hit("ゴング",14,48,"銅鑼 金属 劇伴 gong","低い打音から不規則な倍音が広がり、長い時間をかけて消える銅鑼。",
                ()=>new ModalPatch{Ratios=[.61,1,1.36,1.52,1.73,1.91,2.38,2.63,3.28,4.09,5.51,7.87],Amps=[.43,1,.51,.55,.61,.53,.4,.32,.38,.21,.18,.11],Decays=[4,4.2,2.9,2.45,3.3,2.7,2.8,1.9,2.4,2,.94,.84],Attack=.03,Hammer=.35,HammerDecay=.073,HammerHz=1030,Release=.84,Strings=2,Detune=7.41,Second=1.26,Pickup=.13,Stereo=.79}),
            Hit("タン・ドラム",114,57,"スリット 金属 民族 tongue drum","切れ込みのある金属板の低く丸い共鳴。穏やかな反復に向きます。",
                ()=>new ModalPatch{Ratios=[1,2.011,2.993,4.471,6.712],Amps=[1,.57,.29,.084,.038],Decays=[2.31,1.61,.65,.43,.27],Hammer=.136,HammerHz=670,Attack=.0038,Release=.71,Board=.32}),
            Hit("ミュージカルソー",92,67,"ノコギリ 滑らか 弓 singing saw","金属を弓でこするような高い持続音。深いビブラートを伴って滑り込みます。",
                ()=>new AnalogPatch{Oscs=[new(W.Sine),new(W.Sine,2,.2,.129),new(W.Sine,3,1.7,.056)],A=.124,D=.56,S=.93,R=.41,VibCents=41,VibRate=5.62,VibDelay=.113,PitchCents=-83,PitchTime=.127,Drift=4.5,Noise=.024,NoiseHz=4320}),

            Bed("コーラス・イ",54,60,"声 合唱 母音 choir ee","高い位置の共鳴を持つ「イ」の合唱。ストリングスに重ねると上声が浮かびます。",
                ()=>Choir([P(309,0,4.6),P(2290,-6,9),P(3020,-11,10),P(3770,-18,9)],4,9,.26,.62,9)),
            Bed("コーラス・エ",54,60,"声 合唱 母音 choir eh","「エ」を伸ばした中域に芯のある合唱。広い和音でも輪郭が残ります。",
                ()=>Choir([P(523,0,5.7),P(1910,-4.5,8),P(2550,-12,9),P(3540,-18,9)],4,12,.31,.71,12)),
            Bed("ハミング合唱",53,55,"声 ハム 柔らかい humming","口を閉じて歌うように高域を丸めた合唱。静かな歌の下に薄く重ねられます。",
                ()=>Tweak(Choir([P(272,0,4.3),P(880,-12,5.5),P(2200,-28,7)],5,8,.35,.77,8),p=>{p.Noise=.015;p.Oscs=[new(W.Tri),new(W.Saw,1,.2,.28)];})),
            Bed("チャペルクワイア",52,55,"声 教会 聖歌 choir chapel","オクターブ上の声を加え、遅いアタックで合唱が少しずつ重なります。",
                ()=>Tweak(Choir(Ah,6,15,.61,1.27,9),p=>{p.Oscs=[new(W.Saw),new(W.Saw,2,1,.48)];p.Trem=.055;p.TremRate=1.34;})),
            Bed("弓弾きグラス",92,64,"弦 ガラス 持続音 glass arco","細いガラスの響きをこすり続けるような透明なパッド。高音の和音に。",
                ()=>Pad([new(W.Sine),new(W.Sine,2.005,0,.4),new(W.Sine,3.01,0,.14),new(W.Tri,4,-3,.17)],3610,3,5,.48,1.08,lfo:.66,lfoRate:.31)),
            Bed("リードアンサンブル",89,55,"木管 アコーディオン 合奏 reed pad","柔らかなリードの合奏。伸ばすほどフィルターが開き、暖かい倍音が広がります。",
                ()=>Tweak(Pad([new(W.Square,1,0,.91,.41),new(W.Saw,1,1,.37)],1230,4,9,.39,.87,res:1.08,lfo:.41,lfoRate:.22),
                    p=>{p.Body=[P(321,2.2,1.1),P(914,3.2,1.7)];p.Noise=.036;p.NoiseHz=1400;})),
            Bed("弦とハープの余韻",88,60,"弦楽器 ハープ 夢 幻想 harp pad","短く明るい倍音が先に消え、ゆっくりと弦の層が残る幻想的なパッド。",
                ()=>Tweak(Pad([new(W.Tri),new(W.Saw,1,-3,.43),new(W.Sine,2,0,.57,Decay:.62),new(W.Sine,4,3,.31,Decay:.22)],2810,4,10,.044,1.47,env:-.93),p=>{p.FD=.68;p.D=1.7;p.S=.66;})),
            Bed("夜明けのブラスパッド",90,52,"金管 シネマ パッド sunrise","低い弦の上からブラスがゆっくり開くように、長い音で明るさが変わります。",
                ()=>Tweak(Pad([new(W.Saw),new(W.Tri,.5,-2,.52),new(W.Saw,2,2,.23)],745,5,12,.57,1.39,env:2.14,lfo:.38,lfoRate:.16),
                    p=>{p.FA=.91;p.FS=.87;p.Drive=.29;p.Body=[P(655,2.3,1.5),P(1580,2.9,1.4)];}))
        ];
        internal static SoundPatch Create(int index)
        {
            var voice=All[index].Make();
            if(index<Trims.Length)voice.Gain*=Trims[index];
            return voice;
        }
        // Measured with each built-in stereo audition phrase. Keep transient
        // headroom while bringing quiet plucked strings near the older bank.
        static readonly double[] Trims=[
            1.529,1.288,2.506,1.469,2.213,1.227,1.247,2.077,1.820,0.768,1.464,0.906,
            4.966,9.616,2.344,2.339,2.304,3.949,1.939,2.907,3.424,7.745,2.432,2.550,
            1.424,4.093,5.248,1.083,1.208,1.186,0.969,1.746,0.796,1.312,0.990,4.775,
            1.026,1.714,1.147,6.592,1.057,1.020,1.119,0.841,1.687,1.293,1.291,1.007,
            0.866,0.985,0.984,0.972,0.906,0.984,5.000,5.834,5.534,0.993,0.930,0.976,
            0.808,1.105,6.524,1.884,6.060,1.864,1.211,1.093,0.884,0.713,0.989,1.390,
            1.656,0.998,1.179,0.908,1.172,1.474,0.990,2.515,1.109,0.613,1.830,1.104
        ];
    }
}
