using Microsoft.Win32;
using System.Windows.Automation;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed class AiPanel:DockPanel
{
    readonly Studio studio;
    readonly Button mcp,api,start,swap,rights,scope,send,clear,provider;
    static readonly (string Name,string Url,string Model)[] providers=[
        ("OpenAI",AiEndpoint.DefaultUrl,AiEndpoint.DefaultModel),
        ("Google Gemini","https://generativelanguage.googleapis.com/v1beta/openai/chat/completions","gemini-helium"),
        ("Anthropic Claude","https://api.anthropic.com/v1/chat/completions","claude-opus-5-5"),
        ("その他の互換 API","","")
    ];
    readonly StackPanel apiForm,mcpForm;
    readonly ScrollViewer options;
    readonly DockPanel conversation,composer;
    readonly TextBlock status=Label("",12,Muted,true),project=Label("",13,Ink,true),hint=Note(""),heading=Label("",12,Accent,true);
    readonly TextBlock error=Note("",Hot);
    readonly TextBlock welcome=Note(""),placeholder=Note("");
    readonly TextBox url=Input("接続先 URL",AiEndpoint.DefaultUrl),model=Input("モデル",AiEndpoint.DefaultModel);
    readonly PasswordBox key=new(){Height=26,MaxLength=2048,Padding=new(6,2,6,2),Background=B(Field),BorderBrush=B(Edge),
        Foreground=B(Ink),CaretBrush=B(Accent),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="API キーは接続中のみ保持します"};
    readonly TextBox log=new(){IsReadOnly=true,IsUndoEnabled=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        TextWrapping=TextWrapping.Wrap,FontSize=12,Padding=new(9,6,9,6),Background=B(Field),BorderThickness=new(0)};
    readonly TextBox prompt=new(){MaxLength=16000,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        TextWrapping=TextWrapping.Wrap,FontSize=13,Padding=new(7,5,7,5),Height=53,ToolTip="AI への指示　Ctrl + Enter で送信"};
    bool useApi,edit=true,showLog;
    string? folder;
    bool Compact=>ActualWidth<630;

    static TextBox Input(string title,string value){
        var field=new TextBox{Text=value,Height=26,FontSize=12,Padding=new(6,1,6,1),VerticalContentAlignment=VerticalAlignment.Center,ToolTip=title};
        AutomationProperties.SetName(field,title);return field;
    }
    static void FieldRow(Panel parent,string title,Control field){
        var row=parent.Put(new DockPanel{Margin=new(0,2,0,2)});
        row.Put(Label(title,12,Muted)).Width=72;row.Put(field);
    }
    internal AiPanel(Studio studio)
    {
        this.studio=studio;
        AutomationProperties.SetName(key,"API キー");
        AutomationProperties.SetName(prompt,"AI への指示");
        AutomationProperties.SetName(log,"AI との会話と操作履歴");
        var bar=this.Put(new DockPanel{Margin=new(9,6,9,5)},Dock.Top);
        start=bar.Put(Btn("",Connect,null,110,28),Dock.Right);
        swap=bar.Put(Btn("",()=>{showLog=!showLog;ArrangePanes();},null,64,27),Dock.Right);
        bar.Put(status);
        var tabs=this.Put(new DockPanel{Margin=new(9,0,9,6)},Dock.Top);
        mcp=tabs.Put(Btn(Label("MCP",13,Ink,true),()=>Choose(false),"外部 AI からローカル接続",59,27));
        api=tabs.Put(Btn(Label("API",13,Ink,true),()=>Choose(true),"API キーを使ってチャット",56,27));
        tabs.Put(Glyph("\uE72E",13,Accent)).Margin=new(12,0,6,0);tabs.Put(project);
        this.Put(error,Dock.Top);error.Visibility=Visibility.Collapsed;
        var form=new StackPanel{Margin=new(10,1,10,9)};
        options=this.Put(Scroll(form),Dock.Left);
        rights=Picker(double.NaN,()=>MenuOf(("全操作",edit?"✓":"",()=>{edit=true;Sync();}),
            ("読み取り専用",!edit?"✓":"",()=>{edit=false;Sync();})));
        scope=Picker(double.NaN,AreaMenu);
        FieldRow(form,"操作権限",rights);FieldRow(form,"作業領域",scope);
        form.Put(hint);hint.Margin=new(0,2,0,5);
        mcpForm=form.Put(new StackPanel());
        mcpForm.Put(Label("外部 AI からローカル接続",12,Accent,true)).Margin=new(0,3,0,5);
        var actions=mcpForm.Put(new WrapPanel());
        actions.Put(Btn("JSON をコピー",()=>CopyConfig(false),"MCP サーバー設定",106,26,Edge));
        actions.Put(Btn("TOML をコピー",()=>CopyConfig(true),"Codex 向けの設定",109,26,Edge)).Margin=new(4,0,4,0);
        actions.Put(Btn("キー再発行",Rotate,null,82,26));
        mcpForm.Put(Note("この曲専用の設定を信頼できる AI に登録し、待ち受けを開始します。設定には接続キーが含まれます。")).Margin=new(0,5,0,0);
        apiForm=form.Put(new StackPanel());
        provider=Picker(double.NaN,ProviderMenu,"サービスを選択すると URL とモデル名が入ります");
        FieldRow(apiForm,"サービス",provider);ShowProvider();
        FieldRow(apiForm,"接続先 URL",url);FieldRow(apiForm,"モデル",model);FieldRow(apiForm,"API キー",key);
        url.MaxLength=1024;model.MaxLength=180;
        url.TextChanged+=(_,_)=>{key.Clear();ShowProvider();};
        url.ToolTip="Responses または Chat Completions 互換の URL を末尾まで入力";
        apiForm.Put(Note("キーは保存しません。送信すると指示と操作に必要な曲の情報を接続先に送ります。利用料がかかる場合があります。")).Margin=new(0,4,0,0);

        conversation=this.Put(new DockPanel{Margin=new(9,1,9,8)});
        var head=conversation.Put(new DockPanel{Height=27},Dock.Top);
        clear=head.Put(Btn("履歴を消去",Clear,null,86,23),Dock.Right);
        head.Put(heading);
        composer=conversation.Put(new DockPanel{Margin=new(0,6,0,0)},Dock.Bottom);
        var controls=composer.Put(new StackPanel{Margin=new(6,0,0,0)},Dock.Right);
        send=controls.Put(Primary("送信",Submit,76));send.Height=31;
        controls.Put(Label("Ctrl + Enter",11,Muted)).HorizontalAlignment=HorizontalAlignment.Center;
        var input=composer.Put(new Grid());
        input.Put(prompt);input.Put(placeholder);placeholder.IsHitTestVisible=false;placeholder.Margin=new(9,4,4,4);
        prompt.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){
                e.Handled=true;if(studio.Chat?.Running!=true)Submit();
            }
        };
        prompt.TextChanged+=(_,_)=>UpdateSend();
        var transcript=conversation.Put(new Grid());
        transcript.Put(log);transcript.Put(welcome);welcome.IsHitTestVisible=false;
        welcome.Margin=new(14,10,14,10);welcome.LineHeight=21;welcome.FontSize=12.5;
        log.TextChanged+=(_,_)=>welcome.Visibility=log.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        SizeChanged+=(_,_)=>ArrangePanes();
        Sync();
    }
    void ShowProvider()=>ToolsUI.Name(provider,providers.FirstOrDefault(p=>p.Url==url.Text.Trim()).Name??providers[^1].Name,Accent);
    internal ContextMenu ProviderMenu()=>ToolsUI.List(providers,p=>p.Name,providers.FirstOrDefault(p=>p.Url==url.Text),p=>{
        url.Text=p.Url;model.Text=p.Model;
        if(p.Url=="")url.Focus();else key.Focus();
    });
    void ArrangePanes()
    {
        swap.Visibility=Compact?Visibility.Visible:Visibility.Collapsed;
        swap.Content=showLog?"設定":useApi?"会話":"履歴";
        SetDock(options,Compact?Dock.Top:Dock.Left);
        options.Width=Compact?double.NaN:Math.Clamp(ActualWidth*.44,342,480);
        options.Visibility=Compact&&showLog?Visibility.Collapsed:Visibility.Visible;
        conversation.Visibility=Compact&&!showLog?Visibility.Collapsed:Visibility.Visible;
    }
    void Choose(bool mode)
    {
        if(studio.Access!=null)return;
        if(mode!=useApi){key.Clear();Clear();}
        showLog=false;useApi=mode;Sync();
    }
    ContextMenu AreaMenu()
    {
        var work=studio.Work;
        return MenuOf(("編集中の曲だけ",folder==null?"✓":"",()=>SetFolder(null)),
            ("プロジェクト直下",work!=null&&folder==work.Root?"✓":"",work==null?null:()=>SetFolder(work.Root)),
            ("書き出しフォルダー","",work==null?null:()=>Try(()=>SetFolder(work.ExportDirectory))),
            ("フォルダーを選択…","",work==null?null:()=>{
                var dialog=new OpenFolderDialog{Title="このプロジェクト内の作業領域を選択",InitialDirectory=work.Root};
                if(dialog.ShowDialog(Window.GetWindow(this))==true)SetFolder(dialog.FolderName);
            }));
    }
    void SetFolder(string? path)=>Try(()=>{
        folder=path==null?null:new AiArea(studio.Work,path).Folder;Sync();
    });
    void Try(Action action)
    {
        error.Visibility=Visibility.Collapsed;
        try{action();}
        catch(Exception e){
            error.Text=AiAccess.Error(e);error.Visibility=Visibility.Visible;
        }
    }
    void Connect()=>Try(()=>{
        if(studio.Access!=null){studio.DisconnectAi();return;}
        if(useApi){
            studio.StartApi(new(url.Text,model.Text,key.Password),edit,edit?folder:null);
            key.Clear();showLog=true;ArrangePanes();prompt.Focus();
        }else studio.SetConnection(true,edit,edit?folder:null);
    });
    void CopyConfig(bool toml)=>Try(()=>{
        Clipboard.SetText(studio.ConnectionConfig(toml));Log((toml?"TOML":"JSON")+" をコピーしました。");
    });
    void Rotate()
    {
        if(MessageBox.Show(Window.GetWindow(this),"接続を終了し、全プロジェクトの MCP 接続キーを更新します。以前の設定は使えなくなります。","キーを再発行しますか？",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK)
            Try(studio.RotateMcpKey);
    }
    internal void Log(string text)
    {
        if(log.Text.Length>100000)log.Text=log.Text[^64000..];
        log.AppendText((log.Text.Length==0?"":"\r\n")+DateTime.Now.ToString("HH:mm")+"   "+text);
        log.ScrollToEnd();
    }
    void Clear(){studio.Chat?.Clear();log.Clear();error.Visibility=Visibility.Collapsed;}
    internal void Stopped(bool changed)
    {
        key.Clear();showLog=false;prompt.IsUndoEnabled=false;prompt.Clear();prompt.IsUndoEnabled=true;
        error.Visibility=Visibility.Collapsed;
        if(changed){Clear();folder=studio.Work?.Root;}
        else Log("接続を終了しました。");
        Sync();
    }
    void UpdateSend()
    {
        bool running=studio.Chat?.Running==true;
        placeholder.Text=studio.Chat==null?"接続後に指示を入力":edit?"例　4小節のピアノ伴奏を作って":"例　この曲のコード進行を教えて";
        placeholder.Visibility=prompt.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        send.Content=Label(running?"中止":"送信",12,Dark,true);send.Background=B(running?Hot:Accent);
        send.IsEnabled=studio.Chat!=null&&(running||!string.IsNullOrWhiteSpace(prompt.Text));
        clear.IsEnabled=!running;
    }
    internal void Sync()
    {
        var grant=studio.Access;
        bool active=grant!=null;
        if(grant!=null){useApi=studio.Chat!=null;edit=grant.Write;if(edit)folder=grant.Area?.Folder;}
        project.Text="対象　"+studio.AiTitle;project.ToolTip=studio.ProjectFile??studio.AiTitle;
        status.Text=!active?"●  未接続":useApi?studio.Chat?.Running==true?"●  AI が処理中":"●  API 送信可能":
            studio.AiPeers==0?"●  接続待ち":$"●  接続中　{studio.AiPeers} 件";
        status.Foreground=B(active?Accent:Muted);
        start.Content=active?"停止して切断":useApi?"API を接続":"待ち受け開始";
        start.Background=B(active?"#80424A":"#236257");
        mcp.IsEnabled=!active||!useApi;api.IsEnabled=!active||useApi;
        Mark(mcp,!useApi);Mark(api,useApi);
        rights.IsHitTestVisible=!active;scope.IsHitTestVisible=!active&&edit&&studio.Work!=null;
        ToolsUI.Name(rights,edit?"全操作":"読み取り専用");
        string area=!edit||folder==null?"編集中の曲だけ":folder==studio.Work?.Root?"プロジェクト直下":Path.GetRelativePath(studio.Work!.Root,folder);
        ToolsUI.Name(scope,area);scope.ToolTip=edit?folder:null;
        if(active)rights.Content=Label(edit?"全操作":"読み取り専用",12,Accent,true);
        if(!scope.IsHitTestVisible)scope.Content=Label(area,12,Ink);
        hint.Text=!edit?"曲の情報を確認できます。編集とファイル操作は無効です。":
            studio.Work==null?"ファイルを使うには、作業フォルダー付きで保存してください。":
            folder==null?"この曲を編集できます。ファイル操作は無効です。":
            folder==studio.Work.Root?"曲の編集・上書き保存と、直下の入出力を許可します。":"曲の編集と、指定フォルダー直下の入出力を許可します。";
        hint.Text+=" 曲の切り替えで自動切断します。";
        apiForm.Visibility=composer.Visibility=useApi?Visibility.Visible:Visibility.Collapsed;
        apiForm.IsEnabled=!active;prompt.IsEnabled=active&&useApi;
        mcpForm.Visibility=useApi?Visibility.Collapsed:Visibility.Visible;
        heading.Text=useApi?"チャットと操作履歴":"接続と操作の履歴";
        welcome.Text=useApi?"API キーを入力して「API を接続」を押します。\n指示を送信すると、ここに AI の回答と操作が表示されます。":
            "外部 AI に設定を追加してから、この曲で待ち受けを開始してください。\nここに接続状況と AI の操作が表示されます。";
        UpdateSend();ArrangePanes();
    }
    async void Submit()
    {
        if(studio.Chat is not {} session)return;
        if(session.Running){session.Cancel();return;}
        string input=prompt.Text.Trim();
        if(input.Length==0)return;
        if(session.ContainsKey(input)){
            prompt.IsUndoEnabled=false;prompt.Clear();prompt.IsUndoEnabled=true;
            Log("指示に API キーが含まれていたため送信を中止しました。");return;
        }
        prompt.Clear();Log("あなた　"+input);
        try{
            var task=session.Send(input);Sync();
            string result=await task;
            if(studio.Chat==session)Log("AI　"+result);
        }catch(Exception ex){
            if(studio.Chat!=session)return;
            Log(ex is AiApiException?ex.Message:AiAccess.Error(ex));
            if(prompt.Text.Length==0)prompt.Text=input;
        }finally{if(studio.Chat==session)Sync();}
    }
}
