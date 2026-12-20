using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using OtoRoom;
using static ExtendedChecks;

static partial class Studio17Checks
{
    const string TestKey="test-key-do-not-persist";
    sealed class FakeAi:HttpMessageHandler
    {
        internal readonly List<JsonObject> Requests=[];
        internal readonly Queue<object> Replies=[];
        internal HttpStatusCode Status=HttpStatusCode.OK;
        internal TaskCompletionSource Delay;
        internal readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Cancelled;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Check(req.Method==HttpMethod.Post&&req.Headers.Authorization?.Scheme=="Bearer"&&
                req.Headers.Authorization.Parameter==TestKey,"API bearer header");
            string body=await req.Content.ReadAsStringAsync(token);
            Check(!body.Contains(TestKey)&&!body.Contains("OTOROOM_MCP_KEY"),"no credentials in API message");
            Requests.Add(JsonNode.Parse(body).AsObject());
            if(Delay!=null){
                using var registration=token.Register(()=>Cancelled=true);
                Started.TrySetResult();
                await Delay.Task;
            }
            return new HttpResponseMessage(Status){Content=new StringContent(JsonSerializer.Serialize(Replies.Dequeue()),Encoding.UTF8,"application/json")};
        }
    }
    static object Tool(string name,string id,object args)=>new{type="function_call",call_id=id,name="otoroom_"+name,arguments=JsonSerializer.Serialize(args)};
    static object TextReply(string text)=>new{output=new[]{new{type="message",role="assistant",content=new[]{new{type="output_text",text}}}}};
    static async Task Denied(Task task,string label)
    {
        try{await task;}
        catch(Exception ex)when(ex is ArgumentException or OperationCanceledException or InvalidOperationException or AiApiException){
            Check(true,label);return;
        }
        throw new Exception("Expected denial: "+label);
    }
    static void Invalid(Action test,string label)
    {
        try{test();}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){
            Check(true,label);return;
        }
        throw new Exception("Expected rejection: "+label);
    }
    static Task<object> Operate(Studio s,string name,object args)=>s.RunAiTool(s.Access,"otoroom_"+name,
        JsonSerializer.SerializeToNode(args).AsObject(),default);

    static async Task AiTests(Studio s,Action<string> view)
    {
        Reset(s);
        var parent=Path.GetFullPath(Root+"ai-"+Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(parent);
        ProjectFolder Create(string name)=>ProjectFolder.Create(ProjectFolder.Location(parent,name,true),s.Song);
        Invalid(()=>s.SetConnection(true,true,parent),"unsaved songs cannot grant file access");
        var work=Create("灯り");
        s.AdoptCopy(work);
        s.Workspace.Activate("mcp");view("AI-MCP");
        var panel=s.AiTool;
        Button Named(string label)=>Find<Button>(panel).Single(b=>(b.Content as TextBlock)?.Text==label||b.Content as string==label);
        Check(s.Workspace.All.Single(w=>w.Id=="mcp").Title=="AI連携"&&s.Shortcuts.Single(c=>c.Id=="mcp").Title=="AI連携","AI window retains original layout and shortcut id");
        Press(Named("API"));
        s.Status("AI連携　｜　編集中の曲と作業領域を確認してください。");
        view("AiSetup");
        var input=Find<PasswordBox>(panel).Single();
        TextBox Field(string title)=>Find<TextBox>(panel).Single(t=>AutomationProperties.GetName(t)==title);
        input.Password=TestKey;
        Field("接続先 URL").Text="https://example.invalid/v1/chat/completions";
        Check(input.Password=="","destination changes invalidate an entered API key");
        void Service(string name)=>panel.ProviderMenu().Items.OfType<MenuItem>().Single(p=>p.Header.ToString()==name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Service("Google Gemini");
        Check(Field("接続先 URL").Text.Contains("googleapis.com")&&Field("モデル").Text.Length>0,"select API service with default URL and model");
        Service("Anthropic Claude");
        Check(Field("接続先 URL").Text.Contains("anthropic.com"),"select Claude service");
        Service("OpenAI");
        s.Workspace.Float("mcp");view("");
        var floating=Window.GetWindow(panel);
        floating.Width=320;floating.Height=366;floating.UpdateLayout();
        void CompactShot(string name){
            floating.UpdateLayout();
            var body=(FrameworkElement)floating.Content;
            Smoke.Png(body,(int)body.ActualWidth,(int)body.ActualHeight,Root+name+".png");
        }
        CompactShot("AiNarrow");
        var scroll=Find<ScrollViewer>(panel).Single(v=>v.Content is StackPanel&&Find<PasswordBox>(v).Contains(input));
        Check(scroll.ScrollableHeight>0&&scroll.ActualWidth>255,"narrow AI layout uses the available width and scrolls");
        scroll.ScrollToBottom();floating.UpdateLayout();
        Check(input.IsVisible&&scroll.VerticalOffset>0,"all API settings reachable in narrow dock");
        input.Password=TestKey;Press(Named("API を接続"));
        Check(input.Password==""&&s.Chat!=null&&s.Access is {Write:true,Area.ProjectRoot:true},"API key cleared after setup, no request until Send");
        CompactShot("AiNarrowChat");
        Check(Field("AI への指示").IsVisible&&Named("停止して切断").IsVisible,"compact mode switches to chat and retains disconnect action");
        await panel.Attach(new[]{"assets/OtoRoom.png","tests/fixtures/Stereo24.wav","output/pdf/OtoRoom-Plugin-Guide.pdf"}.Select(Path.GetFullPath).ToArray());
        Field("AI への指示").Text="この動画に合わせて https://youtu.be/aB34_-78901";
        CompactShot("AiNarrowMedia");
        var add=Named("＋ 添付");
        Check(add.IsVisible&&add.TranslatePoint(new Point(0,add.ActualHeight),panel).Y<=panel.ActualHeight&&
              Named("送信").IsVisible&&Named("Gemini を設定").IsVisible,"compact mode keeps attachment controls and media routing visible");
        Press(Named("設定"));floating.UpdateLayout();
        Check(input.IsVisible&&!input.IsEnabled&&Named("会話").IsVisible,"compact view can inspect locked settings");
        Press(Named("停止して切断"));
        Check(s.Chat==null&&s.Access==null,"API UI disconnect");
        Check(input.Password.Length==0&&Named("保存分を削除").IsEnabled,"stored key detected on disconnect");
        Press(Named("API を接続"));
        Check(s.Chat!=null&&input.Password.Length==0&&s.Chat.ContainsKey(TestKey),"UI reconnect with blank password and saved key");
        Press(Named("停止して切断"));
        AiKey.Delete(AiEndpoint.ParseUrl(AiEndpoint.DefaultUrl));
        s.Workspace.Float("mcp");view("");
        foreach(string url in new[]{"http://example.com/v1/responses","file:///tmp/responses","https://user@host/v1/responses","https://example.com/v1/responses?other=1","https://example.com/v1/responses#key","https://example.com/"})
            Invalid(()=>new AiEndpoint(url,"demo",TestKey),"invalid API URL");
        Invalid(()=>new AiEndpoint(AiEndpoint.DefaultUrl,"demo"," "),"empty API key");
        Invalid(()=>new AiEndpoint(AiEndpoint.DefaultUrl,"demo","x\ny"),"invalid bearer token");
        Invalid(()=>new AiEndpoint(AiEndpoint.DefaultUrl,"",TestKey),"empty model");
        var endpoint=new AiEndpoint(AiEndpoint.DefaultUrl,AiEndpoint.DefaultModel,TestKey);
        var api=new FakeAi();
        api.Replies.Enqueue(new{output=new object[]{new{type="reasoning",encrypted_content="opaque"},
            Tool("state","first",new{}),Tool("song","second",new{bpm=154}),Tool("notes","third",new{action="add",notes=new[]{new{tick=0,pitch=60,length=96,lyric="灯り"}}})}});
        api.Replies.Enqueue(new{output=new[]{Tool("file","outside",new{action="memo",name="../other.txt"}),Tool("command","denied",new{id="open"})}});
        api.Replies.Enqueue(TextReply("テンポを154に変更し、ドを1拍追加しました。"));
        s.StartApi(endpoint,true,work.Root,api);
        Field("AI への指示").Text="入力ミス "+TestKey;Press(Named("送信"));
        Check(!Field("AI との会話と操作履歴").Text.Contains(TestKey)&&api.Requests.Count==0,"credential in prompt neither sent nor logged");
        Field("AI への指示").Text="テンポを154にして、最初にドを1拍入れてください。";Press(Named("送信"));
        for(int i=0;i<500&&s.Chat.Running;i++)await Task.Delay(10);
        view("AI-Chat");
        Check(s.Song.Bpm==154&&s.Item.Notes.Single().Pitch==60&&api.Requests.Count==3&&
            Field("AI との会話と操作履歴").Text.Contains("ドを1拍追加"),"Responses tool loop from UI edits the open document");
        var first=api.Requests[0];
        Check(!first["store"].GetValue<bool>()&&first["model"].ToString()==AiEndpoint.DefaultModel&&
            first["tools"].AsArray().Count==McpCatalog.Tools.Count&&first["input"].AsArray().Count==1,"full project tools advertised, no implicit song upload");
        var reply=api.Requests[1]["input"].AsArray();
        Check(reply[1]["encrypted_content"].ToString()=="opaque"&&reply[5]["call_id"].ToString()=="first"&&
            reply[5]["output"].ToString().Contains("bpm")&&!reply[5]["output"].ToString().Contains(parent),"Responses tool output and encrypted reasoning continuity");
        Check(api.Requests[2]["input"].AsArray().TakeLast(2).All(o=>o["output"].ToString().Contains("error"))&&
            !File.Exists(Path.Combine(parent,"other.txt")),"API cannot escape project or start a project picker");
        api.Replies.Enqueue(TextReply("次の小節に進みます。"));
        await s.Chat.Send("次の小節は？");
        Check(api.Requests.Last()["input"].AsArray().Count==3,"chat context in this connection");
        Press(Named("履歴を消去"));api.Replies.Enqueue(TextReply("了解"));
        await s.Chat.Send("先頭を確認");
        Check(api.Requests.Last()["input"].AsArray().Count==1,"clear chat context");
        await Operate(s,"file",new{action="lyrics",name="うた.srt",track=0,lyrics="灯り"});
        await Operate(s,"compose",new{action="memo",lyrics="朝日"});
        await Operate(s,"file",new{action="memo",name="メモ.txt"});
        await Operate(s,"file",new{action="saveCurrent"});
        Check(!s.Modified&&Song.Load(work.FilePath).Bpm==154&&File.ReadAllText(Path.Combine(work.Root,"うた.srt")).Contains("灯り")&&
            File.ReadAllText(Path.Combine(work.Root,"メモ.txt")).Contains("朝日"),"current project save, captions, memo");
        Check(!File.ReadAllText(work.FilePath).Contains(TestKey)&&!JsonSerializer.Serialize(s.Prefs).Contains(TestKey),"no API keys in song or preferences");
        s.DisconnectAi();
        await CompatibleApi(s,endpoint);
        await LocalHttp(s);
        await ProjectScope(s,work,Create("灯り2"),view);
        await PitchTools(s);
        Reset(s);
    }
    static async Task PitchTools(Studio s)
    {
        Reset(s,TestVocal());
        s.SetConnection(true,true);
        await Operate(s,"pitch",new{action="analyze",clip=0});
        var pitch=(JsonNode)await Operate(s,"state",new{section="pitch",clip=0});
        var entries=pitch["regions"]["entries"].AsArray();
        Check(entries.Count==2&&entries[0]["end"].GetValue<int>()>48,"AI can analyze vocal pitches");
        long before=s.ActiveRevision;
        await Operate(s,"pitch",new{action="shift",clip=0,indices=new[]{0},cents=87});
        await Denied(Operate(s,"pitch",new{action="analyze",clip=0}),"reanalysis needs replace flag");
        await Denied(Operate(s,"pitch",new{action="reset",clip=0,indices=new[]{0,50}}),"reject invalid pitch batch");
        Check(s.ClipSelection.Correction.Regions[0].Shift==87&&s.ClipSelection.Correction.Regions[1].Shift==0,"shift selected pitch only");
        await Operate(s,"pitch",new{action="split",clip=0,indices=new[]{0},tick=96});
        Check(s.ClipSelection.Correction.Regions.Length==3,"AI splits recorded pitch");
        await Operate(s,"pitch",new{action="bypass",clip=0,enabled=true});
        await Operate(s,"pitch",new{action="tune",clip=0,amount=100,tighten=35});
        Check(s.ClipSelection.Correction.Bypass&&s.ClipSelection.Correction.Regions.All(n=>n.Strength==35),"auto tune respects original comparison");
        var history=(JsonNode)await Operate(s,"state",new{section="history"});
        Check(history["entries"].AsArray().Any(e=>e["revision"].GetValue<long>()==before),"AI project history accessible");
        await Operate(s,"history",new{action="goto",revision=(int)before});
        Check(s.ClipSelection.Correction.Regions.Length==2&&!s.ClipSelection.Correction.Audible,"restore pitch revision");
        string original=s.Workspace.CaptureLayout();
        await Operate(s,"window",new{action="layout",preset=2});
        Check(s.Workspace.Visible("utau"),"AI can apply a factory layout");
        Check(s.GlobalLayout(s.Workspace.CaptureLayout())==original,"AI layout cannot replace application defaults");
        s.DisconnectAi();
    }
}

static partial class Studio17Checks
{
    static async Task CompatibleApi(Studio s,AiEndpoint endpoint)
    {
        var compat=new AiEndpoint("http://127.0.0.1:11434/v1/chat/completions","test-model",TestKey);
        var api=new FakeAi();
        object ChatCalls(params object[] tools)=>new{choices=new[]{new{message=new{role="assistant",tool_calls=tools}}}};
        object Function(string name,string id,object args)=>new{id,type="function",function=new{name="otoroom_"+name,arguments=JsonSerializer.Serialize(args)}};
        api.Replies.Enqueue(ChatCalls(Function("song","a",new{bpm=108}),Function("state","b",new{})));
        api.Replies.Enqueue(new{choices=new[]{new{message=new{role="assistant",content="OK"}}}});
        s.StartApi(compat,true,null,api);
        Check(await s.Chat.Send("108 BPM")=="OK"&&s.Song.Bpm==108,"Chat Completions can edit the current song");
        var q=api.Requests[1];
        var messages=q["messages"].AsArray();
        Check(q["tools"].AsArray().All(t=>t["function"]["name"].ToString()!="otoroom_file")&&messages[0]["role"].ToString()=="system"&&
            messages[3]["role"].ToString()=="tool"&&messages[4]["tool_call_id"].ToString()=="b"&&messages[4]["content"].ToString().Contains("108"),
            "Chat Completions tool result order and no file permission");
        s.DisconnectAi();

        api=new FakeAi();
        api.Replies.Enqueue(new{output=new[]{Tool("song","readonly",new{bpm=208})}});
        api.Replies.Enqueue(TextReply("編集できません"));
        s.StartApi(endpoint,false,null,api);
        await s.Chat.Send("確認");
        Check(api.Requests[0]["tools"].AsArray().Count==2&&s.Song.Bpm==108&&
            api.Requests[1]["input"].AsArray().Last()["output"].ToString().Contains("error"),"read-only denies unadvertised tool calls at execution");
        api.Replies.Enqueue(new{output=new[]{Tool("song","duplicate",new{bpm=125}),Tool("song","duplicate",new{bpm=130})}});
        await Denied(s.Chat.Send("duplicate"),"invalid API tool response");
        api.Status=HttpStatusCode.Unauthorized;api.Replies.Enqueue(new{error=TestKey});
        try{await s.Chat.Send("401");throw new Exception("Expected authentication failure");}
        catch(AiApiException e){Check(e.Message.Contains("401")&&!e.Message.Contains(TestKey),"auth failure does not echo response or credentials");}
        s.DisconnectAi();

        api=new FakeAi{Delay=new()};
        api.Replies.Enqueue(new{output=new[]{Tool("song","late",new{bpm=201})}});
        s.StartApi(endpoint,true,null,api);
        var pending=s.Chat.Send("中止");
        await api.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Denied(s.Chat.Send("二重送信"),"double send blocked");
        s.Chat.Cancel();api.Delay.SetResult();await Denied(pending,"cancel during API call");
        Check(api.Cancelled&&!s.Chat.Running&&s.Song.Bpm==108,"cancelled response cannot edit project");
        s.DisconnectAi();
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern bool CreateHardLinkW(string file,string target,IntPtr security);
    static async Task LocalHttp(Studio s)
    {
        // Exercise the real HTTP stack without a provider account or an
        // Internet request. A redirect must not receive the bearer token.
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string url=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/v1/responses";
        async Task<JsonNode> Serve(object data,bool redirect=false)
        {
            using var socket=await listener.AcceptTcpClientAsync(timeout.Token);
            var stream=socket.GetStream();
            using var reader=new StreamReader(stream,Encoding.Latin1);
            int bytes=0;bool authorized=false;
            Check(await reader.ReadLineAsync(timeout.Token)=="POST /v1/responses HTTP/1.1","real API POST to local endpoint");
            while(await reader.ReadLineAsync(timeout.Token) is {Length:>0} line){
                if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))bytes=int.Parse(line.Split(':')[1]);
                if(line=="Authorization: Bearer "+TestKey)authorized=true;
            }
            Check(authorized&&bytes>0,"local HTTP authorization and body");
            char[] body=new char[bytes];
            Check(await reader.ReadBlockAsync(body,timeout.Token)==bytes,"complete HTTP payload");
            string payload=JsonSerializer.Serialize(data);
            string status=redirect?"307 Temporary Redirect\r\nLocation: "+url:"200 OK";
            string reply=$"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n{payload}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply),timeout.Token);
            return JsonNode.Parse(Encoding.Latin1.GetBytes(body));
        }
        s.StartApi(new(url,"test",TestKey),true,null);
        try{
            var first=Serve(new{output=new[]{Tool("song","real-1",new{bpm=117})}});
            var request=s.Chat.Send("テンポを117にしてください");
            Check((await first)["input"][0]["content"].ToString().Contains("テンポ"),"real HTTP UTF-8 request");
            var follow=await Serve(TextReply("編集しました"));
            Check((await request.WaitAsync(timeout.Token))=="編集しました"&&s.Song.Bpm==117&&
                follow["input"].AsArray().Last()["call_id"].ToString()=="real-1","real HTTP model-to-editor round trip");
            var next=Serve(new{},true);
            var refused=s.Chat.Send("redirect");await next;
            try{await refused.WaitAsync(timeout.Token);throw new Exception("Unexpected redirect");}
            catch(AiApiException ex){Check(ex.Message.Contains("307")&&!listener.Pending(),"no redirects or credentials forwarded");}
        }finally{s.DisconnectAi();}
    }
    static async Task ProjectScope(Studio s,ProjectFolder work,ProjectFolder other,Action<string> view)
    {
        Invalid(()=>s.SetConnection(true,true,other.Root),"sibling with shared prefix denied");
        Invalid(()=>s.SetConnection(true,true,Directory.GetParent(work.Root).FullName),"parent folder denied");
        Invalid(()=>s.SetConnection(true,true,@"\\server\other"),"network folder denied");
        var inner=ProjectFolder.Create(ProjectFolder.Location(work.Root,"別の曲",true),new Song());
        Invalid(()=>s.SetConnection(true,true,inner.ExportDirectory),"nested project denied");
        string zone=work.ExportDirectory;
        s.SetConnection(true,true,zone);
        foreach(string name in new[]{"../another.wav",@"..\outside.wav","NUL.wav","C:other.wav",":track.wav","hidden.wav.",".secret.wav","\\server\\data.wav"}){
            await Denied(Operate(s,"file",new{action="wav",name}),"unsafe name rejected");
        }
        var copy=Path.Combine(other.Root,"Private.wav");
        File.Copy("tests/fixtures/Stereo24.wav",copy);
        Check(CreateHardLinkW(Path.Combine(zone,"Alias.wav"),copy,IntPtr.Zero),"link test fixture");
        await Denied(Operate(s,"file",new{action="import",name="Alias.wav"}),"hard-linked audio cannot be read");
        Check(!JsonSerializer.Serialize(await Operate(s,"file",new{action="list"})).Contains("Alias.wav"),"linked file hidden");
        string former=Path.Combine(work.Root,"old");
        using(var held=s.Access.Area.Pin()){
            try{Directory.Move(zone,former);throw new Exception("Directory moved during protected file operation");}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){Check(Directory.Exists(zone),"authorized folder pinned until file operation completes");}
        }
        Directory.Move(zone,former);Directory.CreateDirectory(zone);
        await Denied(Operate(s,"file",new{action="list"}),"substituted directory needs a new grant");
        var priorBpm=s.Song.Bpm;
        int previousGrid=s.Prefs.Grid,previousVelocity=s.Prefs.Velocity;
        var priorLabel=s.Library.Labels.GetValueOrDefault("i.8");
        int grid=previousGrid==16?24:16;
        await Operate(s,"settings",new{grid});
        await Operate(s,"library",new{id="i.8",tags="青"});
        await Operate(s,"command",new{id="up",gesture="Ctrl+Shift+F"});
        s.Prefs.Velocity=previousVelocity==96?72:96;
        Check(s.Prefs.Grid==grid&&s.GlobalPreferences().Grid==previousGrid&&s.GlobalPreferences().Velocity==s.Prefs.Velocity&&
            s.GlobalLibrary().Labels.GetValueOrDefault("i.8")==priorLabel,"manual preferences preserved while AI overrides stay in project");
        string cfg=s.ConnectionConfig();
        var grant=s.Access;
        s.DisconnectAi();
        var api=new FakeAi{Delay=new()};
        api.Replies.Enqueue(new{output=new[]{Tool("song","after-switch",new{bpm=286})}});
        s.StartApi(new(AiEndpoint.DefaultUrl,AiEndpoint.DefaultModel,TestKey),true,work.Root,api);
        var late=s.Chat.Send("project A");
        await api.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        s.AdoptCopy(other);
        api.Delay.SetResult();await Denied(late,"late API reply dismissed after Save As");
        Check(s.Access==null&&s.Chat==null&&s.Song.Bpm==priorBpm&&cfg!=s.ConnectionConfig()&&api.Cancelled&&
            s.Prefs.Grid==previousGrid&&s.Prefs.Bindings.GetValueOrDefault("up")!="Ctrl+Shift+F"&&s.Library.Labels.GetValueOrDefault("i.8")==priorLabel,
            "switch revokes access, clears project overrides and changes MCP secret");
        s.SetConnection(true,true,other.Root);
        await Denied(s.RunAiTool(grant,"otoroom_song",new JsonObject{["bpm"]=276},default),"stale session cannot use new grant");
        s.SelectPart(0,0,false);await Operate(s,"command",new{id="all"});await Operate(s,"command",new{id="copy"});
        Reset(s);
        Check(s.Access==null&&s.Work==null,"New revokes MCP consent");
        s.SetConnection(true,true);
        await Operate(s,"command",new{id="paste"});
        Check(s.Item.Notes.Count==0,"no cross-project clipboard");
        s.DisconnectAi();
        s.Workspace.Activate("mcp");view("AI-Unsaved");
    }
}
