using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OtoRoom;

// One batch per instruction. Only URIs returned by this upload are eligible
// for polling and cleanup. Never send an API key with a resumable upload URL.
internal sealed class GeminiFiles(HttpClient client,AiEndpoint google):AiUploads(client,google)
{
    static readonly Uri Start=new("https://generativelanguage.googleapis.com/upload/v1beta/files");
    static bool Resource(Uri url)=>url.Scheme=="https"&&url.Host==Start.Host&&url.IsDefaultPort&&
        url.UserInfo==""&&url.Query==""&&url.Fragment==""&&Regex.IsMatch(url.AbsolutePath,@"\A/v1beta/files/[a-z0-9-]{1,40}\z");
    internal static bool Allows(HttpRequestMessage message)=>message.RequestUri is {} url&&
        (message.Method==HttpMethod.Post&&url==Start||
         (message.Method==HttpMethod.Get||message.Method==HttpMethod.Delete)&&Resource(url));

    internal override async Task<string> Upload(AiAttachment file,CancellationToken token)
    {
        var begin=new HttpRequestMessage(HttpMethod.Post,Start){
            Content=new StringContent(JsonSerializer.Serialize(new{file=new{display_name=file.Name}}),Encoding.UTF8,"application/json")
        };
        begin.Headers.Add("X-Goog-Upload-Protocol","resumable");
        begin.Headers.Add("X-Goog-Upload-Command","start");
        begin.Headers.Add("X-Goog-Upload-Header-Content-Length",file.Size.ToString(CultureInfo.InvariantCulture));
        begin.Headers.Add("X-Goog-Upload-Header-Content-Type",file.Mime);
        using var response=await Send(begin,token);
        if(!response.Headers.TryGetValues("X-Goog-Upload-URL",out var headers)||
           !Uri.TryCreate(headers.FirstOrDefault(),UriKind.Absolute,out var target)||target.UserInfo!=""||
           target.GetLeftPart(UriPartial.Path)!=Start.AbsoluteUri||target.Query==""||target.Fragment!="")throw Failed();
        var write=new HttpRequestMessage(HttpMethod.Post,target){Content=file.Body()};
        write.Content.Headers.ContentType=new(file.Mime);
        write.Headers.Add("X-Goog-Upload-Offset","0");
        write.Headers.Add("X-Goog-Upload-Command","upload, finalize");
        using var sent=await Send(write,token,false);
        var item=JsonNode.Parse(await sent.Content.ReadAsStringAsync())?["file"]??throw Failed();
        if(!Uri.TryCreate(item["uri"]?.GetValue<string>(),UriKind.Absolute,out var remote)||!Resource(remote)||
           remote.AbsolutePath!="/v1beta/"+item["name"]?.GetValue<string>())throw Failed();
        created.Add(remote);
        while(item["state"]?.GetValue<string>()=="PROCESSING"){
            await Task.Delay(1500,token);
            using var status=await Send(new(HttpMethod.Get,remote),token);
            item=JsonNode.Parse(await status.Content.ReadAsStringAsync(token))??throw Failed();
        }
        if(item["state"]?.GetValue<string>()!="ACTIVE")throw Failed();
        return remote.AbsoluteUri;
    }
}
