using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

public sealed record Knob(string Name,int Low,int High,int Initial,string Unit="",double Scale=1)
{
    public string Display(int value)=>(value*Scale).ToString("0.##")+Unit;
}
public sealed record EffectInfo(string Key,string Name,string Category,string Description,string Tags,int Mix,Knob A,Knob? B=null);

public sealed partial class Effect
{
    public string Kind {get;set;}="room";
    public bool Enabled {get;set;}=true;
    public int Mix {get;set;}
    public int A {get;set;}
    public int B {get;set;}
    public string Labels {get;set;}="";
    public bool Folded {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public VstPatch? External {get;set;}
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] internal PluginFxPatch? Program {get;set;}
    [JsonIgnore] public EffectInfo Info=>Program!=null?Program.Info:External is {} ext?new("vst",ext.Name,ext.Format,
        ext.Format+"　"+ext.Vendor,"外部エフェクト",100,new("適用量",0,100,100," %")):Effects.ByKey[Kind];
    public Effect Copy(){var fx=(Effect)MemberwiseClone();fx.External=External?.Copy();fx.Automation=Automation.CopyLanes();return fx;}
    public bool Valid()
    {
        if(Kind==null||Labels is not {Length:<=100}||Mix is <0 or >100)return false;
        if(Kind=="vst")return Program==null&&External?.Valid()==true&&this.ValidMotion();
        if(External!=null)return false;
        if(Kind=="otoroomp"){
            if(Program?.Valid()!=true||Program.Info.B==null&&B!=0)return false;
        }else if(Program!=null||!Effects.ByKey.ContainsKey(Kind))return false;
        var spec=Info;
        return A>=spec.A.Low&&A<=spec.A.High&&(spec.B==null||B>=spec.B.Low&&B<=spec.B.High)&&this.ValidMotion();
    }
    internal (FxRecipe,FxRecipe) Recipes()=>Program==null?EffectPresets.Pair(Kind):
        (new("控えめ",Info.A.Initial,Info.B?.Initial??0,Info.Mix/2),new("作者設定",Info.A.Initial,Info.B?.Initial??0,Info.Mix));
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
        new("ring","リングモジュレーター","歪み","信号を変調して金属的な響きにします。","ロボット 電子 ring",64,new("周波数",12,2000,110," Hz"),Percent("深さ",100)),
        new("notch","ノッチフィルター","フィルター","気になる共鳴音など、狭い帯域だけを抑えます。","共振 除去 notch",100,Freq(440),new("鋭さ",3,150,20,"",.1)),
        new("tilt","チルト EQ","フィルター","低音と高音を逆方向に動かし、音色の傾きを変えます。","音質 明るさ 暗さ tilt",100,new("境界",100,5000,880," Hz"),new("傾き",-12,12,4," dB")),
        new("radio","ラジオ","フィルター","低域と高域を削り、古いラジオのように鳴らします。","電話 放送 レトロ radio",88,new("低域カット",100,1200,350," Hz"),new("高域カット",1500,8000,3100," Hz")),
        new("phaser","フェイザー","揺らぎ","位相をずらした音を重ね、滑らかなうねりを作ります。","位相 ギター phaser",55,Speed(6),Percent("深さ",70)),
        new("wah","オートワウ","揺らぎ","強く弾くほど強調する周波数が上がります。","フィルター ファンク wah",65,Percent("感度",65),new("戻る時間",25,600,160," ms")),
        new("tape","テープの揺れ","揺らぎ","緩やかな音程の揺れと細かい揺れを重ねます。","カセット ワウ フラッター tape",100,Speed(6),Percent("深さ",37)),
        new("multi","マルチタップディレイ","空間","異なる位置と音量で 3 回の反射音を重ねます。","多重 反射 エコー multitap",40,new("間隔",15,340,145," ms"),Percent("減衰",45)),
        new("haas","ステレオディレイ","定位","片側だけを少し遅らせ、音の方向や広がりを調整します。","時間差 ハース 広がり haas",85,new("左右差",-400,400,115," ms",.1),Percent("遅延側の音量",95)),
        new("center","センター調整","定位","左右に共通する中央の音を抑えたり強めたりします。","中央 伴奏 センターカット mid",100,new("中央の音量",0,200,65," %")),
        new("clip","ハードクリップ","歪み","大きな波形の先端を平らに切り、硬い歪みを作ります。","リード クリップ 歪み hard clip",65,new("入力",0,30,13," dB"),Percent("出力",42)),
        new("fuzz","ファズ","歪み","強い非対称の歪みで毛羽立つような音にします。","ギター ざらつき fuzz",54,Percent("歪み",68),Percent("出力",44)),
        new("excite","エキサイター","歪み","高域に倍音を加えて、音の輪郭を際立たせます。","倍音 存在感 明瞭 exciter",65,new("境界",350,12000,3100," Hz"),Percent("強さ",58)),
        new("oct","オクターブファズ","歪み","波形を折り返し、1 オクターブ上の成分を重ねます。","倍音 オクターバー ギター octave",44,Percent("歪み",41),Percent("出力",59)),
        new("rhythm","リズムゲート","音量","指定した速さと長さで音をリズミカルに刻みます。","刻み 断続 ゲート trance",90,Speed(42),new("開く割合",5,95,54," %")),
        new("attack","アタック調整","音量","打音の出だしを強調したり、穏やかにしたりします。","立ち上がり ドラム transient",100,new("強さ",-100,100,48," %"),new("追従時間",10,280,86," ms")),
        // Entries below extend the original 40 effects. Keys are saved in projects.
        new("plate","プレートリバーブ","空間","金属板の明るく密度の高い残響を加えます。ボーカルやスネアに向きます。","残響 ボーカル 明るい plate",28,Percent("残響の長さ",52),Percent("明るさ",72)),
        new("spring","スプリングリバーブ","空間","ばね式の跳ねるような残響を加えます。ギターアンプの定番です。","残響 ギター ビンテージ spring",30,Percent("残響の長さ",55),Percent("明るさ",50)),
        new("gated","ゲートリバーブ","空間","大きな残響を途中で断ち切る、80 年代風のドラムの響きです。","残響 ドラム 80年代 gated",45,Percent("長さ",45),Percent("明るさ",60)),
        new("shimmer","シマーリバーブ","空間","1 オクターブ上の響きが重なっていく幻想的な残響です。","残響 アンビエント 幻想 shimmer",35,Percent("残響の長さ",60),Percent("明るさ",65)),
        new("early","初期反射","空間","短い反射音だけで、余韻を長くせずに部屋の存在感を加えます。","部屋 奥行き 反射 early reflection",40,Percent("部屋の大きさ",50),Percent("明るさ",60)),
        new("tapeecho","テープエコー","空間","テープの揺れと劣化を伴う温かいエコーです。反復を上げると発振気味になります。","反復 ビンテージ ダブ tape echo",32,new("間隔",40,1000,330," ms"),new("反復",0,95,45," %")),
        new("lowshelf","ローシェルフ","フィルター","境界より下の帯域をまとめて増減します。","低音 EQ シェルフ low shelf",100,new("周波数",30,1000,150," Hz"),Level(4)),
        new("highshelf","ハイシェルフ","フィルター","境界より上の帯域をまとめて増減し、空気感や明るさを調整します。","高音 EQ シェルフ 空気感 high shelf",100,new("周波数",1000,16000,6000," Hz"),Level(4)),
        new("lp24","24dB ローパス","フィルター","急峻なローパスで高域を大きく削ります。共振を上げると癖のあるシンセらしい音になります。","シンセ ラダー カット 24dB lowpass",100,Freq(1600),new("共振",0,40,8)),
        new("dj","DJ フィルター","フィルター","左に回すとローパス、右に回すとハイパスがかかります。中央では素通しです。","スイープ ローパス ハイパス DJ",100,new("位置",-100,100,-35),new("共振",0,40,10)),
        new("expand","エキスパンダー","音量","しきい値より小さな音をさらに小さくして、メリハリを出します。","ダイナミクス ノイズ 余韻 expander",100,new("しきい値",-70,0,-38," dB"),new("比率",1,8,2," : 1")),
        new("deess","ディエッサー","音量","サ行などの耳障りな歯擦音の帯域だけを抑えます。","ボーカル サ行 歯擦音 de-esser",100,new("周波数",2000,12000,5000," Hz"),new("しきい値",-60,0,-40," dB")),
        new("glue","バスコンプ","音量","ゆったりとした動きで圧縮し、複数の音をひとまとまりにします。","まとまり ミックス グルー bus compressor",100,new("しきい値",-40,0,-20," dB"),new("比率",15,100,25," : 1",.1)),
        new("maximize","マキシマイザー","音量","音量を持ち上げつつ、上限を超えないように整えます。","音圧 マスタリング maximizer",100,new("ブースト",0,24,6," dB"),new("上限",-12,0,-1," dB")),
        new("pump","ポンプ","音量","一定の速さで音量が沈み込む、サイドチェインのような効果です。","サイドチェーン ダッキング EDM pump",100,Speed(20),Percent("深さ",70)),
        new("multiband","マルチバンドコンプ","音量","低域・中域・高域を別々に圧縮し、帯域ごとのバランスを整えます。","帯域 マスタリング multiband",100,new("しきい値",-50,0,-24," dB"),new("比率",1,20,3," : 1")),
        new("rotary","ロータリースピーカー","揺らぎ","回転スピーカーのうねりと広がりを作ります。オルガンの定番です。","オルガン レスリー 回転 rotary",100,Speed(66),Percent("深さ",70)),
        new("ensemble","アンサンブル","揺らぎ","3 声のコーラスで、ストリングスマシンのような豊かな厚みを加えます。","厚み ストリングス コーラス ensemble",55,Speed(6),Percent("深さ",60)),
        new("autofilter","オートフィルター","揺らぎ","ローパスフィルターの周波数を周期的に動かします。","LFO スイープ うねり auto filter",100,Speed(10),Percent("深さ",65)),
        new("pitch","ピッチシフト","ピッチ","音の長さを保ったまま音程を変えます。","音程 移調 pitch shift",100,new("音程",-12,12,12," 半音"),new("粒の長さ",20,120,55," ms")),
        new("harmony","ハーモナイザー","ピッチ","指定した音程の音を重ねてハモらせます。","ハモリ 和音 harmonizer",100,new("音程",-12,12,7," 半音"),Percent("音量",60)),
        new("suboct","オクターブダウン","ピッチ","1 オクターブ下の音を加えて低音を太くします。","低音 サブ octave down",100,Percent("音量",60),new("明るさ",100,4000,900," Hz")),
        new("doubler","ダブラー","ピッチ","左右にわずかに音程と時間をずらした音を重ね、二重録りのようにします。","二重 広がり ボーカル doubler",80,new("ずれ",1,50,12," セント"),new("遅延",5,40,14," ms")),
        new("tube","真空管","歪み","真空管のような温かい偶数次倍音を加えます。","アナログ 温かい サチュレーション tube",80,Percent("歪み",40),Percent("出力",70)),
        new("tapesat","テープサチュレーション","歪み","テープ録音のような柔らかな飽和と低域の膨らみを加えます。","アナログ 太さ テープ saturation",100,Percent("飽和",40),Percent("高域の丸み",30)),
        new("fold","ウェーブフォルダー","歪み","波形を折り返して、金属的で複雑な倍音を作ります。","シンセ 倍音 金属 wavefolder",70,Percent("折り返し",45),Percent("出力",60)),
        new("amp","アンプシミュレーター","歪み","ギターアンプとスピーカーキャビネットの歪みと音色を再現します。","ギター キャビネット アンプ amp",100,Percent("歪み",55),Percent("明るさ",55)),
        new("lofi","ローファイ","歪み","サンプリングの粗さ、揺れ、ノイズで古い機材のような質感にします。","劣化 チル ヒップホップ lo-fi",100,Percent("劣化",50),Percent("揺れ",40)),
        new("vinyl","レコード","歪み","レコードのチリノイズと狭い帯域、わずかな回転むらを加えます。","アナログ ノイズ 懐かしい vinyl",100,Percent("ノイズ",45),Percent("古さ",45)),
        new("monobass","低域モノラル化","定位","境界より低い音を中央にまとめ、低音を安定させます。","低音 モノラル ミックス mono bass",100,new("境界",40,400,140," Hz")),
        new("stereoize","ステレオ化","定位","モノラルの音を自然に左右へ広げます。","擬似ステレオ 広がり stereo",100,Percent("幅",60),new("遅延",2,30,11," ms")),
        new("formant","ボイスフィルター","特殊","母音の響きを付け、しゃべるような音色にします。0 から あ・え・い・お・う の順に変わります。","母音 トーキング フォルマント formant",100,new("母音",0,400,0),Percent("共鳴",50)),
        new("comb","コムフィルター","特殊","短い遅延を重ね、金属的な共鳴を作ります。","共鳴 金属 comb",70,new("周波数",40,4000,220," Hz"),new("フィードバック",-95,95,70," %")),
        new("resonator","レゾネーター","特殊","指定した高さの基音・5 度・オクターブで共鳴させ、響きの和音を加えます。","共鳴 和音 弦 resonator",45,new("基音",40,2000,220," Hz"),Percent("余韻",60)),
        new("stutter","スタッター","特殊","短く切り取った断片を繰り返します。","繰り返し グリッチ リズム stutter",100,new("断片",30,500,125," ms"),new("繰り返し",1,8,3," 回")),
        new("reverse","リバース","特殊","短い区間ごとに逆再生します。","逆再生 グリッチ 幻想 reverse",100,new("区間",50,500,250," ms")),
        new("cathedral","大聖堂","空間","石造りの大聖堂のような、非常に長く広い残響です。","残響 教会 壮大 アンビエント cathedral",30,Percent("残響の長さ",65),Percent("明るさ",50)),
        new("ambience","アンビエンス","空間","ごく短い響きで、残響を感じさせずに空気感と奥行きを足します。","空気感 部屋 自然 ambience",35,Percent("広さ",45),Percent("明るさ",60)),
        new("dubdelay","ダブディレイ","空間","こもった反復が左右に飛び交うダブ風のディレイです。反復を 100 % 以上にすると歪みながら膨らみます。","レゲエ ダブ 反復 発振 dub delay",35,new("間隔",60,1000,375," ms"),new("反復",0,110,70," %")),
        new("dimension","ディメンション","揺らぎ","揺れを感じさせずに左右へ自然に広げる、穏やかなコーラスです。","広がり ステレオ 厚み dimension",100,Percent("深さ",40),Percent("広がり",55)),
        new("jet","ジェットフランジャー","揺らぎ","強いフィードバックで、ジェット機が通り過ぎるようなうねりを作ります。","うねり シュワシュワ ギター jet flanger",70,Speed(2),Percent("フィードバック",75)),
        new("air","エアー","フィルター","10 kHz より上を自然に持ち上げ、こもった音に空気感と抜けを加えます。","空気感 高域 明るい 抜け air",100,new("ゲイン",0,12,4," dB"),Percent("倍音",25)),
        new("bassenh","ベースエンハンサー","歪み","低音の倍音を作って加え、小さなスピーカーでもベースが聞こえるようにします。","低音 倍音 スマホ bass enhancer",100,new("境界",50,250,110," Hz"),Percent("強さ",45)),
        new("freqshift","周波数シフター","特殊","すべての成分を同じ周波数だけずらし、金属的でうねる不思議な音にします。","金属 うねり 実験 frequency shifter",60,new("シフト",-1000,1000,7," Hz"),Percent("フィードバック",30)),
        new("bbd","BBD コーラス","揺らぎ","アナログ素子のコーラスを再現した、少し暗く温かい揺らぎです。","アナログ ビンテージ 温かい chorus",100,Speed(5),Percent("深さ",60)),
        new("swell","ボリュームスウェル","音量","音の出だしを消してふわっと立ち上げ、ボリュームペダルのようにします。","フェードイン バイオリン奏法 swell",100,new("立ち上がり",20,2000,450," ms"),Percent("感度",50)),
        new("leveler","レベラー","音量","ゆっくりと音量を目標に近づけ、大小のばらつきを整えます。","音量 自動 ボーカル 平均化 leveler",100,new("目標",-30,-6,-16," dB"),Percent("補正幅",60)),
        new("phone","電話","フィルター","電話越しのような狭い帯域と軽い歪みにします。","通話 ローファイ 声 telephone",100,Percent("歪み",35),Percent("狭さ",40)),
        new("duckverb","ダッキングリバーブ","空間","音が鳴っている間は残響を控え、すき間で響かせます。ボーカルをくっきり保てます。","残響 ボーカル 明瞭 ducking reverb",35,Percent("残響の長さ",60),Percent("ダッキング",70)),
        new("dist","ディストーション","歪み","低域を締めた硬いクリッピングで、ロック向けの鋭い歪みを作ります。","ギター ロック ハード distortion",100,Percent("歪み",55),Percent("明るさ",45)),
        ..ExpandedEffects.All,
        ..StudioEffects.All.Select(slot=>slot.Info),
        ..SessionEffects.All.Select(slot=>slot.Info)
    ];
    public static readonly Dictionary<string,EffectInfo> ByKey=All.ToDictionary(e=>e.Key);
}

