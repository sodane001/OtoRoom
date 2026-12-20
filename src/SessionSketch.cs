using static System.Math;
namespace OtoRoom;

internal sealed partial class TourSketch
{
    void PitchChart(DrawingContext d)
    {
        double span=w-65;
        Grid(d,43,span,16,99);
        for(int i=0;i<5;i++){
            double y=32+i*20;
            d.Txt(new[]{"E4","D♯4","D4","C♯4","C4"}[i],7,y,11,Muted,true);
            d.Rect(Grey,43,y+9,span,1);
        }
        double[] offsets=[6,-7,5,-5];
        int[] pitches=[0,2,3,2];
        for(int i=0;i<4;i++){
            double x=45+i*span*.25,width=span*.25-6,y=112-pitches[i]*20;
            var color=i==2?Peach:Accent;
            double target=y+(option==0?offsets[i]:option==2&&i==2?-20:0);
            d.Rect(Alpha(color,"36"),x,target-8,width,16);
            for(int k=0;k<width;k++){
                double wav=Sin(k/width*21)*2;
                d.Rect(Muted,x+k,y+offsets[i]+wav,1.4,1);
                d.Rect(color,x+k,target+wav,1.5,2);
            }
        }
    }
    void ClipChart(DrawingContext d)
    {
        double width=w-28;
        for(int i=0;i<width;i+=2){
            double t=i/width;
            if(kind=="reverse"&&option==1)t=1-t;
            double v=Exp(-(t*4%1)*2.6)*(.55+.42*Abs(Sin(724*t)))*(1-.59*t);
            double height=42*v;
            if(kind=="pressure")height*=1+option*1.8/(1+5*v);
            d.Rect(Accent,14+i,72-height,1.3,height*2);
        }
        d.Rect(Grey,14,72,width,1);
        d.Txt(kind=="reverse"&&option==1?"終わりから再生  →":"先頭から再生  →",14,13,11.5,Muted,true);
    }
    void LibraryChart(DrawingContext d)
    {
        bool pack=kind=="plugins",deleted=option==1;
        d.Txt(pack?"Glass Garden    /    .otoroomp":deleted?"ごみ箱    /    元の場所に戻す":"プロジェクト一覧",16,16,12,Muted,true);
        string[] rows=pack?["硝子の演奏室","硝子の鍵盤","朝露エコー"]:deleted?["春の小道"]:["春の小道","夜の街","星のしずく"];
        for(int i=0;i<rows.Length;i++){
            double y=44+i*31;
            bool active=i==(pack?option:0);
            d.Rect(active?"#264A46":Grey,14,y-13,w-28,26);
            d.Txt(rows[i],24,y,12.5,active?Accent:Ink,active);
            string action=pack?new[]{"表示","試聴","追加"}[i]:i>0?"整理":deleted?"復元":option==0?"固定中":"復元済み";
            d.Txt(action,w-85,y,12,active?Accent:Muted,true);
        }
    }
    void VoiceSketch(DrawingContext d)
    {
        bool hum=kind=="voiceCapture",input=hum&&option==0;
        d.Txt(hum?"鼻歌から自動採譜":"ピアノロール　／　調声",14,13,12,Ink,true);
        double step=(w-31)/7;
        if(step<=0)return;
        double[] rise=[0,2,4,5,4,2,0];
        var pen=new Pen(B(Peach),1.8);
        for(int i=0;i<7;i++){
            double x=15+i*step,y=77-rise[i]*8;
            d.Rect(Grey,x,28,1,61);
            if(!input)d.Rect(hum&&option==2?Purple:Accent,x,y-6,step-3,13);
            if(hum&&option==2)d.Txt("そらのひかりよ"[i].ToString(),x+3,y,10,Dark,true);
            else{
                double Y(double t)=>y+(input?5*Sin(t*14):option switch{
                    1=>12*Exp(-t*6)+4*Sin(t*14)*t+9*t*t,
                    2=>4*Exp(-t*8)-3*t,
                    _=>5*Sin(6*t)+2*Cos(11*t)});
                Point last=new(x,Y(0));
                for(int k=1;k<=36;k++){
                    var next=new Point(x+(step-3)*k/36,Y(k/36.0));
                    d.DrawLine(pen,last,next);last=next;
                }
            }
        }
        d.Rect("#264A46",12,94,w-24,27);
        string[] captions=hum?["録音した声の高さ","7 音　／　ピアノで試聴","UTAU　→　VOCALOID7"]:["音符の上をドラッグ","語尾を下げて余韻を残す","歌い始めを強く、音程を安定させる"];
        d.Txt(captions[option],19,107,12,Accent,true,max:w-36);
    }
    void VocaloidChart(DrawingContext d)
    {
        d.Txt("ピアノロール",13,15,12,Ink,true);
        d.Txt(option==2?"✓ 同期済み":"● 自動同期",w-96,15,12,Accent,true);
        d.Rect(Grey,12,31,w-24,52);
        double unit=(w-24)/6;
        for(int i=1;i<6;i++)d.Rect("#444951",12+unit*i,31,1,52);
        for(int i=0;i<4;i++){
            double x=13+unit*(i+1),y=i is 1 or 2?36:59;
            d.Rect(option==1&&i>=2?Ink:Purple,x,y,unit-4,19);
            d.Txt((option==0?"ああああ":"あおそら")[i].ToString(),x+5,y+9,12,Dark,true);
        }
        d.Rect("#264A46",12,91,w-24,30);
        d.Txt(option switch{0=>"空白をクリックして音符を追加",1=>"歌詞　 そら　　 Enter で反映",_=>"VOCALOID7　　あ・お・そ・ら"},20,106,12,Accent,true,max:w-36);
    }
    void AiChart(DrawingContext d)
    {
        if(kind=="mp4api"){
            d.Txt("OpenAI    /    GPT-6.3 Astra",15,18,12,Muted,true);
            d.Rect(Grey,14,35,w-28,33);
            d.Txt("演奏.mp4　　 曲のテンポと楽器を教えて",23,51,12.5,Ink,true);
            d.Rect("#264A46",14,78,w-28,39);
            d.Txt(option==1?"✓ MP4 互換モード　 音声 ＋ 静止画":"□ MP4 互換モード　 動画を直接送信",23,98,12,Accent,true);
            return;
        }
        bool key=option==0,video=option==2;
        d.Txt(key?"API　 /　接続先ごとに保管":video?"公開動画　 /　Google Gemini":"＋ 添付　 /　今回の指示のみ",15,18,12,Muted,true);
        d.Rect(Grey,14,35,w-28,33);
        d.Txt(key?"API キー　　●●●●●●●●":video?"動画の BPM を調べて　＋ リンク":"メロディ.mid　　歌詞.txt",23,51,12.5,Ink,true);
        d.Rect("#264A46",14,78,w-28,39);
        d.Txt(key?"✓ キーを暗号化して保存":video?"✓ 動画として送信（1）":"添付 2 件　　× で外す",23,98,12,Accent,true);
        if(w>=310){
            d.Rect(Accent,w-114,84,94,27);
            d.Txt(key?"API を接続":"送信",w-(key?98:80),98,12,Dark,true);
        }
    }
    void TextChart(DrawingContext d)
    {
        string[][] examples=[
            ["[00:00.00]空の向こうへ","[00:02.50]君と歩く"],
            ["1","00:00:00,000 --> 00:00:02,500","空の向こうへ"],
            ["WEBVTT","","00:00:00.000 --> 00:00:02.500","空の向こうへ"],
            ["空の向こうへ","君と歩く"]
        ];
        bool history=kind=="history";
        string[] lines=history?["音符を追加","音源を変更","エフェクトを追加"]:examples[option];
        for(int i=0;i<lines.Length;i++){
            double y=21+i*30;
            bool active=history&&option==i;
            if(history)d.Rect(active?"#264A46":Grey,14,y-13,w-28,26);
            string prefix=history?(active?"▶  ":"    ")+(i+1)+"     ":"";
            d.Txt(prefix+lines[i],21,y,12.5,active?Accent:history&&i>option?Muted:Ink,active);
        }
    }
    void LayoutChart(DrawingContext d)
    {
        string[][] names=[
            ["タイムライン","ピアノロール","コード","プロパティ"],
            ["タイムライン","ミキサー","負荷","エフェクト"],
            ["映像","タイムライン","歌詞","マーカー"]
        ];
        double a=(w-25)*(option==2?.735:.676);
        for(int i=0;i<4;i++){
            double split=i>=2?64:option==2?80:47;
            double x=i<2?10:15+a,y=i%2==0?9:13+split;
            d.Rect(new[]{"#245953","#564378","#384B64","#663C54"}[i],x,y,i<2?a:w-25-a,i%2==0?split:110-split);
            d.Txt(names[option][i],x+6,y+15,11,Ink,true);
        }
    }
    void LoadChart(DrawingContext d)
    {
        d.Txt("CPU",13,13,11,Accent,true);
        d.Txt("音声",63,13,11,Peach,true);
        for(int i=0;i<3;i++){
            d.Txt((100-i*50)+"%",11,34+39*i,11,Muted);
            d.Rect(i==0?Hot:Edge,54,34+39*i,w-64,1);
        }
        for(int i=0;i<2;i++){
            Point PointAt(double u){
                double load=i==0?13+4*Sin(28*u):30+19*u+6*Sin(38*u);
                if(i==1&&option==1)load+=63*Exp(-Pow((u-.725)*15,2));
                return new(54+u*(w-64),112-.78*load);
            }
            var pen=new Pen(B(i==0?Accent:Peach),1.7);
            for(int j=1;j<=110;j++)d.DrawLine(pen,PointAt((j-1)/110d),PointAt(j/110d));
        }
    }
}
