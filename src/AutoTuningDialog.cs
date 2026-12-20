using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    readonly List<Button> tuneActions=[];
    void AddTuneAction(StackPanel row)
    {
        var button=row.Put(Btn("AI 調声…",OpenAutoTuning,"歌い方を言葉で指定します。選択中の音符またはアイテムの歌声が対象です。",77,27,"#315957"),margin:2);
        tuneActions.Add(button);button.Visibility=Visibility.Collapsed;
    }
    internal async void OpenAutoTuning()
    {
        if(!CanAutoTune||Recorder.Active||VstBusy||rendering!=null||VocaloidTyping){
            Status("録音や入力を終えて、UTAU または VOCALOID:AI の歌声を選んでください。");return;
        }
        if(TuneScope(true).Length==0){Status("休符・ブレスを除く歌声の音符がありません。");return;}
        var original=Item;long savedRevision=revision;
        var view=new AutoTuningDialog(this);
        var window=Dialog("AI 調声　｜　歌い方を指定",view,570);
        var ok=MelodyTools.Accept(window,"調声を反映");
        view.CanApply=b=>ok.IsEnabled=b;ok.IsEnabled=view.Valid;
        window.Closed+=(_,_)=>view.Close();
        window.Loaded+=(_,_)=>{view.Words.Focus();view.Words.SelectAll();};
        try{
            if(window.ShowDialog()!=true||!view.Valid||view.Plan==null)return;
            if(original!=Item||savedRevision!=revision){Status("編集内容が変わりました。歌声を選び直してください。");return;}
            await CommitAutoTuning(view.Plan);
        }catch(Exception e){if(testing)throw;Error(e);}
    }
}