// A unit belongs to a single effect instance on a single channel. Stereo delay lines
// and filter history survive live slider changes and are cleared on seek.
internal sealed partial class EffectUnit
{
    const int Rate=Synth.Rate;
    readonly string kind;
    readonly float[] ring;
    double zL,zR,z2L,z2R,b0,b1,b2,a1,a2;
    int cursor;
    double level,phase,envelope=1,holdL,holdR;
    double a=double.NaN,b,wet,coefficient,threshold;
    readonly double[] comb=new double[4];
    readonly FxDsp? dsp;
    double prevL,prevR,attackC,releaseC,knee,makeup;
    public VstSession? External;
    public EffectUnit(Effect e,VstSession? external=null)
    {
        External=external;
        kind=e.Kind;
        if(e.Program!=null)program=new(e.Program.Definition);
        dsp=FxDsp.Create(kind);
        ring=new float[kind switch{
            "delay" or "ping"=>2*(Rate+1),
            "slap"=>Rate/2, "multi"=>Rate*3, "chorus" or "flange" or "vibrato" or "tape" or "haas"=>4096, _=>0
        }];
        Configure(e);
    }

    public void Clear()
    {
        updateAt=-1;External?.Reset();Array.Clear(ring);Array.Clear(comb);Array.Clear(stages);dsp?.Clear();program?.Clear();
        zL=zR=z2L=z2R=holdL=holdR=level=phase=prevL=prevR=feedL=feedR=0;cursor=0;envelope=1;
    }
    public void Configure(Effect e)
    {
        initialA=e.A;initialB=e.B;wet=initialWet=e.Mix*.01;updateAt=-1;
        // Keep filter and delay history when only the wet mix changed.
        // NaN forces the first setup even when the defaults are both zero.
        if(a!=initialA||b!=initialB)SetValues(initialA,initialB);
    }
    void SetValues(double first,double second)
    {
        a=first;b=second;
        program?.Configure(a,b);
        dsp?.Configure(a,b);
        switch(kind)
        {
            case "low":case "high":case "band":case "peak":case "notch":
                double w=Tau*a/Rate,cos=Cos(w),alpha=Sin(w)/(2*(kind=="peak"?1:b*.1)),amplitude=Pow(10,b/40);
                double a0=1+alpha;
                a1=-2*cos;a2=1-alpha;
                if(kind=="low"){b0=b2=(1-cos)/2;b1=1-cos;}
                if(kind=="high"){b0=b2=(1+cos)/2;b1=-1-cos;}
                if(kind=="band"){b0=alpha;b1=0;b2=-alpha;}
                if(kind=="notch"){b0=b2=1;b1=a1;}
                if(kind=="peak"){b0=1+alpha*amplitude;b1=a1;b2=1-alpha*amplitude;a0=1+alpha/amplitude;a2=1-alpha/amplitude;}
                b0/=a0;b1/=a0;b2/=a0;a1/=a0;a2/=a0;
                break;
            case "bass":case "treble":
                coefficient=1-Exp(-Tau*a/Rate);threshold=Pow(10,b/20)-1;break;
            case "gain":case "comp":case "limit":case "gate":
                threshold=Pow(10,a/20);coefficient=1-Exp(-1000.0/(Rate*Max(1,b)));
                // Compressor: soft knee in the dB domain, 5 ms attack, 140 ms release, partial make-up gain.
                attackC=1-Exp(-1/(.005*Rate));releaseC=1-Exp(-1/(.14*Rate));knee=6;
                makeup=1;
                break;
            case "drive":case "fuzz":case "oct":coefficient=1-Exp(-Tau*6500/Rate);break;
            case "delay":case "ping":case "slap":coefficient=1-Exp(-Tau*5200/Rate);threshold=1-Exp(-Tau*70/Rate);break;
            case "radio":coefficient=1-Exp(-Tau*a/Rate);threshold=1-Exp(-Tau*b/Rate);break;
            case "tilt":coefficient=1-Exp(-Tau*a/Rate);threshold=Pow(10,b/20);break;
            case "clip":coefficient=Pow(10,a/20);break;
            case "attack":case "wah":coefficient=1-Exp(-1000/(b*Rate));break;
            case "excite":coefficient=1-Exp(-Tau*a/Rate);break;
            case "crush":coefficient=Pow(2,a-1);break;
        }
    }
    // Cubic (Hermite) read between samples keeps modulated delays from dulling the highs.
    double Tap(double delay,int channel)
    {
        int len=ring.Length/2;
        double point=cursor-delay;
        if(point<0)point+=len;
        int k=(int)point;
        double f=point-k;
        double y0=ring[((k-1+len)%len)*2+channel],y1=ring[k*2+channel],y2=ring[((k+1)%len)*2+channel],y3=ring[((k+2)%len)*2+channel];
        double c1=.5*(y2-y0),c2=y0-2.5*y1+2*y2-.5*y3,c3=.5*(y3-y0)+1.5*(y1-y2);
        return ((c3*f+c2)*f+c1)*f+y1;
    }
    public void Process(float[] data,int count,int frame)
    {
        if(automationClock==null&&wet==0)return;
        if(program!=null){ProcessProgram(program,data,count,frame);return;}
        if(kind=="vst"){External?.ProcessBlock(data,count,frame,initialWet);return;}
        // Avoid denormal tails costing more than the active EQ on silent
        // vocal items. The bound is below -500 dB relative to full scale.
        if(kind is "low" or "high" or "band" or "peak" or "notch"&&
            Abs(zL)+Abs(zR)+Abs(z2L)+Abs(z2R)<1e-26){
            zL=zR=z2L=z2R=0;
            if(data.AsSpan(0,count).IndexOfAnyExcept(0f)<0)return;
        }
        for(int i=0;i<count;i+=2)
        {
            if(automationClock!=null)Movement(automationClock,frame+i/2);
            double l=data[i],r=data[i+1],x=l,y=r;
            if(dsp!=null)dsp.Run(l,r,out x,out y);
            else switch(kind)
            {
                case "delay":case "ping":case "slap":
                    int frames=ring.Length/2,dt=(int)(Rate*a/1000);
                    int p=(cursor+frames-dt)%frames;
                    int q=kind=="slap"?(cursor+frames-dt-(int)(b*8))%frames:p;
                    double dl=ring[2*p],dr=ring[2*q+1],f=kind=="slap"?0:b*.01;
                    if(automatedA!=null||kind=="slap"&&automatedB!=null){
                        double ms=Rate*a/1000;dl=Tap(ms,0);dr=Tap(ms+(kind=="slap"?b*8:0),1);
                    }
                    // Repeats lose highs and lows, like an analog delay.
                    zL+=(dl-zL)*coefficient;zR+=(dr-zR)*coefficient;
                    z2L+=(zL-z2L)*threshold;z2R+=(zR-z2R)*threshold;
                    if(dl==0&&dr==0&&Abs(zL)+Abs(zR)+Abs(z2L)+Abs(z2R)<1e-26)
                        zL=zR=z2L=z2R=0;
                    double fl=zL-z2L,fr=zR-z2R;
                    double nextL=kind=="ping"?(l+r)*.5+fr*f:l+fl*f,nextR=kind=="ping"?fl*f:r+fr*f;
                    ring[2*cursor]=Abs(nextL)<1e-30?0:(float)nextL;
                    ring[2*cursor+1]=Abs(nextR)<1e-30?0:(float)nextR;
                    cursor=(cursor+1)%frames;
                    x=l*.67+dl;y=r*.67+dr;break;
                case "low":case "high":case "band":case "peak":case "notch":
                    x=b0*l+zL;zL=b1*l-a1*x+z2L;z2L=b2*l-a2*x;
                    y=b0*r+zR;zR=b1*r-a1*y+z2R;z2R=b2*r-a2*y;break;
                case "bass":case "treble":
                    zL+=(l-zL)*coefficient;zR+=(r-zR)*coefficient;
                    x+=threshold*(kind=="bass"?zL:l-zL);y+=threshold*(kind=="bass"?zR:r-zR);break;
                case "comp":
                {
                    double peak=Max(Abs(l),Abs(r));
                    level+=(peak-level)*(peak>level?attackC:releaseC);
                    double over=20*Log10(level+1e-9)-a,slope=1-1/Max(1,b);
                    double reduce=over<-knee/2?0:over>knee/2?over*slope:slope*(over+knee/2)*(over+knee/2)/(2*knee);
                    envelope=Pow(10,-reduce/20)*makeup;
                    x*=envelope;y*=envelope;break;
                }
                case "limit":case "gate":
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
                    if(kind=="chorus")
                    {
                        // Three voices a third of a cycle apart, mirrored between the sides.
                        x=(Tap(offset+depth*Sin(phase),0)+Tap(offset*.83+depth*Sin(phase+2.094),0)+Tap(offset*1.19+depth*Sin(phase+4.189),0))*.45;
                        y=(Tap(offset+depth*Sin(phase+1.57),1)+Tap(offset*.83+depth*Sin(phase+3.665),1)+Tap(offset*1.19+depth*Sin(phase+5.76),1))*.45;
                    }
                    else
                    {
                        x=Tap(offset+depth*Sin(phase),0);
                        y=Tap(offset+depth*Sin(phase+(kind=="vibrato"?0:1.57)),1);
                    }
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
                {
                    // Anti-aliased tanh followed by a gentle tone roll-off.
                    double g=1+a*.17;
                    x=Saturate.Tanh(l*g,ref prevL);y=Saturate.Tanh(r*g,ref prevR);
                    zL+=(x-zL)*coefficient;zR+=(y-zR)*coefficient;
                    x=zL*b*.01;y=zR*b*.01;break;
                }
                case "crush":
                    if(cursor==0){holdL=Round(l*coefficient)/coefficient;holdR=Round(r*coefficient)/coefficient;}
                    if(++cursor>=b)cursor=0;x=holdL;y=holdR;break;
                default:Extra(l,r,out x,out y);break;
            }
            if(phase>Tau)phase-=Tau;
            data[i]=(float)Clamp(l+(x-l)*wet,-8,8);data[i+1]=(float)Clamp(r+(y-r)*wet,-8,8);
        }
    }
}
