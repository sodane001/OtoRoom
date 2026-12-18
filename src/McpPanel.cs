using Microsoft.Win32;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace OtoRoom;

public partial class Studio
{
    McpTransport? bridge;
    readonly TextBlock listenState=Label("",13,Accent,true),fileArea=Label("",11.8,Muted);
    readonly TextBlock mcplog=Label("接続の履歴がここに表示されます。",11.5,Muted,false,Mono);
    readonly TextBlock mcpRights=Label("",12,Muted);
    readonly Queue<string> mcpEvents=[];
    Button listenButton=null!,permissionButton=null!;
    string? mcpKey;
    string? mcpFolder;
    bool mcpEdit,mcpBusy;
    static string LocalToken=>Path.Combine(SettingsFolder,"mcp.key");
    string ConnectionKey(bool renew=false)
    {
        if(!renew&&mcpKey!=null)return mcpKey;
        if(!testing&&!renew&&File.Exists(LocalToken)){
            var saved=File.ReadAllText(LocalToken).Trim();
            if(saved.Length==64&&saved.All(char.IsAsciiHexDigit))return mcpKey=saved;
        }
        string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        if(!testing){Directory.CreateDirectory(SettingsFolder);Atomic(LocalToken,p=>File.WriteAllText(p,key));}
        return mcpKey=key;
    }
    string ProgramPath=>Path.Combine(AppContext.BaseDirectory,"OtoRoom.exe");
    public string ConnectionConfig(bool toml=false)
    {
        if(toml){
            string path=JsonSerializer.Serialize(ProgramPath,new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
            return $"[mcp_servers.otoroom]\ncommand = {path}\nargs = [\"--mcp\"]\n\n[mcp_servers.otoroom.env]\nOTOROOM_MCP_KEY = \"{ConnectionKey()}\"\n";
        }
        return JsonSerializer.Serialize(new{mcpServers=new{otoroom=new{command=ProgramPath,args=new[]{"--mcp"},env=new{OTOROOM_MCP_KEY=ConnectionKey()}}}},
            new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
    }
    public void SetConnection(bool start,bool edit,string? folder=null)
    {
        if(folder!=null&&!Directory.Exists(folder))throw new DirectoryNotFoundException();
        mcpEdit=edit;mcpFolder=folder;
        if(start&&bridge==null){bridge=new McpTransport(this,ConnectionKey());LogMcp("待ち受け開始");}
        if(!start){bridge?.Dispose();bridge=null;LogMcp("待ち受け停止");}
        McpDisplay();
    }
    void LogMcp(string msg)
    {
        mcpEvents.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"    "+msg);
        while(mcpEvents.Count>7)mcpEvents.Dequeue();
        mcplog.Text=string.Join("\n",mcpEvents.Reverse());
    }
    internal void McpEvent(McpTransport source,string message)
    {
        if(bridge!=source)return;
        LogMcp(message);McpDisplay();
    }
    void McpDisplay()
    {
        listenButton.Content=bridge==null?"接続を開始":"停止して切断";
        listenButton.Background=B(bridge==null?"#246355":"#7A454C");
        listenState.Text=bridge==null?"●  停止中":bridge.Connections==0?"●  接続待ち":$"●  接続中　{bridge.Connections} クライアント";
        listenState.Foreground=B(bridge==null?Muted:Accent);
        permissionButton.Content=mcpEdit?"読み書き ▾":"読み取り専用 ▾";
        mcpRights.Text=mcpEdit?"AI が曲・設定・配置を変更し、登録済みのプラグインを操作できます。":"曲の内容、設定や素材名の確認を許可します。";
        fileArea.Text=mcpFolder==null?"ファイル操作は無効です。":mcpFolder;
        fileArea.ToolTip=fileArea.Text;
    }
    void BuildMcp()
    {
        var body=new StackPanel{Margin=new(14,9,14,13)};
        var head=body.Put(new DockPanel{Height=35});
        listenButton=head.Put(Btn("",()=>{
            try{SetConnection(bridge==null,mcpEdit,mcpFolder);}catch(Exception e){Error(e);}
        },null,110,27,Edge),Dock.Right);
        head.Put(listenState);
        void Body(string text){
            var p=body.Put(Label(text,12,Muted));p.TextWrapping=TextWrapping.Wrap;p.LineHeight=19;p.Margin=new(0,3,0,4);
        }
        Heading(body,"1　アクセス権を選択");
        var mode=body.Put(new DockPanel{Margin=new(0,4,0,4)});
        void Allow(bool edit){mcpEdit=edit;McpDisplay();LogMcp(edit?"読み書きに変更":"読み取り専用に変更");}
        permissionButton=mode.Put(UI.Drop("",()=>MenuOf(("読み取り専用",!mcpEdit?"✓":"",()=>Allow(false)),("読み書き",mcpEdit?"✓":"",()=>Allow(true)))));
        permissionButton.Width=125;permissionButton.Height=26;permissionButton.Background=B(Field);
        mcpRights.TextWrapping=TextWrapping.Wrap;mode.Put(mcpRights,margin:8);
        var path=body.Put(new DockPanel{Height=30});
        path.Put(Btn("作業フォルダー…",()=>{
            var dlg=new OpenFolderDialog{Title="MCP で読み込み・新規保存を許可するフォルダー"};
            if(dlg.ShowDialog(this)==true){mcpFolder=dlg.FolderName;McpDisplay();}
        },null,125,24,Edge));
        path.Put(UI.Icon("\uE8BB",()=>{mcpFolder=null;McpDisplay();},"ファイル操作を無効にする",24,12,Muted),Dock.Right);
        path.Put(fileArea,margin:8);
        Body("フォルダーは任意です。読み書きを許可すると、指定した場所の音楽ファイルを読み込んだり、新規保存したりできます。既存ファイルは上書きしません。");
        Heading(body,"2　接続を開始してクライアントに登録");
        Body("画面上の「接続を開始」を押します。利用する AI アプリの MCP 設定に、下のボタンでコピーした内容を追加し、クライアントを再接続します。");
        var actions=body.Put(new WrapPanel());
        void Copy(bool toml){
            try{Clipboard.SetText(ConnectionConfig(toml));LogMcp((toml?"TOML":"JSON")+" をコピーしました");}
            catch(Exception e){Error(e);}
        }
        actions.Put(Btn("JSON をコピー",()=>Copy(false),"mcpServers 用",128,26,"#335B57"),margin:2);
        actions.Put(Btn("TOML をコピー",()=>Copy(true),"Codex などの MCP 設定用",128,26,Edge),margin:2);
        actions.Put(Btn("キーを再発行",()=>{
            if(MessageBox.Show(this,"現在の接続を停止し、古い設定を無効にしますか？","MCP 接続",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
            try{SetConnection(false,false);ConnectionKey(true);LogMcp("新しい設定をコピーしてください");}catch(Exception e){Error(e);}
        },"古い設定を無効にする",109,26,Edge),margin:2);
        Body("接続方式はローカルの stdio です。設定には接続キーが含まれます。信頼できるクライアントだけに渡してください。OtoRoom を開き直すたびに接続は停止状態に戻ります。");
        Heading(body,"3　接続を確認");
        Body("AI に「OtoRoom のテンポとトラックを教えて」と頼みます。編集を許可したら「ピアノを追加して、4 小節のメロディを作って」などと指示できます。");
        mcplog.TextWrapping=TextWrapping.Wrap;mcplog.LineHeight=18;
        body.Put(Box(mcplog,Field,0,8));
        Workspace.AddPanel("mcp","MCP 接続","\uE968",new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false},Row());
        Closed+=(_,_)=>{bridge?.Dispose();bridge=null;};
        McpDisplay();
    }
}