internal sealed class AutoTuningDialog:StackPanel
{
    readonly Studio studio;
    readonly TextBlock status=Label("",11.8,Muted),summary=Label("",12,Ink,true);
    readonly TextBlock stats=Label("",11.5,Muted);
    readonly MelodyGraph graph=new();
    readonly StackPanel settings;
    readonly Button api,local,listenBefore,listenAfter;
    readonly CheckBox before;
    readonly ValueBox intensity=new(1,100,100,66);
    internal readonly TextBox Words=new(){Height=49,Padding=new(6,4,6,4),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
        VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    internal Action<bool>? CanApply;
    internal AutoTuning? Plan;
    internal bool Valid=>Plan!=null&&active==null&&Plan.Count!=0&&intensity.Valid;
    bool whole,keep=true,closed;
    VoiceAdvice? advice;
    string label="";
    CancellationTokenSource? active;

    internal AutoTuningDialog(Studio owner)
    {
        studio=owner;
        bool yamaha=owner.EditingVocaloid;
        whole=owner.TuneScope(false).Length==0;
        var heading=this.Put(new DockPanel());
        heading.Put(Label(yamaha?"VOCALOID7":"UTAU",12,Accent,true),Dock.Right);
        heading.Put(Label("どんな歌い方にしますか？",14,Ink,true));
        settings=this.Put(new StackPanel());
        settings.Put(Words);Words.Margin=new(0,8,0,6);
        Words.TextChanged+=(_,_)=>{advice=null;Refresh();};
        var examples=settings.Put(Row());
        foreach(string text in new[]{"切なく","力強く","ささやく","明るく","自然に","まっすぐ"}){
            examples.Put(Btn(text,()=>{Words.Text=text;Local();},"ローカルで試す",77,24,Edge)).Margin=new(0,0,6,0);
        }
        var choices=settings.Put(Row());choices.Margin=new(0,6,0,6);
        var scope=MelodyTools.Choice(choices,"対象",new[]{false,true},whole,
            x=>x?$"アイテム全体　{owner.TuneScope(true).Length} 音":$"選択中　{owner.TuneScope(false).Length} 音",
            x=>{whole=x;if(label=="AI の提案")advice=null;Refresh();},157);
        scope.IsEnabled=!whole;
        var mix=choices.Put(new StackPanel{Margin=new(5,5,14,5)});
        mix.Put(Label("強さ（%）",11.5,Muted)).Margin=new(0,0,0,4);
        mix.Put(intensity);intensity.Edited+=_=>Refresh();
        choices.Put(Check("既存のピッチカーブを残す",true,x=>{keep=x;Refresh();},
            "手描きカーブや手動のしゃくり・語尾がある音は、その音程を優先します。")).Margin=new(7,19,0,0);
        var actions=this.Put(Row());
        local=actions.Put(Btn("ローカルで試す",Local,"通信しません。定番の歌い方や語尾・ビブラートの指定に対応します。",133,29,Edge));
        api=actions.Put(Btn(owner.Chat==null?"AI 連携を開く":"AI に提案を依頼",()=>_=Ask(),
            owner.Chat==null?"この画面を閉じ、AI 連携の接続画面に移動します。":"接続先の API を 1 回呼び出します。利用料金が発生する場合があります。",157,29,"#315957"),margin:6);
        this.Put(ToolsUI.Note(owner.Chat==null?
            "ローカルは通信なしで使えます。自由な指示で提案を受けるには AI 連携で API に接続します。":
            "AI に依頼すると、指示と音符数を接続先に送ります。API の利用料金がかかる場合があります。")).Margin=new(0,6,0,4);
        this.Put(graph);graph.Height=105;
        this.Put(summary);this.Put(stats).Margin=new(0,4,0,2);
        var audition=this.Put(Row());
        before=audition.Put(Check("変更前の線を表示",false,_=>ShowPreview()));
        listenBefore=audition.Put(Btn("▷  変更前",()=>_=Listen(false),"元の音符を試聴",92,25,Edge),margin:9);
        listenAfter=audition.Put(Btn("▷  調声後",()=>_=Listen(true),"反映する前に試聴",92,25,"#315957"),margin:2);
        if(yamaha)listenBefore.Visibility=listenAfter.Visibility=Visibility.Collapsed;
        this.Put(status);status.TextWrapping=TextWrapping.Wrap;status.Margin=new(0,7,0,0);
        Words.Text="切なく、語尾に深いビブラート";Local();
    }
    void Message(string message,bool error=false){status.Text=message;status.Foreground=B(error?Hot:Muted);}
    void UpdateActions()
    {
        settings.IsEnabled=local.IsEnabled=active==null;
        api.Content=active!=null?"中止":studio.Chat==null?"AI 連携を開く":"AI に提案を依頼";
        listenBefore.IsEnabled=listenAfter.IsEnabled=Plan!=null&&active==null;
        before.IsEnabled=Plan!=null;
        CanApply?.Invoke(Valid);
    }
    void ShowPreview()=>graph.Show(Plan==null?studio.TuneScope(whole):before.IsChecked==true?Plan.Original:Plan.Result,studio.EditingVocaloid);
    void Refresh()
    {
        studio.Audio.StopPreview();
        Plan=null;
        var notes=studio.TuneScope(whole);
        if(advice!=null&&notes.Length>0){
            Plan=new(studio.Song,studio.Item,notes,advice,intensity.Value,keep);
            summary.Text=$"{label}　／　{advice.Name}　　{Plan.Count} 音を変更　・　ピッチを保護 {Plan.Preserved} 音";
            stats.Text="目安　　"+Plan.Summary;
            Message(Plan.Count==0?"すでに同じ調声です。":"音符の位置・長さ・歌詞は変わりません。反映後は一度で元に戻せます。");
        }else{
            summary.Text="歌い方を指定して提案を作成してください。";stats.Text="";
            Message("例　力強く、語尾は下げて。　／　切なく、だんだん強く。");
        }
        ShowPreview();UpdateActions();
    }
    void Local()
    {
        advice=VoiceAdvice.Local(Words.Text);label="ローカル";Refresh();
        if(advice==null)Message("定番の歌い方から選ぶか、AI に提案を依頼してください。",true);
    }
    internal async Task Ask()
    {
        if(active!=null){active.Cancel();return;}
        if(studio.Chat is not {} chat){
            Window.GetWindow(this)?.Close();studio.Workspace.Activate("mcp");return;
        }
        using var cancel=active=new();
        advice=null;Refresh();Message("歌い方を AI に相談しています…");
        try{
            var task=chat.ProposeVoice(Words.Text,studio.TuneScope(whole).Length,cancel.Token);
            studio.AiTool.Sync();
            var suggestion=await task;
            if(closed||cancel.IsCancellationRequested||studio.Chat!=chat)return;
            advice=suggestion;label="AI の提案";Refresh();
        }catch(OperationCanceledException){Message("提案の依頼を中止しました。");}
        catch(Exception e){Message(e is AiApiException?e.Message:AiAccess.Error(e),true);}
        finally{active=null;if(!closed)UpdateActions();if(studio.Chat==chat)studio.AiTool.Sync();}
    }
    async Task Listen(bool edited)
    {
        if(Plan==null||active!=null)return;
        if(studio.Audio.PreviewSound==Synth.PhrasePreview){studio.Audio.StopPreview();Message("試聴を停止しました。");return;}
        using var cancel=active=new();UpdateActions();Message("試聴する歌声を準備中…");
        try{Message(await studio.AuditionTuning(Plan,edited,cancel.Token));}
        catch(Exception e){Message(AiAccess.Error(e),true);}
        finally{active=null;if(!closed)UpdateActions();}
    }
    internal void Close(){closed=true;active?.Cancel();studio.Audio.StopPreview();}
}
