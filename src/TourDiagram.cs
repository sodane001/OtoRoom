using static System.Math;
namespace OtoRoom;

// Small, editable demonstrations. They never instantiate an audio engine,
// create a project, enumerate hardware or touch user settings.
internal sealed class TourDiagram:DockPanel
{
    readonly Button[] buttons;
    readonly TourSketch? sketch;
    readonly SpectralArt? movie;
    readonly bool session;
    internal TourDiagram(string kind)
    {
        string[] options=kind switch{
            "motion"=>["直線移動","加減速移動","振動","階段移動"],
            "expression"=>["ささやく → 力強く","切ない → 楽しい","悲しい → 怒り"],
            "tempo"=>["変更前","BPM を設定","両方を設定"],
            "scale"=>["背景を表示","音を補正","ガイドなし"],
            "drums"=>["8 ビート","4 つ打ち","空にする"],
            "progression"=>["王道進行","循環進行","小室進行"],
            "backing"=>["メロディ","＋ ベース","＋ コード・ドラム"],
            "arrange"=>["メロディ","＋ トラック","繰り返す"],
            "master"=>["処理前","処理後"],
            "record"=>["録音の例","トラックに追加"],
            "presets"=>["元の音色","＋ EQ","＋ ディレイ"],
            "breath"=>["元のフレーズ","＋ ブレス","＋ 揺れ"],
            "harmony"=>["主旋律","上のハモリ","下のハモリ"],
            "pitch"=>["解析結果","自動補正","1 音を移動"],
            "reverse"=>["通常","逆再生"],
            "textfile"=>["LRC","SRT","VTT","TXT"],
            "pressure"=>["原音","音圧 100 %","音圧 200 %"],
            "plugins"=>["ウィンドウ","楽器","エフェクト"],
            "projects"=>["先頭に固定","ごみ箱へ","元に戻す"],
            "mcp"=>["キーの保存","添付","YouTube"],
            "mp4api"=>["MP4 を送信","互換モード"],
            "vocaloidSync"=>["音符を描く","歌詞を入力","同期を確認"],
            "voiceShape"=>["ピッチ","切なく","力強く"],
            "voiceCapture"=>["鼻歌","採譜","歌声の変換"],
            "layout"=>["作曲","ミックス","映像・歌詞"],
            "history"=>["音符を追加","音源を変更","エフェクトを追加"],
            "monitor"=>["再生中","負荷が高い例"],
            "scenes"=>["夜の街","ネオン街道","花万華鏡","渦巻銀河"],
            "visual"=>["光のリング","星の軌道","上下ミラー","波の稜線"],
            _=>["ド・ミ・ソ","長さを変更","音を追加"]
        };
        var bar=this.Put(new DockPanel{Height=32,Background=B("#303338")},Dock.Top);
        bar.Put(Label("操作例",11.5,Muted,true),margin:10);
        var row=Row();
        bar.Put(new ScrollViewer{Content=row,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
        buttons=options.Select((s,i)=>row.Put(Btn(s,()=>Choose(i),s,double.NaN,26),margin:1)).ToArray();
        foreach(var b in buttons){b.Focusable=true;b.FontSize=12.5;}
        session=kind=="scenes";
        if(session||kind=="visual")movie=this.Put(new SpectralArt());
        else sketch=this.Put(new TourSketch(kind));
        Choose(kind switch{"tempo" or "backing" or "arrange" or "breath" or "presets"=>2,"expression" or "drums" or "visual" or "scenes" or "monitor" or "textfile" or "progression" or "scale"=>0,_=>1});
    }
    internal void Choose(int index)
    {
        for(int i=0;i<buttons.Length;i++){
            buttons[i].Background=B(i==index?"#315955":"#303338");buttons[i].Foreground=B(i==index?Accent:Ink);
        }
        if(movie!=null){
            var style=new VisualStyle(Mode:(session?new[]{8,9,10,15}:new[]{1,7,6,4})[index],
                Palette:(session?new[]{10,11,12,17}:new[]{0,7,1,2})[index],ShowTitle:false);
            movie.SetPalette(style);movie.Sound.Illustration(style);movie.Picture("","",.3,1.2);
        }
        sketch?.Set(index);
    }
}

internal sealed partial class TourSketch:FrameworkElement
{
    const string Blue="#78C8FE",Peach="#FFBA80",Pink="#FF9BC3",Grey="#2B3239",Purple="#C3AAF7";
    readonly string kind;
    int option;
    double w;
    readonly bool[,] drums=new bool[3,16];
    double dx=.56,dy=.77;
    internal TourSketch(string kind){
        this.kind=kind;ClipToBounds=true;
        if(kind is "motion" or "expression" or "drums"){
            Cursor=Cursors.Hand;
            ToolTip=kind=="drums"?"マスを押してリズムを変えてみましょう":"ドラッグで変化の形を試せます";
        }
    }
    internal void Set(int index)
    {
        option=index;
        if(kind=="drums"){
            for(int i=0;i<16;i++){
                drums[0,i]=option!=2&&i%2==0;
                drums[1,i]=option!=2&&i%8==4;
                drums[2,i]=option==0?i is 0 or 7 or 8 or 10:option==1&&i%4==0;
            }
        }
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if(w<5)return;
        var p=e.GetPosition(this);
        if(kind is "motion" or "expression"){
            CaptureMouse();PointAt(p);e.Handled=true;
        }else if(kind=="drums"&&p.X>=84&&p.X<w-12&&p.Y>=25&&p.Y<121){
            int row=(int)((p.Y-25)/32),i=Clamp((int)((p.X-84)*16/(w-96)),0,15);
            drums[row,i]=!drums[row,i];InvalidateVisual();e.Handled=true;
        }
    }
    void PointAt(Point p){
        double a=kind=="motion"?53:79;
        dx=Clamp((p.X-a)/Max(2,w-a-20),.06,.94);dy=Clamp((119-p.Y)/89,0,1);InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured)PointAt(e.GetPosition(this));}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
    protected override void OnRender(DrawingContext d)
    {
        w=ActualWidth;if(w<230||ActualHeight<16)return;
        d.Rect("#181D21",0,0,w,ActualHeight);
        switch(kind){
            case "pitch":PitchChart(d);break;
            case "reverse":case "pressure":ClipChart(d);break;
            case "plugins":case "projects":LibraryChart(d);break;
            case "mcp":case "mp4api":AiChart(d);break;
            case "vocaloidSync":VocaloidChart(d);break;
            case "voiceCapture":case "voiceShape":VoiceSketch(d);break;
            case "textfile":case "history":TextChart(d);break;
            case "layout":LayoutChart(d);break;
            case "monitor":LoadChart(d);break;
            case "motion":case "expression":Curve(d);break;
            case "drums":Drums(d);break;
            case "tempo":Tempo(d);break;
            case "progression":Chords(d);break;
            case "backing":case "arrange":Tracks(d);break;
            case "presets":case "record":case "master":Wave(d);break;
            default:Roll(d);break;
        }
    }
    void Grid(DrawingContext d,double x,double span,int cells,int h=96)
    {
        for(int i=0;i<=cells;i++){
            double a=x+i*span/cells;
            d.Rect(i%4==0?"#46505B":Grey,a,22,1,h);
            if(i%4==0&&i<cells)d.Txt((i/4+1).ToString(),a+4,11,11,Muted,true,Mono);
        }
    }
    void Curve(DrawingContext d)
    {
        bool voice=kind=="expression";
        double l=voice?79:53,span=w-l-20;
        Grid(d,l,span,16,101);
        string a=voice?new[]{"力強く","楽しい","怒り"}[option]:"100%",b=voice?new[]{"ささやく","切ない","悲しい"}[option]:"0%";
        d.Txt(a,9,29,12,voice?Pink:Accent,true);d.Txt(b,9,119,12,voice?Purple:Muted,true);
        for(int i=0;i<5;i++)d.Rect(Grey,l,30+i*22.25,span,1);
        MotionKind method=voice?MotionKind.Smooth:new[]{MotionKind.Linear,MotionKind.Ease,MotionKind.Wave,MotionKind.Steps}[option];
        var lane=new MotionLane("Gain",[new(0,3,method,Count:4),new((int)Round(dx*1000),(int)Round(dy*100),method,Count:3),new(1000,98)]);
        var color=voice?Pink:Accent;
        Point Position(double tick)=>new(l+tick*.001*span,119-.89*lane.Value(tick));
        var pen=new Pen(B(color),2.1);var shadow=new Pen(B(Alpha(color,"2A")),1.8);
        var prev=Position(0);
        for(int i=1;i<=span;i++){
            var p=Position(i/span*1000);
            d.DrawLine(shadow,p,new(p.X,120));d.DrawLine(pen,prev,p);prev=p;
        }
        foreach(var point in lane.Points){
            var center=Position(point.Tick);
            d.PushTransform(new RotateTransform(45,center.X,center.Y));
            d.Rect(Ink,center.X-4,center.Y-4,8,8);d.Pop();
        }
        d.Txt("点をドラッグ",w-98,11,11,Ink,true);
    }
    void Drums(DrawingContext d)
    {
        double width=(w-96)/16;
        string[] label=["ハイハット","スネア","キック"],color=[Peach,Pink,Accent];
        for(int i=0;i<3;i++){
            d.Txt(label[i],10,40+i*32,12,color[i],true);
            for(int j=0;j<16;j++){
                double x=84+j*width;
                if(i==0&&j%4==0)d.Txt((1+j/4).ToString(),x+4,12,11,Muted,true,Mono);
                d.Rect(drums[i,j]?color[i]:j%4==0?"#404A52":"#292F35",x+1,25+i*32,width-2,29);
            }
        }
        d.Txt("マスをクリック",w-98,12,11,Ink,true);
    }
    void Tempo(DrawingContext d)
    {
        double width=(w-69)/8;
        d.Txt("BPM",10,14,11,Muted,true);d.Txt("拍子",10,107,11,Muted,true);
        d.Txt("140",10,32,13,Ink,true,Mono);d.Txt("112",10,76,13,Ink,true,Mono);
        for(int i=0;i<8;i++){
            double x=53+i*width,top=option>0&&i>=4?32:76;
            d.Txt((i+1).ToString(),x+3,12,11,Muted,true,Mono);
            d.Rect(i==4?"#696161":Edge,x,24,1,100);
            d.Rect("#263D40",x,top,width,92-top);
            d.Rect(Accent,x,top,width,2);
            if(option>0&&i==4)d.Rect(Accent,x,top,2,76-top);
            if(i==0||i==4&&option>0)d.DrawEllipse(B(Ink),null,new Point(x,top+1),4,4);
            int n=i>=4&&option==2?3:4;
            if(i%4==0)d.Txt(n+"/4",x+4,105,12,Peach,true,Mono);
            for(int j=0;j<n;j++)d.Rect(j==0?Peach:Edge,x+width*j/n,116,width/n-2,5);
        }
    }
    void Chords(DrawingContext d)
    {
        string[][] names=[["F","G","Em","Am"],["C","Am","Dm","G"],["Am","F","G","C"]];
        int[][] keys=[[5,7,4,9],[0,9,2,7],[9,5,7,0]];
        double width=(w-22)/4;
        for(int i=0;i<4;i++){
            double x=12+width*i;
            d.Rect(Grey,x,12,width-4,111);
            d.Txt(names[option][i],x+10,31,18,Ink,true);
            int key=keys[option][i];
            foreach(int a in new[]{key,key+(key is 0 or 5 or 7?4:3),key+7})
                d.Rect(i==0?Accent:Blue,x+10,110-(a+5)%12*5,width-24,4);
        }
    }
    void Tracks(DrawingContext d)
    {
        double x=79,span=w-x-13;Grid(d,x,span,16,100);
        bool band=kind=="backing";
        string[] labels=["メロディ",band?"ベース":"ピアノ",band?"コード":"ベース","ドラム"],colors=[Accent,Purple,Blue,Peach];
        for(int i=0;i<4;i++){
            double y=23+i*25;
            d.Txt(labels[i],10,y+11,12,i<2||band?Ink:Muted,true);
            d.Rect("#252A32",x,y,span,23);
            if(i>0&&(option==0||!band&&i>1||option==1&&i>1))continue;
            int beats=band||option==2?4:2;
            for(int q=0;q<beats;q++){
                double a=x+span*q/4;
                d.Rect(Alpha(colors[i],"49"),a,y,span/4-2,23);d.Rect(colors[i],a,y,span/4-2,2);
                for(int j=0;j<4;j++)d.Rect(colors[i],a+j*span/16+3,y+5+(i*4+j*8+q*2)%13,span/16-6,3);
            }
        }
        d.Rect(Hot,x+span*.43,6,1.5,119);
    }
    void Wave(DrawingContext d)
    {
        bool master=kind=="master",preset=kind=="presets";
        string label=master?option==1?"出力を補正":"入力":preset?new[]{"シンセ音色","EQ","EQ  +  Delay"}[option]:option==1?"録音テイク  01":"マイクの入力例";
        string color=master?Peach:preset?Blue:option==1?Accent:Pink;
        d.Txt(label,15,18,12,color,true);
        d.Rect(Edge,14,77,w-28,1);
        for(int i=0;i<w-28;i+=2){
            double t=i/(w-28),amp=Abs(Sin(t*7.5*PI+.1))*(.65+.35*Cos(t*4*PI))+.16;
            if(master&&option==1)amp=Min(1,amp*1.92);
            if(preset&&option>0)amp*=.79+.21*Sin(t*68);
            if(preset&&option==2)amp+=.29*Abs(Cos(t*7.5*PI-.1));
            double height=Min(43,41*amp*(.55+.25*Sin(i*4.1)+.19*Cos(i*1.18)));
            d.Rect(color,14+i,77-height,1.8,height*2);
        }
        if(master)for(int i=0;i<32;i++)d.Rect(i<22?Accent:i<28?Peach:Hot,w-157+i*4.4,13,3.3,i<23+option*4?8:2);
    }
    void Roll(DrawingContext d)
    {
        double x=49,span=w-x-14;Grid(d,x,span,16,104);
        bool scale=kind=="scale",voice=kind is "breath" or "harmony";
        for(int i=0;i<12;i++){
            bool ok=i is 0 or 2 or 4 or 5 or 7 or 9 or 11;
            double y=119-i*8.5;
            d.Rect(ok?"#BBC5CF":"#4F5861",10,y,ok?35:23,7.5);
            if(ok&&scale&&option!=2)d.Rect("#24413F",x,y,span,7.5);
        }
        string[] lyric=["き","み","に","と","ど","け"];
        int[] keys=voice?[3,5,6,5,6,8]:[0,4,7,9,7,4,2,0];
        int limit=voice?6:scale||option==2?8:3;
        for(int i=0;i<limit;i++){
            int pitch=scale&&i is 2 or 5?keys[i]-(option==1?0:1):keys[i];
            double left=x+span*(voice?(i*2+(i>=3?2:0)):i*2)/16;
            double width=span*(voice&&i==5?4:!voice&&!scale&&i==2&&option==1?6:2)/16-3;
            if(kind=="breath"&&option==2)left+=Sin(i*8)*2;
            double y=119-pitch*8.5;
            bool outOfScale=scale&&i is 2 or 5&&option!=1;
            if(kind=="harmony"&&option!=0)d.Rect(Purple,left,y+(option==1?-25.5:25.5),width,7.8);
            d.Rect(voice?Pink:outOfScale?Hot:Accent,left,y,width,7.8);
            if(voice)d.Txt(lyric[i],left+4,y-9,11,Ink,true);
            if(i==2&&kind=="breath"&&option>0){
                d.Rect(Blue,x+span*.39,100,span*.094,6);
                d.Txt("息",x+span*.4,88,11,Blue,true);
            }
        }
        d.Rect(Hot,x+span*.32,7,1.3,120);
    }
}
