namespace OtoRoom;

// One host per rack entry, including independent instances of the same effect.
// A host stays alive when its channel is muted or its editor is closed.
public sealed class VstRack:IDisposable
{
    public VstCatalog Catalog {get;set;}=new();
    public bool Offline;
    readonly Dictionary<Effect,VstSession> running=[];
    readonly Dictionary<Effect,string> unavailable=[];
    readonly Dictionary<Effect,int> lastRevision=[];
    readonly HashSet<VstSession> borrowed=[];
    internal void Borrow(IReadOnlyDictionary<Effect,VstSession>? editors)
    {
        if(editors==null)return;
        foreach(var (fx,session) in editors){borrowed.Add(session);Attach(fx,session);}
    }
    void Release(VstSession session)
    {
        if(!borrowed.Remove(session)){session.Dispose();return;}
        if(session.Offline)try{session.RenderMode(false);}catch(Exception){/* fault is surfaced by WatchVst */}
        session.ReadTransport();session.EnableTransport(true);
    }
    internal static bool Muted(Song song,Effect target)
    {
        if(!target.Enabled||!target.Audible)return true;
        bool solo=song.Tracks.Any(t=>t.Solo);
        return !song.Tracks.Any(t=>!t.Mute&&t.Volume>0&&(!solo||t.Solo)&&
            t.Items.Any(m=>m.Generator==target&&!m.Mute&&m.Audible));
    }
    public IReadOnlyDictionary<Effect,VstSession> Sessions=>running;
    public static IEnumerable<Effect> Effects(Song song)=>song.Tracks
        .SelectMany(t=>t.Items.SelectMany(m=>m.Generator==null?m.Effects:m.Effects.Prepend(m.Generator)).Concat(t.Clips.SelectMany(c=>c.Effects))).Where(f=>f.External!=null).Distinct();
    public VstSession? Get(Effect effect)=>running.GetValueOrDefault(effect);
    public string? Problem(Effect effect)=>unavailable.GetValueOrDefault(effect)??
        (Get(effect) is {Healthy:false} h?h.Fault??"VST ホストが終了しました。":null);
    // A history snapshot represents the same rack entries. Duplicating a track or a clip
    // uses new identities instead, so simultaneous copies always have independent editors.
    public static Song HistoryCopy(Song original)
    {
        var copy=original.Copy();
        foreach(var (track,clone) in original.Tracks.Zip(copy.Tracks))
            foreach(var (item,snapshot) in track.Items.Zip(clone.Items))snapshot.ClipboardId=item.ClipboardId;
        foreach(var (a,b) in Effects(original).Zip(Effects(copy)))b.External!.Identity=a.External!.Identity;
        return copy;
    }
    public void RestoreUnchanged(Song target)
    {
        if(running.Count==0&&unavailable.Count==0)return;
        var existing=running.Keys.Concat(unavailable.Keys).ToDictionary(f=>f.External!.Identity);
        foreach(var next in Effects(target))
        {
            var patch=next.External!;
            if(!existing.TryGetValue(patch.Identity,out var old)||old==next)continue;
            if(old.External!.State!=patch.State){
                if(Get(old) is not {Sequencer:true,Healthy:true} editor||
                   old.External.EditTarget is not {} from||patch.EditTarget is not {} to||
                   from.Track!=to.Track||from.Part!=to.Part||from.Ai!=to.Ai)continue;
                editor.Link.Accepted??=old.External.State;
            }
            if(running.Remove(old,out var host)){
                running.Add(next,host);
                lastRevision.Add(next,lastRevision[old]);lastRevision.Remove(old);
            }else if(unavailable.Remove(old,out var reason))unavailable.Add(next,reason);
        }
    }
    public void Adopt(VstRack prepared)
    {
        foreach(var (fx,host) in prepared.running)Attach(fx,host);
        foreach(var (fx,reason) in prepared.unavailable)unavailable[fx]=reason;
        prepared.running.Clear();prepared.lastRevision.Clear();prepared.unavailable.Clear();
    }
    public void Attach(Effect fx,VstSession session)
    {
        unavailable.Remove(fx);
        if(Vocaloid7.IsEditor(fx))session.EnableTransport(!Offline);
        running.Add(fx,session);lastRevision[fx]=session.Revision;
    }
    public void Prepare(Song song,CancellationToken token=default)
    {
        var generators=song.Tracks.SelectMany(t=>t.Items).Where(m=>m.Generator!=null).ToDictionary(m=>m.Generator!,m=>m.From);
        var entries=new Dictionary<Effect,int>(generators);
        foreach(var track in song.Tracks){
            foreach(var m in track.Items)foreach(var fx in m.Effects)if(fx.External!=null)entries[fx]=m.From;
            foreach(var c in track.Clips)foreach(var fx in c.Effects)if(fx.External!=null)entries[fx]=c.Tick;
        }
        foreach(var fx in Effects(song))
        {
            token.ThrowIfCancellationRequested();
            if(Offline&&(!fx.Enabled||!fx.Audible||Vocaloid7.IsEditor(fx)&&Muted(song,fx)))continue;
            if(!running.ContainsKey(fx)&&!unavailable.ContainsKey(fx))
            {
                var patch=fx.External!;
                var reg=Catalog.Find(patch.Id);
                if(reg==null)unavailable[fx]="未登録です。ファイルから同じ VST を読み込んでください。";
                // Undo, duplication and inspector changes run on the UI thread.
                // Only an explicit Connect, Open or export may wait for the vendor dialog.
                else if(!Offline&&!token.CanBeCanceled&&Vocaloid7.IsEditor(reg))
                    unavailable[fx]="ボーカロイド → VOCALOID7 Editor に接続 から再接続できます。";
                else try{Attach(fx,VstSession.Start(reg,patch,token));}
                catch(Exception ex)when(ex is not OperationCanceledException){unavailable[fx]=ex.Message;}
            }
            if(Get(fx) is {} host)
            {
                if(Offline&&Vocaloid7.IsEditor(fx)&&!host.Offline)host.RenderMode(true);
                host.SetClock(song.Clock,generators.GetValueOrDefault(fx));
                host.Automate(fx,song.Clock,entries.GetValueOrDefault(fx));
                host.Bpm=song.Bpm;host.Numerator=song.Numerator;host.Denominator=song.Denominator;host.Offline=Offline;
            }
        }
    }
    public void Prune(Song song)
    {
        var keep=Effects(song).ToHashSet();
        foreach(var fx in running.Keys.Where(e=>!keep.Contains(e)).ToList())Detach(fx);
        foreach(var fx in unavailable.Keys.Where(e=>!keep.Contains(e)).ToList())unavailable.Remove(fx);
    }
    public void Detach(Effect fx)
    {
        if(running.Remove(fx,out var host))Release(host);
        lastRevision.Remove(fx);unavailable.Remove(fx);
    }
    public void Retry(string id)
    {
        foreach(var f in unavailable.Keys.Where(f=>f.External!.Id==id).ToList())unavailable.Remove(f);
    }
    public bool Pending(Effect fx)=>Get(fx) is {Healthy:true} v&&v.Revision!=lastRevision[fx];
    internal void Acknowledge(Effect fx,int? revision=null){if(Get(fx) is {} host)lastRevision[fx]=revision??host.Revision;}
    public bool Capture(Effect fx)
    {
        if(Get(fx) is not {Healthy:true} host)return false;
        var patch=fx.External!;
        int revision=host.Revision;
        byte[] data=host.Snapshot();
        lastRevision[fx]=revision;
        if(patch.State.AsSpan().SequenceEqual(data))return false;
        patch.State=data;return true;
    }
    public void Dispose()
    {
        foreach(var host in running.Values)Release(host);
        running.Clear();unavailable.Clear();lastRevision.Clear();
    }
}
