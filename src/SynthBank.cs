using static OtoRoom.Shape;
namespace OtoRoom;

// Keep each saved index, synthesis program, audition range and description
// together. Append new entries after these rather than reordering the bank.
internal static class SynthBank
{
    internal const int Start=200;
    internal static bool Contains(int sound)=>sound>=Start&&sound<Start+Entries.Length;
    internal const string Lead="リード",Bass="ベース",Pluck="プラック",Keys="キー・コード",
        Pad="パッド",Bell="ベル・効果音",Steps="アルペジオ・ゲート";
    internal static readonly string[] Roles=[Lead,Bass,Pluck,Keys,Pad,Bell,Steps];
    internal sealed record Preset(Instrument Info,SoundPatch Patch);
    internal static bool Synced(int sound)=>sound>=Start&&sound<Start+Entries.Length&&Entries[sound-Start].Patch is WavePatch{Pulse:not null};
    static Preset Add(string role,string name,int gm,int note,string tags,string description,SoundPatch patch)
    {
        if(patch is FmPatch fm)fm.LimitSpectrum=true;
        string terms=role switch{
            Lead=>"lead 主旋律",Bass=>"bass 低音",Pluck=>"pluck 短音",Keys=>"keys chord 和音",
            Pad=>"pad 持続音",Bell=>"bell fx",_=>"arp sequence テンポ同期 BPM"
        };
        return new(new Instrument(name,gm,"シンセ",tags+" "+terms+" synth 追加シンセ",note){Role=role,Detail=description},patch);
    }

