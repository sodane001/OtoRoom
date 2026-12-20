using static OtoRoom.ToolsUI;
using static System.Math;
using Microsoft.Win32;
namespace OtoRoom;

public partial class Studio
{
    internal RecordPanel Recorder {get;private set;}=null!;
    readonly Button recorderLamp=new(){Width=32,Height=27,Cursor=Cursors.Hand};
    readonly TextBlock recorderTime=Label("",12,"#291515",true,Mono);
    bool lit,checking;
    internal string RecordingLabel=>recorderTime.Text;
    internal bool IsTesting=>testing;
    internal bool RecordingBusy=>loading!=null||rendering!=null;
    void BuildRecorder()
    {
        Recorder=new(this);
        Workspace.AddTool("record","録音","\uE720",Recorder);
        recorderLamp.Click+=(_,_)=>{
            if(Recorder.Active)Recorder.Stop();
            Workspace.Activate("record");
        };
        RecordLight(false);
        SizeChanged+=(_,_)=>UpdateLampWidth();
        ModelChanged+=Recorder.Sync;
        PositionChanged+=Recorder.Position;
        Closed+=(_,_)=>Recorder.Dispose();
    }
    void UpdateLampWidth()
    {
        bool show=(lit||checking)&&ActualWidth>=1120;
        recorderTime.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        recorderLamp.Width=show?108:32;
    }
    internal void RecordLight(bool live,bool pending=false)
    {
        lit=live;checking=pending;counting=false;
        var row=Row();
        row.Put(Glyph(live?"\uE71A":"\uE720",15,live||pending?"#291515":Hot));
        if(recorderTime.Parent is Panel p)p.Children.Remove(recorderTime);
        row.Put(recorderTime);
        recorderTime.Margin=new(5,0,0,0);recorderTime.Text=pending?"テイク確認":"";
        recorderLamp.Content=row;
        recorderLamp.Background=B(live?Hot:pending?"#FFCF75":"#303235");
        recorderLamp.ToolTip=live?"録音を終了して確認":pending?"録音を聴いて追加または保存":"録音ウィンドウを開く";
        UpdateLampWidth();
        if(undoBtn!=null)UpdateTitle();
        if(meterButton!=null)Transport();
    }
    internal void TickRecording(string text,bool count)
    {
        recorderTime.Text=text;
        bool amber=count&&!checking;
        if(amber!=counting){counting=amber;recorderLamp.Background=B(counting?"#FFCF75":Hot);}
    }
    bool counting;
    internal async Task InsertTake(AudioClip take,int destination)
    {
        if(RecordingBusy)throw new InvalidOperationException("現在のファイル処理が完了してから追加してください。");
        if(take.Tick<0||take.Tick>=Song.Limit||destination>=-1&&Song.ClipEnd(take)>Song.Limit)
            throw new InvalidDataException("配置すると曲の上限を超えます。配置位置を前に移動するか、音声素材のみに追加してください。");
        if(destination>=Song.Tracks.Count||destination== -1&&Song.Tracks.Count==64)
            throw new InvalidDataException("トラックの上限は 64 本です。既存のトラックを指定してください。");
        var known=Song.Sources.FirstOrDefault(a=>a.Key==take.AssetKey);
        if(known!=null)take.Source=known;
        else if(Song.Sources.Sum(a=>a.Cost)+take.Source.Cost>AudioAsset.MemoryLimit)
            throw new InvalidDataException("音声容量の上限に達しました。WAV を保存して不要な素材を整理してください。");
        using var cts=loading=new();
        try{
            Busy(true);
            await KeepAudio([take],cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            Audio.StopPreview();
            if(destination== -1){AddClips([take]);return;}
            Checkpoint();Song.RememberAudio(take);
            if(destination>=0){
                Index=destination;Current.Clips.Add(take);ClipSelection=take;Selected.Clear();ItemFocus=false;
            }
            Commit();
            if(destination>=0){Timeline.Reveal();Seek(take.Tick);}
            else Workspace.Activate("media");
        }finally{loading=null;Busy(false);}
    }
}

internal sealed class RecordPanel:DockPanel,IDisposable
{
    readonly Studio s;
    readonly Button input,refresh,layout,format,count,record,stop,play,place,clear,save,destination,relocate;
    internal readonly Button Transcribe;
    readonly CheckBox backing,click;
    readonly TextBlock status,length,position,message;
    readonly ValueBox trim;
    readonly TextBox title;
    readonly RecordingDisplay display;
    readonly StackPanel configuration;
    List<Microphone> devices=[];
    Microphone? selected;
    int channels=1,rate=44100,bars=1,route=-1;
    int at;
    bool finishing,stopping,disposed,restoreClick,restoreLoop;
    IRecorderInput? source;
    TakeBuffer? buffer;
    RecordingSetup? active;
    Microphone? usingInput;
    TaskCompletionSource<bool>? finished;
    internal AudioAsset? Take{get;private set;}
    internal bool Active=>source!=null;
    internal Task Finished=>finished?.Task??Task.CompletedTask;
    internal bool Pending=>Active||finishing||Take!=null;
    internal int At=>at;
    internal RecordPanel(Studio owner)
    {
        s=owner;Background=B(Bg);
        configuration=this.Put(new StackPanel(),Dock.Top);
        StackPanel SettingsRow()
        {
            var r=Row();r.Margin=new(4,3,4,3);
            configuration.Put(Scroll(r,true));return r;
        }
        var head=SettingsRow();
        head.Put(Label("マイク",12,Muted),margin:6);
        input=head.Put(Picker(314,Devices,"Windows の録音デバイスを選択"),margin:2);
        refresh=head.Put(UI.Icon("\uE72C",RefreshDevices,"入力機器を再検出",30,14),margin:1);
        layout=head.Put(Picker(97,()=>ToolsUI.List(new[]{1,2},Channels,channels,k=>{channels=k;Sync();})),margin:2);
        format=head.Put(Picker(107,()=>ToolsUI.List(new[]{44100,48000},Rate,rate,k=>{rate=k;Sync();})),margin:2);
        head.Put(Divider());
        head.Put(Label("遅延補正 ms",11.5,Muted),margin:3);
        trim=head.Put(new ValueBox(0,500,0,64,"声が曲より遅れるときは、ずれた時間だけ先頭を短くします。"),margin:2);
        var sync=SettingsRow();
        sync.Put(Label("予備拍",12,Muted),margin:6);
        count=sync.Put(Picker(86,()=>ToolsUI.List(new[]{0,1,2},Count,bars,n=>{bars=n;Sync();}),"録音の前に小節の拍数を鳴らします。予備拍は録音されません。"),margin:2);
        backing=sync.Put(Check("曲を再生",true,tip:"録音中、赤線の位置から曲をヘッドホンで聴けます。"),margin:8);
        click=sync.Put(Check("メトロノーム",false),margin:6);
        sync.Put(Divider());
        sync.Put(Label("開始位置",11.5,Muted),margin:4);
        position=sync.Put(Label("",13,Accent,true,Mono),margin:3);
        sync.Put(Label("　録音する前にタイムラインで赤線を動かします。",11.5,Muted),margin:2);
        var bottom=new StackPanel();this.Put(bottom,Dock.Bottom);
        var result=Row();result.Margin=new(5,2,5,2);
        bottom.Put(Scroll(result,true));
        result.Put(Label("名前",11.5,Muted),margin:5);
        title=result.Put(new TextBox{Width=170,Height=25,FontSize=12,MaxLength=80,VerticalContentAlignment=VerticalAlignment.Center,Padding=new(5,0,5,0)},margin:2);
        destination=result.Put(Picker(175,Destinations,"録った音の追加先を選ぶ"),margin:3);
        relocate=result.Put(Btn("今の赤線へ",()=>{at=Min(s.PositionTick,s.Song.Limit-1);Sync();},"配置位置だけを現在の再生位置に変更",93,25,Edge),margin:2);
        place=result.Put(Primary("＋ 録音を追加",async()=>await Insert(),125,"音声素材と選んだトラックに追加する"),margin:4);
        save=result.Put(Btn("WAVで保存",SaveWave,"録った音を単独の WAV に保存します。",95,25,Edge),margin:2);
        clear=result.Put(Btn("破棄",Clear,"このテイクを破棄",56,25,Edge),margin:2);
        message=bottom.Put(Label("",11.5,Muted));message.Margin=new(9,4,8,6);
        var actions=Toolbar(this);
        record=actions.Put(Btn(Label("●　録音開始",12,"#2F0A0A",true),Start,"このボタンを押すと選択中のマイクが有効になります。",116,28,"#FA8581"),margin:3);
        stop=actions.Put(Btn("■　録音終了",Stop,"マイクを閉じて内容を確認",108,28,Edge),margin:2);
        play=actions.Put(Btn("▷　試聴・停止",Preview,"録音全体を聴く。もう一度クリックで停止。",120,28,Edge),margin:2);
        Transcribe=actions.Put(Btn("鼻歌を採譜",async()=>{
            if(Take!=null)await s.Transcribe(AudioClip.Create(Take,TakeName,at));
        },"録音を残し、声の高さから音符を作ります。",97,28,"#315957"),margin:2);
        actions.Put(Divider());
        length=actions.Put(Label("00:00.00",18,Ink,true,Mono),margin:4);
        status=actions.Put(Label("",12,Muted,true),margin:8);
        display=this.Put(new RecordingDisplay{Margin=new(7,3,7,5)});
        IsVisibleChanged+=(_,_)=>{if(IsVisible){if(!Pending)RefreshDevices();else Sync();}};
        Name(input,"入力機器を選択");
        Explain("録音開始を押すときだけマイクを開きます。曲を再生するときは音の回り込みを防ぐためヘッドホンを使ってください。");
    }
    static string Channels(int value)=>value==1?"モノラル":"ステレオ";
    static string Rate(int n)=>n==44100?"44.1 kHz":"48 kHz";
    static string Count(int n)=>n==0?"なし":n+" 小節";
    static string Time(double sec){int cs=(int)Floor(sec*100);return $"{cs/6000:00}:{cs/100%60:00}.{cs%100:00}";}
    void Explain(string text,bool warn=false)
    {
        message.Text=text;message.ToolTip=text;message.Foreground=B(warn?"#FFC77C":Muted);
        if(warn)s.Status(text);
    }
    ContextMenu Devices()=>ToolsUI.List(devices,d=>d.Label,selected!,d=>{selected=d;channels=1;Sync();},d=>d.Channels+" ch");
    internal void RefreshDevices()
    {
        if(Pending)return;
        devices=Microphone.Available();
        selected=devices.FirstOrDefault(d=>d==selected)??devices.FirstOrDefault();
        if(selected==null)Explain("録音デバイスがありません。マイクを接続し、Windows のマイクへのアクセスを許可して一覧を更新してください。",true);
        else Explain("録音開始を押すときだけマイクを開きます。曲を再生するときはヘッドホンを使ってください。");
        Sync();
    }
    string Route(int i)=>i switch{-2=>"音声素材のみ",-1=>"新しいトラック",_=>$"{i+1:00}  {s.Song.Tracks[i].Name}"};
    ContextMenu Destinations()=>ToolsUI.List(Enumerable.Range(-2,s.Song.Tracks.Count+2),Route,route,i=>{route=i;Sync();});
    internal void Position(int tick)
    {
        if(!Pending)at=Min(tick,s.Song.Limit-1);
        position.Text=s.Song.Position(at);
    }
    internal void Sync()
    {
        if(!IsVisible&&!Pending)return;
        if(route>=s.Song.Tracks.Count)route=-1;
        Position(s.PositionTick);
        var shown=usingInput??selected;
        Name(input,shown?.Label??"入力機器なし",shown==null?Muted:Ink);
        Name(layout,Channels(active?.Channels??Take?.Channels??channels));Name(format,Rate(active?.Rate??Take?.OriginalRate??rate));Name(count,Count(active?.CountBars??bars));Name(destination,Route(route));
        input.IsEnabled=devices.Count>0;
        bool ready=Take!=null&&!finishing;
        configuration.IsEnabled=!Pending;title.IsEnabled=play.IsEnabled=Transcribe.IsEnabled=save.IsEnabled=clear.IsEnabled=place.IsEnabled=ready;
        relocate.IsEnabled=ready&&route!=-2;destination.IsEnabled=ready;
        record.IsEnabled=!Pending&&selected!=null;stop.IsEnabled=Active&&!stopping;
        if(!Active){
            length.Text=Time(Take?.Frames/(double)Synth.Rate??0);
            status.Text=finishing?"録音を確認中…":ready?"テイクを確認　 ・　"+Rate(Take!.OriginalRate)+"　"+Channels(Take.Channels):selected==null?"入力を確認してください":"録音待機中";
            status.Foreground=B(ready?Accent:Muted);
        }
        display.InvalidateVisual();
    }
    void Start()
    {
        if(selected==null||s.IsTesting)return;
        StartInput(new LiveInput(),selected,new(s.PositionTick,rate,channels,bars,backing.IsChecked==true,click.IsChecked==true,trim.Value));
    }
    internal void StartInput(IRecorderInput mic,Microphone device,RecordingSetup options)
    {
        if(disposed||Pending||s.RecordingBusy){mic.Dispose();Explain("現在のテイクかファイル処理を完了してください。",true);return;}
        restoreClick=s.Audio.Click;restoreLoop=s.Audio.Loop;
        try{
            options.Validate(s.Song);
            at=options.Tick;
            var target=buffer=new(s.Song,options);
            s.Audio.PrepareInput(!s.IsTesting&&(options.Backing||options.CountBars>0||options.Click));
            s.Audio.Click=options.Click;s.Audio.Loop=false;
            finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
            active=options;usingInput=device;source=mic;stopping=false;
            display.Reset();
            int ending=0;
            void EndOnce(Exception? error){
                if(Interlocked.Exchange(ref ending,1)==0)
                    Dispatcher.BeginInvoke(()=>{if(mic==source&&!disposed)FinalizeTake(error);});
            }
            mic.Begin(device,options,(data,bytes)=>{
                try{
                    if(target.Append(data.AsSpan(0,bytes)))Dispatcher.BeginInvoke(()=>{if(mic==source)Stop();});
                }catch(Exception ex){EndOnce(ex);}
            },EndOnce);
            s.Audio.BeginTake(s.Song,options);
            s.RecordLight(true);
            title.Text="録音 "+DateTime.Now.ToString("MMdd-HHmmss");
            Explain("録音中です。「録音終了」か上部の赤い停止ボタンでテイクを確認できます。");
            s.Status("● 録音中　　"+device.Label);Sync();Meter();
        }catch(Exception ex){
            source=null;active=null;usingInput=null;mic.Dispose();buffer?.Dispose();buffer=null;Restore();
            Explain("録音を開始できません。入力機器、マイクの許可、サンプリング周波数を確認してください。 "+ex.Message,true);
            finished?.TrySetResult(false);Sync();
        }
    }
    void Restore()
    {
        s.RecordLight(false);s.Audio.Pause();s.Audio.Click=restoreClick;s.Audio.Loop=restoreLoop;
        s.Seek(Min(at,s.Song.Duration));
    }
    internal void Meter()
    {
        if(buffer==null||active==null||!Active||stopping)return;
        var reading=buffer.Read(display.History);
        display.Show(reading);
        length.Text=Time(reading.Frames/(double)active.Rate);
        s.TickRecording(reading.Remaining>0?"−"+(reading.Remaining/(double)active.Rate).ToString("0.0")+" 秒":length.Text,reading.Remaining>0);
        status.Text=reading.Remaining>0?"予備拍　"+(reading.Remaining/(double)active.Rate).ToString("0.0")+" 秒":
            reading.Over?"入力が大きすぎます。マイクの音量を下げてください。":"● 録音中　　 残り "+Time((buffer.Limit-reading.Frames)/(double)active.Rate);
        status.Foreground=B(reading.Remaining>0?"#FFCF75":Hot);
    }
    internal void Stop()
    {
        if(stopping||!Active)return;
        stopping=true;stop.IsEnabled=false;
        try{source!.End();}
        catch(Exception ex){FinalizeTake(ex);}
    }
    async void FinalizeTake(Exception? error)
    {
        if(source==null||buffer==null)return;
        var inputDevice=source;source=null;var data=buffer;buffer=null;active=null;
        finishing=true;stopping=false;
        try{
            try{inputDevice.Dispose();}catch(Exception ex){error??=ex;}
            Restore();Sync();
            var last=data.Read();
            var take=await Task.Run(()=>data.Finish(AudioAsset.MemoryLimit,default));
            if(disposed)return;
            Take=take;
            display.ReadTake(take,last.Over,data.MaximumLeft,data.MaximumRight);
            string result=error!=null?"入力が中断されました。録音できたところまで確認してください。 "+error.Message:
                last.Full?"録音時間が上限に達しました。テイクを確認してください。":
                last.Over?"音のピークが上限に達しました。音割れがないか試聴してください。":
                "試聴後に「録音を追加」で音声素材に登録できます。録音はまだプロジェクトに保存されていません。";
            s.Status($"録音を終了しました　｜　{take.Frames/(double)Synth.Rate:0.00} 秒");
            Explain(result,last.Full||last.Over||error!=null);
        }catch(Exception ex){display.Reset();Explain(error?.Message??ex.Message,true);}
        finally{
            data.Dispose();finishing=false;
            if(Take==null)usingInput=null;
            if(!disposed){s.RecordLight(false,Take!=null);Sync();}
            finished?.TrySetResult(Take!=null);
        }
    }
    string TakeName=>string.IsNullOrWhiteSpace(title.Text)?"録音":title.Text.Trim();
    internal void Preview()
    {
        if(Take==null)return;
        try{
            if(s.Audio.PreviewSound==Synth.TakePreview)s.Audio.StopPreview();
            else s.Audio.ListenTake(Take,!s.IsTesting);
        }catch(Exception ex){Explain(ex.Message,true);}
    }
    internal async Task Insert(int? target=null)
    {
        if(Take==null||finishing)return;
        finishing=true;Sync();
        try{
            int lane=target??route;
            var clip=AudioClip.Create(Take,TakeName,at);clip.Tags+=" 録音";clip.FadeIn=2;clip.FadeOut=5;
            await s.InsertTake(clip,lane);
            Reset();
            string text=lane== -2?"録音を音声素材に追加しました。":"録音をタイムラインと音声素材に追加しました。";
            Explain(text);s.Status(text);
        }catch(Exception ex){Explain(ex.Message,true);}
        finally{finishing=false;Sync();}
    }
    void SaveWave()
    {
        if(Take==null)return;
        try{
            var dlg=new SaveFileDialog{Title="録音を WAV に保存",Filter="WAV 音声|*.wav",DefaultExt=".wav",FileName=string.Concat(TakeName.Split(Path.GetInvalidFileNameChars()))};
            if(!s.SetExportDirectory(dlg)||dlg.ShowDialog(s)!=true)return;
            WriteWave(dlg.FileName);Explain("WAV を保存しました。 "+dlg.FileName);
        }catch(Exception ex){Explain(ex.Message,true);}
    }
    internal void WriteWave(string path)
    {
        if(Take is not {} audio)throw new InvalidOperationException("録音されたテイクがありません。");
        Atomic(path,tmp=>{using var dest=File.Create(tmp);using var src=audio.OriginalStream();src.CopyTo(dest);});
    }
    void Reset()
    {
        if(s.Audio.PreviewSound==Synth.TakePreview)s.Audio.StopPreview();
        Take=null;usingInput=null;s.RecordLight(false);display.Reset();title.Text="";Sync();
    }
    void Clear()
    {
        if(Take!=null&&MessageBox.Show(s,"この録音を破棄しますか？","録音",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
            Reset();Explain("録音を破棄しました。");
        }
    }
    internal bool ConfirmSwitch()
    {
        if(!Pending)return true;
        s.Workspace.Activate("record");
        if(Active){Stop();s.Status("録音を終了します。テイクを確認してからもう一度操作してください。");return false;}
        if(finishing||s.IsTesting)return false;
        if(MessageBox.Show(s,"未配置の録音があります。録音を破棄して続けますか？\n「いいえ」で録音に戻り、追加または WAV 保存ができます。","録音",
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        Reset();return true;
    }
    public void Dispose()
    {
        disposed=true;
        try{source?.Dispose();}finally{source=null;buffer?.Dispose();buffer=null;finished?.TrySetResult(false);}
    }
}

public sealed partial class Synth
{
    internal const int TakePreview=-10;
    internal void ListenTake(AudioAsset audio,bool live)
    {
        Pause();
        var clip=AudioClip.Create(audio,"録音");
        StartPreview(new Track{Clips=[clip],Volume=86},audio.Frames,TakePreview,live);
    }
}

internal sealed class RecordingDisplay:FrameworkElement
{
    internal float[] History{get;}=new float[640];
    TakeMeter meter;
    bool completed;
    internal RecordingDisplay(){ClipToBounds=true;}
    internal void Reset(){Array.Clear(History);meter=default;completed=false;InvalidateVisual();}
    internal void Show(TakeMeter value){meter=value;InvalidateVisual();}
    internal void ReadTake(AudioAsset take,bool over,double left,double right)
    {
        for(int i=0;i<History.Length;i++)
            History[i]=take.Peak((int)((long)i*take.Frames/History.Length),(int)((long)(i+1)*take.Frames/History.Length));
        meter=new(take.Frames,0,left,right,over,false);completed=true;InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        d.Rect(Field,0,0,w,h);
        if(w<175||h<25)return;
        double span=w-103;
        double X(double db)=>32+span*Clamp(1+db/60,0,1);
        void Bar(int y,double peak,string label){
            d.Txt(label,12,y,11,Ink,true,Mono);
            double db=20*Log10(Max(.00001,peak));
            d.Rect("#3A4043",32,y-4,span,8);
            d.Rect(Accent,32,y-4,X(Min(db,-12))-32,8);
            d.Rect("#F6CD6C",X(-12),y-4,X(Min(db,-3))-X(-12),8);
            d.Rect(Hot,X(-3),y-4,X(db)-X(-3),8);
            d.Txt(peak<.001?"−∞ dB":db.ToString("0.0")+" dB",w-62,y,11,db>=-.1?Hot:Ink,true,Mono);
        }
        Bar(13,meter.Left,"L");Bar(28,meter.Right,"R");
        foreach(int db in new[]{-60,-48,-36,-24,-12,-6,0}){
            if(span<380&&db is -48 or -24 or -6)continue;
            d.Rect(Field,X(db),6,1,28);d.Txt(db.ToString(),X(db)-5,44,10,Muted,false,Mono);
        }
        if(h<76)return;
        double center=(h+59)*.5;
        d.Rect("#16191C",5,56,w-10,h-61);
        for(int i=1;i<12;i++)d.Rect("#252A2D",5+(w-10)*i/12,56,1,h-61);
        d.Rect(Edge,5,center,w-10,1);
        double step=(w-10)/History.Length;
        for(int i=0;i<History.Length;i++){
            double y=History[i]*(h-70)*.5;
            d.Rect(History[i]>.999?Hot:Accent,5+i*step,center-y,Max(1,step),2*y);
        }
        if(h>100)d.Txt(completed?"録音全体":"入力波形　 ・　直近 6.4 秒",14,70,11,Muted,true);
    }
}
