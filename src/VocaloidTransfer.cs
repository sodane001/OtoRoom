namespace OtoRoom;

internal enum VocaloidDirection { Auto, Capture, Receive, Replace }
internal enum VocaloidChange { None, Received, Sent, Conflict, Hold, Failed, Preview }

internal sealed record VocaloidResult(VocaloidChange Change,byte[] State,VocaloidSequence.Part? Part=null,
    string Message="",List<Note>? Notes=null,VocaloidScore? Preview=null,int? Observed=null)
{
    internal bool Blocked=>Change is VocaloidChange.Failed or VocaloidChange.Conflict or VocaloidChange.Hold or VocaloidChange.Preview;
}

// All inputs are immutable snapshots taken on the UI thread. No live Note or
// project is mutated by this worker, even if a second edit arrives mid-send.
internal sealed record VocaloidTransfer(byte[] State,byte[] Accepted,VocaloidTarget Target,
    Note[] Melody,int Origin,int Limit,bool Cropped,VocaloidDirection Direction,byte[]? DraftBase=null)
{
    internal static Note[] Ordered(MusicItem item)=>item.Notes.OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
    internal static VocaloidTransfer Create(MusicItem item,byte[]? accepted,int limit,VocaloidDirection direction)
    {
        var patch=item.Generator!.External!;
        return new(patch.State,accepted??patch.State,patch.EditTarget!,
            Ordered(item).Select(n=>n.Copy()).ToArray(),item.From,item.WholeSong?limit:Math.Min(item.End,limit),item.Crop!=null,direction,patch.DraftBase);
    }
    internal bool Current(MusicItem item)
    {
        if(item.Generator?.External is not {} patch||patch.State!=State||patch.EditTarget!=Target||patch.DraftBase!=DraftBase||
           item.From!=Origin||item.Notes.Count!=Melody.Length||Cropped!=(item.Crop!=null))return false;
        var notes=Ordered(item);
        for(int i=0;i<notes.Length;i++){
            var a=notes[i];var b=Melody[i];
            if(a.Tick!=b.Tick||a.Length!=b.Length||a.Pitch!=b.Pitch||a.Lyric!=b.Lyric||
               a.Velocity!=b.Velocity||a.Vocaloid!=b.Vocaloid||!Equals(a.Tune.Pitch,b.Tune.Pitch))return false;
        }
        return true;
    }
    internal VocaloidResult Exchange(Func<byte[]> read,Action<byte[]> send,bool idle=false)
    {
        var live=read();
        if(idle&&VocaloidSequence.SameSnapshot(State,live))return new(VocaloidChange.None,State);
        var latest=VocaloidSequence.TryRead(live);
        var actual=latest?.Find(Target);
        VocaloidResult Conflict(string message)=>new(VocaloidChange.Conflict,live,actual,message);
        if(latest==null){
            // The projection reader does not supply offsets for writing.
            // Retain the editable draft until the plug-in returns a known format.
            if(VocaloidScore.ReadState(live) is {Entries.Count:>0} score)
                return new(VocaloidChange.Preview,live,null,"歌声を表示のみで取得。下書きは保持しています。",Preview:score);
            return new(VocaloidChange.Failed,State,null,"歌声を再取得中です。続く場合は VOCALOID7 側でも保存してください。");
        }
        if(actual==null||actual.Ai!=Target.Ai)
            return Conflict("編集先が見つかりません。「歌声」からパートを選び直してください。");
        if(Cropped)return new(VocaloidChange.Hold,live,actual,"端を縮めたアイテムです。端を戻してから同期してください。");
        VocaloidResult ReadPart()=>new(VocaloidChange.Received,live,actual,Notes:actual.ToNotes(Origin,Limit));
        if(Direction==VocaloidDirection.Receive)return ReadPart();

        var saved=VocaloidSequence.TryRead(State);
        var original=saved?.Find(Target);
        var baseline=Accepted==State?original:VocaloidSequence.TryRead(Accepted)?.Find(Target);
        bool replace=Direction==VocaloidDirection.Replace;
        const string collision="両方の譜面が変わりました。自動同期を保留中です。「歌声」から残す譜面を選んでください。";
        if((original?.Target!=Target||DraftBase!=null)&&!replace)return Conflict(collision);
        bool edited=original==null||!original.Matches(Melody,Origin);
        bool history=baseline!=null&&baseline.Target!=Target;
        bool incoming=baseline?.Target!=actual.Target;
        if(!replace&&incoming&&(edited||history||Direction==VocaloidDirection.Capture))return Conflict(collision);
        if(!replace&&!edited&&!history){
            if(incoming||Melody.Any(n=>n.Vocaloid is {CurveKnown:false}))return ReadPart();
            return new(saved!.Equivalent(latest)?VocaloidChange.None:VocaloidChange.Received,live,actual);
        }
        if(Direction==VocaloidDirection.Capture)
            return new(VocaloidChange.Hold,live,actual,"自動同期はオフです。編集内容を送るには「今すぐ同期」を選びます。");

        // Only replace rows and length in the chosen part. The most recent
        // project supplies other tracks, singer, mixer, automation and media.
        byte[] candidate;
        VocaloidSequence.Part desired;
        try{
            var draft=DraftBase==null?original:VocaloidSequence.TryRead(DraftBase)?.Find(Target);
            var from=draft?.Target==Target?draft:actual;
            var composed=edited||replace?from.Write(Melody,Origin):State;
            desired=VocaloidSequence.TryRead(composed)?.Find(Target)??throw VocaloidSequence.Unsupported();
            candidate=DraftBase==null&&actual.Target==from.Target&&saved!=null&&saved.SameControls(latest)&&saved.Equivalent(latest)?
                composed:actual.WithNotesFrom(desired);
        }catch(InvalidDataException ex){return new(VocaloidChange.Hold,live,actual,ex.Message);}
        if(desired.Target==actual.Target)return new(VocaloidChange.Sent,live,actual);
        send(candidate);
        var result=read();
        var returned=VocaloidSequence.TryRead(result)?.Find(Target);
        if(returned!=null&&desired.SameNotes(returned))
            return new(VocaloidChange.Sent,result,returned);

        // A plugin can report success while dropping a syllable. The native
        // host repeats the comparison before rollback just as for a send.
        send(live);
        var restored=read();
        if(VocaloidSequence.TryRead(restored)?.Find(Target) is not {} prior||!prior.SameNotes(actual))
            return new(VocaloidChange.Failed,restored,null,"歌声を復元できませんでした。VOCALOID7 側の譜面を確認してください。");
        return new(VocaloidChange.Hold,restored,prior,"反映結果が一致しないため、送信前の歌声に戻しました。発音記号や音符を確認してください。");
    }
}

public sealed partial class VstSession
{
    internal VocaloidResult Exchange(VocaloidTransfer transfer,bool manual,bool idle=false)
    {
        lock(sync){
            try{
                if(!Healthy||Offline||!Sequencer||VstEditorWindow.DialogOpen(ProcessId))
                    throw new InvalidOperationException("VOCALOID7 の接続と確認画面を確認してください。");
                int revision=Revision;
                return transfer.Exchange(()=>Snapshot(forDisplay:!manual),data=>ApplySequence(data,revision),idle) with{Observed=revision};
            }catch(Exception e){
                return new(VocaloidChange.Failed,transfer.State,null,e.Message);
            }
        }
    }
}
