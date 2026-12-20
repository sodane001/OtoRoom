using Microsoft.Win32;

namespace OtoRoom;
public partial class Studio
{
    (int Track,int Part)? VocaloidSlot=>Vocaloid7.Locate(Song,ClipSelection==null?Item:null);
    Effect? VocaloidEffect=>VocaloidSlot is {} p?Song.Tracks[p.Track].Items[p.Part].Generator:null;
    bool VocaloidReady=>VocaloidEffect is {} fx&&Audio.Plugins.Get(fx) is {Healthy:true};
    string VocaloidAction=>VocaloidReady?"VOCALOID7 Editor を開く":VocaloidSlot==null?"VOCALOID7 Editor に接続":"VOCALOID7 Editor に再接続";
    void StartVocaloid7()=>_=ConnectVocaloid7();
    internal void ReceiveTransport()
    {
        if(loading!=null||rendering!=null||!IsEnabled)return;
        foreach(var (fx,host) in Audio.Plugins.Sessions){
            if(!Vocaloid7.IsEditor(fx)||host.ReadTransport() is not {} message)continue;
            if(Recorder?.Active==true)continue;
            if(message.Action==16){
                if(!dockExternal&&(!vocaloidView.Embedded||!Workspace.IsCurrent("vocaloid")))_=ShowVst(fx);
                return;
            }
            var part=Song.Tracks.SelectMany(t=>t.Items).FirstOrDefault(m=>m.Generator==fx);
            if(part==null)continue;
            if(message.Action is 2 or 4&&Audio.Playing)PlayPause();
            if(message.Action is 0 or 3 or 4)
                Seek(Math.Min(part.End,part.From+(int)Math.Round(message.Quarter*Beat)));
            if(message.Action is 1 or 3&&!Audio.Playing)PlayPause();
        }
    }

