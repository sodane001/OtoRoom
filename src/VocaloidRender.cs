namespace OtoRoom;

public partial class Studio
{
    // VST editors can contain an entire arrangement. Borrow the current instance
    // during a bounce, so export doesn't initialise a second editor or prompt for
    // the same license again. All other plug-ins still use independent snapshots.
    internal async Task RenderWithEditors(Song copy,Func<IReadOnlyDictionary<Effect,VstSession>?,Task> render)
    {
        if(!Vocaloid7.HasEditor(copy)){await render(null);return;}
        var editors=new Dictionary<Effect,VstSession>();
        foreach(var (live,snap) in VstRack.Effects(Song).Zip(VstRack.Effects(copy))){
            if(!Vocaloid7.IsEditor(snap)||VstRack.Muted(copy,snap))continue;
            if(!Vocaloid7.IsEditor(live)||Audio.Plugins.Get(live) is not {Healthy:true} session)
                throw new InvalidOperationException("ボーカロイド → VOCALOID7 Editor に接続 から歌声を再接続してください。歌声が不要な場合はミュートして書き出せます。");
            if(Linked(live,session)&&!live.External!.SyncPaused&&
               (session.Link.Pending||session.Link.Work!=null||session.Link.Issue!=""))
                throw new InvalidOperationException("歌声の変更がまだ反映されていません。停止後にピアノロールの「歌声」で同期を確認してください。"+session.Link.Issue);
            editors.Add(snap,session);
        }
        if(editors.Count==0){await render(null);return;}
        using var guard=loading=new();
        try{
            Busy(true);Audio.Reserve(true);Transport();
            Status("VOCALOID7 の歌声を含めて書き出し中　｜　完了するまで専用画面での編集をお待ちください。");
            await render(editors);
        }finally{
            Audio.Reserve(false);loading=null;Busy(false);Transport();
        }
    }
}
