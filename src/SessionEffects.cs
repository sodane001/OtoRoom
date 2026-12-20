namespace OtoRoom;

internal static class SessionEffects
{
    internal const int Start=192;
    static Knob Pc(string name,int n)=>new(name,0,100,n," %");
    static Knob Speed(int n)=>new("速さ",1,145,n," Hz",.1);
    static Knob Delay(int n)=>new("間隔",32,800,n," ms");
    static Knob Amount(int n)=>Pc("強さ",n);
    static Knob Tone(int n)=>Pc("明るさ",n);
    static Knob Width(int n)=>Pc("広がり",n);
    static Knob Depth(int n)=>Pc("深さ",n);
    static Knob Echo(int n)=>new("反復",0,82,n," %");
    static Knob Drive(int n)=>Pc("歪み",n);
    static Knob Shift(int n)=>new("移調",-12,12,n," 半音");
    static StudioEffects.Slot Add(string id,string name,string category,string help,string tags,int mix,
        Knob a,Knob b,FxRecipe first,FxRecipe second)=>
        new(new(id,name,category,help,tags+" 新着 0.0.17",mix,a,b),first,second,()=>category switch{
            "音量" when id=="vocalbody"=>new VocalPressure(),
            "音量"=>new SessionDynamics(id),
            "空間"=>new SessionEcho(id),
            "定位"=>new SessionImage(id),
            "歪み"=>new SessionDrive(id),
            "揺らぎ"=>new SessionModulation(id),
            "ピッチ"=>new SessionVoices(id),
            "特殊"=>new SessionSlices(id),
            _=>throw new ArgumentOutOfRangeException(nameof(category))
        });

