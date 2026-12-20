using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace OtoRoom;

public partial class Studio
{
    McpTransport? bridge;
    internal AiAccess? Access {get;private set;}
    internal AiPanel AiTool {get;private set;}=null!;
    internal AiChat? Chat {get;private set;}
    internal string AiTitle=>title;
    internal int AiPeers=>bridge?.Connections??0;
    Button aiIndicator=null!;
    void ShowAccess()
    {
        aiIndicator.Visibility=Access==null?Visibility.Collapsed:Visibility.Visible;
        string mode=Chat==null?"MCP":"API";
        aiIndicator.Content=Label($"●  AI連携  {mode}   切断",11.5,Accent,true);
        aiIndicator.ToolTip=Access==null?null:AiTitle+"　｜　"+(Access.Write?"全操作":"読み取り専用")+"　｜　クリックで切断";
    }
    bool mcpBusy;
    string? mcpKey;
    string documentId=Guid.NewGuid().ToString("N");
    // Previous versions handed the raw key to clients. Never reuse it as
    // the master secret for project-scoped connection settings.
    static string LocalToken=>Path.Combine(SettingsFolder,"mcp-project.key");

    string ConnectionKey(bool renew=false)
    {
        if(!testing&&!renew&&mcpKey==null&&File.Exists(LocalToken)){
            var saved=File.ReadAllText(LocalToken).Trim();
            if(saved.Length==64&&saved.All(char.IsAsciiHexDigit))mcpKey=saved;
        }
        if(mcpKey==null||renew){
            string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            if(!testing){Directory.CreateDirectory(SettingsFolder);Atomic(LocalToken,p=>File.WriteAllText(p,key));}
            mcpKey=key;
        }
        // A client configured for A cannot reconnect to B, even if both
        // projects have the same title or one was copied from the other.
        string context=file==null?documentId:Work?.Id.ToString("N")+"|"+Path.GetFullPath(file);
        return Convert.ToHexString(HMACSHA256.HashData(Convert.FromHexString(mcpKey),Encoding.UTF8.GetBytes(context)));
    }
    string ProgramPath=>Path.Combine(AppContext.BaseDirectory,"OtoRoom.exe");
    public string ConnectionConfig(bool toml=false)
    {
        var options=new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
        if(toml){
            string path=JsonSerializer.Serialize(ProgramPath,options);
            return $"[mcp_servers.otoroom]\ncommand = {path}\nargs = [\"--mcp\"]\n\n[mcp_servers.otoroom.env]\nOTOROOM_MCP_KEY = \"{ConnectionKey()}\"\n";
        }
        return JsonSerializer.Serialize(new{mcpServers=new{otoroom=new{command=ProgramPath,args=new[]{"--mcp"},env=new{OTOROOM_MCP_KEY=ConnectionKey()}}}},options);
    }
    internal void RotateMcpKey()
    {
        DisconnectAi();
        ConnectionKey(true);
        AiTool.Log("キーを再発行しました。各プロジェクトで設定をコピーし直してください。");
    }
    public void SetConnection(bool start,bool edit,string? folder=null)
    {
        if(!start){DisconnectAi();return;}
        if(Chat!=null||mcpBusy||loading!=null)throw new InvalidOperationException("実行中の操作または API 接続を終了してください。");
        var area=!edit||folder==null?null:new AiArea(Work,folder);
        if(bridge==null){
            string key=ConnectionKey();
            Access=new(this,edit,area);
            bridge=new McpTransport(this,key);
            AiTool.Log("MCP の待ち受けを開始しました。");
        }else Access!.Configure(edit,area);
        ShowAccess();AiTool.Sync();
    }
    internal void StartApi(AiEndpoint endpoint,bool edit,string? folder,System.Net.Http.HttpMessageHandler? handler=null)
    {
        if(Access!=null||mcpBusy||loading!=null)throw new InvalidOperationException("現在の接続または操作を終了してください。");
        var access=new AiAccess(this,edit,!edit||folder==null?null:new AiArea(Work,folder));
        Chat=new AiChat(endpoint,this,access,handler);
        Access=access;
        AiTool.Log("API の準備ができました。指示を送ると通信します。");
        ShowAccess();AiTool.Sync();
    }
    internal void DisconnectAi(bool changed=false)
    {
        var prior=Access;
        Access=null;
        bridge?.Dispose();bridge=null;
        prior?.Dispose();
        Chat?.Dispose();Chat=null;
        if(changed)documentId=Guid.NewGuid().ToString("N");
        ShowAccess();AiTool?.Stopped(changed);
    }
    internal void McpEvent(McpTransport source,string message)
    {
        if(bridge!=source)return;
        AiTool.Log(message);AiTool.Sync();
    }
    void BuildMcp()
    {
        AiTool=new(this);
        // Keep the internal id for existing layouts and shortcut bindings.
        Workspace.AddPanel("mcp","AI連携","\uE968",AiTool,Row());
        Closed+=(_,_)=>DisconnectAi(true);
    }
}
