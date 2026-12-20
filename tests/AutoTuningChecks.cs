using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using OtoRoom;
using static ExtendedChecks;

static partial class Studio16Checks
{
    static async Task AutoTuningChecks(Studio s,Action<string> layout)
    {
        var song=new Song{Bpm=120,Bars=6};
        var item=song.Tracks[0].Item;
        item.Singer=VoiceLibrary.Unassigned.Id;item.SingerName=VoiceLibrary.Unassigned.Name;
        int[] keys=[60,62,64,65,64,62,60];
        item.Notes=keys.Select((p,i)=>new Note{Tick=i*96,Length=i==6?192:94,Pitch=p,Lyric="そらのひかりよ"[i].ToString()}).ToList();
        item.Notes.Insert(4,new(){Tick=383,Length=1,Lyric="R",Pitch=60});
        var curve=new PitchEnvelope([new(0,10),new(300,-40),new(680,27),new(1000,0)]);
        item.Notes[0].ApplyTuning(new(){Pitch=curve});
        Reset(s,song);s.Workspace.Activate("roll");layout("");
        Check(VoiceAdvice.Local("切なく、だんだん強く") is {Style:VoiceStyle.Wistful,Crescendo:24}&&
            VoiceAdvice.Local("力強く、ビブラートなし") is {Style:VoiceStyle.Strong,Vibrato:0}&&VoiceAdvice.Local("abc")==null,
            "local musical instructions and honest unsupported response");
        var notes=s.TuneScope(true);
        var plan=new AutoTuning(song,item,notes,VoiceAdvice.Local("力強く、語尾を上げて"),100,true);
        Check(plan.Preserved==1&&plan.Result[0].Tune.Pitch==curve&&plan.Result[^1].Tune.Pitch.Points.Last().Cents==43&&
            plan.Result.All(n=>n.Delivery.Power>100)&&plan.Result.Length==7&&notes.All(n=>n.Delivery==null),
            "preview skips rests and keeps hand edits without mutating input");
        bool seen=false;
        InteractionChecks.InDialog(s,UI.Btn("調声",s.OpenAutoTuning),dialog=>{
            dialog.UpdateLayout();var body=Find<AutoTuningDialog>(dialog).Single();
            Check(body.Valid&&body.Plan.Count==7,"local proposal available without API");
            VoiceDialogPicture(dialog,"AutoTuning");seen=true;
            body.Words.Text="力強く";Check(!body.Valid,"prompt edit invalidates old suggestion");
            Press(Named(body,"ローカルで試す"));
            Check(body.Valid&&body.Plan.Advice.Style==VoiceStyle.Strong,"explicit local request");
            dialog.DialogResult=true;
        });
        Check(seen&&s.Item.Notes[0].Delivery.Style==VoiceStyle.Strong&&s.Item.Notes[4].Delivery==null&&s.Item.Notes[7].Vibrato>0,
            "apply to UTAU in a single edit");
        s.Undo();Check(s.Item.Notes.All(n=>n.Delivery==null)&&s.Item.Notes[0].Tune.Pitch.Equals(curve),"auto tuning one undo");
        s.Selected.Clear();s.Selected.UnionWith(s.Item.Notes.Skip(1).Take(2));s.UpdateSelection();
        var scope=s.TuneScope(false);
        await s.CommitAutoTuning(new(s.Song,s.Item,scope,VoiceAdvice.Local("切なく"),100,true));
        Check(s.Item.Notes.Count(n=>n.Delivery?.Style==VoiceStyle.Wistful)==2&&s.Item.Notes[0].Delivery==null,"selection limits the arrangement");
        var f=LiveRoot+"Tuned.otoroom";s.Song.Save(f);
        Check(Song.Load(f).Tracks[0].Notes[1].Tune.StartPower!=null,"new controls persist");
        await Studio17Checks.VoiceApi(s);
        Reset(s);
    }
}

static partial class Studio17Checks
{
    internal static async Task VoiceApi(Studio s)
    {
        const string answer="""{"style":"wistful","power":48,"attack":38,"release":23,"vibrato":79,"scoop":-24,"fall":-35,"crescendo":8}""";
        var api=new FakeAi();var endpoint=new AiEndpoint("http://127.0.0.1:18800/v1/responses","fake",TestKey);
        s.StartApi(endpoint,false,null,api);
        try{
            api.Replies.Enqueue(TextReply("履歴にだけ残る応答"));
            await s.Chat.Send("secret-history");
            api.Replies.Enqueue(TextReply("\x60\x60\x60json\n"+answer+"\n\x60\x60\x60"));
            s.Item.Notes[0].Lyric="private-lyric";
            var dialog=new AutoTuningDialog(s);dialog.Words.Text="雨があがった瞬間の歌い方";
            await dialog.Ask();
            var payload=api.Requests.Last();
            Check(dialog.Valid&&dialog.Plan.Advice is {Style:VoiceStyle.Wistful,Power:48,Vibrato:79}&&
                  payload["input"].AsArray().Count==1&&!payload.ContainsKey("tools")&&!payload.ToJsonString().Contains("secret-history")&&
                  !payload.ToJsonString().Contains("private-lyric")&&!payload["store"].GetValue<bool>(),
                "isolated proposal sends only prompt and count, no tools or chat history");
            dialog.Close();
            await Denied(s.Chat.ProposeVoice(TestKey,7,default),"secret in tuning instruction blocked");
            Check(api.Requests.Count==2,"credential rejected before request");
            api.Replies.Enqueue(TextReply(answer.Replace("79","101")));
            await Denied(s.Chat.ProposeVoice("test",7,default),"out of range proposal refused");
            api.Replies.Enqueue(new{output=new[]{Tool("song","bad",new{bpm=153})}});
            await Denied(s.Chat.ProposeVoice("test",7,default),"tool call cannot run from a tuning proposal");
            Check(s.Song.Bpm==120&&!s.Chat.Running,"bad responses cannot edit the project or leave a stuck request");
            await Denied(s.RunAiTool(s.Access,"otoroom_sing",new(){["action"]="tune",["scope"]="item",["style"]="strong"},default),"MCP read-only protects auto tuning");
        }finally{s.DisconnectAi();}
        api=new();endpoint=new AiEndpoint("http://127.0.0.1:18800/v1/chat/completions","chat",TestKey);
        s.StartApi(endpoint,true,null,api);
        try{
            api.Replies.Enqueue(new{choices=new[]{new{message=new{content=answer}}}});
            var proposal=await s.Chat.ProposeVoice("切なく",7,default);
            Check(proposal.Release==23&&api.Requests.Single()["messages"].AsArray().Count==2,"Chat Completions proposal");
            await s.RunAiTool(s.Access,"otoroom_sing",new(){["action"]="tune",["scope"]="item",["style"]="strong",["level"]=74,["preservePitch"]=true},default);
            Check(s.Item.Notes[0].Delivery.Style==VoiceStyle.Strong&&s.Item.Notes[0].Tune.Pitch.Points[0].Cents==10,"MCP tune uses same pitch protection");
            api.Delay=new();api.Replies.Enqueue(new{choices=new[]{new{message=new{content=answer}}}});
            using var cts=new CancellationTokenSource();
            var job=s.Chat.ProposeVoice("test",7,cts.Token);await api.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
            cts.Cancel();api.Delay.SetResult();
            await Denied(job,"cancel AI proposal");Check(!s.Chat.Running,"idle after cancellation");
        }finally{s.DisconnectAi();}
    }
}
