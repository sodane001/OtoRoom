using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal MasterPanel MasterTool {get;private set;}=null!;
    void BuildMaster()
    {
        MasterTool=new(this);
        Workspace.AddTool("master","マスタリング","\uE9D9",MasterTool);
        ModelChanged+=MasterTool.Sync;
    }
    internal void MasterChange(MasterTone tone,bool record=true,bool refresh=true)
    {
        if(!tone.Valid())throw new InvalidDataException("マスターの設定値が範囲外です。");
        if(tone==Song.Mastering)return;
        if(record)Checkpoint();Song.Mastering=tone;Audio.SetMaster(tone);UpdateTitle();
        if(refresh)MasterTool.Sync();
    }
    internal async Task<MasterReading> AnalyzeMaster(CancellationToken token=default)
    {
        if(Recorder?.Active==true)throw new InvalidOperationException("録音を終了してから解析してください。");
        if(rendering!=null||loading!=null)throw new InvalidOperationException("別の処理が実行中です。");
        if(!FlushVst())throw new IOException(CaptureIssue);
        var plan=new AudioExportPlan(Song,new());
        var catalog=Audio.Plugins.Catalog.Copy();
        using var cts=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);
        cancelBtn.Visibility=Visibility.Visible;
        try{
            Status("マスター出力を解析しています…");
            var progress=new Progress<int>(p=>{if(rendering==cts)Status($"マスタリング　｜　曲全体を解析中　{p}%");});
            var scan=new LoudnessScan();
            await RenderWithEditors(plan.Snapshot,editors=>Task.Run(()=>{
                using var engine=new Synth();
                var mix=plan.Mix(0);
                var sessions=editors==null?null:VstRack.Effects(mix).Where(editors.ContainsKey).ToDictionary(f=>f,f=>editors[f]);
                engine.SetupExport(mix,catalog,cts.Token,sessions);
                int end=mix.Frame(mix.Duration)+2*Synth.Rate,prev=-1;
                var buffer=new float[8192];
                for(int i=0;i<end;i+=4096){
                    cts.Token.ThrowIfCancellationRequested();
                    int n=Min(4096,end-i)*2;engine.Read(buffer,0,n);scan.Add(buffer,n);
                    int percent=(int)(100L*i/end);
                    if(percent!=prev){prev=percent;((IProgress<int>)progress).Report(percent);}
                }
            },cts.Token));
            return scan.Result();
        }finally{
            rendering=null;cancelBtn.Visibility=Visibility.Collapsed;
        }
    }
    internal long RevisionNumber=>revision;
    internal void MasterNumber(Knob knob,int value,Func<MasterTone,int,MasterTone> set,string help)
    {
        var original=Song.Mastering;
        var panel=new ParameterPanel(knob,value,n=>Audio.SetMaster(set(original??new(),n) with{Enabled=true}),help);
        var dialog=Dialog("マスタリング　｜　"+knob.Name,panel,389);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        panel.ValidityChanged+=valid=>ok.IsEnabled=valid;
        bool accepted=false;
        try{accepted=dialog.ShowDialog()==true&&panel.InputOk;}
        finally{Audio.SetMaster(original);}
        if(accepted&&panel.Value!=value)MasterChange(set(original??new(),panel.Value) with{Enabled=true});
    }
}
internal sealed class MasterPanel:DockPanel
{
    readonly Studio s;
    readonly Button recipe,scan,apply,history,peakAt;
    internal readonly MasterChart History;
    readonly ScrollViewer controls;
    readonly TextBlock reading;
    readonly CheckBox enabled;
    readonly UniformGrid sections=new(){Columns=3,Margin=new(3,2,3,2)};
    readonly MasterLevels bars;
    internal readonly ValueBox Target;
    long measured=-1;
    Song? measuredSong;
    MasterReading result;
    MasterTone? displayed;
    MasterTone Value=>s.Song.Mastering??new MasterTone(false);
    internal static readonly (string Name,MasterTone Tone,string Tip)[] Presets=[
        ("自然な仕上げ",new(),"軽く圧縮して大きなピークを抑えます。"),
        ("歌声を近くに",new(HighPass:36,Low:-8,Mid:16,High:12,Width:102,Threshold:-20,Ratio:20,Attack:14,Gain:30),"中域と高域を持ち上げて言葉を聞き取りやすくします。"),
        ("ポップス",new(Low:13,Mid:-5,High:16,Width:112,BassMono:92,Threshold:-18,Ratio:24,Attack:21,Drive:8,Gain:38),"低音を中央へ集め、左右を少し広げます。"),
        ("クラブ",new(HighPass:28,Low:24,Mid:-9,High:12,Width:121,BassMono:126,Threshold:-16,Ratio:27,Attack:35,Release:106,Drive:12,Gain:46,Ceiling:-12),"キックのアタックを残し、低域を強調します。"),
        ("アコースティック",new(HighPass:32,Mid:4,High:8,Width:104,Threshold:-15,Ratio:13,Attack:45,Release:260,Gain:8,Ceiling:-15),"演奏の強弱を残し、少しだけ明るくします。"),
        ("ウォーム",new(Low:14,Mid:6,High:-16,Width:95,Threshold:-19,Ratio:20,Drive:20,Gain:10),"柔らかな歪みで音をまとめます。"),
        ("モノラル確認",MasterTone.Flat with{Width=0,Ceiling=-10},"左右を混ぜたときのバランスを確認します。")
    ];
    internal MasterPanel(Studio owner)
    {
        s=owner;Background=B(Bg);
        var top=Toolbar(this);
        enabled=top.Put(Check("マスター処理",false,on=>s.MasterChange(Value with{Enabled=on}),"オンとオフを切り替えて音を比較"),margin:6);
        recipe=top.Put(Picker(139,Recipes,"曲に合う出発点を選択"),margin:3);
        top.Put(Btn("初期化",()=>s.MasterChange(new()),"自然な仕上げに戻す",55,25,Edge),margin:1);
        top.Put(UI.Icon("\uE74E",()=>s.OpenShelf(PresetKind.Master,true),"この設定を保存",27,13),margin:2);
        top.Put(Btn("マイプリセット",()=>s.OpenShelf(PresetKind.Master),"この PC に保存した設定を開く",102,25,Edge),margin:1);
        top.Put(Divider());
        scan=top.Put(Primary("曲全体を解析",()=>_=Scan(),108,"最終出力を無音で解析。曲の長さに応じて時間がかかります。"),margin:3);
        top.Put(Label("目標",11,Muted),margin:4);
        Target=top.Put(new ValueBox(-36,-5,-14,55,"仕上げたい音量の目安（LUFS）"),margin:1);
        top.Put(Label("LUFS",11,Muted),margin:2);
        apply=top.Put(Btn("出力を補正",Match,"解析値と目標値の差を出力ゲインに反映。補正後に再解析してください。",89,25,Edge),margin:4);
        bars=this.Put(new MasterLevels(s){Height=70,Margin=new(6,1,6,3)},Dock.Top);
        var strip=this.Put(new DockPanel{MinHeight=29,Margin=new(6,0,6,1)},Dock.Top);
        history=strip.Put(Btn("音量の推移",ToggleGraph,"解析後に、曲に沿った音量変化とタイムスタンプを表示",88,23,Edge),Dock.Right,1);
        peakAt=strip.Put(Btn("ピークへ",LocatePeak,"推定ピークが最大の位置に赤線を移動します",78,23,Edge),Dock.Right,2);
        reading=strip.Put(Label("",11.5,Muted),margin:3);
        var pages=this.Put(new Grid());
        controls=pages.Put(Scroll(sections));
        History=pages.Put(new MasterChart(s){Visibility=Visibility.Collapsed});
        Target.Edited+=_=>Readout();
        SizeChanged+=(_,_)=>{
            sections.Columns=ActualWidth>=795?3:ActualWidth>=545?2:1;
            bars.Height=Clamp(ActualHeight*.22,40,82);
            UpdateBars();
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();};
    }
    void UpdateBars()
    {
        bars.Visibility=ActualHeight<(History.Visibility==Visibility.Visible?365:199)?Visibility.Collapsed:Visibility.Visible;
    }
    void ToggleGraph()
    {
        bool show=history.IsEnabled&&History.Visibility!=Visibility.Visible;
        History.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        controls.Visibility=show?Visibility.Collapsed:Visibility.Visible;
        history.Content=show?"調整に戻る":"音量の推移";
        history.ToolTip=show?"音質や音量のつまみを表示します":"解析後に、曲に沿った音量変化とタイムスタンプを表示";
        History.UpdatePosition();UpdateBars();
    }
    void LocatePeak()
    {
        if(measuredSong!=s.Song||measured!=s.RevisionNumber||result.Silent){Readout();return;}
        if(History.Visibility!=Visibility.Visible)ToggleGraph();
        s.Seek(History.Tick(result.PeakFrame));History.UpdatePosition();
    }
    internal async Task Scan()
    {
        if(!scan.IsEnabled)return;
        scan.IsEnabled=apply.IsEnabled=false;measured=-1;Readout();
        long revision=s.RevisionNumber;var project=s.Song;
        reading.Text="曲全体を解析中です。キャンセルで中止できます。";reading.ToolTip=reading.Text;
        try{
            var next=await s.AnalyzeMaster();
            if(revision!=s.RevisionNumber||project!=s.Song){s.Status("曲が変更されました。もう一度解析してください。");return;}
            measured=revision;measuredSong=project;result=next;
            s.Status(result.Silent?"音声がありません。ミュートや音量を確認してください。":"マスター出力の解析が完了しました。");
        }catch(OperationCanceledException){s.Status("解析を中止しました。");}
        catch(Exception ex){s.Status("解析できません　"+ex.Message);}
        finally{scan.IsEnabled=true;Readout();}
    }
    void Match()
    {
        if(measuredSong!=s.Song||measured!=s.RevisionNumber||result.Silent||!Target.Accept())return;
        int change=(int)Round(10*(Target.Value-result.Loudness));
        var basis=Value.Enabled?Value:MasterTone.Flat with{Ceiling=-10};
        int gain=Clamp(basis.Gain+change,-180,240);
        s.MasterChange(basis with{Gain=gain,Enabled=true});
        s.Status($"出力ゲインを {gain*.1:0.0} dB に設定しました。上限で音量が変わるため、再解析で確認してください。");
    }
    ContextMenu Recipes()
    {
        var menu=new ContextMenu();
        foreach(var p in Presets){
            var option=new MenuItem{Header=p.Name,ToolTip=p.Tip,IsChecked=p.Tone==(Value with{Enabled=true})};
            option.Click+=(_,_)=>s.MasterChange(p.Tone);menu.Items.Add(option);
        }
        return menu;
    }
    internal void Readout()
    {
        bool valid=measuredSong==s.Song&&measured==s.RevisionNumber&&measured>=0;
        apply.IsEnabled=valid&&!result.Silent;
        history.IsEnabled=valid&&result.Trace?.Points.Length>0;
        peakAt.IsEnabled=history.IsEnabled&&!result.Silent;
        History.Set(valid?result:default,Target.Value);
        if(!valid&&History.Visibility==Visibility.Visible)ToggleGraph();
        string level=valid?$"{MasterReading.Text(result.Loudness)} LUFS　　推定ピーク  {MasterReading.Text(result.TruePeak)} dBTP　　抑揚  {result.Range:0.0} LU　　PCM  {MasterReading.Text(result.Peak)} dBFS　　RMS  {MasterReading.Text(result.Rms)} dBFS　　相関  {result.Correlation:0.00}":
            "「曲全体を解析」で音量の目安、ピーク、時間ごとの変化を確認できます。";
        bool overload=valid&&result.TruePeak>0;
        reading.Text=(overload?"ピーク超過　":"")+level;
        reading.Foreground=B(overload?Hot:valid?Accent:Muted);
        reading.ToolTip=valid?level+"\nピークはサンプル間を 4 倍に補間した目安です。抑揚は 3 秒平均の分布から求めた目安です。"+
            (overload?"\n出力ゲインか出力上限を下げて再解析してください。":"\n「音量の推移」のグラフをクリックすると、その位置へ移動できます。"):level;
    }
    internal void Sync()
    {
        if(!IsVisible)return;
        Readout();var v=Value;
        enabled.IsChecked=v.Enabled;
        string name=Presets.FirstOrDefault(e=>e.Tone==(v with{Enabled=true})).Name??"カスタム";
        Name(recipe,name,v.Enabled?Accent:Muted);
        if(displayed==v)return;
        displayed=v;sections.Children.Clear();
        StackPanel Group(string name,string color)
        {
            var p=sections.Put(new StackPanel{Margin=new(3,0,3,4),Background=B("#2A2E32")});
            var head=p.Put(new DockPanel{Height=26,Background=B(Header)});
            head.Put(new Border{Background=B(color),Width=3});head.Put(Label(name,12,Ink,true),margin:8);return p;
        }
        void Param(StackPanel parent,Knob spec,int initial,Func<MasterTone,int,MasterTone> set,string help,string tint)
        {
            var row=parent.Put(new DockPanel{Height=29,Margin=new(6,0,4,0),ToolTip=help});
            row.Put(Label(spec.Name,11.5,Ink)).Width=83;
            var value=row.Put(Btn(spec.Display(initial),()=>s.MasterNumber(spec,initial,set,help),help,75,22,Field),Dock.Right,1);
            value.Padding=new(1,0,1,0);value.FontSize=11.5;value.Foreground=B(tint);
            var slider=row.Put(new Fader(spec.Low,spec.High,initial,tint){Margin=new(2,0,4,0)});
            bool checkpoint=false;
            slider.Changed=n=>{
                s.MasterChange(set(Value,n) with{Enabled=true},!checkpoint,false);
                checkpoint=true;enabled.IsChecked=true;value.Content=spec.Display(n);Readout();
            };
            slider.Done=()=>{if(checkpoint)Sync();};
            void Reset(object sender,MouseButtonEventArgs e){s.MasterChange(set(Value,spec.Initial) with{Enabled=true});e.Handled=true;}
            value.MouseRightButtonDown+=Reset;slider.MouseRightButtonDown+=Reset;
        }
        const string eq="#6ADDC9",comp="#9BBFFF",final="#FFC174";
        var tone=Group("音質　・　EQ",eq);
        Param(tone,new("低域カット",0,160,22," Hz"),v.HighPass,(p,n)=>p with{HighPass=n},"低い振動を抑えます。0 でオフ。",eq);
        Param(tone,new("低音", -120,120,0," dB",.1),v.Low,(p,n)=>p with{Low=n},"118 Hz 付近から低い帯域を調整します。",eq);
        Param(tone,new("中音",-120,120,0," dB",.1),v.Mid,(p,n)=>p with{Mid=n},"1.15 kHz 付近の声や楽器の存在感を変えます。",eq);
        Param(tone,new("高音",-120,120,0," dB",.1),v.High,(p,n)=>p with{High=n},"6.6 kHz 付近から上の明るさを変えます。",eq);
        var compressor=Group("コンプレッサー",comp);
        Param(compressor,new("しきい値",-48,0,-16," dB"),v.Threshold,(p,n)=>p with{Threshold=n},"圧縮を始める音量です。",comp);
        Param(compressor,new("比率",10,100,16," : 1",.1),v.Ratio,(p,n)=>p with{Ratio=n},"しきい値を超えた分の圧縮比。1 でオフ。",comp);
        Param(compressor,new("アタック",1,100,24," ms"),v.Attack,(p,n)=>p with{Attack=n},"圧縮をかける速さを決めます。",comp);
        Param(compressor,new("リリース",20,1200,160," ms"),v.Release,(p,n)=>p with{Release=n},"音量を戻す時間です。",comp);
        var output=Group("ステレオ　・　最終出力",final);
        Param(output,new("左右の幅",0,180,100," %"),v.Width,(p,n)=>p with{Width=n},"0 でモノラル、100 で元の広がり。",final);
        Param(output,new("低音を中央",0,350,0," Hz"),v.BassMono,(p,n)=>p with{BassMono=n},"低い帯域の左右差を抑えます。0 でオフ。",final);
        Param(output,new("温かみ",0,100,0," %"),v.Drive,(p,n)=>p with{Drive=n},"柔らかい歪みを加えて音を太くします。",final);
        Param(output,new("出力ゲイン",-180,240,12," dB",.1),v.Gain,(p,n)=>p with{Gain=n},"リミッターの前で音量を調整します。",final);
        Param(output,new("出力上限",-180,0,-10," dB",.1),v.Ceiling,(p,n)=>p with{Ceiling=n},"左右連動のリミッターで PCM のピークを抑えます。",final);
    }
    internal void Meter(){if(IsVisible){if(bars.IsVisible)bars.InvalidateVisual();if(History.IsVisible)History.UpdatePosition();}}
}

