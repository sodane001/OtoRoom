using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OtoRoom;

// Each batch belongs to a single instruction. Cleanup must still run when
// the instruction's cancellation token has already been signalled.
internal abstract class AiUploads(HttpClient client,AiEndpoint endpoint)
{
    protected readonly List<Uri> created=[];
    protected AiApiException Failed()=>new((endpoint.Gemini?"Gemini":"OpenAI")+" に添付を送れませんでした。API キー・形式・容量・ネットワークを確認してください。");
    protected async Task<HttpResponseMessage> Send(HttpRequestMessage message,CancellationToken token,bool signed=true)
    {
        using(message){
            if(signed)endpoint.Authorize(message);
            var response=await client.SendAsync(message,token);
            if(response.IsSuccessStatusCode||message.Method==HttpMethod.Delete&&response.StatusCode==HttpStatusCode.NotFound)return response;
            response.Dispose();throw Failed();
        }
    }
    internal abstract Task<string> Upload(AiAttachment file,CancellationToken token);
    internal async Task<bool> Remove()
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        bool success=true;
        foreach(var uri in created){
            try{using var response=await Send(new(HttpMethod.Delete,uri),deadline.Token);}
            catch(Exception){success=false;}
        }
        created.Clear();return success;
    }
}

internal sealed class OpenAiFiles(HttpClient client,AiEndpoint openAi):AiUploads(client,openAi)
{
    const string Root="https://api.openai.com/v1/files";
    const string FileId=@"file-[A-Za-z0-9_-]{1,120}";
    internal static bool Allows(HttpRequestMessage message)=>message.RequestUri is {} uri&&
        (message.Method==HttpMethod.Post&&uri.AbsoluteUri==Root||
         message.Method==HttpMethod.Delete&&Regex.IsMatch(uri.AbsoluteUri,@"\A"+Regex.Escape(Root)+"/"+FileId+@"\z"));

    internal override async Task<string> Upload(AiAttachment file,CancellationToken token)
    {
        var form=new MultipartFormDataContent();
        form.Add(new StringContent("user_data"),"purpose");
        form.Add(new StringContent("created_at"),"expires_after[anchor]");
        form.Add(new StringContent("3600"),"expires_after[seconds]");
        var content=file.Body();
        content.Headers.ContentType=new(file.Mime);
        // A random basename avoids leaking directories and binds the returned
        // file ID to this specific upload before allowing a later DELETE.
        string name=Guid.NewGuid().ToString("N")+Path.GetExtension(file.Name).ToLowerInvariant();
        form.Add(content,"file",name);
        using var response=await Send(new HttpRequestMessage(HttpMethod.Post,Root){Content=form},token);
        var result=JsonNode.Parse(await response.Content.ReadAsStringAsync())??throw Failed();
        if(result["id"]?.GetValue<string>() is not {} id||!Regex.IsMatch(id,@"\A"+FileId+@"\z")||
           result["purpose"]?.GetValue<string>()!="user_data"||result["filename"]?.GetValue<string>()!=name)
            throw Failed();
        created.Add(new Uri(Root+"/"+id));
        return id;
    }
}
