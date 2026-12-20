namespace OtoRoom;

// Lives with the VST instance, across selection changes and undo/redo. Accepted
// is the last acknowledged host state, not the patch from a history snapshot.
internal sealed class VocaloidLink
{
    internal byte[]? Accepted;
    internal VocaloidTransfer? Request,Clean;
    internal Task<VocaloidResult>? Work;
    internal long Due,Started;
    internal int? Observed;
    internal int Failures;
    internal VocaloidScore? Projection;
    internal bool AutoPreview;
    internal bool Pending,Sending;
    internal string Issue="";
    internal VocaloidChange Last;
    internal void Queue(){
        // One short window for adjacent changes. A gesture itself is already
        // grouped by mouse capture and Japanese IME composition by the editor.
        Due=Environment.TickCount64+32;Pending=true;
        Clean=null;
        if(Last!=VocaloidChange.Conflict)Issue="";
    }
}

public sealed partial class VstSession
{
    internal readonly VocaloidLink Link=new();
}

public partial class Studio
{
    internal static bool Linked(Effect fx,VstSession host)=>host.Sequencer&&Vocaloid7.IsEditor(fx)&&fx.External!.EditTarget!=null;
    MusicItem? VoiceItem(Effect fx)=>Song.Tracks.SelectMany(t=>t.Items).FirstOrDefault(p=>p.Generator==fx);
    void QueueVocaloid()
    {
        foreach(var (fx,host) in Audio.Plugins.Sessions){
            if(!Linked(fx,host)||fx.External!.SyncPaused)continue;
            // Mixer moves and unrelated tracks should not ask the singer to
            // save a ZIP during playback. Compare against the last clean copy.
            if(host.Link.Clean is {} last&&VoiceItem(fx) is {} item&&last.Limit==VoiceLimit(item)&&last.Current(item))continue;
            host.Link.Queue();
        }
    }
    int VoiceLimit(MusicItem item)=>item.WholeSong?Song.Limit:Math.Min(item.End,Song.Duration);
    bool VocaloidInUse=>Audio.Playing||Recorder?.Active==true||rendering!=null;
    bool DeferVocaloid(VstPatch patch)=>Recorder?.Active==true||rendering!=null||Audio.Playing&&patch.DeferWhilePlaying;
    void WakeVocaloid()
    {
        if(Item.Generator is {} fx&&Audio.Plugins.Get(fx) is {Sequencer:true} host&&!host.Link.Pending){
            host.Link.Due=0;
        }
    }
    internal void PollVocaloidSync()
    {
        if(loading!=null||rendering!=null||editingVst||!IsEnabled||Roll.IsMouseCaptured||Timeline.IsMouseCaptured||Mouse.Captured is Fader||
            vocaloidView.Editor is {Available:false})return;
        long now=Environment.TickCount64;
        foreach(var (fx,host) in Audio.Plugins.Sessions){
            if(!Linked(fx,host)||!host.Healthy||host.Offline)continue;
            var link=host.Link;
            if(link.Work is {IsCompleted:false})continue;
            if(link.Work!=null)FinishVocaloid(fx,host);
            if(fx.External!.SyncPaused||DeferVocaloid(fx.External)||VoiceItem(fx) is not {} item)continue;
            bool notified=link.Observed!=host.Revision;
            // The VST3 handler marks actual edits even when its editor is in
            // a different tab. Never retrieve an idle ZIP on every audio block.
            if((link.Pending||!notified)&&now<link.Due)continue;
            if(Audio.Playing&&!notified&&!link.Pending&&link.Due!=0&&link.Last!=VocaloidChange.Failed)continue;
            // Do not change which lyric is being edited while the IME is open.
            if(item==Item&&VocaloidTyping&&!link.Pending)continue;
            var request=link.Clean??VocaloidTransfer.Create(item,link.Accepted,VoiceLimit(item),VocaloidDirection.Auto);
            bool idle=link.Clean!=null;
            link.Sending=link.Pending;link.Pending=false;link.Request=request;link.Started=now;
            link.Work=Task.Run(()=>host.Exchange(request,false,idle));
            if(item==displayedVocaloid)UpdateScoreHint();
        }
    }
    bool FinishVocaloid(Effect fx,VstSession host)
    {
        var link=host.Link;
        var result=link.Work!.GetAwaiter().GetResult();
        var request=link.Request!;
        link.Work=null;link.Request=null;link.Sending=false;
        if(VoiceItem(fx) is not {} item)return false;
        return AcceptVocaloid(item,host,request,result,false);
    }
    bool AcceptVocaloid(MusicItem item,VstSession host,VocaloidTransfer request,VocaloidResult result,bool capture)
    {
        var link=host.Link;
        var fx=item.Generator!;
        var patch=fx.External!;
        bool sent=result.Change==VocaloidChange.Sent;
        if(sent)link.Accepted=result.State;
        if(!request.Current(item)||request.Limit!=VoiceLimit(item)||
           (!capture&&item==Item&&VocaloidTyping&&result.Notes!=null)){
            // The user's next edit owns the live note objects. The host may
            // already have accepted the previous edit, so retain its baseline.
            link.Queue();return false;
        }
        link.Clean=result.Change==VocaloidChange.None&&request.Direction==VocaloidDirection.Auto?request:null;
        link.Observed=result.Observed??host.Revision;
        link.Issue=result.Message;link.Last=result.Change;link.Pending=false;
        link.Failures=result.Change==VocaloidChange.Failed?Math.Min(5,link.Failures+1):0;
        long cooldown=Math.Clamp((Environment.TickCount64-link.Started)*2,160,1800);
        link.Due=Environment.TickCount64+(result.Change switch{
            VocaloidChange.Hold or VocaloidChange.Conflict=>4000,
            VocaloidChange.Failed=>100<<link.Failures,VocaloidChange.Preview=>850,
            _=>host.EditorOpen||item==Item&&Roll.IsVisible?cooldown:Math.Max(cooldown,750)
        });
        if(result.Change==VocaloidChange.Failed){
            if(item==Item)UpdateScoreHint();
            return false;
        }
        Audio.Plugins.Acknowledge(fx,result.Observed);
        bool firstPreview=link.Projection==null;
        link.Projection=result.Preview;
        if(item==displayedVocaloid&&result.Preview is {} view){
            if(firstPreview&&Selected.Count==0&&draftChosen&&!VocaloidTyping){draftChosen=false;link.AutoPreview=true;}
            SetSequence(view,false);UpdateScoreHint();RefreshVocaloidLyrics(false);
        }else if(!firstPreview&&item==displayedVocaloid){
            if(link.AutoPreview)draftChosen=true;
            link.AutoPreview=false;lastScoreState=null;UpdateVocaloidRoll();RefreshVocaloidLyrics(false);
        }
        if(result.Blocked){
            // On Save, keep the latest host archive AND the independent draft.
            // The stale stamp continues to block implicit overwrites on reopen.
            if(capture&&(result.Preview!=null&&!patch.State.AsSpan().SequenceEqual(result.State)||
               VocaloidSequence.TryRead(result.State) is {} latest&&VocaloidSequence.TryRead(patch.State)?.Equivalent(latest)!=true)){
                Checkpoint("VOCALOID7 の歌声と下書きを保存");
                if(result.Part?.Target!=patch.EditTarget&&patch.State.Length!=0)patch.DraftBase??=patch.State;
                patch.State=result.State;link.Accepted=result.State;
                if(item==Item)UpdateVocaloidRoll();
                UpdateTitle();
            }
            if(request.Direction==VocaloidDirection.Capture&&!patch.SyncPaused&&result.Change==VocaloidChange.Hold)
                link.Queue();
            if(item==Item)UpdateScoreHint();
            return true;
        }
        if(sent||result.Change==VocaloidChange.Received){
            var part=result.Part!;
            if(!sent)Checkpoint("VOCALOID7 の編集を取り込む");
            patch.State=result.State;patch.EditTarget=part.Target;patch.DraftBase=null;
            if(sent){
                int row=0;
                foreach(var n in VocaloidTransfer.Ordered(item)){
                    n.ApplyTuning(n.Tune with{Pitch=part.PitchFor(row)});
                    n.Lyric??="あ";n.Vocaloid=new(++row,part.Target.Stamp[..16],CurveKnown:true);
                }
            }else if(result.Notes is {} updated){
                var positions=item.Notes.Select((n,i)=>(n,i)).Where(p=>Selected.Contains(p.n)).ToArray();
                bool firstNotes=item==Item&&item.Notes.Count==0&&updated.Count>0;
                Selected.ExceptWith(item.Notes);
                item.Notes=updated;
                if(firstNotes&&!Audio.Playing){Roll.Center();Roll.Reveal(updated[0]);}
                if(positions.Length>0){
                    var byPosition=updated.ToLookup(n=>(n.Tick,n.Pitch));
                    foreach(var (note,index) in positions){
                        var match=byPosition[(note.Tick,note.Pitch)].FirstOrDefault()??updated.ElementAtOrDefault(index);
                        if(match!=null)Selected.Add(match);
                    }
                }
            }
            link.Accepted=result.State;
            if(!sent){
                if(item.WholeSong&&item.ContentEnd>Song.Duration){
                    Song.Bars=Song.RequiredBars;Song.FitSongItems();RefreshAll();
                }else{UpdateTitle();UpdateSelection();ModelChanged?.Invoke();}
            }else if(item==displayedVocaloid)UpdateVocaloidRoll();
            Roll.InvalidateVisual();Timeline.InvalidateVisual();
        }else link.Accepted=patch.State;
        if(item==Item)UpdateScoreHint();
        return true;
    }
    internal bool SyncVocaloid(Effect fx,VstSession host,VocaloidDirection direction,bool capture=false)
    {
        if(!Linked(fx,host)||VoiceItem(fx) is not {} item)return false;
        var link=host.Link;
        if(link.Work!=null&&FinishVocaloid(fx,host)&&!capture&&direction==VocaloidDirection.Auto&&link.Issue=="")return true;
        var request=VocaloidTransfer.Create(item,link.Accepted,VoiceLimit(item),direction);
        link.Started=Environment.TickCount64;
        var result=host.Exchange(request,true);
        bool accepted=AcceptVocaloid(item,host,request,result,capture);
        if(result.Blocked)Status("VOCALOID7　｜　"+result.Message);
        return accepted&&(capture||!result.Blocked);
    }
    // Starting playback immediately after a gesture must not play the previous phrase.
    bool FlushVocaloidEdits()
    {
        foreach(var (fx,host) in Audio.Plugins.Sessions){
            if(!Linked(fx,host)||!host.Healthy||fx.External!.SyncPaused)continue;
            if((host.Link.Work!=null||host.Link.Pending)&&!SyncVocaloid(fx,host,VocaloidDirection.Auto))return false;
        }
        return true;
    }
}
