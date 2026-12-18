namespace OtoLoom;

public sealed record Instrument(string Name, int Program, string Category, string Keywords, int BaseNote=60, int Attack=110, int Tail=5500)
{
    public bool Kit=>Category=="ドラム";
    public string Search=>Name+" "+Category+" "+Keywords;
}

public static class Instruments
{
    // IDs are saved in projects. Keep existing entries in order when extending the bank.
    public static readonly Instrument[] All=[
        new("グランドピアノ",0,"鍵盤","ピアノ 透明 ポップ piano",60,95,10000),
        new("エレピ",4,"鍵盤","エレクトリックピアノ 丸い ジャズ EP",60,100,8000),
        new("ナイロンギター",24,"ギター","アコースティック 柔らかい guitar",52),
        new("エレキベース",33,"ベース","フィンガー 低音 バンド bass",36),
        new("ストリングス",48,"弦楽器","弦楽合奏 壮大 オーケストラ strings",60,2900,16000),
        new("ウォームパッド",89,"パッド","柔らかい 空間 シンセ pad",55,4900,16000),
        new("シンセリード",80,"シンセ","リード 主旋律 太い synth",60),
        new("ベル",10,"打楽器","金属 きらめき bell",72,40,18000),
        new("マリンバ",12,"打楽器","木琴 木の音 marimba",60,35,3800),
        new("オルガン",16,"鍵盤","ドローバー 教会 organ",60),
        new("フルート",73,"管楽器","木管 笛 澄んだ flute",72,800),
        new("ドラムキット",0,"ドラム","ポップ アコースティック リズム drums",36,10,15500),
        new("フェルトピアノ",1,"鍵盤","ピアノ 優しい しっとり piano",60,350,14500),
        new("ブライトピアノ",2,"鍵盤","ピアノ 華やか ロック piano",60,45,8000),
        new("FM エレピ",5,"鍵盤","エレクトリックピアノ 透明 金属 EP",60,80,9000),
        new("チェンバロ",6,"鍵盤","バロック はじく 古典 harpsichord",60,35,2500),
        new("パイプオルガン",19,"鍵盤","教会 壮大 低音 organ",48,1100,12800),
        new("アコーディオン",21,"鍵盤","リード 民族 フォーク accordion",60,680),
        new("スチールギター",25,"ギター","アコギ 弾き語り 明るい steel",55,42),
        new("クリーンギター",27,"ギター","エレキ 透明 バンド clean",55,70),
        new("ミュートギター",28,"ギター","エレキ 短い ファンク muted",55,30,1600),
        new("ドライブギター",30,"ギター","エレキ 歪み ロック distortion",48,60,3900),
        new("ウクレレ",26,"ギター","アコースティック 軽い 南国 ukulele",67,45,2600),
        new("ウッドベース",32,"ベース","低音 ジャズ アコースティック bass",36,200),
        new("スラップベース",36,"ベース","低音 ファンク アタック slap",36,30,3100),
        new("サブベース",38,"ベース","低音 深い シンセ sub",36,220,4800),
        new("アシッドベース",39,"ベース","低音 電子 ダンス acid",36,70,3300),
        new("バイオリン",40,"弦楽器","弓 ソロ ビブラート violin",67,1450,7300),
        new("チェロ",42,"弦楽器","弓 低音 温かい cello",48,1900,8400),
        new("ピチカート",45,"弦楽器","弦 短い はじく pizzicato",60,40,2900),
        new("ハープ",46,"弦楽器","アルペジオ 幻想 harP",60,95,15300),
        new("琴",107,"和楽器","箏 和風 はじく koto",60,35,11500),
        new("三味線",106,"和楽器","和風 民謡 撥 shamisen",55,24,3500),
        new("尺八",77,"和楽器","和風 竹笛 息 shakuhachi",62,1400,9200),
        new("クラリネット",71,"管楽器","木管 丸い ジャズ clarinet",60,640),
        new("オーボエ",68,"管楽器","木管 ソロ クラシック oboe",65,680),
        new("サックス",65,"管楽器","木管 アルト ジャズ sax",55,420),
        new("トランペット",56,"管楽器","金管 華やか ブラス trumpet",60,470),
        new("ホルン",60,"管楽器","金管 柔らかい オーケストラ horn",48,1550,9500),
        new("オカリナ",79,"管楽器","笛 素朴 民族 ocarina",72,400),
        new("オルゴール",10,"打楽器","きらめき 優しい music box",72,26,19000),
        new("ビブラフォン",11,"打楽器","鉄琴 ジャズ 揺れ vibraphone",60,32,13600),
        new("カリンバ",108,"打楽器","親指ピアノ 短い 民族 kalimba",67,22,7500),
        new("スチールドラム",114,"打楽器","金属 南国 steel pan",60,40,7400),
        new("矩形波リード",80,"シンセ","ゲーム 8bit レトロ square",60,32,850),
        new("ノコギリ波リード",81,"シンセ","電子 鋭い EDM saw",60,50,3200),
        new("三角波",82,"シンセ","ゲーム 柔らかい triangle",60,60,1500),
        new("シンセプラック",98,"シンセ","短い 電子 ダンス pluck",60,70,4700),
        new("スーパーソウ",87,"シンセ","電子 厚い EDM リード supersaw",55,350,8300),
        new("クワイア",52,"パッド","声 合唱 幻想 choir",55,3600,17000),
        new("グラスパッド",92,"パッド","透明 きらめき 空間 glass",60,3700,20000),
        new("スペースパッド",99,"パッド","宇宙 浮遊 アンビエント space",48,4800,21700),
        new("レトロドラム",16,"ドラム","ゲーム 8bit 電子 リズム chip",36,9,7300),
        new("ダンスドラム",25,"ドラム","電子 EDM キック リズム dance",36,10,14600),
        new("ローファイドラム",8,"ドラム","ヒップホップ くすみ lo-fi",36,25,11000),
        new("和太鼓セット",48,"ドラム","和楽器 和風 祭り リズム taiko",36,15,16000)
    ];

    // Each entry is a playable, transposed two-second example using its own synthesis path.
    public static Track Phrase(int sound)
    {
        var inst=All[sound];
        var t=new Track{Sound=sound,Name=inst.Name,Volume=87};
        if(inst.Kit)
        {
            Song.AddBeat(t,0,4,4,true);
            t.Add(168,45,38,98);
        }
        else if(inst.Category=="ベース")
        {
            int[] line=[0,0,12,7,5,7];
            for(int i=0;i<line.Length;i++)t.Add(new[]{0,72,96,144,192,288}[i],inst.BaseNote+line[i],i==0?66:i==5?84:38,i%2==0?108:88);
        }
        else if(inst.Category=="パッド"||sound==4)
        {
            foreach(int p in new[]{0,4,7})t.Add(0,inst.BaseNote+p,184,85);
            foreach(int p in new[]{2,7,11})t.Add(192,inst.BaseNote+p,185,82);
        }
        else if(inst.Category is "ギター" or "鍵盤" or "和楽器" or "打楽器")
        {
            int[] phrase=[0,4,7,12,11,7];
            for(int i=0;i<phrase.Length;i++)t.Add(i*48,inst.BaseNote+phrase[i],i==5?110:60,105-6*(i%3));
        }
        else
        {
            int[] phrase=[0,2,7,4,0];
            for(int i=0;i<phrase.Length;i++)t.Add(new[]{0,84,120,192,288}[i],inst.BaseNote+phrase[i],new[]{77,30,65,88,82}[i],99);
        }
        return t;
    }
}
