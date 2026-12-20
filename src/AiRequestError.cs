using System.Text.Json;
using System.Net.Http;

namespace OtoRoom;

// Provider error messages may echo keys, full prompts, or attachments. Map
// recognized errors to local text, never place the raw message in the UI.
internal static class AiRequestError
{
    internal static async Task<AiApiException> Input(HttpResponseMessage response,bool gemini,string fallback,CancellationToken token)
    {
        string prefix=(gemini?"Gemini ":"")+$"API エラー（HTTP {(int)response.StatusCode}）　";
        string param="",code="",message="";
        try{
            if(response.Content.Headers.ContentLength is >0 and <=65536){
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
                var error=json.RootElement.GetProperty("error");
                string Field(string key)=>error.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?
                    value.GetString()!.ToLowerInvariant():"";
                param=Field("param");code=Field("code");message=Field("message");
            }
        }catch(Exception e)when(e is JsonException or InvalidOperationException or KeyNotFoundException){}
        var detail=code+" "+message;
        bool Has(params string[] words)=>words.Any(word=>detail.Contains(word,StringComparison.Ordinal));
        AiApiException Error(string reason,bool media=false)=>new(prefix+reason,media);
        if(Has("content_policy","safety","blocked","moderation","content filter","policy violation","not allowed for your","region","country"))
            return Error("接続先の利用条件や提供範囲により処理できませんでした。");
        if(Has("insufficient_quota","rate_limit","billing","out of credits"))
            return Error("接続先の利用上限と残高を確認してください。");
        if(Has("context_length","context window","maximum context","too many tokens","input_too_long","token limit"))
            return Error("指示や会話、添付の合計がモデルの入力上限を超えました。「履歴を消去」するか、対象を分けてください。");
        if(Has("audio_too_large","audio duration","audio size","audio too long","decoded audio"))
            return Error("音声がモデルの長さ・容量上限を超えました。動画や音声の範囲を短くしてお試しください。");
        if(Has("invalid_api_key","incorrect api key","api key not valid"))return Error("接続先の API キーを確認してください。");
        if(param=="model"||Has("model_not_found","does not exist or you do not have access"))
            return Error("このモデルを使用できません。モデル名と利用権限を確認してください。");
        if(Has("video_read","input_video","video input","video file","unsupported_video","invalid_video","video format","mp4","video processing"))
            return gemini?Error(fallback):Error("接続先で動画入力を処理できません。動画形式と対応モデルを確認してください。",true);
        if(Has("invalid_function_parameters","invalid schema","function definition")||param.StartsWith("tools"))
            return Error("モデルがツールの定義を受け付けませんでした。ツール対応モデルを確認してください。",!Has("invalid_function_parameters","invalid schema","function definition"));
        if(Has("input_image","invalid_image","image_url","image format"))return Error("画像の形式、容量、モデルの画像入力への対応を確認してください。");
        if(Has("input_audio","audio_url","audio format"))return Error("音声入力の形式と、使用モデルの音声対応を確認してください。");
        if(Has("invalid_pdf","pdf file","pdf format"))return Error("PDF の形式、容量、パスワードの有無を確認してください。");
        if(param is "include" or "store" or "reasoning" or "instructions")
            return Error("接続先がリクエストの設定に対応していません。モデルと API 形式を確認してください。");
        // A content rejection can have an empty body or a generic invalid_request_error.
        // Only the first, unsuccessful request with a hosted MP4 may be retried.
        bool input=param==""||param.StartsWith("input");
        bool generic=code is "" or "invalid_request_error" or "invalid_value" or "unsupported_value" or "unsupported_parameter" or "invalid_file";
        return Error(param.StartsWith("input")?"モデルが入力内容を受け付けませんでした。添付形式と容量を確認してください。":fallback,input&&generic);
    }
}
