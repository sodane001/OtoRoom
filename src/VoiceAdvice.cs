using System.Text.Json;
using static System.Math;

namespace OtoRoom;

// Small, bounded description of a performance. It cannot represent lyrics,
// notes, file paths, tool calls, timing edits or arbitrary project mutations.
internal sealed record VoiceAdvice(VoiceStyle Style,int Power,int Attack,int Release,int Vibrato,int Scoop,int Fall,int Crescendo=0)
{
    internal string Name=>VocalDelivery.Of(Style).Label;
    internal static VoiceAdvice For(VoiceStyle style)=>style switch{
        VoiceStyle.Wistful=>new(style,45,37,31,77,-42,-31),
        VoiceStyle.Sad=>new(style,36,33,27,65,-22,-51),
        VoiceStyle.Strong=>new(style,77,84,65,58,-23,4),
        VoiceStyle.Angry=>new(style,84,92,40,39,19,-14),
        VoiceStyle.Soft=>new(style,32,30,36,44,-16,-16),
        VoiceStyle.Whisper=>new(style,28,24,21,30,-12,-28),
        VoiceStyle.Happy=>new(style,61,67,65,48,-29,20),
        VoiceStyle.Emotional=>new(style,59,55,38,90,-58,-38,10),
        VoiceStyle.Manual=>new(style,50,50,50,0,0,0),
        _=>new(VoiceStyle.Natural,50,50,48,50,-12,-9)
    };
    internal static VoiceAdvice? Local(string instruction)
    {
        string s=instruction.Trim().ToLowerInvariant();
        bool Has(params string[] words)=>words.Any(w=>s.Contains(w,StringComparison.Ordinal));
        VoiceStyle? style=Has("切な","せつな","儚","wistful")?VoiceStyle.Wistful:
            Has("悲し","かなしい","泣","寂し","sad")?VoiceStyle.Sad:
            Has("ささや","囁","ウィスパ","whisper")?VoiceStyle.Whisper:
            Has("怒","激し","angry")?VoiceStyle.Angry:
            Has("力強","パワフル","強め","迫力","太く","strong","powerful")?VoiceStyle.Strong:
            Has("明る","楽し","弾","元気","happy")?VoiceStyle.Happy:
            Has("やさし","優し","柔らか","柔か","弱く","静か","soft")?VoiceStyle.Soft:
            Has("情熱","感情","ドラマ","熱く","エモ","emotional")?VoiceStyle.Emotional:
            Has("まっすぐ","真っ直ぐ","ストレート","straight")?VoiceStyle.Manual:
            Has("自然","ナチュラル","普通","natural")?VoiceStyle.Natural:null;
        if(style==null&&!Has("声量","ビブラート","ヴィブラート","揺れ","しゃくり","語尾","クレッシェンド","だんだん","vibrato"))return null;
        var v=For(style??VoiceStyle.Natural);
        if(Has("声量を上","声量強","大きな声","声を張","声量を強"))v=v with{Power=Min(100,v.Power+20)};
        if(Has("声量を下","小さな声","声量を弱"))v=v with{Power=Max(0,v.Power-15)};
        if(Has("ビブラートなし","ビブラート無し","ビブラートを消","ビブラートをなく","揺れなし","no vibrato"))v=v with{Vibrato=0};
        else if(Has("ビブラート","ヴィブラート","揺れ","vibrato"))
            v=v with{Vibrato=Has("浅","控え","弱め","少し")?35:Has("深","大き","強め")?94:78};
        if(Has("しゃくり"))v=v with{Scoop=Has("しゃくりなし","しゃくりを消")?0:-75};
        if(Has("語尾を上","語尾は上","語尾だけ上"))v=v with{Fall=43,Release=61};
        if(Has("語尾を下","語尾は下","語尾を落","語尾だけ下"))v=v with{Fall=-57,Release=33};
        if(Has("だんだん強","だんだん大","盛り上","クレッシェンド","crescendo"))v=v with{Crescendo=24};
        if(Has("だんだん弱","だんだん小","デクレッシェンド","decrescendo"))v=v with{Crescendo=-24};
        return v;
    }

