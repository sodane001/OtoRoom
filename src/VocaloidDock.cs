using System.Windows.Threading;
namespace OtoRoom;

public partial class Studio
{
    internal readonly EditorViewport vocaloidView=new(){Visibility=Visibility.Collapsed};
    readonly TextBlock dockCaption=Label("",12,Muted),dockTitle=Label("",16,Ink,true),dockDetail=Label("",12.5,Muted);
    Button dockSize=null!,dockSeparate=null!,dockOpen=null!;
    FrameworkElement dockStart=null!;
    VstSession? dockSession;
    bool dockOpening,dockExternal;
    string dockIssue="";
    long nextDockCheck;
    void BuildVocaloidDock()
    {
        var panel=new DockPanel{Background=B(Field)};
        var bar=panel.Put(new DockPanel{Height=32,Background=B(Header),LastChildFill=true},Dock.Top);
        dockSize=bar.Put(Btn("広く表示",()=>{
            Workspace.ToggleEnlarge("vocaloid");UpdateVocaloidDock();
        },"ウィンドウの配置を保ったまま編集画面を広げます",80,24,Edge),margin:3);
        dockSeparate=bar.Put(Btn("外部表示",()=>_=ShowOutsideDock(),"同じ編集画面を独立したウィンドウで開きます",80,24,Edge),margin:2);
        var guide=bar.Put(UI.Icon("\uE897",()=>Vocaloid7Guide(),"VOCALOID7 の接続ガイド",29,14),Dock.Right);
        var midi=bar.Put(Btn("歌詞付き MIDI…",VocaloidMelody,"選択したメロディを VOCALOID7 に渡す",110,24,Edge),Dock.Right,3);
        var roll=bar.Put(Btn("ピアノロールで編集",OpenVocaloidPiano,"音符・歌詞と調声を同期します",139,24,"#2A645C"),margin:2);
        bar.Put(dockCaption,margin:7);
        bar.SizeChanged+=(_,_)=>{
            dockSize.Width=dockSeparate.Width=bar.ActualWidth<175?Math.Max(52,(bar.ActualWidth-10)/2):80;
            roll.Visibility=bar.ActualWidth>=356?Visibility.Visible:Visibility.Collapsed;
            midi.Visibility=bar.ActualWidth>=500?Visibility.Visible:Visibility.Collapsed;
            guide.Visibility=bar.ActualWidth>=215?Visibility.Visible:Visibility.Collapsed;
            dockCaption.Visibility=bar.ActualWidth>=340?Visibility.Visible:Visibility.Collapsed;
        };
        var area=panel.Put(new Grid());
        var guidePanel=new StackPanel{Margin=new(14),MaxWidth=530,VerticalAlignment=VerticalAlignment.Center};
        var heading=guidePanel.Put(Row());
        heading.Put(Glyph("\uE968",17,Accent),margin:1);
        heading.Put(Label("VOCALOID7 Editor",17,Ink,true)).Margin=new(9,0,12,0);
        var badge=heading.Put(Box(Label("VST3 音源",11,Accent,true),"#203F3C",0,4));
        guidePanel.SizeChanged+=(_,_)=>{
            badge.Visibility=guidePanel.ActualWidth>=260?Visibility.Visible:Visibility.Collapsed;
            dockOpen.MaxWidth=Math.Max(96,guidePanel.ActualWidth);
        };
        guidePanel.Put(dockTitle).Margin=new(0,17,0,6);
        dockDetail.TextWrapping=TextWrapping.Wrap;dockDetail.LineHeight=20;
        guidePanel.Put(dockDetail).Margin=new(0,0,0,13);
        var actions=guidePanel.Put(new WrapPanel());
        dockOpen=actions.Put(Btn("",StartVocaloid7,null,176,30,"#2A645C"));
        actions.Put(Btn("接続ガイド",()=>Vocaloid7Guide(),null,94,30,Edge)).Margin=new(6,0,0,0);
        dockStart=area.Put(new ScrollViewer{Content=guidePanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalContentAlignment=VerticalAlignment.Center});
        area.Put(vocaloidView);
        panel.IsVisibleChanged+=(_,_)=>{
            if(!panel.IsVisible)return;
            UpdateVocaloidDock();
            _=Dispatcher.BeginInvoke(()=>{
                if(panel.IsVisible&&!VstBusy&&!dockOpening&&rendering==null&&dockSession==null&&VocaloidReady&&dockIssue.Length==0)
                    _=ShowVst(VocaloidEffect!);
            },DispatcherPriority.Background);
        };
        Workspace.AddPanel("vocaloid",Vocaloid7.Title,"\uE968",panel,Row());
        UpdateVocaloidDock();
    }
    internal void DraggingPanel(bool moving)=>vocaloidView.Dragging(moving);
    void UpdateVocaloidDock()
    {
        bool embedded=vocaloidView.Embedded;
        bool live=VocaloidReady;
        dockSize.Content=Workspace.Enlarged("vocaloid")?"元に戻す":"広く表示";
        dockSeparate.IsEnabled=live&&!dockOpening;
        dockSeparate.Content=dockExternal?"前面へ":"外部表示";
        dockOpen.IsEnabled=!dockOpening;
        dockCaption.Text=dockOpening?"接続中…":!live?"未接続":dockExternal?"別ウィンドウで編集中":
            VocaloidSlot is {} slot?$"VST3　｜　{slot.Track+1:00}　{Song.Tracks[slot.Track].Name}":"VST3 接続中";
        dockStart.Visibility=embedded?Visibility.Collapsed:Visibility.Visible;
        vocaloidView.Visibility=embedded?Visibility.Visible:Visibility.Collapsed;
        if(embedded)return;
        dockTitle.Text=dockOpening?"編集画面を準備しています":dockIssue!=""?"編集画面を確認してください":
            dockExternal?"別ウィンドウで編集中です":live?"接続中の画面をここに表示します":"歌声をこのタブで編集";
        dockDetail.Text=dockOpening?"VOCALOID7 の起動を待っています。確認画面が出たらヤマハの案内に沿って操作してください。":
            dockIssue!=""?dockIssue:dockExternal?
            "「ここに戻す」で同じ編集画面に戻ります。再接続せずに作業を続けられます。":
            live?"VOCALOID7 の画面でボイスを選び、歌詞とメロディを編集できます。":
            "VOCALOID7VSTi.vst3 を読み込んでヤマハの編集画面を開きます。\n初回は歌声用のトラックを追加します。";
        dockOpen.Content=dockOpening?"準備中…":dockExternal?"ここに戻す":live?"ここに表示":VocaloidSlot==null?"VST3 音源に接続":"VST3 音源に再接続";
    }
    void TrackDockSession(VstSession? session)
    {
        if(dockSession==session)return;
        if(dockSession!=null)dockSession.EditorClosing-=EditorClosing;
        dockSession=session;
        if(session!=null)session.EditorClosing+=EditorClosing;
    }
    void EditorClosing(VstSession session)
    {
        if(!Dispatcher.CheckAccess()){Dispatcher.Invoke(()=>EditorClosing(session));return;}
        if(dockSession!=session)return;
        ReleaseDock(true);UpdateVocaloidDock();
    }
    void ReleaseDock(bool park=false)
    {
        if(park&&dockSession!=null&&vocaloidView.Editor is {MainEditor:true,Live:true} main)
            dockSession.ParkedEditor=main;
        TrackDockSession(null);
        vocaloidView.Release(false);
        dockExternal=false;dockIssue="";
    }
    void CheckVocaloidDock()
    {
        if(dockOpening||VstBusy||rendering!=null||Environment.TickCount64<nextDockCheck)return;
        nextDockCheck=Environment.TickCount64+250;
        if(dockSession is {} session){
            if(!session.Healthy||!Audio.Plugins.Sessions.Values.Contains(session)){
                ReleaseDock();
            }else if(vocaloidView.Editor is {} child&&(!child.Attached||child.Hidden)){
                ReleaseDock(true);dockIssue="編集画面が閉じられました。「ここに表示」で開き直せます。";
            }
        }
        if(Workspace.IsCurrent("vocaloid")&&(vocaloidView.Embedded!=(vocaloidView.Visibility==Visibility.Visible)||
            (dockSize.Content as string=="元に戻す")!=Workspace.Enlarged("vocaloid")||dockSeparate.IsEnabled!=VocaloidReady))
            UpdateVocaloidDock();
    }
    async Task ShowOutsideDock()
    {
        if(VocaloidEffect is not {} fx||Audio.Plugins.Get(fx) is not {Healthy:true} host||VstBusy||dockOpening)return;
        if(dockSession!=host)ReleaseDock(true);
        var editor=vocaloidView.Editor??host.ParkedEditor;
        if(editor!=null&&!editor.Available){Status("VOCALOID7 の確認画面を閉じてから切り替えてください。");return;}
        vocaloidView.Release(true);
        TrackDockSession(host);
        dockExternal=true;dockIssue="";
        UpdateVocaloidDock();
        if(editor?.Live==true){host.ParkedEditor=null;if(!testing)editor.BringForward();return;}
        try{
            if(VstEditorWindow.FindMain(host.ProcessId)==0&&host.Native){
                using var cts=loading=new();
                Busy(true);
                try{await Task.Run(()=>host.OpenEditor(!testing,cts.Token),cts.Token);}
                finally{loading=null;Busy(false);}
            }
            if(!testing)host.FocusEditor();
        }catch(Exception ex){dockIssue=ex.Message;Status(dockIssue);UpdateVocaloidDock();}
    }
    async Task ShowVocaloidDock(VstSession host)
    {
        if(dockOpening||VstBusy||rendering!=null)return;
        if(dockSession!=host)ReleaseDock(true);
        TrackDockSession(host);
        if(!Workspace.IsCurrent("vocaloid")||Workspace.Floating("vocaloid"))Workspace.Activate("vocaloid");
        if(vocaloidView.Embedded){UpdateVocaloidDock();Status("VOCALOID7 Editor　｜　接続中の編集画面を表示しました。");return;}
        using var cts=loading=new();
        dockOpening=true;dockIssue="";
        Busy(true);Status(Vocaloid7.Waiting);UpdateVocaloidDock();
        try{
            if(host.Native&&!host.EditorOpen)await Task.Run(()=>host.OpenEditor(false,cts.Token),cts.Token);
            // The top-level editor may acquire its title after the VST3 reply.
            VstEditorWindow? editor=null;
            for(int i=0;i<40;i++){
                cts.Token.ThrowIfCancellationRequested();
                editor=VstEditorWindow.Find(host);
                if(editor!=null||!host.Healthy)break;
                await Task.Delay(75,cts.Token);
            }
            if(editor==null)throw new InvalidOperationException("ヤマハの編集画面が見つかりません。「外部表示」で画面を確認してから「ここに戻す」を押してください。");
            if(!editor.Available)throw new InvalidOperationException("VOCALOID7 の確認画面を閉じてから、もう一度このタブで開いてください。");
            vocaloidView.Visibility=Visibility.Visible;
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            cts.Token.ThrowIfCancellationRequested();
            if(dockSession!=host||!host.Healthy)return;
            vocaloidView.UpdateLayout();
            if(!vocaloidView.Embed(editor))throw new InvalidOperationException("この編集画面を埋め込めませんでした。「外部表示」から同じ接続で編集できます。");
            host.ParkedEditor=null;dockExternal=false;
            Status("VOCALOID7 Editor を表示しました　｜　「広く表示」で作業領域を拡大できます。");
        }catch(Exception ex){
            dockIssue=ex is OperationCanceledException?"編集画面の表示を中止しました。":ex.Message;
            Status(dockIssue);
        }finally{
            dockOpening=false;loading=null;Busy(false);UpdateVocaloidDock();
        }
    }
}
