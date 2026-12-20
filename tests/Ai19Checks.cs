using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using OtoRoom;
using static ExtendedChecks;

static partial class Studio17Checks
{
    const string GoogleTestKey="separate-fake-media-key";
    sealed class MediaApi:HttpMessageHandler
    {
        internal readonly Queue<object> Replies=[];
        internal readonly List<JsonObject> Requests=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
        {
            if(request.RequestUri==AiEndpoint.VideoApi){
                if(request.Headers.Authorization!=null||request.Headers.GetValues("x-goog-api-key").Single()!=GoogleTestKey)
                    throw new Exception("Wrong Gemini authentication");
            }else if(request.Headers.Authorization?.Parameter!=TestKey||request.Headers.Contains("x-goog-api-key"))
                throw new Exception("Wrong primary endpoint authentication");
            string body=await request.Content.ReadAsStringAsync(cancel);
            if(body.Contains(TestKey)||body.Contains(GoogleTestKey)||body.Contains("OTOROOM_MCP_KEY"))throw new Exception("Credential in message");
            Requests.Add(JsonNode.Parse(body).AsObject());
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(Replies.Dequeue()),Encoding.UTF8,"application/json")};
        }
    }
    static void Keys()
    {
        var address=AiEndpoint.ParseUrl(AiEndpoint.DefaultUrl);
        var other=AiEndpoint.ParseUrl("https://api.openai.com/other/responses");
        var alias=AiEndpoint.ParseUrl("https://API.OPENAI.COM:443/v1/responses/");
        var path=AiKey.Location(address);var alternate=AiKey.Location(other);
        Check(!File.Exists(alternate)&&path==AiKey.Location(alias)&&path!=alternate&&
              path!=AiKey.Location(AiEndpoint.ParseUrl("https://example.test/v1/responses")),"encrypted credentials bound to normalized URL and path");
        var input=new PasswordBox{Password=TestKey};
        new AiEndpoint(other.AbsoluteUri,"demo",input,false);
        Check(!File.Exists(alternate),"session-only checkbox does not write");
        new AiEndpoint(address.AbsoluteUri,"demo",input,true);input.Clear();
        byte[] bytes=File.ReadAllBytes(path);
        Check(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(TestKey))<0&&bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(TestKey))<0&&
            !Encoding.ASCII.GetString(bytes).Contains(Convert.ToBase64String(Encoding.ASCII.GetBytes(TestKey)))&&
            !Directory.EnumerateFiles(Path.GetDirectoryName(path),"*.tmp").Any(),"saved blob contains no plaintext, UTF-16, base64 or plaintext temp");
        var saved=new AiEndpoint(alias.AbsoluteUri,"demo",input,true);
        Check(input.Password==""&&saved.ContainsKey(TestKey)&&saved.Redact(TestKey)=="[非表示]","password-free reconnect and redaction");
        using var request=new HttpRequestMessage(HttpMethod.Post,address);
        saved.Authorize(request);
        Check(request.Headers.Authorization.Parameter==TestKey,"saved key authorizes only the correct API");
        void RejectKey(Action run,string message){
            try{run();throw new Exception("Expected failure");}
            catch(AiApiException e){Check(!e.Message.Contains(TestKey),message);}
        }
        RejectKey(()=>saved.Authorize(new HttpRequestMessage(HttpMethod.Post,other)),"refuse credentials for a different path");
        File.Copy(path,alternate);
        RejectKey(()=>AiKey.Load(other),"reject ciphertext copied to another endpoint");
        bytes[^1]^=1;File.WriteAllBytes(path,bytes);
        RejectKey(()=>AiKey.Load(address),"fail closed on tampered DPAPI data");
        input.Password=GoogleTestKey;
        new AiEndpoint(address.AbsoluteUri,"new-model",input,true);input.Clear();
        Check(AiKey.Load(address).Contains(GoogleTestKey)&&!AiKey.Load(address).Contains(TestKey),"replace damaged key and ignore previous value");
        AiKey.Delete(address);AiKey.Delete(other);
        Check(!File.Exists(path)&&!File.Exists(alternate),"delete only selected encrypted API key");
    }

    static async Task AttachmentTests(Studio s,Action<string> view)
    {
        Reset(s);Keys();
        const string id="aB34_-78901";
        string link="https://www.youtube.com/watch?v="+id;
        string links=$"曲 https://youtu.be/{id}?si=private と {link}&t=4、https://youtube.com/shorts/11122233344。";
        Check(YouTubeInput.Extract(links).SequenceEqual(new[]{link,"https://www.youtube.com/watch?v=11122233344"})&&
            YouTubeInput.Extract("https://music.youtube.com/watch?list=1&v="+id).Single()==link&&
            YouTubeInput.Extract($"www.youtube.com/live/{id} https://www.youtube-nocookie.com/embed/{id}").Single()==link,
            "YouTube URLs normalize, remove tracking, deduplicate and preserve order");
        Check(YouTubeInput.Extract("https://notyoutube.com/watch?v="+id+" https://youtu.be.evil.test/"+id+
            " https://www.youtube.com.evil/watch?v="+id+" https://example.test/youtu.be/"+id+" https://youtu.be/short"+
            " https://example.test/?next=https://youtu.be/"+id).Length==0,
            "reject lookalike hosts, nested paths and invalid ids");
        string folder=Directory.CreateDirectory(Path.Combine(Studio.SettingsFolder,"テスト 添付")).FullName;
        string txt=Path.Combine(folder,"歌詞 テスト.txt"),lyrics="朝のひかり\nここにいる。";
        File.WriteAllText(txt,lyrics);
        string png=Path.GetFullPath("assets/OtoRoom.png"),wav=Path.GetFullPath("tests/fixtures/Stereo24.wav");
        string pdf=Path.GetFullPath("output/pdf/OtoRoom-Plugin-Guide.pdf");
        var read=async (string file)=>await AiAttachment.Read(file,default);
        var text=await read(txt);var image=await read(png);var sound=await read(wav);var document=await read(pdf);
        await Denied(read(Path.Combine(folder,"app.exe")),"unsupported attachment extension");
        await Denied(read(@"\\server\files\secret.txt"),"no network files by path");
        var blank=Path.Combine(folder,"blank.txt");File.WriteAllText(blank,"");
        await Denied(read(blank),"empty attachment");
        using(var large=File.Create(Path.Combine(folder,"large.pdf")))large.SetLength(AiAttachment.MaxBytes+1);
        await Denied(read(Path.Combine(folder,"large.pdf")),"refuse oversized inline attachment before reading");
        var song=new Song{Bpm=133};song.Tracks[0].Add(96,67,88);
        var scoreFile=Path.Combine(folder,"譜面.otoroom");song.Save(scoreFile);
        var score=await read(scoreFile);
        Check(score.Text.Contains("\"pitch\":67")&&score.Text.Contains("\"bpm\":133")&&!score.Text.Contains("Materials"),"score attachment contains notation only");
        var midiPath=Path.Combine(folder,"伴奏.mid");MidiIO.Save(song,midiPath);
        Check((await read(midiPath)).Text.Contains(",67,"),"MIDI conversion contains played notes");

        var primary=new AiEndpoint(AiEndpoint.DefaultUrl,"demo",TestKey);
        var google=new AiEndpoint(AiEndpoint.GeminiUrl,AiEndpoint.GeminiModel,GoogleTestKey);
        var api=new MediaApi();
        s.StartApi(primary,false,null,api);s.Workspace.Activate("mcp");view("");
        var panel=s.AiTool;
        Button Named(string name)=>Find<Button>(panel).Single(b=>(b.Content as TextBlock)?.Text==name||b.Content as string==name);
        var prompt=Find<TextBox>(panel).Single(b=>AutomationProperties.GetName(b)=="AI への指示");
        Check(prompt.MaxLength==0,"no WPF prompt length cap");
        await panel.Attach([txt,png,pdf]);File.WriteAllText(txt,"changed after selection");
        prompt.Text="歌詞と楽譜を確認";view("AI-Attached");
        Press(Find<Button>(panel).Single(b=>AutomationProperties.GetName(b)=="添付を外す　"+Path.GetFileName(png)));
        api.Replies.Enqueue(TextReply("確認しました。"));Press(Named("送信"));
        for(int i=0;i<500&&s.Chat.Running;i++)await Task.Delay(10);
        var body=api.Requests.Single()["input"][0]["content"].AsArray();
        Check(body.Count==3&&body[0]["text"].ToString().Contains(lyrics)&&body[1]["type"].ToString()=="input_file"&&
            body[1]["file_data"].ToString().StartsWith("data:application/pdf;base64,")&&!body.ToJsonString().Contains("UtauTest-")&&
            !Named("送信").IsEnabled,"UI sends frozen file bytes without directories, removes unwanted attachment and clears on success");
        api.Replies.Enqueue(TextReply("続き"));await s.Chat.Send("続き");
        Check(!api.Requests.Last().ToJsonString().Contains("base64,")&&!api.Requests.Last().ToJsonString().Contains("歌詞 テスト.txt"),"attachments excluded from following instructions");
        api.Replies.Enqueue(TextReply("画像"));await s.Chat.Send("画像",[image]);
        Check(api.Requests.Last()["input"].AsArray().Last()["content"][0]["image_url"].ToString().StartsWith("data:image/png;base64,"),"Responses image part");
        int before=api.Requests.Count;
        await Denied(s.Chat.Send(link),"no silent YouTube relay without explicit Google setup");
        await Denied(s.Chat.Send("拒否",[text with{Text=TestKey}]),"no API secret in attached text");
        await Denied(s.Chat.Send("拒否",[document with{Bytes=Encoding.ASCII.GetBytes("%PDF-1.7 "+TestKey)}]),"no exposed API secret in inline PDF bytes");
        Check(before==api.Requests.Count,"rejected inputs have no network side effects");
        api.Replies.Enqueue(TextReply("URL"));await s.Chat.Send(link,null,false);
        Check(api.Requests.Last()["input"].AsArray().Last()["content"].ToString()==link,"link-only opt out");
        object Gemini(string answer)=>new{steps=new[]{new{type="model_output",content=new[]{new{type="text",text=answer}}}}};
        s.Chat.ConfigureMedia(google);
        api.Replies.Enqueue(Gemini("120 BPM の伴奏"));api.Replies.Enqueue(TextReply("解析OK"));
        await s.Chat.Send("private instruction "+links,[text,sound]);
        var media=api.Requests[^2];var downstream=api.Requests.Last().ToJsonString();
        Check(!media["store"].GetValue<bool>()&&media["tools"]==null&&!media.ToJsonString().Contains("private instruction")&&
            !media.ToJsonString().Contains("si=private")&&!media.ToJsonString().Contains("歌詞 テスト.txt")&&media["input"][0]["uri"].ToString()==link&&
            media["input"][3]["type"].ToString()=="audio"&&downstream.Contains("120 BPM")&&!downstream.Contains("audio/wav"),
            "opt-in relay isolates media, sends analysis to primary without media, uses separate authentication");
        s.DisconnectAi();
        panel.ProviderMenu().Items.OfType<MenuItem>().Single(p=>p.Header.ToString()=="Google Gemini").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        api=new();s.StartApi(google,true,null,api);
        await panel.Attach([wav]);prompt.Text="この動画のテンポを調べて "+link;view("AI-Video");
        api.Replies.Enqueue(new{steps=Array.Empty<object>()});
        Press(Named("送信"));
        for(int i=0;i<500&&s.Chat.Running;i++)await Task.Delay(10);
        Check(prompt.Text.Contains(link)&&!prompt.IsReadOnly&&Named("送信").IsEnabled&&
            api.Requests.Single()["input"][0]["content"][0]["type"].ToString()=="video"&&
            Find<Button>(panel).Any(b=>AutomationProperties.GetName(b)=="添付を外す　"+Path.GetFileName(wav)),
            "UI detects video by default and retains prompt and file for retry after failure");
        api.Requests.Clear();prompt.Clear();
        api.Replies.Enqueue(new{steps=new object[]{new{type="thought",signature="keep-me"},new{type="function_call",id="f1",name="otoroom_song",arguments=new{bpm=131}}}});
        api.Replies.Enqueue(Gemini("動画に合わせました"));
        Check(await s.Chat.Send("テンポ変更 "+links,[image,document,sound])=="動画に合わせました"&&s.Song.Bpm==131,"Gemini video and attachments can drive OtoRoom tools");
        var native=api.Requests[0]["input"][0]["content"].AsArray();
        Check(native.Count(x=>x["type"].ToString()=="video")==2&&native.Any(x=>x["mime_type"]?.ToString()=="image/png")&&
            native.Any(x=>x["mime_type"]?.ToString()=="application/pdf")&&native.Any(x=>x["mime_type"]?.ToString()=="audio/wav")&&
            api.Requests[1]["input"].AsArray().Last()["call_id"].ToString()=="f1"&&api.Requests[1].ToJsonString().Contains("keep-me"),
            "typed video URI, audio, image, PDF, thought signature and function result");
        s.DisconnectAi();
        api=new();s.StartApi(new AiEndpoint("http://127.0.0.1:3141/chat/completions","chat",TestKey),false,null,api);
        Check(!Named("送信").IsEnabled,"disconnect clears pending files and links");
        api.Replies.Enqueue(new{choices=new[]{new{message=new{role="assistant",content="読み込み"}}}});
        await s.Chat.Send("確認",[sound,text,image,document]);
        var chat=api.Requests.Single()["messages"][1]["content"];
        Check(chat[0]["input_audio"]["format"].ToString()=="wav"&&chat[1]["text"].ToString().Contains(lyrics)&&
            chat[2]["image_url"]["url"].ToString().StartsWith("data:image/png;")&&chat[3]["file"]["filename"].ToString()==document.Name,
            "chat-completions typed sound, text, image and PDF");
        s.DisconnectAi();
        api=new();s.StartApi(primary,false,null,api);
        string longText=new string('a',2_010_000)+"終端";
        api.Replies.Enqueue(TextReply("長文OK"));
        Check(await s.Chat.Send(longText)=="長文OK"&&api.Requests[0]["input"][0]["content"].ToString()==longText,"prompt over 16k and request over 2M characters received without truncation");
        for(int i=0;i<26;i++)api.Replies.Enqueue(new{output=Enumerable.Range(0,4).Select(j=>Tool("state",$"r{i}c{j}",new{})).ToArray()});
        api.Replies.Enqueue(TextReply("全操作完了"));
        Check(await s.Chat.Send("最後まで")=="全操作完了"&&api.Requests.Last()["input"].AsArray().Count(v=>v["type"]?.ToString()=="function_call_output")==104,"continue past 24 rounds and 96 tool calls to completion");
        s.DisconnectAi();
        await LargeFiles(s,google,folder);
        await DirectMedia(s,sound,folder);
        Reset(s);
    }
    sealed class AstraApi:HttpMessageHandler
    {
        const string Base="https://api.openai.com/v1/files";
        internal bool Mismatch,Reject,Hold;
        internal Func<int,HttpResponseMessage> Answer;
        internal readonly List<string> Uploaded=[],Removed=[];
        internal readonly List<JsonObject> Requests=[];
        internal readonly TaskCompletionSource Ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            HttpResponseMessage Json(object data)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(data))};
            if(request.Headers.Authorization?.Parameter!=TestKey||request.Headers.Contains("x-goog-api-key"))
                throw new Exception("OpenAI authentication");
            string url=request.RequestUri.AbsoluteUri;
            if(url==Base&&request.Method==HttpMethod.Post){
                var form=((MultipartFormDataContent)request.Content).ToDictionary(p=>p.Headers.ContentDisposition.Name.Trim('"'));
                if(await form["purpose"].ReadAsStringAsync(token)!="user_data"||
                    await form["expires_after[anchor]"].ReadAsStringAsync(token)!="created_at"||
                    await form["expires_after[seconds]"].ReadAsStringAsync(token)!="3600")
                    throw new Exception("OpenAI file lifetime");
                var data=form["file"];
                string name=data.Headers.ContentDisposition.FileName.Trim('"');
                if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(name),"N",out _)||
                    data.Headers.ContentType.MediaType is not ("video/mp4" or "audio/wav"))throw new Exception("OpenAI media metadata");
                await data.CopyToAsync(Stream.Null,token);
                string id="file-test-"+Uploaded.Count;
                Uploaded.Add(id);
                return Json(new{id,purpose="user_data",filename=Mismatch?"different.mp4":name});
            }
            if(request.Method==HttpMethod.Delete&&Uploaded.Any(id=>url==Base+"/"+id)){
                Removed.Add(url.Split('/').Last());
                return Json(new{deleted=true});
            }
            if(url!=AiEndpoint.DefaultUrl)throw new Exception("Unexpected request");
            var body=JsonNode.Parse(await request.Content.ReadAsStringAsync(token)).AsObject();
            Requests.Add(body);Ready.TrySetResult();
            if(Hold)await Task.Delay(Timeout.Infinite,token);
            if(Reject)return new(HttpStatusCode.BadRequest);
            if(Answer!=null)return Answer(Requests.Count);
            if(Requests.Count==1)return Json(new{output=new object[]{
                new{type="video_read_call",call_id="read1"},new{type="video_read_call_output",call_id="read1"},
                Tool("state","state1",new{})}});
            return Json(TextReply("映像と音声を確認しました。"));
        }
    }
    static async Task DirectMedia(Studio s,AiAttachment sound,string folder)
    {
        var openAi=new AiEndpoint(AiEndpoint.DefaultUrl,AiEndpoint.DefaultModel,TestKey);
        string path=Path.Combine(folder,"直接送りたい動画.mp4"),song=Path.Combine(folder,"音声.wav");
        File.WriteAllBytes(path,[1,2,3]);
        using(var f=File.Create(song))f.SetLength(45_000_000);
        var server=new AstraApi();s.StartApi(openAi,false,null,server);
        using(var video=await AiAttachment.Read(path,default,s.Chat.StreamMedia))
        using(var big=await AiAttachment.Read(song,default,s.Chat.StreamMedia)){
            Check(video.Bytes.Length==0&&big.Bytes.Length==0&&!s.Chat.NeedsMedia([sound,video,big],false)&&
                s.Chat.NeedsMedia([video],true),"direct OpenAI local audio/video, secondary service only for links or unsupported media");
            await s.Chat.Send("資料を確認",[sound,video,big]);
            var shape=server.Requests.First();var sent=shape["input"][0]["content"].AsArray();
            Check(sent[0]["audio_url"].ToString()=="data:audio/wav;base64,"+Convert.ToBase64String(sound.Bytes)&&
                sent[1]["type"].ToString()=="input_video_reference"&&sent[1]["file_id"].ToString()=="file-test-0"&&
                sent[4]["type"].ToString()=="input_audio"&&sent[4]["file_id"].ToString()=="file-test-1"&&
                shape["tools"].AsArray().Single(t=>t["type"].ToString()=="video_read")["execution"].ToString()=="server"&&
                server.Requests.Last()["input"][2]["type"].ToString()=="video_read_call_output"&&
                server.Uploaded.Count==2&&server.Removed.SequenceEqual(server.Uploaded),
                "OpenAI inline and uploaded audio, hosted video reads, tool continuity and cleanup");
            s.DisconnectAi();server=new(){Reject=true};s.StartApi(openAi,false,null,server);
            await Denied(s.Chat.Send("失敗",[video]),"OpenAI failed inference");
            Check(server.Removed.Count==1,"OpenAI upload cleanup after error");
            s.DisconnectAi();server=new(){Hold=true};s.StartApi(openAi,false,null,server);
            var work=s.Chat.Send("中断",[video]);await server.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            s.DisconnectAi();await Denied(work,"OpenAI cancellation on disconnect");
            Check(server.Removed.Count==1,"OpenAI upload cleanup after disconnect");
            server=new(){Mismatch=true};s.StartApi(openAi,false,null,server);
            await Denied(s.Chat.Send("無効",[video]),"mismatched remote identity");
            Check(server.Requests.Count==0&&server.Removed.Count==0,"unverified file not referenced or deleted");
            s.DisconnectAi();
        }
        File.Delete(song);File.Delete(path);
    }
    sealed class UploadApi:HttpMessageHandler
    {
        const string Root="https://generativelanguage.googleapis.com";
        const string Begin=Root+"/upload/v1beta/files",FileUrl=Root+"/v1beta/files/temp-19";
        internal bool BadUrl,Fail,Wait,Removed,Sent,Attached;
        internal TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            HttpResponseMessage Json(object data)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(data))};
            string url=request.RequestUri.AbsoluteUri;
            if(url==Begin+"?upload_id=local"){
                if(request.Headers.Contains("x-goog-api-key")||request.Headers.Authorization!=null||
                    request.Content.Headers.ContentLength!=AiAttachment.MaxBytes+1)throw new Exception("Invalid upload credentials or length");
                await request.Content.CopyToAsync(Stream.Null,token);
                Sent=true;Started.TrySetResult();
                return Json(new{file=new{name="files/temp-19",uri=FileUrl,state=Wait?"PROCESSING":"ACTIVE"}});
            }
            if(request.Headers.GetValues("x-goog-api-key").Single()!=GoogleTestKey)throw new Exception("Missing Gemini key");
            if(url==Begin){
                var response=Json(new{});
                response.Headers.Add("X-Goog-Upload-URL",BadUrl?"https://evil.test/receive":Begin+"?upload_id=local");
                return response;
            }
            if(url==FileUrl&&request.Method==HttpMethod.Delete){Removed=true;return Json(new{});}
            if(url==AiEndpoint.VideoApi.AbsoluteUri){
                string json=await request.Content.ReadAsStringAsync(token);
                Attached=json.Contains(FileUrl)&&json.Contains("video/mp4")&&!json.Contains("base64,")&&!json.Contains(GoogleTestKey);
                if(Fail)return new(HttpStatusCode.BadRequest);
                return Json(new{steps=new[]{new{type="model_output",content=new[]{new{type="text",text="読めました"}}}}});
            }
            throw new Exception("Unexpected outgoing destination");
        }
    }
    static async Task LargeFiles(Studio s,AiEndpoint google,string folder)
    {
        string filename=Path.Combine(folder,"大きな 動画.mp4");
        using(var file=File.Create(filename))file.SetLength(AiAttachment.MaxBytes+1);
        using(var video=await AiAttachment.Read(filename,default)){
            Check(video.Bytes.Length==0&&video.Size==AiAttachment.MaxBytes+1,"large media retained on disk");
            var server=new UploadApi();
            s.StartApi(google,false,null,server);
            Check(await s.Chat.Send("動画",[video])=="読めました"&&server.Removed&&server.Attached&&server.Sent,
                "stream larger video into Gemini Files, reference remote part, delete after success");
            s.DisconnectAi();
            server=new(){Fail=true};s.StartApi(google,false,null,server);
            await Denied(s.Chat.Send("動画",[video]),"propagate model error");
            Check(server.Removed&&server.Attached,"remove uploaded video after error");
            s.DisconnectAi();
            server=new(){Wait=true};s.StartApi(google,false,null,server);
            var pending=s.Chat.Send("動画",[video]);
            await server.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            s.Chat.Cancel();await Denied(pending,"cancel during video processing");
            Check(server.Removed&&!server.Attached,"remove uploaded video after cancellation");
            s.DisconnectAi();
            server=new(){BadUrl=true};s.StartApi(google,false,null,server);
            await Denied(s.Chat.Send("動画",[video]),"reject foreign upload destination before sending data");
            Check(!server.Sent&&!server.Attached&&!server.Removed,"no content or deletion on foreign server");
        }
        File.Delete(filename);
        s.DisconnectAi();Reset(s);
    }
}
