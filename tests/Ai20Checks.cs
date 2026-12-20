using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using System.Windows.Controls;
using OtoRoom;
using static ExtendedChecks;

static partial class Studio17Checks
{
    static async Task VideoApiTests(Studio s,Action<string> view)
    {
        Reset(s);
        var movie=Path.Combine(Studio.SettingsFolder,"星の 夜.mp4");
        Directory.CreateDirectory(Studio.SettingsFolder);
        s.Song.Tracks[0].Add(0,60,108);s.Song.Tracks[0].Add(96,67,96);
        await s.WriteFilm(movie,new(0,0,960,24),new AudioExportOptions(Start:0,End:192,TailMs:0));
        var ai=new AiEndpoint(AiEndpoint.DefaultUrl,AiEndpoint.DefaultModel,TestKey);
        HttpResponseMessage Reply(object value,HttpStatusCode status=HttpStatusCode.OK)=>new(status){
            Content=new StringContent(JsonSerializer.Serialize(value))};
        HttpResponseMessage Failure(string code="unsupported_value",string param="input[0].content[0].type",string message="unsupported input_video_reference")=>
            Reply(new{error=new{param,code,message=message+" "+TestKey}},HttpStatusCode.BadRequest);
        const string prompt="この MP4 のメロディと速さを教えて";
        const string done="確認が完了しました。";
        var api=new AstraApi{Answer=n=>n==1?Failure():Reply(TextReply(done))};
        s.StartApi(ai,false,null,api);s.Workspace.Activate("mcp");view("");
        using(var file=await AiAttachment.Read(movie,default,s.Chat.StreamMedia)){
            Check(await s.Chat.Send(prompt,[file])==done&&api.Requests.Count==2&&api.Uploaded.Count==1&&api.Removed.SequenceEqual(api.Uploaded),
                "Astra first 400 converts real MP4 and retries once with cleanup");
            var first=api.Requests[0]["input"][0]["content"].AsArray();
            var second=api.Requests[1]["input"][0]["content"].AsArray();
            var wav=Convert.FromBase64String(second.Single(n=>n["type"].ToString()=="input_audio")["audio_url"].ToString().Split(',')[1]);
            var images=second.Where(n=>n["type"].ToString()=="input_image").ToArray();
            Check(first[0]["type"].ToString()=="input_video_reference"&&first[0]["execution"].ToString()=="server"&&
                  first.Last()["text"].ToString()==prompt&&!first.ToJsonString().Contains("UtauTest")&&
                  !api.Requests[1].ToJsonString().Contains("video_read")&&!second.ToJsonString().Contains("file-test-")&&
                  second.Last()["text"].ToString()==prompt&&second.Any(n=>n["text"]?.ToString().Contains("Frame at")==true)&&
                  images.Length is >=1 and <=16&&images.All(n=>n["image_url"].ToString().StartsWith("data:image/jpeg;base64,/9j/"))&&
                  wav.AsSpan(0,4).SequenceEqual("RIFF"u8)&&BitConverter.ToInt32(wav,24)==16000&&wav.Skip(44).Any(b=>b>0),
                  "video input becomes timestamped JPEG frames + audible 16 kHz PCM, original prompt preserved");
            s.DisconnectAi();
            api=new(){Answer=_=>Failure("context_length_exceeded","input","maximum context length")};
            s.StartApi(ai,false,null,api);
            try{await s.Chat.Send(prompt,[file]);throw new Exception("wanted error");}
            catch(AiApiException e){Check(e.Message.Contains("入力上限")&&!e.Message.Contains(TestKey)&&api.Requests.Count==1,
                "actionable 400 hint without server echo or retry for context length");}
            s.DisconnectAi();
            api=new(){Answer=_=>Failure("content_policy_violation","input","safety")};s.StartApi(ai,false,null,api);
            await Denied(s.Chat.Send(prompt,[file]),"respect service refusal");
            Check(api.Requests.Count==1&&api.Removed.Count==1,"never retry policy refusal");
            s.DisconnectAi();
            api=new(){Answer=n=>n==1?Reply(new{output=new[]{Tool("song","change-1",new{bpm=119})}}):Failure()};
            s.StartApi(ai,true,null,api);
            await Denied(s.Chat.Send(prompt,[file]),"reject after editing");
            Check(api.Requests.Count==2&&s.Song.Bpm==119&&api.Removed.Count==1,"no automatic repeat after editor tool call");
            s.DisconnectAi();
            api=new(){Answer=_=>Failure()};s.StartApi(ai,false,null,api);
            await Denied(s.Chat.Send(prompt,[file]),"unsupported fallback response");
            Check(api.Requests.Count==2&&api.Removed.Count==1,"one fallback only, no retry loop");
            s.DisconnectAi();
        }
        api=new(){Answer=_=>Reply(TextReply(done))};s.StartApi(ai,false,null,api);
        var panel=s.AiTool;
        await panel.Attach([movie]);
        var field=Find<TextBox>(panel).Single(b=>AutomationProperties.GetName(b)=="AI への指示");
        field.Text=prompt;view("");
        var toggle=Find<CheckBox>(panel).Single(b=>b.Content?.ToString().Contains("MP4 互換モード")==true);
        Check(toggle.IsVisible&&toggle.IsChecked==false,"MP4 compatibility mode available in Astra UI");
        toggle.IsChecked=true;toggle.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent,toggle));view("AI-MP4");
        Press(Find<Button>(panel).Single(b=>(b.Content as TextBlock)?.Text=="送信"));
        for(int i=0;i<1200&&s.Chat.Running;i++)await Task.Delay(10);
        Check(api.Uploaded.Count==0&&api.Requests.Count==1&&api.Requests.Single().ToJsonString().Contains("input_audio")&&
            !api.Requests.Single().ToJsonString().Contains("input_video_reference")&&field.Text==""&&toggle.IsChecked==false,
            "compatibility selection skips the original MP4 upload and clears after success");
        s.DisconnectAi();File.Delete(movie);Reset(s);
    }
}