    internal static readonly Preset[] Entries=[
        // 200–207  Leads
        Add(Lead,"モーフリード",81,60,"ウェーブテーブル 変化 WT morph","押し続けると、丸い波形から鋭い倍音へ滑らかに変わります。",
            new WavePatch(Velvet,Needle){Bias=.53,Sweep=.27,Motion=.45,Rate=1.68,Width=.32,Spread=5,Vib=8}),
        Add(Lead,"レーザーリード",84,60,"位相歪み PD 鋭い laser","発音直後に硬い倍音が立ち、すぐに細い芯が残ります。",
            new WavePatch(Reed,Phase){Bias=.18,Sweep=.87,Time=.082,Touch=.59,Motion=.09,Rate=3.3,Vib=16,Attack=.0018,Release=.096}),
        Add(Lead,"リボンリード",80,65,"アナログ ビブラート 滑らか ribbon","少し下から音程が上がる、歌うようなソロ向きの音です。",
            new AnalogPatch{Oscs=[new(W.Tri),new(W.Square,1,3,.32,.36)],Filter=1,Cutoff=2500,KeyTrack=.4,Res=1.2,VelOct=1,A=.024,D=.7,S=.82,R=.25,PitchCents=-162,PitchTime=.047,VibDelay=.13,VibCents=24,VibRate=5.2,Trem=.08,TremRate=5.2}),
        Add(Lead,"ネオンユニゾン",81,60,"アナログ EDM ユニゾン neon","左右に広がるノコギリ波を、短いオクターブ上の音が縁取ります。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,-4,.45,.18),new(W.Saw,2,0,.62,.5,.083)],Unison=5,Spread=17,Width=.88,Filter=2,Cutoff=2800,KeyTrack=.51,Res=1.3,EnvOct=1.9,FD=.15,FS=.16,A=.003,D=.35,S=.74,R=.16,Drive=.62,Drift=2.9}),
        Add(Lead,"トーキングリード",85,57,"ベクトル 母音 フォルマント voice vector","母音に似た響きがゆっくり移る、声のようなリードです。",
            new WavePatch(Vowel,Growl,Organ,Resonance){Bias=.46,Sweep=-.4,Motion=.47,Rate=2.4,Orbit=.64,Attack=.012,Decay=.7,Release=.19,Vib=11}),
        Add(Lead,"パワーフィフス",86,55,"アナログ ロック 5度 power fifth","原音と完全5度を重ねた太い音。単音のリフに向きます。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1.4983,0,.77,.44),new(W.Tri,.5,0,.32)],Unison=2,Spread=4,Width=.61,Drive=2.35,Filter=2,Cutoff=1700,KeyTrack=.62,EnvOct=1.55,FD=.28,FS=.21,A=.003,D=.55,S=.93,R=.135}),
        Add(Lead,"FM ホイッスル",82,72,"FM 笛 澄んだ whistle","息のような短い倍音のあと、澄んだ笛の響きが伸びます。",
            new FmPatch{Ops=[new(1,3,.68,.035,1,0,1.6),new(2,2,.38,.1,.16,.26)],A=.014,D=.8,S=.83,R=.34,PitchCents=-72,PitchTime=.028,VibDelay=.12,VibRate=5.9,VibCents=19,Width=.38}),
        Add(Lead,"フォールドリード",84,60,"ウェーブフォルダー 歪み fold","強く弾くほど波形を折り返したような、ざらついた音になります。",
            new WavePatch(Saw,Fold){Bias=.67,Sweep=.28,Time=.19,Touch=1.08,Motion=.16,Rate=3.7,Width=.21,Spread=10,Attack=.003,Decay=.19,Sustain=.77,Release=.14}),

        // 208–215  Basses
        Add(Bass,"テーブルベース",39,36,"ウェーブテーブル WT 太い growl","低い芯を残して、うなるように倍音が移り変わります。",
            new WavePatch(Organ,Growl){Bias=.52,Sweep=.4,Time=.16,Motion=.42,Rate=2.65,Sub=.46,Attack=.004,Decay=.29,Sustain=.72,Release=.115}),
        Add(Bass,"ラバーベース",38,36,"アナログ 弾む rubber funk","弾んだアタックと素早く閉じるフィルターが特徴です。",
            new AnalogPatch{Oscs=[new(W.Square,1,0,1,.35),new(W.Tri,.5,0,.54)],Filter=2,Cutoff=220,Res=3.25,KeyTrack=.58,EnvOct=3.8,VelOct=2.2,FA=.028,FD=.094,FS=.05,PitchCents=86,PitchTime=.036,A=.0018,D=.14,S=.44,R=.08,Drive=.89}),
        Add(Bass,"ディープサブ",38,36,"サイン波 低域 deep sub","正弦波を中心に、鍵盤を強く弾いたときに倍音が立ちます。",
            new WavePatch(Sine,Velvet){Bias=.18,Sweep=.45,Time=.086,Touch=.42,Motion=0,Attack=.012,Decay=.52,Sustain=.93,Release=.21}),
        Add(Bass,"FM ノックベース",38,36,"FM 硬い アタック knock","高い金属音と丸い低域が一緒に鳴ります。細かいフレーズ向けです。",
            new FmPatch{Ops=[new(1,1,1.95,.069,1,0),new(2,8,3.65,.025,.55,.059,1.5),new(1,2,.37,0,.26,.26)],A=.0014,D=.18,S=.6,R=.094,PitchCents=68,PitchTime=.018,Drive=.44}),
        Add(Bass,"アシッドスライド",39,40,"アナログ レゾナンス テクノ acid slide","下から滑り込む音程と、鋭い共鳴が特徴のベースです。",
            new AnalogPatch{Oscs=[new(W.Square,1,0,1,.31),new(W.Saw,1,-3,.38)],Filter=2,Cutoff=335,Res=5.1,KeyTrack=.55,EnvOct=3.9,FA=.016,FD=.13,FS=.15,VelOct=1.45,A=.002,D=.5,S=.72,R=.085,PitchCents=-310,PitchTime=.049,Drive=1.8}),
        Add(Bass,"デジタルリース",39,36,"ベクトル うねり DnB reese vector","左右で異なる倍音を揺らしながら、低域は中央に保ちます。",
            new WavePatch(Saw,Comb,Hollow,Fold){Bias=.41,Sweep=.17,Motion=.37,Rate=.91,Orbit=.47,Width=.62,Spread=22,Sub=.58,Attack=.011,Sustain=.95,Release=.16}),
        Add(Bass,"ポップコーンベース",38,41,"位相歪み PD 短い コミカル pop","歯切れのよい低音。発音直後だけ硬い倍音が飛び出します。",
            new WavePatch(Sine,Resonance){Bias=.04,Sweep=.96,Time=.048,Touch=.26,Motion=0,Attack=.002,Decay=.116,Sustain=.055,Release=.105}),
        Add(Bass,"ブラスベース",38,36,"アナログ 金管 80年代 brass","少し遅れてフィルターが開く、金管のような厚いベースです。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,1,-7,.66),new(W.Square,2,6,.27,.29)],Filter=2,Cutoff=380,Res=1.08,KeyTrack=.42,EnvOct=2.9,FA=.073,FD=.19,FS=.29,VelOct=1,A=.014,D=.35,S=.81,R=.14,Drive=.7,PitchCents=-37,PitchTime=.06}),

        // 216–223  Plucks
        Add(Pluck,"トランスプラック",98,60,"アナログ トランス EDM trance","厚いユニゾンを素早く絞った音。細かい分散和音に向きます。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,2,0,.4)],Unison=5,Spread=17,Width=.8,Filter=2,Cutoff=420,KeyTrack=.65,Res=1.85,EnvOct=4.1,FA=.001,FD=.095,FS=0,VelOct=1.9,A=.0015,D=.22,S=.03,R=.25}),
        Add(Pluck,"マリンプラック",98,60,"FM 木琴 軽い tropical","木琴のような粒立ちと、短く残るサイン波の余韻です。",
            new FmPatch{Ops=[new(1,4,1.75,.022,1,.45),new(3.994,1,.4,.035,.44,.067),new(1.003,9,1,.015,.23,.11)],A=.002,D=.36,S=.07,R=.38,Width=.7}),
        Add(Pluck,"バブルプラック",98,65,"FM 水滴 可愛い bubble","音程が素早く上昇する、小さな泡のような音です。",
            new FmPatch{Ops=[new(1,2,.88,.062,1,.38),new(2,3,.9,.028,.2,.08)],A=.006,D=.145,S=.01,R=.22,PitchCents=-940,PitchTime=.029}),
        Add(Pluck,"コームプラック",98,60,"ウェーブテーブル WT 透明 comb","間引いた倍音が滑らかに戻る、弦を弾くような音です。",
            new WavePatch(Velvet,Comb){Bias=.12,Sweep=.91,Time=.144,Touch=.44,Motion=.055,Rate=4.6,Width=.35,Spread=5,Attack=.0016,Decay=.26,Sustain=.022,Release=.34}),
        Add(Pluck,"ピクセルプラック",80,60,"チップチューン 8bit レトロ ゲーム pixel","段階的な三角波に細いパルスを重ねたゲーム向けの短音です。",
            new WavePatch(Chip,Needle){Bias=.22,Sweep=.47,Time=.055,Motion=0,Attack=.002,Decay=.137,Sustain=.055,Release=.045}),
        Add(Pluck,"ガラス弦",98,60,"グラニュラー 粒子 硝子 granular","細かく散る高音の粒と、長めの澄んだ響きを重ねます。",
            new GrainPatch(Wire,Chime){Milliseconds=86,Scatter=8,Width=.87,Scan=2.4,Anchor=.58,Intervals=[0,12,0,0],Attack=.003,Decay=.245,Sustain=.015,Release=.74}),
        Add(Pluck,"ドライスタブ",81,55,"アナログ 歯切れ ファンク stab","余韻を切ったパルス波。休符を生かしたコードに向きます。",
            new AnalogPatch{Oscs=[new(W.Square,1,0,1,.21),new(W.Saw,2,-4,.33)],Filter=3,Cutoff=1150,KeyTrack=.5,EnvOct=1.95,FA=.003,FD=.081,FS=.1,VelOct=1.6,Res=1.9,A=.001,D=.152,S=.032,R=.051,Drive=.65}),
        Add(Pluck,"エアプラック",99,62,"ベクトル 空気 空間 vector","息を含んだアタックから柔らかな余韻に変化します。",
            new WavePatch(Velvet,Air,Hollow,Spark){Bias=.11,Sweep=.85,Time=.078,Motion=.1,Rate=2.1,Orbit=.78,Width=.45,Spread=8,Attack=.012,Decay=.27,Sustain=.066,Release=.76}),

        // 224–231  Keys and chord stabs
        Add(Keys,"ベルベットキー",90,55,"ウェーブテーブル WT 柔らかい lo-fi velvet","穏やかな立ち上がりと少し揺れる余韻。静かなコード伴奏向けです。",
            new WavePatch(Velvet,Reed){Bias=.18,Sweep=.5,Time=.17,Touch=.39,Motion=.08,Rate=.86,Width=.39,Spread=4,Attack=.022,Decay=.67,Sustain=.43,Release=.81,Vib=3,VibRate=3.1}),
        Add(Keys,"クリスタルキー",10,60,"FM 透明 ガラス crystal","細いガラスの倍音が長く尾を引く、明るい鍵盤音です。",
            new FmPatch{Ops=[new(1,3,.69,.31,1,1.8),new(2,7,1.46,.061,.29,.52),new(4.004,.5,.52,.23,.13,1.03)],A=.003,D=1.42,S=.19,R=1.13,Width=.92}),
        Add(Keys,"ハウスオルガン",17,53,"アナログ ダンス ハウス house organ","打楽器的なアタックのオルガンです。短い和音の連打に向きます。",
            new AnalogPatch{Oscs=[new(W.Sine),new(W.Sine,.5,0,.77),new(W.Sine,1.5,0,.73),new(W.Sine,3,0,.5,.046),new(W.Sine,4,0,.19,.22)],A=.003,D=.205,S=.38,R=.12,Drive=.89,Rotary=.25,RotaryRate=4.4}),
        Add(Keys,"レトロポリ",90,55,"アナログ 80年代 PWM synthwave","幅の変わる矩形波を左右に広げた、懐かしいポリシンセです。",
            new AnalogPatch{Oscs=[new(W.Square,1,0,1,.42),new(W.Saw,1,-7,.63),new(W.Tri,2,2,.32)],Unison=3,Spread=8,Width=.78,PwmRate=.59,PwmDepth=.39,Filter=2,Cutoff=1150,Res=1.32,EnvOct=2.3,FA=.009,FD=.24,FS=.18,VelOct=.75,A=.016,D=.49,S=.62,R=.42,Drift=3.7}),
        Add(Keys,"ベクターキー",90,60,"ベクトル ベル 金属 vector","打鍵時の金属音が、持続するうちに中空な響きへ移ります。",
            new WavePatch(Hollow,Prism,Organ,Wire){Bias=.27,Sweep=.74,Time=.19,Motion=.22,Rate=.77,Orbit=.42,Width=.49,Spread=4,Attack=.005,Decay=.32,Sustain=.44,Release=.66}),
        Add(Keys,"コードスウェル",89,55,"アナログ 逆再生 膨らみ swell","遅れてふくらんでから素早く消える、裏拍に合うコード音です。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Tri,2,6,.55)],Unison=4,Spread=15,Width=.86,Filter=2,Cutoff=680,KeyTrack=.6,EnvOct=3,FA=.24,FD=.11,FS=.46,Res=.93,A=.215,D=.19,S=.59,R=.077}),
        Add(Keys,"チップコード",82,60,"チップチューン 8bit ゲーム chip","角のある三角波から矩形波に移る、短い和音向けの音です。",
            new WavePatch(Reed,Chip){Bias=.26,Sweep=.72,Time=.102,Motion=0,Attack=.002,Decay=.176,Sustain=.5,Release=.046}),
        Add(Keys,"FM クラビ",7,55,"FM ファンク カッティング clav","鼻にかかったような鋭い響き。鍵盤を強く弾くと硬くなります。",
            new FmPatch{Ops=[new(1,2,2.08,.14,1,.71,1.8),new(3,2,1.12,.053,.52,.17,1.4),new(1,4,.72,.19,.31,.88)],A=.0014,D=.32,S=.15,R=.069,Drive=.48,Width=.26}),

        // 232–239  Pads
        Add(Pad,"オーロラパッド",95,53,"ベクトル 光 透明 vector aurora","四つの波形をゆっくり巡り、上の倍音が浮き沈みします。",
            new WavePatch(Velvet,Prism,Hollow,Air){Bias=.51,Sweep=-.4,Time=.93,Motion=.41,Rate=.34,Orbit=.19,Width=.55,Spread=7,Attack=.39,Decay=1.6,Sustain=.84,Release=1.85,Pan=.56}),
        Add(Pad,"粒子の雲",99,55,"グラニュラー 粒子 浮遊 cloud granular","原音の周りを細かい粒が漂います。長い和音で広がりを楽しめます。",
            new GrainPatch(Velvet,Air){Milliseconds=198,Scatter=21,Width=.96,Scan=.42,Anchor=.38,Intervals=[0,12,0,7,0,12,0,0],Attack=.42,Sustain=.91,Release=2.56}),
        Add(Pad,"テープストリングス",50,55,"アナログ lo-fi 弦 テープ strings","緩やかな音程の揺れとこもった高域で、古い録音のように響きます。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Saw,2,-6,.38)],Section=true,Unison=4,Spread=10,Width=.95,Filter=2,Cutoff=1850,KeyTrack=.38,Res=.86,LfoOct=.5,LfoRate=.41,A=.36,D=2,S=.78,R=1.48,VibRate=4.2,VibCents=8,Drift=9,Noise=.036,NoiseHz=3600}),
        Add(Pad,"深海パッド",99,43,"ウェーブテーブル WT 暗い 水中 deep","深い低域にかすかな共鳴が漂う、低い持続音向けの音です。",
            new WavePatch(Sine,Resonance){Bias=.27,Sweep=.26,Time=1.6,Motion=.24,Rate=.24,Width=.47,Spread=11,Sub=.18,Attack=.61,Decay=2,Sustain=.94,Release=2.3,Vib=6,VibRate=.8}),
        Add(Pad,"コーラスミスト",91,55,"グラニュラー 声 母音 霧 choir granular","母音に近い倍音を重ね、息のような粒で輪郭をぼかします。",
            new GrainPatch(Vowel,Organ){Milliseconds=137,Scatter=17,Width=.77,Scan=.53,Anchor=.23,Intervals=[0,0,0,12],Attack=.31,Decay=.86,Sustain=.77,Release=1.7}),
        Add(Pad,"フローズンパッド",92,60,"グラニュラー 氷 きらめき granular ice","上のオクターブに粒が散る、冷たくきらめく和音です。",
            new GrainPatch(Chime,Spark){Milliseconds=278,Scatter=6,Width=.92,Scan=.38,Anchor=.24,Intervals=[12,0,12,24,0,0],Attack=.48,Sustain=.76,Release=2.37}),
        Add(Pad,"シネマブラス",63,48,"ベクトル 壮大 金管 cinema brass","丸い低音から明るい金管のような厚い響きに変わります。",
            new WavePatch(Velvet,Saw,Organ,Phase){Bias=.76,Sweep=-.91,Time=.38,Motion=.16,Rate=.62,Orbit=.43,Width=.51,Spread=12,Sub=.19,Attack=.18,Decay=.8,Sustain=.76,Release=1.18}),
        Add(Pad,"FM スターダスト",88,60,"FM 星 倍音 宇宙 stardust","近い周波数のベルがゆっくりうなり、透明な余韻を残します。",
            new FmPatch{Ops=[new(1,1,.56,.92,1,0),new(1.003,3,.95,1.3,.54,0),new(4.001,1.5,.33,.6,.16,2.6),new(5.012,3,.6,1,.15,1.6)],A=.28,D=1.9,S=.71,R=2.25,Width=.46,Trem=.16,TremRate=.54}),

        // 240–247  Bells and pitched effects
        Add(Bell,"水晶ベル",98,72,"FM ベル 金属 crystal","澄んだ基音の上に、少しずれた高い倍音が残ります。",
            new FmPatch{Ops=[new(1,2.01,.48,.41,1,2.2),new(2.71,1.73,1.14,.098,.31,.84),new(5.34,.72,.48,.26,.16,.42)],A=.001,D=1.87,S=.02,R=1.62,Width=.84}),
        Add(Bell,"スノーチャイム",98,67,"グラニュラー ベル 雪 チャイム granular","高さの違う小さな粒が左右に散るチャイムです。",
            new GrainPatch(Prism,Chime){Milliseconds=113,Scatter=8,Width=.98,Scan=.92,Anchor=.38,Intervals=[0,12,19,24,12,0],Attack=.008,Decay=.46,Sustain=.042,Release=1.42}),
        Add(Bell,"メタルゴング",14,48,"FM 金属 ゴング 打楽器 gong","不規則な金属の倍音が立ち上がり、低い響きへ落ち着きます。",
            new FmPatch{Ops=[new(1,1.413,2.38,.71,1,1.3),new(1.53,2.12,3.1,.32,.68,.73),new(3.44,1.73,1.32,.46,.19,.94)],A=.006,D=1.86,S=.02,R=1.65,PitchCents=65,PitchTime=.28,Width=.62}),
        Add(Bell,"レトロコイン",98,72,"チップチューン 8bit 効果音 ゲーム coin","短く跳ね上がって消える、ゲーム風のアクセントです。",
            new AnalogPatch{Oscs=[new(W.Square,1,0,1,.27),new(W.Sine,2,0,.27)],Filter=1,Cutoff=8200,KeyTrack=.04,A=.001,D=.098,S=0,R=.086,Steps=11,PitchCents=-710,PitchTime=.018}),
        Add(Bell,"スペクトルドロップ",96,60,"ベクトル 落下 効果音 vector drop","強い倍音がすばやく消え、そのあとに細い音が残ります。",
            new WavePatch(Sine,Spark,Wire,Vowel){Bias=.13,Sweep=.94,Time=.08,Motion=.11,Rate=2.61,Orbit=1.76,Width=.48,Spread=7,Attack=.004,Decay=.36,Sustain=.034,Release=.58,Pan=2.1}),
        Add(Bell,"オービット",101,55,"グラニュラー 宇宙 効果音 granular orbit","左右を移動する粒が跳躍し続けます。長い音で変化が出ます。",
            new GrainPatch(Needle,Vowel){Milliseconds=207,Scatter=35,Width=1,Scan=1.62,Anchor=.26,Intervals=[0,12,-12,7,19,0,12,0],Attack=.043,Decay=.5,Sustain=.55,Release=.98}),
        Add(Bell,"ライジングスパーク",103,55,"アナログ 上昇 効果音 riser","ノートを伸ばすと音程が上がります。曲の転換を予告する音です。",
            new AnalogPatch{Oscs=[new(W.Saw),new(W.Square,1,-3,.26,.2)],Unison=3,Spread=16,Width=.8,Filter=3,Cutoff=900,KeyTrack=.35,Res=1.13,EnvOct=2.2,FA=1.12,FD=.5,FS=.77,Rise=490,A=.12,D=1,S=.87,R=.52,Noise=.078,NoiseHz=4700,NoiseToFilter=true}),
        Add(Bell,"ドップラーディップ",103,65,"FM 下降 効果音 レーザー dip","高い音から急降下して、音符で指定した高さに止まります。",
            new FmPatch{Ops=[new(1,2.7,1.39,.136,1,.64),new(1.012,1.41,2.68,.08,.37,.49)],A=.002,D=.39,S=.05,R=.36,PitchCents=1450,PitchTime=.118,Width=.71}),

        // 248–255  Patterns. Lengths are expressed in project ticks.
        Add(Steps,"オクターブパルス",80,48,"16分 オクターブ パルス octave","16分音符で上下のオクターブを行き来します。単音を長めに置いてください。",
            new WavePatch(Pulse,Needle){Bias=.18,Sweep=.46,Motion=.14,Time=.068,Attack=.001,Sustain=.94,Release=.084,
                Pulse=new(24,[0,12,0,24,0,12,0,12],[1,.74,.84,.66],.76,.134)}),
        Add(Steps,"三連グラス",98,60,"3連符 ベル 分散和音 triplet","ベルの音が1拍に3音ずつ、5度とオクターブを往復します。",
            new WavePatch(Velvet,Chime){Bias=.28,Sweep=.71,Motion=.10,Time=.069,Width=.39,Spread=5,Attack=.003,Release=.21,Pan=.53,
                Pulse=new(32,[0,7,12,19,12,7],[1,.82,.7],.99,.108)}),
        Add(Steps,"メジャーラン",81,55,"16分 長調 分散和音 major","長三和音を順に上がる16分のフレーズです。入力音が根音になります。",
            new WavePatch(Saw,Reed){Bias=.61,Sweep=-.5,Motion=.25,Rate=.86,Width=.34,Spread=7,Attack=.002,Sustain=.91,Release=.14,
                Pulse=new(24,[0,4,7,12,16,12,7,4],[1,.67,.86,.64],.86,.162)}),
        Add(Steps,"マイナーステップ",84,55,"8分 短調 分散和音 minor","短三和音を上下する8分のパターンです。入力音が根音になります。",
            new WavePatch(Organ,Phase){Bias=.17,Sweep=.85,Time=.093,Motion=.13,Rate=1.6,Width=.32,Spread=4,Attack=.004,Sustain=.87,Release=.21,
                Pulse=new(48,[0,7,12,3,7,15,12,7],[1,.73,.84,.64],.96,.21)}),
        Add(Steps,"シーケンスベース",38,36,"16分 ベース シンコペーション sequence bass","音を抜いた16分のベースです。休符とアクセントが繰り返されます。",
            new WavePatch(Velvet,Growl){Bias=.25,Sweep=.68,Time=.053,Motion=.16,Rate=1.25,Sub=.22,Attack=.001,Decay=.49,Sustain=.95,Release=.073,
                Pulse=new(24,[0,0,12,0,0,12,0,7],[1,0,.64,.79,0,.84,.71,0,1,.62,0,.87,0,.68,.78,.66],.83,.14)}),
        Add(Steps,"トランスゲート",95,55,"16分 リズム ゲート trance gate","置いた和音を保ったまま16分の強弱をつけて刻みます。",
            new WavePatch(Hollow,Saw){Bias=.55,Sweep=.22,Width=.51,Spread=15,Motion=.26,Rate=.67,Attack=.013,Sustain=.95,Release=.084,
                Pulse=new(24,[0],[.93,.38,.77,1,.34,.79,.33,.78],.68)}),
        Add(Steps,"スキップゲート",90,53,"付点 リズム ゲート skip gate","3・3・2 の間隔で音を切り替えます。コードを押さえて使えます。",
            new WavePatch(Organ,Wire,Vowel,Pulse){Bias=.42,Sweep=.22,Motion=.41,Rate=1.11,Orbit=.45,Width=.4,Spread=6,Attack=.002,Sustain=.9,Release=.13,
                Pulse=new(24,[0],[1,0,0,.84,0,0,.73,0],.98,.112)}),
        Add(Steps,"ポンピングパッド",89,53,"4分 サイドチェイン EDM コード pump","拍の頭を弱めてからふくらむパッドです。1拍ごとに音量が戻ります。",
            new WavePatch(Velvet,Saw,Reed,Phase){Bias=.55,Sweep=.25,Time=.18,Motion=.22,Rate=.57,Orbit=.35,Width=.66,Spread=12,Attack=.04,Decay=.78,Sustain=.88,Release=.32,
                Pulse=new(96,[0],[1],Pump:true)})
    ];

    internal static Track Example(Track t,Instrument inst)
    {
        int root=inst.BaseNote;
        void Notes(int[] intervals,int step,int length,int vel=102){
            for(int i=0;i<intervals.Length;i++)t.Add(i*step,root+intervals[i],length,vel-9*(i%3));
        }
        void Chord(int at,int length,int velocity,params int[] offsets){
            foreach(int k in offsets)t.Add(at,root+k,length,velocity);
        }
        switch(inst.Role){
            case Bass:
                t.Add(0,root,67,106);t.Add(72,root+12,21,86);t.Add(96,root,60,101);t.Add(168,root+7,20,89);
                t.Add(192,root+5,65,108);t.Add(264,root+3,43,93);t.Add(312,root,57,101);break;
            case Pluck:
                Notes([0,7,12,14,16,12,7,4],48,42,110);break;
            case Keys:
                Chord(0,82,89,0,4,7);Chord(120,58,76,0,4,9);Chord(192,158,91,2,7,11);break;
            case Pad:
                Chord(0,296,83,0,7,14);break;
            case Bell:
                if(t.Sound is 245 or 246 or 247)t.Add(0,root,303,103);
                else{t.Add(0,root,79,96);t.Add(96,root+7,66,92);t.Add(192,root+12,107,105);}break;
            case Steps:
                if(t.Sound>=253)Chord(0,384,82,0,4,7);
                else t.Add(0,root,384,102);
                break;
            default:
                t.Add(0,root,44,105);t.Add(48,root+2,42,90);t.Add(96,root+7,84,104);t.Add(192,root+4,164,101);break;
        }
        return t;
    }
}