internal sealed class MasterLevels(Studio s):FrameworkElement
{
    readonly float[] buffer=new float[8192];
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<116||h<25)return;
        d.Rect(Field,0,0,w,h);
        double gr=s.Audio.ReadMonitor(buffer);
        if(!s.Audio.Audible){Array.Clear(buffer);gr=0;}
        double left=0,right=0;
        for(int i=0;i<buffer.Length;i+=2){left=Max(left,Abs(buffer[i]));right=Max(right,Abs(buffer[i+1]));}
        double len=w-111;
        for(int row=0;row<3;row++){
            double y=(row+.5)*h/3,db=row<2?MasterReading.Db(row==0?left:right):gr;
            double size=(row<2?Clamp(1+db/60,0,1):Clamp(db/20,0,1))*len;
            d.Txt(row==0?"L":row==1?"R":"GR",7,y,10.5,Ink,true,Mono);
            d.Rect("#384048",31,y-4,len,8);d.Rect(row==2?"#FFC174":Accent,31,y-4,size,8);
            if(row<2&&size>.9*len)d.Rect("#FFB466",31+.9*len,y-4,size-.9*len,8);
            if(row<2&&size>.9833*len)d.Rect(Hot,31+.9833*len,y-4,size-.9833*len,8);
            for(int k=1;k<10;k++)d.Rect("#9A17191C",31+len*k/10,y-5,1,10);
            d.Txt(MasterReading.Text(db)+" dB",w-73,y,11,Ink,false,Mono);
        }
        ToolTip="L・R は左右のサンプルピーク、GR は圧縮とリミッターで抑えた音量です。";
    }
}