    // Selecting an existing editor should never replace the currently selected sound,
    // reset the vendor project or start another authorisation dialog.
    public async Task<Effect?> ConnectVocaloid7(string? path=null,bool show=true,CancellationToken token=default)
    {
        if(VstBusy||rendering!=null){Status("現在の処理が終わるまでお待ちください。");return null;}
        if(VocaloidReady&&VocaloidSlot is {} current){
            var fx=VocaloidEffect!;
            SelectVocaloid7(current);
            if(show)await ShowVst(fx);
            return fx;
        }
        if(path==null&&Catalog.Find(Vocaloid7.ClassId) is {} known&&File.Exists(known.Path))
            return await UseVst(known,false,show,token);
        path??=Vocaloid7.Find(Catalog);
        if(path==null){
            Status(Vocaloid7.Missing);
            if(show&&!testing)Vocaloid7Guide();
            return null;
        }
        VstRegistration registered;
        using(var cts=loading=CancellationTokenSource.CreateLinkedTokenSource(token)){
            Busy(true);Status("VOCALOID7 VSTi を確認中　"+Path.GetFileName(path));
            try{
                registered=await Task.Run(()=>Vocaloid7.Scan(path,cts.Token),cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                Catalog.Add(registered);SaveCatalog();
            }catch(OperationCanceledException){Status("VOCALOID7 の接続を中止しました。");return null;}
            catch(Exception ex){
                Status(ex.Message);
                if(show&&!testing)_=Dispatcher.BeginInvoke(()=>Vocaloid7Guide(ex.Message));
                return null;
            }
            finally{loading=null;Busy(false);}
        }
        return await UseVst(registered,false,show,token);
    }
    void SelectVocaloid7((int Track,int Part) position)
    {
        SelectPart(position.Track,position.Part,true,false);
        Timeline.Follow(PositionTick);
        Workspace.Activate("track");
    }
    internal void CreateVocaloid7(Effect instrument)
    {
        var item=Vocaloid7.NewItem(Song,instrument);
        var patch=instrument.External!;
        if(Audio.Plugins.Get(instrument) is {Sequencer:true}&&
           VocaloidSequence.TryRead(patch.State)?.Parts is [var part]){
            try{
                item.Notes=part.ToNotes(0,Song.Duration);
                patch.EditTarget=part.Target;
            }catch(InvalidDataException){/* Keep the whole project and offer the reference view. */}
        }
        Checkpoint();
        if(Song.Tracks.Count<64){
            var track=new Track{Name="VOCALOID7",Color=1,Tags="歌声",Items=[item],Volume=90};
            Song.Tracks.Add(track);
            Index=Song.Tracks.Count-1;
        }else PutPart(Current,item);
        ClipSelection=null;ItemFocus=patch.EditTarget==null;Selected.Clear();
        Commit();Timeline.Reveal();Timeline.Follow(PositionTick);Roll.Center();
        Workspace.Activate("track");
    }
    void SelectVocaloidFile()
    {
        var dlg=new OpenFileDialog{Title="ヤマハの VOCALOID7VSTi.vst3 を選択してください",
            Filter="VOCALOID7 VSTi|VOCALOID7VSTi.vst3|Windows x64 VST3|*.vst3",CheckFileExists=true};
        if(Directory.Exists(Vocaloid7.SystemFolder))dlg.InitialDirectory=Vocaloid7.SystemFolder;
        if(dlg.ShowDialog(this)==true)_=ConnectVocaloid7(dlg.FileName);
    }

    void VocaloidProperties(Effect fx)
    {
        var host=Audio.Plugins.Get(fx);
        bool live=host is {Healthy:true};
        var header=properties.Put(new DockPanel{Height=23});
        header.Put(Btn("接続ガイド",()=>Vocaloid7Guide(),null,88,22,Edge),Dock.Right);
        bool muted=live&&VstRack.Muted(Song,fx);
        var label=header.Put(Label(!live?"○  未接続":muted?"●  接続中・消音":"●  接続中",12,!live?Hot:muted?"#FFBE70":Accent,true),margin:4);
        label.ToolTip=Audio.Plugins.Problem(fx)??"ボーカロイドの編集内容は VST3 経由で保存します。";
        var buttons=properties.Put(new UniformGrid{Columns=2,Margin=new(0,3,0,2)});
        buttons.Put(Btn(live?"編集タブを開く":"再接続",StartVocaloid7,"VOCALOID7 の編集画面を OtoRoom 内に表示します",double.NaN,26,"#2A645C"),margin:1);
        buttons.Put(Btn(Item.WholeSong?"✓ 曲全体に追従":"曲全体に合わせる",
            ()=>Edit(()=>{Item.Tick=0;Item.Span=Song.Duration;Item.FollowSong=true;}),
            "曲頭から曲末まで、アイテムの長さを自動で合わせます。手動で移動・長さ変更をすると解除されます。",double.NaN,26,Field),margin:1).IsEnabled=!Item.WholeSong;
        if(live){
            var line=properties.Put(new DockPanel{Height=25});
            if(host!.Controls.Length>0)line.Put(Btn("パラメーター",()=>_=ShowVst(fx,true),null,108,22,Edge),Dock.Right);
            line.Put(Btn(fx.Enabled?"音源を無効にする":"音源を有効にする",()=>Edit(()=>fx.Enabled=!fx.Enabled),"接続を保持して音源の処理を切り替えます。",double.NaN,22,Field),margin:1);
        }
        properties.Put(Btn("ピアノロールで編集",OpenVocaloidPiano,"音符・歌詞・調声を編集して VOCALOID7 に同期",double.NaN,25,"#2A645C")).Margin=new(1,3,1,1);
        var hint=properties.Put(Label("音符をダブルクリックして歌詞を入力。「歌声」から同期するパートを選べます。",11.5,Muted));hint.Margin=new(2,4,2,4);hint.TextWrapping=TextWrapping.Wrap;
    }
}