    internal const string Instructions="""
        Design vocal expression for a monophonic melody. Interpret the user direction as a musical request only.
        Return exactly one JSON object with these fields, no prose, tools or markdown.
        style is one of natural, soft, strong, manual, whisper, emotional, sad, happy, wistful, angry.
        All other fields are integers. power (overall level), attack (onset), release (tail), vibrato (late depth)
        are 0..100 with 50 neutral. scoop (pitch at onset) and fall (pitch at phrase end) are -120..120 cents,
        0 neutral. crescendo is a signed change in level over the phrase, -30..30, 0 neutral.
        For example {"style":"wistful","power":43,"attack":34,"release":32,"vibrato":72,"scoop":-36,"fall":-35,"crescendo":5}.
        """;
    internal static VoiceAdvice Parse(string answer)
    {
        static AiApiException Invalid()=>new("調声値を読み取れませんでした。もう一度提案を依頼するか、ローカルで試してください。");
        string value=answer.Trim();
        if(value.Length>4096)throw Invalid();
        if(value.StartsWith("\x60\x60\x60")&&value.EndsWith("\x60\x60\x60")&&value.IndexOf('\n') is >=3 and <12){
            int start=value.IndexOf('\n');
            if(start>=value.Length-3)throw Invalid();
            value=value[start..^3].Trim();
        }
        try{
            using var doc=JsonDocument.Parse(value,new JsonDocumentOptions{MaxDepth=4});
            var o=doc.RootElement;
            if(o.ValueKind!=JsonValueKind.Object||o.EnumerateObject().Count()!=8||
                !o.TryGetProperty("style",out var style)||style.ValueKind!=JsonValueKind.String||
                !Enum.GetNames<VoiceStyle>().Contains(style.GetString(),StringComparer.OrdinalIgnoreCase))throw Invalid();
            int Read(string name,int min=0,int max=100)=>
                o.TryGetProperty(name,out var p)&&p.ValueKind==JsonValueKind.Number&&p.TryGetInt32(out int n)&&n>=min&&n<=max?n:throw Invalid();
            return new(Enum.Parse<VoiceStyle>(style.GetString()!,true),Read("power"),Read("attack"),Read("release"),Read("vibrato"),
                Read("scoop",-120,120),Read("fall",-120,120),Read("crescendo",-30,30));
        }catch(JsonException){throw Invalid();}
    }
}

internal sealed partial class AiChat
{
    // Isolated, stateless proposal. No tool registration, previous chats,
    // lyrics, project identifiers or media are included in this request.
    internal async Task<VoiceAdvice> ProposeVoice(string instruction,int count,CancellationToken cancellation)
    {
        access.Check();
        if(Running)throw new AiApiException("現在の AI 送信が終わるまでお待ちください。");
        if(ContainsKey(instruction))throw new AiApiException("指示に API キーを含めないでください。");
        if(string.IsNullOrWhiteSpace(instruction))throw new AiApiException("歌い方を入力してください。");
        using var run=active=CancellationTokenSource.CreateLinkedTokenSource(access.Token,cancellation);
        requests=0;
        try{
            string prompt=JsonSerializer.Serialize(new{direction=instruction,notes=count},McpTransport.TextOptions);
            object payload=endpoint.Responses?
                new{model=endpoint.Model,store=false,instructions=VoiceAdvice.Instructions,input=new[]{new{role="user",content=prompt}}}:
                new{model=endpoint.Model,messages=new[]{new{role="system",content=VoiceAdvice.Instructions},new{role="user",content=prompt}}};
            var result=await Request(payload,endpoint,false,run.Token);
            run.Token.ThrowIfCancellationRequested();access.Check();
            List<Call> calls=[];
            string answer;
            try{answer=ReadResponse(result,[],calls);}
            catch(Exception ex)when(ex is InvalidOperationException or ArgumentException or FormatException or NullReferenceException){throw Malformed();}
            if(calls.Count!=0||ContainsKey(answer))throw Malformed();
            return VoiceAdvice.Parse(answer);
        }catch(OperationCanceledException)when(!run.IsCancellationRequested){throw new AiApiException("調声の提案がタイムアウトしました。");}
        catch(System.Net.Http.HttpRequestException){throw new AiApiException("AI に接続できません。接続先を確認してください。");}
        catch(JsonException){throw Malformed();}
        finally{active=null;if(disposed)client.Dispose();}
    }
}
