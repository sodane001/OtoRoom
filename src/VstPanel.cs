using Microsoft.Win32;
using System.Windows.Threading;
namespace OtoRoom;

public partial class Studio
{
    readonly StackPanel vstRows=new(){Margin=new(6,4,6,8)};
    readonly TextBlock vstTarget=Label("",12,Accent,true);
    readonly TextBlock vstSummary=Label("",11.7,Muted);
    readonly TextBox vstFilter=new(){FontSize=12.5,Height=25,MaxLength=72,ToolTip="VSTエフェクトまたは設定項目を検索"};
    readonly ScrollViewer vstScroll=new(){Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly HashSet<Effect> warned=[];
    Effect? focusedVst;
    VstCatalog Catalog=>Audio.Plugins.Catalog;
    long nextCheck,lastRecorded;
    Effect? lastRecordedFx;
    bool editingVst;
    public bool VstBusy=>loading!=null;
    void BuildVstPanel()
    {
        if(!testing)Audio.Plugins.Catalog=VstCatalog.Read(VstCatalog.Config);
        var panel=new DockPanel();
        var top=panel.Put(new DockPanel{Height=31,Background=B(Header)},Dock.Top);
        top.Put(UI.Icon("\uE72B",()=>OpenVstPanel(),"登録一覧に戻る",28,13));
        top.Put(Btn("読み込み…",BrowseVst,"ファイルから VST エフェクトを登録",86,23,Edge),Dock.Right,4);
        top.Put(UI.Icon("\uE8B7",BrowseVstFolder,"フォルダー形式の VST3 を選択",28,14),Dock.Right);
        top.Put(vstTarget,margin:4);
        var search=panel.Put(new DockPanel{Margin=new(7,5,5,2)},Dock.Top);
        search.Put(Glyph("\uE721",13),margin:5);
        search.Put(UI.Icon("\uE8BB",()=>{vstFilter.Clear();Window.GetWindow(vstFilter)?.Focus();},"検索を解除",22,11),Dock.Right);
        search.Put(vstFilter);
        vstFilter.TextChanged+=(_,_)=>{RefreshVstPanel();vstScroll.ScrollToTop();};
        vstFilter.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Escape){if(e.Key==Key.Escape)vstFilter.Clear();Window.GetWindow(vstFilter)?.Focus();e.Handled=true;}};
        panel.Put(vstSummary,Dock.Bottom,8).Height=24;
        vstScroll.Content=vstRows;panel.Put(vstScroll);
        Workspace.AddPanel("vst","VSTエフェクト","\uE83E",panel,Row());
    }
    MenuItem VstMenu()
    {
        var menu=new MenuItem{Header=Pair("\uE83E","VSTエフェクト"),InputGestureText="▶"};
        var entries=Catalog.Items.Where(v=>!v.Instrument).ToList();
        var repeated=entries.GroupBy(r=>r.Name,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1)
            .Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var r in entries)
        {
            bool included=Chain.Any(f=>f.External?.Id==r.Id);
            string label=repeated.Contains(r.Name)?r.Name+"  ("+r.Vendor+" / "+r.Format+")":r.Name;
            var item=new MenuItem{Header=label,InputGestureText=included?"✓":r.Format,ToolTip=r.Vendor+"\n"+r.Path};
            item.Click+=async(_,_)=>await UseVst(r);menu.Items.Add(item);
        }
        if(menu.Items.Count>0)menu.Items.Add(new Separator{Opacity=.35});
        var overview=new MenuItem{Header="一覧・管理",InputGestureText=ShortcutText("vst")};
        overview.Click+=(_,_)=>OpenVstPanel();menu.Items.Add(overview);
        var add=new MenuItem{Header="VSTエフェクトを読み込む…",InputGestureText=ShortcutText("vstImport")};
        add.Click+=(_,_)=>BrowseVst();menu.Items.Add(add);
        return menu;
    }
    void OpenVstPanel(Effect? focus=null)
    {
        focusedVst=focus;vstFilter.Clear();RefreshVstPanel();vstScroll.ScrollToTop();Workspace.Activate("vst");
    }
    static string ExampleVstDirectory=>Path.Combine(AppContext.BaseDirectory,"VST サンプル");
    void BrowseVst()=>ChooseVst(false);
    void BrowseVstFolder()=>ChooseVst(true);
    void ChooseVst(bool folder,bool instruments=false)
    {
        if(VstBusy||rendering!=null){Status("現在のファイル処理が終わるまでお待ちください。");return;}
        var common=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),"VST3");
        CommonItemDialog dlg=folder?new OpenFolderDialog{Title="信頼できる .vst3 フォルダーを選択（Windows x64）",Multiselect=true}:
            new OpenFileDialog{Title="VST を読み込む　｜　信頼できる Windows x64 版を選択",
                Filter=instruments?"VST3 音源（Windows x64）|*.vst3":"VST（Windows x64）|*.vst3;*.dll|VST3|*.vst3|VST2|*.dll",Multiselect=true,CheckFileExists=true};
        if(Directory.Exists(ExampleVstDirectory)){
            dlg.CustomPlaces.Add(new FileDialogCustomPlace(ExampleVstDirectory));
            if(!Directory.Exists(common))dlg.InitialDirectory=ExampleVstDirectory;
        }
        if(Directory.Exists(common))dlg.InitialDirectory=common;
        if(dlg.ShowDialog(this)==true)
            _=RegisterVst(dlg is OpenFolderDialog directories?directories.FolderNames:((OpenFileDialog)dlg).FileNames);
    }
    void SaveCatalog()
    {
        if(testing)return;
        try{Catalog.Save(VstCatalog.Config);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){Status("VST 一覧を保存できません。"+e.Message);}
    }
    public async Task<int> RegisterVst(IEnumerable<string> paths)
    {
        if(VstBusy||rendering!=null)return 0;
        using var cts=loading=new();Busy(true);
        var failed=new List<string>();var scanned=new Dictionary<string,VstRegistration>();
        try{
            foreach(string path in paths){
                cts.Token.ThrowIfCancellationRequested();
                Status("VST を確認中　"+Path.GetFileName(path));
                try{
                    var entries=await Task.Run(()=>VstSession.Scan(path,cts.Token),cts.Token);
                    foreach(var entry in entries)scanned[entry.Id]=entry;
                }catch(Exception ex)when(ex is not OperationCanceledException){failed.Add(Path.GetFileName(path)+"　"+ex.Message);}
            }
            foreach(var r in scanned.Values){Catalog.Add(r);Audio.Plugins.Retry(r.Id);}
            if(scanned.Count>0){
                SaveCatalog();
                if(VstRack.Effects(Song).Any(f=>scanned.ContainsKey(f.External!.Id)))RefreshAll();
                if(scanned.Values.Any(r=>!r.Instrument))OpenVstPanel();
                else Workspace.Activate("track");
            }
            Status(scanned.Count+" 件の VST を登録　｜　"+(scanned.ContainsKey(Vocaloid7.ClassId)?"ボーカロイド → VOCALOID7 Editor に接続 から使えます。":scanned.Values.Any(r=>r.Instrument)?"左上の「ボーカロイド」から音源名を選択してください。":"ツール → VSTエフェクト → 名前で開けます。"));
            if(failed.Count!=0){
                string message=string.Join("\n",failed.Take(8));
                Status(message);if(!testing)MessageBox.Show(this,message,"VST の読み込み",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }catch(OperationCanceledException){Status("VST の登録を中止しました。");return 0;}
        finally{loading=null;Busy(false);}
        return scanned.Count;
    }
    public async Task<Effect?> UseVst(VstRegistration registration,bool duplicate=false,bool show=true,CancellationToken token=default)
    {
        if(VstBusy||rendering!=null)return null;
        var target=Chain;
        bool instrument=registration.Instrument;
        bool v7=Vocaloid7.IsEditor(registration);
        var slot=v7?VocaloidSlot:null;
        var fx=duplicate?null:instrument?ClipSelection==null&&Item.Generator?.External?.Id==registration.Id?Item.Generator:null:target.LastOrDefault(e=>e.External?.Id==registration.Id);
        if(v7)fx=VocaloidEffect;
        if(fx!=null&&Audio.Plugins.Get(fx) is {Healthy:true}){
            if(slot is {} existing)SelectVocaloid7(existing);
            if(show)await ShowVst(fx);return fx;
        }
        bool add=fx==null;
        if(add&&!instrument&&target.Count>=32){Status("エフェクトは各リスト 32 個までです。");return null;}
        fx??=registration.Make();
        using var cts=loading=CancellationTokenSource.CreateLinkedTokenSource(token);Busy(true);
        VstSession? next=null;
        try{
            if(v7&&Audio.Playing){Audio.Pause();Transport();}
            Status(v7?Vocaloid7.Waiting:"VST の起動中　"+registration.Name);
            next=await Task.Run(()=>VstSession.Start(registration,fx.External!,cts.Token),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(add){
                try{fx.External!.State=await Task.Run(()=>next.Snapshot(cts.Token),cts.Token);}
                catch(InvalidDataException)when(v7){/* A new editor may not have a sequence until the first edit. */}
            }
            cts.Token.ThrowIfCancellationRequested();
            Audio.Plugins.Detach(fx);
            Audio.Plugins.Attach(fx,next);next=null;
            warned.Remove(fx);CloseEffectsList();
            if(v7){
                if(slot is {} position)SelectVocaloid7(position);
                else CreateVocaloid7(fx);
            }
            else if(add&&instrument)ConnectInstrument(fx,duplicate||ClipSelection!=null);
            else if(add)Edit(()=>target.Add(fx));else RefreshAll();
        }catch(Exception ex){
            Status(ex is OperationCanceledException?"VST の起動を中止しました。":"VST の起動に失敗　"+ex.Message);
            if(show&&!testing&&ex is not OperationCanceledException){
                if(v7)_=Dispatcher.BeginInvoke(()=>Vocaloid7Guide("起動できませんでした。"+ex.Message));
                else Error(ex);
            }
            return null;
        }
        finally{next?.Dispose();loading=null;Busy(false);}
        if(show)await ShowVst(fx);return fx;
    }
    async Task ShowVst(Effect fx,bool generated=false)
    {
        if(VstBusy||fx.External is not {} patch)return;
        if(Audio.Plugins.Get(fx) is {Healthy:true} host){
            try{
                if(!generated&&host.Native){
                    using var cts=loading=new();
                    Busy(true);Status(Vocaloid7.IsEditor(fx)?Vocaloid7.Waiting:patch.Name+" の専用画面を準備中");
                    bool opened;
                    try{opened=await Task.Run(()=>host.OpenEditor(!testing,cts.Token),cts.Token);}
                    finally{loading=null;Busy(false);}
                    if(opened){
                        Workspace.Activate(patch.Instrument?"track":"fx");CloseEffectsList();
                        _=Dispatcher.BeginInvoke(()=>{fxScroll.ScrollToEnd();if(!testing)host.FocusEditor();});
                        Status(patch.Name+" の専用画面を開きました　｜　"+FxTarget);return;
                    }
                }
                if(!generated&&Vocaloid7.IsEditor(fx)){
                    if(!testing)host.FocusEditor();
                }else host.Refresh();
            }catch(Exception e){
                Status(patch.Name+"　"+e.Message);
                if(Vocaloid7.IsEditor(fx)){Inspector();UpdateVocaloidRoll();return;}
            }
        }
        if(!generated&&Vocaloid7.IsEditor(fx)){
            Workspace.Activate("track");
            Status(Audio.Plugins.Get(fx) is {Healthy:true}?"VOCALOID7 接続中　｜　ヤマハ側の画面を確認してください。":"VOCALOID7 の接続を確認してください。");
            return;
        }
        OpenVstPanel(fx);Status(patch.Name+"　｜　"+FxTarget);
    }
    void Unregister(VstRegistration entry)
    {
        if(VstRack.Effects(Song).Any(f=>f.External!.Id==entry.Id)){
            Status("この曲で使用中です。先にエフェクト欄から取り外してください。");return;
        }
        if(!testing&&MessageBox.Show(this,entry.Name+" を登録一覧から外しますか？\nプラグイン本体は残ります。","VSTエフェクト",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        Catalog.Remove(entry.Id);SaveCatalog();RefreshVstPanel();Status(entry.Name+" の登録を解除しました。");
    }
    void AddVstEditorButton(StackPanel target,Effect fx)
    {
        var r=target.Put(new DockPanel{Height=28});
        var host=Audio.Plugins.Get(fx);
        if(host is {Healthy:true}){
            if(host.Native)r.Put(Btn("専用画面",()=>_=ShowVst(fx),null,90,23,Edge),Dock.Left,2);
            r.Put(Btn("パラメーター",()=>_=ShowVst(fx,true),"自動生成パネルを開く",double.NaN,23,Edge),margin:2);
        }else{
            if(Catalog.Find(fx.External!.Id) is {} reg)r.Put(Btn("再試行",()=>_=UseVst(reg),null,72,23,Edge),Dock.Right);
            else r.Put(Btn("読み込み…",BrowseVst,null,81,23,Edge),Dock.Right);
            r.Put(Label("バイパス中",12,Hot,true)).ToolTip=Audio.Plugins.Problem(fx);
        }
    }
    void ResetEffect(Effect fx)
    {
        if(fx.External==null){Edit(()=>{var init=OtoRoom.Effect.Create(fx.Kind);fx.Mix=init.Mix;fx.A=init.A;fx.B=init.B;});return;}
        var chain=Chain;int i=chain.IndexOf(fx);if(i<0)return;
        Edit(()=>{var fresh=fx.Copy();fresh.External!.State=[];fresh.Mix=100;chain[i]=fresh;});
    }
    void RefreshVstPanel()
    {
        vstRows.Children.Clear();
        string query=vstFilter.Text.Trim();
        vstTarget.Text=FxTarget;vstTarget.ToolTip="選択中のアイテムに適用";
        if(focusedVst!=null&&!Chain.Contains(focusedVst))
            focusedVst=ClipSelection==null&&Item.Generator?.External?.Identity==focusedVst.External!.Identity?Item.Generator:Chain.FirstOrDefault(x=>x.External!=null&&x.External.Identity==focusedVst.External!.Identity);
        if(focusedVst is {} fx&&fx.External is {} patch)
        {
            var line=vstRows.Put(new DockPanel{Height=28});
            var host=Audio.Plugins.Get(fx);
            if(host is {Healthy:true,Native:true})line.Put(Btn("専用画面",()=>_=ShowVst(fx),null,80,22,Edge),Dock.Right);
            line.Put(Label(patch.Name,14,Ink,true),margin:4);
            if(host is not {Healthy:true}){
                var msg=vstRows.Put(Label(Audio.Plugins.Problem(fx)??"VST が停止中です。",12,Hot));msg.TextWrapping=TextWrapping.Wrap;
                AddVstEditorButton(vstRows,fx);vstSummary.Text="処理をバイパス中";return;
            }
            var info=vstRows.Put(Label(patch.Format+"　"+patch.Vendor+"　｜　"+host.Latency+" サンプルの遅延",11.3,Muted),margin:4);
            info.Height=20;info.ToolTip=info.Text;
            var toggle=vstRows.Put(Btn(Pair(fx.Enabled?"\uE73A":"\uE739",fx.Enabled?"有効":"バイパス中",fx.Enabled?Accent:Muted,12),
                ()=>Edit(()=>fx.Enabled=!fx.Enabled),null,double.NaN,24,Header));
            toggle.HorizontalContentAlignment=HorizontalAlignment.Left;
            Parameter(vstRows,new("適用量",0,100,100," %"),fx.Mix,v=>fx.Mix=v,Accent);
            Heading(vstRows,"パラメーター");
            var matches=host.Controls.Where(v=>v.Title.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            AddControlPage(fx,host,matches,0);
            if(matches.Length==0)vstRows.Put(Label(host.Controls.Length==0?"公開されたパラメーターはありません。":"一致する項目はありません。",12,Muted));
            vstSummary.Text=$"{matches.Length} 項目　｜　数値を押して入力　・　右クリックで初期値";
            return;
        }
        var registrations=Catalog.Items.Where(v=>!v.Instrument).Where(v=>(v.Name+" "+v.Vendor+" "+v.Format).Contains(query,StringComparison.OrdinalIgnoreCase)).ToList();
        var guide=vstRows.Put(Label("名前を押すと現在の対象に追加して開きます。＋ で同じ効果を重ねられます。",11.7,Muted));
        guide.TextWrapping=TextWrapping.Wrap;guide.Margin=new(5,3,5,6);
        foreach(var r in registrations){
            var row=vstRows.Put(new DockPanel{Height=48,Margin=new(1,1,1,2),Background=B("#313438")});
            row.Put(UI.Icon("\uE8BB",()=>Unregister(r),"登録を解除",22,10),Dock.Right);
            row.Put(UI.Icon("\uE710",()=>_=UseVst(r,true),"もう 1 件追加",24,13),Dock.Right);
            var content=new StackPanel();
            content.Put(Label(r.Name,13,Chain.Any(f=>f.External?.Id==r.Id)?Accent:Ink,true));
            content.Put(Label(r.Format+"　"+r.Vendor,11,Muted));
            var open=row.Put(Btn(content,()=>_=UseVst(r),r.Path,double.NaN,48));open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        }
        if(registrations.Count==0){
            if(query=="")vstRows.Put(Btn("＋　VSTエフェクトを読み込む…",BrowseVst,null,double.NaN,33,Edge));
            var note=vstRows.Put(Label(query==""?"Windows x64 の .vst3 または .dll を登録できます。信頼できる提供元のプラグインを選んでください。":"一致する VST はありません。",12,Muted));
            note.Margin=new(6,8,6,0);note.TextWrapping=TextWrapping.Wrap;
        }
        if(query==""&&Directory.Exists(ExampleVstDirectory)){
            var example=vstRows.Put(Btn("付属の VST をまとめて登録（3 種類）",()=>_=RegisterVst(
                [Path.Combine(ExampleVstDirectory,"RoomTrim.vst3"),Path.Combine(ExampleVstDirectory,"RoomDrive.dll")]),
                "Room Trim、Room Air、Room Drive の読み込み",double.NaN,27,Edge));
            example.Margin=new(1,6,1,2);
        }
        vstSummary.Text=$"登録済み {Catalog.Items.Count(v=>!v.Instrument)} 件　｜　Windows x64";
    }
}