    internal static readonly StudioEffects.Slot[] All=[
        Add("vocalbody","ボーカル音圧","音量","100 % を超えると母音をさらに押し出します。サ行が刺さるときは子音保護を上げてください。","歌声 並列 ボーカル コンプ parallel",100,new("音圧",0,VocalPressure.Maximum,52," %"),Pc("子音保護",76),
            new("歌を前に",46,71),new("力強いリード",90,91)),
        Add("tailkeeper","語尾キープ","音量","声が弱まったときだけ音量を補います。静かな語尾を伴奏に埋もれにくくします。","声 減衰 自動 tail",91,Amount(54),new("保持",45,800,315," ms"),
            new("会話を明瞭に",37,167,81),new("歌い終わりを残す",75,467,98)),
        Add("punchcomp","アタック保護コンプ","音量","立ち上がりの強さを残しながら、後に続く大きな音を圧縮します。ギターや打楽器に。","ドラム 強弱 パンチ punch",90,new("しきい値",-42,-3,-18," dB"),Pc("保護",62),
            new("ギターの粒立ち",-21,42,76),new("スネアの芯",-25,87,95)),
        Add("kicktone","キック整形","音量","キックの立ち上がりに合わせて低音を持ち上げ、高音のクリックを別に調整します。","低音 ドラム バスドラム kick",89,Pc("胴鳴り",64),Pc("クリック",42),
            new("重いキック",93,22),new("輪郭を強く",33,86,82)),
        Add("vocalsteady","ロングトーン整音","音量","持続音のばらつきをゆっくり均します。反応を遅くすると歌の抑揚を多く残せます。","持続 歌声 弦楽器 sustain",92,Amount(59),new("反応時間",18,540,136," ms"),
            new("穏やかな弦",43,251,88),new("安定した歌",76,68)),
        Add("proxmic","マイク近接補正","音量","マイクに近づいたときの低域のふくらみを検出し、過剰な部分だけを抑えます。","録音 ボーカル 低域 proximity",100,new("境界",72,430,189," Hz"),Amount(61),
            new("話し声",142,47),new("こもりを減らす",285,81)),

        Add("vslap","ボーカルスラップ","空間","低音を整理した短い反射を左右にずらし、声の輪郭の後ろに奥行きを作ります。","ボーカル ディレイ slap",24,new("間隔",24,190,92," ms"),Width(56),
            new("歌を近く",59,22,18),new("ロカビリー",135,83,34)),
        Add("triotap","三連符ディレイ","空間","指定した間隔を三分割した反射を左、中央、右に流します。拍に合わせて使えます。","リズム 三連符 triplet delay",34,Delay(500),Echo(41),
            new("揺れる八分",375,29,31),new("長い三連",750,68,42)),
        Add("radialecho","広がる木霊","空間","最初は中央、次に左右へ散る反射を重ねます。繰り返すほど遠くから響きます。","山 反射 エコー radial",39,Delay(238),Width(71),
            new("丘の上",132,43,32),new("山びこ",421,97,47)),
        Add("swellroom","逆ゲート残響","空間","後ろの反射ほど大きくし、最後を急に切ります。スネアや掛け声の盛り上げに。","ドラム リバーブ 逆方向 swell",38,new("長さ",65,610,256," ms"),Pc("膨らみ",66),
            new("スネアの広がり",155,57,35),new("吸い込む余韻",507,93,58)),
        Add("dualroom","ダブルルーム","空間","狭い部屋の短い反射と広い部屋の長い反射を混ぜ、音源までの距離を作ります。","室内 反射 部屋 room",27,Pc("奥行き",59),Tone(47),
            new("すぐそば",17,73,22),new("部屋の奥",91,32,44)),
        Add("abyss","深海エコー","空間","反射のたびに高い音を吸収し、少しずつ揺れる低い残響へ沈めます。","暗い 水中 エコー deep",41,Delay(321),Echo(64),
            new("波打ち際",128,39,33),new("海底へ",556,79,57)),

        Add("leadfocus","歌声フォーカス","定位","中央の声の帯域を強調し、同じ帯域の左右成分を少し抑えます。ステレオ素材の歌を前へ。","MS ボーカル 声 center",91,new("下限",180,1600,335," Hz"),Amount(53),
            new("歌を浮かせる",269,47,84),new("セリフを前に",590,75,96)),
        Add("transientwidth","アタックの広がり","定位","強い立ち上がりだけを左右に広げ、持続する部分を中央に寄せます。ドラムの定位に。","打楽器 広がり transient",88,Width(68),new("戻り",12,480,95," ms"),
            new("小さなアクセント",43,49,79),new("派手なドラム",89,172,97)),
        Add("airpan","ブレスワイド","定位","息やブラシの高音だけを左右に拡散します。低音の定位を残しつつ空気感を加えます。","高域 息 広がり air",85,new("境界",1200,11500,4760," Hz"),Width(62),
            new("空気感",6290,42,73),new("ブラシを広げる",2460,82,92)),
        Add("depthpan","遠近パン","定位","遠い側の耳に届く音を少し遅らせ、距離に応じて高域と音量を減らします。","ヘッドホン 距離 空間 distance",100,new("方向",-100,100,-42),Pc("距離",33),
            new("左手前",-69,18),new("右奥",83,76)),

        Add("biasdrive","テープバイアス","歪み","左右非対称の柔らかな飽和を加えます。偏りを強くすると偶数倍音が増えます。","磁気 暖かい 倍音 bias",71,Drive(49),Pc("偏り",38),
            new("薄い温かみ",28,21,52),new("太い輪郭",76,74,81)),
        Add("gritgate","ゲートファズ","歪み","強い歪みに音切れを加えます。しきい値を上げると短くつぶれた音になります。","ギター 断続 ファズ gated fuzz",87,Drive(65),new("しきい値",-64,-9,-35," dB"),
            new("ざらつくリフ",45,-54,75),new("細切れソロ",88,-22,94)),
        Add("basscolour","低域オーバートーン","歪み","低音だけを取り出して倍音を重ねます。小さなスピーカーでもベースの動きを追いやすくします。","ベース サブ 倍音 bass harmonics",86,new("境界",49,330,121," Hz"),Drive(55),
            new("キックの補強",87,48,73),new("ベースを前へ",172,79,92)),
        Add("conespeaker","小型スピーカー","歪み","小さな振動板の共鳴と音量に伴うつぶれを再現します。音を遠くから聞かせる演出に。","スピーカー 古い 箱 speaker",89,new("共鳴",170,1750,512," Hz"),Drive(41),
            new("携帯ラジオ",985,67,95),new("古いテレビ",327,37,86)),

        Add("flutterensemble","テープアンサンブル","揺らぎ","速い細かな揺れと遅いうねりを重ね、別々に録音したような厚みを作ります。","コーラス テープ flutter",42,Speed(6),Depth(47),
            new("古い鍵盤",4,37,39),new("うねる弦",15,81,54)),
        Add("orbitamp","公転パン","揺らぎ","音が左右を往復しながら、遠ざかる位置で音量と明るさを落とします。","回転 奥行き 左右 orbit",86,Speed(9),Depth(78),
            new("緩い軌道",3,61,72),new("高速回転",43,93,99)),
        Add("swingtrem","スウィングトレモロ","揺らぎ","一周期に二回、長短の異なる間隔で音量を揺らします。跳ねる伴奏に。","シャッフル 跳ね swing",82,Speed(20),Pc("跳ね",60),
            new("軽い跳ね",15,39,62),new("深いシャッフル",25,88,97)),
        Add("crosschoir","交差コーラス","揺らぎ","片側の揺れる音を反対側にも流し、音の中心を保ったまま和音を広げます。","左右 ステレオ chorus",45,Speed(13),Pc("交差",57),
            new("静かな広がり",5,38,35),new("動くパッド",27,82,57)),

        Add("openfifth","開放五度","ピッチ","原音より下の完全四度と上の完全五度を混ぜます。広い音域で一つの音程を補います。","五度 和声 open fifth",38,Shift(0),Pc("上声",57),
            new("低い支え",0,18,31),new("高く開く",5,83,46)),
        Add("susvoices","浮遊する四度","ピッチ","完全四度と長九度を重ねます。解決を先に延ばすような透明な和音を作ります。","和音 サス 四度 sus4 add9",35,Shift(0),Pc("九度の量",47),
            new("浮遊感",0,63,36),new("低い響き",-12,44,42)),
        Add("breathdouble","ブレスダブル","ピッチ","母音の低い成分を二重にし、息の高い成分を一度だけ残して子音の重なりを抑えます。","歌声 ダブル detune double",43,new("音程差",1,60,11," ct"),Pc("子音保護",64),
            new("柔らかい歌",7,85,33),new("太いユニゾン",24,48,54)),
        Add("sparkvoice","星屑ハーモニー","ピッチ","高い二声から低域を除き、ゆっくり交互に鳴らします。長い声やパッドに。","きらきら 高音 shimmer",31,Shift(0),Speed(5),
            new("遠い光",-5,3,24),new("流れる星",5,24,42)),

        Add("rushroll","加速リピート","特殊","区間の先頭を次第に短い周期で刻みます。次の小節に向かうフィルに。","ドラム 加速 ロール rush",85,Delay(486),Pc("加速",58),
            new("軽い追い込み",655,35,73),new("急加速",337,91,95)),
        Add("dualscrub","左右逆行","特殊","直前の区間を左は順方向、右は逆方向で読み直します。交差を上げると両側になじみます。","逆再生 断片 reverse stereo",79,Delay(318),Pc("交差",41),
            new("短い断片",119,68,57),new("反対へ",644,12,94)),
        Add("skiptape","テープスキップ","特殊","区間の後半で少し前の音に飛び、切れたテープが引っ掛かるような音を作ります。","反復 故障 skip",87,Delay(409),Pc("戻り幅",55),
            new("瞬く音",168,35,73),new("大きく戻る",576,91,96)),
        Add("sonarpulse","ソナーパルス","特殊","入力の強さに応じて、音源と同じリズムで短い反響音を鳴らします。","電子音 レーダー sonar",47,new("音程",120,2690,812," Hz"),new("減衰",34,880,286," ms"),
            new("水中信号",594,522,49),new("高い信号",1776,135,38))
    ];
    static readonly Dictionary<string,StudioEffects.Slot> ById=All.ToDictionary(x=>x.Info.Key);
    internal static FxDsp? Create(string id)=>ById.TryGetValue(id,out var slot)?slot.Create():null;
    internal static (FxRecipe,FxRecipe)? Pair(string id)=>ById.TryGetValue(id,out var slot)?(slot.One,slot.Two):null;
}
