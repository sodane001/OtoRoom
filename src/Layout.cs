using System.Windows.Shell;
namespace OtoRoom;
public partial class Studio
{
    readonly TextBlock project=Label("",13,Muted),status=Label("クリックで入力　・　右クリックで削除",12,Muted),
        selection=Label("",12),time=Label("",18,Accent,true,Mono),clock=Label("",13,Muted,false,Mono);
    readonly StackPanel properties=new(){Margin=new(8,5,8,6)};
    readonly UniformGrid channels=new(){Rows=1};
    readonly List<Meter> meters=[];
    readonly List<Button> ghostButtons=[];
    Button meterButton=null!,undoBtn=null!,redoBtn=null!,play=null!,click=null!,repeat=null!,bpmBtn=null!,cancelBtn=null!,barsBtn=null!;
    Meter stereo=null!;
    FrameworkElement menusBar=null!,transportBar=null!;
    void BuildUI()
    {
        var root=new DockPanel();
        Content=root;
        var top=root.Put(new DockPanel{Height=34,Background=B("#1E1F21")},Dock.Top);
        top.Put(new Image{Source=Logo(),Width=21,Height=21,Margin=new(9,3,7,0)});
        top.Put(Label("OtoRoom",15,Ink,true)).Margin=new(0,2,15,0);
        var menus=top.Put(Row());
        menusBar=menus;WindowChrome.SetIsHitTestVisibleInChrome(menus,true);
        menus.Put(UI.Drop("ファイル",Files));menus.Put(UI.Drop("編集",NoteMenu));menus.Put(UI.Drop("トラック",TrackMenu));
        menus.Put(UI.Drop("ボーカロイド",VocaloidMenu));menus.Put(UI.Drop("ツール",ToolbarMenu));menus.Put(UI.Drop("表示",WindowsMenu));menus.Put(UI.Drop("レイアウト",LayoutMenu));menus.Put(HintFor(Btn("設定",()=>OpenSettings(),"設定を開く"),"settings"));menus.Put(UI.Drop("ヘルプ",()=>MenuOf(
            ("チュートリアル","",TutorialFull),("このバージョンの新機能",UI.Version,TutorialChanges),("図解ガイドを開く","",OpenHandbook),("プラグイン開発ガイド（PDF）","",OpenPluginGuide),("操作ガイド",ShortcutText("help"),Help),("-","",null),("OtoRoom について","",()=>MessageBox.Show(this,"OtoRoom   "+UI.Version+"   開発版\n\nWindows x64  •  内蔵シンセサイザー\nNAudio ・ NLayer ・ VST 3 Interfaces   /   MIT License\nBravura   /   SIL Open Font License","OtoRoom")))));
        var buttons=top.Put(Row(),Dock.Right);WindowChrome.SetIsHitTestVisibleInChrome(buttons,true);
        toolsTab=buttons.Put(HintFor(Btn(Pair("\uE8B9","ツール  ▾",Ink,12.5),ShowTools,"ウィンドウの表示・非表示を管理",94,27,Header),"tools"),margin:6);
        buttons.Put(UI.Icon("\uE921",()=>WindowState=WindowState.Minimized,"最小化",45,11));
        var max=buttons.Put(UI.Icon("\uE922",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized,"最大化 / 元に戻す",45,11));
        StateChanged+=(_,_)=>{((TextBlock)max.Content).Text=WindowState==WindowState.Maximized?"\uE923":"\uE922";};
        buttons.Put(UI.Icon("\uE8BB",Close,"閉じる",46,12));
        var activeProject=top.Put(new DockPanel{LastChildFill=true,HorizontalAlignment=HorizontalAlignment.Center},margin:5);
        activeProject.Put(openWorkFolder,Dock.Right,3);
        openWorkFolder.Content=Glyph("\uE8B7",13,Accent);openWorkFolder.Width=28;openWorkFolder.Height=26;
        openWorkFolder.Cursor=Cursors.Hand;openWorkFolder.Click+=(_,_)=>ShowWorkFolder();openWorkFolder.Visibility=Visibility.Collapsed;
        WindowChrome.SetIsHitTestVisibleInChrome(openWorkFolder,true);
        activeProject.Put(project);
        var strip=root.Put(new DockPanel{Height=43,Background=B("#303235"),Margin=new(0,0,0,3)},Dock.Top);
        transportBar=strip;
        var left=strip.Put(Row(),margin:5);
        left.Put(HintFor(UI.Icon("\uE710",ChooseProject,"プロジェクトを選択・作成",32,16),"new"));left.Put(HintFor(UI.Icon("\uE8B7",()=>Browse(),"開く",32,16),"open"));
        left.Put(HintFor(UI.Icon("\uE74E",()=>Save(),"保存",32,16),"save"));left.Put(Divider());
        undoBtn=left.Put(HintFor(UI.Icon("\uE7A7",()=>Undo(),"元に戻す"),"undo"));
        redoBtn=left.Put(HintFor(UI.Icon("\uE7A6",()=>Undo(true),"やり直す"),"redo"));
        left.Put(recorderLamp,margin:2);
        var right=strip.Put(Row(),Dock.Right,9);
        stereo=right.Put(new Meter(Audio,64,true){Width=70,Height=17});
        right.Put(Divider());
        var export=right.Put(HintFor(Btn(Pair("\uE898","書き出し",Dark),ExportAudio,"WAV・MP3・トラック別出力・MIDI・MP4"),"export"));
        export.Background=B(Accent);export.Height=28;export.Padding=new(13,2,13,2);
        var mid=strip.Put(Row());mid.HorizontalAlignment=HorizontalAlignment.Center;
        mid.Put(HintFor(UI.Icon("\uE892",()=>Seek(0),"先頭へ",34,16),"home"));
        play=mid.Put(HintFor(UI.Icon("\uE768",PlayPause,"再生 / 一時停止",36,17,Dark),"play"),margin:4);
        play.Background=B(Accent);play.Height=29;
        mid.Put(HintFor(UI.Icon("\uE71A",Stop,"停止",35,16),"stop"));
        repeat=mid.Put(HintFor(UI.Icon("\uE8EE",ToggleLoop,"ループ再生",33,17),"loop"));
        click=mid.Put(HintFor(UI.Icon("\uE916",ToggleClick,"メトロノーム",33,16),"click"));
        var readout=Row();readout.Put(time,margin:11);readout.Put(clock,margin:8);
        mid.Put(Box(readout,Base),margin:8).Height=31;
        mid.Put(Label("BPM",11,Muted,true),margin:2);mid.Put(UI.Icon("\uE738",()=>Tempo(Song.TempoAt(PositionTick)-1),"テンポを下げる",24,11));
        bpmBtn=mid.Put(HintFor(Btn("",ChangeBpm,"テンポを指定",43,28,Field),"bpm"));bpmBtn.FontSize=15;bpmBtn.FontWeight=FontWeights.SemiBold;
        mid.Put(UI.Icon("\uE710",()=>Tempo(Song.TempoAt(PositionTick)+1),"テンポを上げる",24,11));
        mid.Put(Divider());meterButton=mid.Put(UI.Drop("",MeterMenu,"拍子を選択"));meterButton.Width=77;
        meterButton.Background=B(Field);meterButton.Height=28;meterButton.FontWeight=FontWeights.SemiBold;
        mid.Put(HintFor(UI.Icon("\uE9D9",()=>Workspace.Activate("tempo"),"テンポマップを開く",29,15,Accent),"tempo"),margin:2);
        strip.SizeChanged+=(_,_)=>{stereo.Visibility=strip.ActualWidth<1060?Visibility.Collapsed:Visibility.Visible;clock.Visibility=strip.ActualWidth<1010?Visibility.Collapsed:Visibility.Visible;};
        var foot=root.Put(new DockPanel{Height=24,Background=B("#1E1F21")},Dock.Bottom);
        foot.Put(Glyph("\uE946",13,Muted),margin:9);
        foot.Put(Label("OtoRoom   "+UI.Version+"   DEV",11,Muted,true),Dock.Right,12);
        foot.Put(Divider(),Dock.Right);
        foot.Put(Label("44.1 kHz   /   Stereo",11,Muted),Dock.Right,7);
        foot.Put(selection,Dock.Right,15).MaxWidth=240;
        aiIndicator=foot.Put(Btn("",()=>DisconnectAi(),"AI 連携を停止して切断",119,21,Edge),Dock.Right,4);
        aiIndicator.Visibility=Visibility.Collapsed;
        cancelBtn=foot.Put(Btn("中止",()=>{rendering?.Cancel();loading?.Cancel();},null,50,22,Edge),Dock.Right);
        cancelBtn.Visibility=Visibility.Collapsed;
        foot.Put(status);
        root.Put(Workspace);
        var a=Row();
        a.Put(HintFor(Btn(Pair("\uE710","トラック",Ink,12),()=>AddTrack(),"トラックを追加"),"track"));
        a.Put(UI.Icon("\uE8C8",()=>AddTrack(0,true),"トラックを複製",28,13,Muted));
        a.Put(UI.Icon("\uE74D",RemoveTrack,"トラックを削除",28,13,Muted));
        a.Put(Divider());
        a.Put(HintFor(Btn("＋ アイテム",()=>NewPart(),"このトラックに楽器アイテムを追加"),"item"));
        a.Put(UI.Drop("選択 ▾",ItemPicker,"重なったアイテムも一覧から選べます"));
        a.Put(HintFor(Btn(Pair("\uE8D6","音源",Ink,12),OpenSounds,"試聴して音色を選ぶ"),"sounds"));
        a.Put(HintFor(Btn(Pair("\uE8B7","音声読込",Ink,12),BrowseAudio,"MP3・WAV を追加"),"import"));
        a.Put(Divider());
        barsBtn=a.Put(HintFor(Btn("",SetBars,"曲の長さを変更",79,23,Field),"length"));
        rowHeight=a.Put(UI.Drop("",Heights,"トラックの高さ"));SetHeight(Prefs.RowHeight);
        ZoomButtons(a,Timeline);
        Workspace.AddPanel("arrange","タイムライン","\uE8EF",WithTools(Timeline,a),Row());
        var r=Row();
        rollEditTools=r.Put(Row());
        RollButtons(rollEditTools);
        r.Put(editorReadOnly);
        GhostToggle(r);DrumSwitch(r);
        r.Put(UI.Drop("アイテム ▾",ItemPicker,"編集するアイテムを選択"));
        rollEntryTools=r.Put(Row());NoteUnits(rollEntryTools,melodicTools);
        melodicTools.Put(HintFor(Btn("＋ コード",Chord,"コードを挿入"),"chord"),margin:5);
        melodicTools.Put(HintFor(UI.Icon("\uE8F1",()=>Workspace.Activate("scale"),"スケールガイド",27,13),"scale"));
        DrumEntryTools(rollEntryTools);ZoomButtons(r,Roll);
        var piano=new DockPanel();piano.Put(VoiceControls(true),Dock.Top);piano.Put(VocaloidRollBar(),Dock.Top);
        piano.Put(VocaloidLyricBar(),Dock.Top);piano.Put(Roll);
        Workspace.AddPanel("roll","ピアノロール","\uE8F1",PianoWorkspace(WithTools(piano,r)),Row());
        var inspect=new ScrollViewer{Content=properties,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
        Workspace.AddPanel("track","プロパティ","\uE9E9",inspect,Row());
        var mix=new ScrollViewer{Content=channels,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        Workspace.AddPanel("mix","ミキサー","\uE9D9",mix,Row());
        BuildLibraries();BuildSettings();BuildPerformance();BuildVstPanel();BuildEffectPanel();BuildUtau();BuildTuner();BuildVocaloidDock();BuildMcp();BuildSongTools();BuildHarmonyTools();BuildSynthTool();BuildBeat();BuildTempoMap();BuildMotion();BuildShelf();BuildMaster();BuildScale();BuildProgression();BuildBacking();BuildRecorder();BuildVisualizer();BuildVoiceExpression();BuildHistory();BuildMonitor();
        BuildPluginTools();
        RollHint();
    }
    readonly List<(Button grid,Button length)> noteUnits=[];
    void GhostToggle(StackPanel row)
    {
        var ghost=row.Put(UI.Icon("\uE7B3",()=>ShowGhost(!Roll.Ghost,true),"他のトラックを透かして表示",30,15,Muted));
        ghostButtons.Add(ghost);Mark(ghost,Roll.Ghost);row.Put(Divider());
    }
    void ShowGhost(bool visible,bool save=false)
    {
        Prefs.ShowGhost=Roll.Ghost=VocalRoll.Ghost=visible;
        foreach(var b in ghostButtons)Mark(b,visible);
        Roll.InvalidateVisual();VocalRoll.InvalidateVisual();
        if(save)SavePreferences();
    }
    void NoteUnits(StackPanel row,StackPanel? lengthGroup=null)
    {
        Button UnitButton(string title,Func<int> current,Action<int> choose)
        {
            var box=lengthGroup!=null&&title=="音長"?row.Put(lengthGroup):row;
            box.Put(Label(title,11.5,Muted),margin:6);
            var button=box.Put(UI.Drop("",()=>MenuOf(Units.Select<int,(string,string,Action?)>(n=>
                (Unit(n),current()==n?"✓":"",()=>choose(n))).ToArray()),title));
            button.Width=70;button.Height=23;button.Background=B(Field);return button;
        }
        noteUnits.Add((UnitButton("グリッド",()=>GridTicks,n=>SetGrid(n)),UnitButton("音長",()=>LengthTicks,n=>SetNoteLength(n,true))));
        RefreshUnits();
    }
    void SetGrid(int ticks,bool save=true)
    {
        Prefs.Grid=GridTicks=ticks;
        if(save)SavePreferences();
        RefreshUnits();Roll.InvalidateVisual();VocalRoll.InvalidateVisual();Score.SyncSelection();
    }
    void RefreshUnits()
    {
        foreach(var (grid,length) in noteUnits){
            grid.Content=Unit(GridTicks)+"  ▾";length.Content=Unit(LengthTicks)+"  ▾";
        }
    }
    readonly List<(RollTool tool,Button button,TextBlock text,System.Windows.Shapes.Path icon)> rollButtons=[];
    void RollButtons(StackPanel row)
    {
        foreach(RollTool tool in Enum.GetValues<RollTool>())
        {
            string geometry=tool switch
            {
                RollTool.Draw=>"M2,14 L3,10 L11,2 L14,5 L6,13 Z M9,4 L12,7",
                RollTool.Select=>"M3,1 L3,13 L6,10 L9,15 L11,14 L8,9 L13,9 Z",
                RollTool.Box=>"M2,6 V2 H6 M10,2 H14 V6 M14,10 V14 H10 M6,14 H2 V10 M5,7 H11 V9 H5 Z",
                RollTool.Time=>"M2,2 V14 M14,2 V14 M4,8 H12 M7,5 L4,8 L7,11 M9,5 L12,8 L9,11",
                _=>"M5,13 L1,9 L9,1 L14,6 L7,13 Z M4,6 L9,11 M6,13 H15"
            };
            var rowText=Row();
            var icon=rowText.Put(new System.Windows.Shapes.Path{Data=Geometry.Parse(geometry),Width=16,Height=16,StrokeThickness=1.35,StrokeLineJoin=PenLineJoin.Round});
            var text=rowText.Put(Label(PianoRoll.ToolTitle(tool),12.1,Ink,true));text.Margin=new(4,0,0,0);
            var button=row.Put(HintFor(Btn(rowText,()=>SetRollTool(tool),PianoRoll.ToolTitle(tool)+"　｜　"+PianoRoll.ToolInfo(tool),double.NaN,27),"roll."+tool));
            button.Padding=new(6,1,6,1);
            button.Tag=tool;
            System.Windows.Automation.AutomationProperties.SetName(button,PianoRoll.ToolTitle(tool));
            rollButtons.Add((tool,button,text,icon));
        }
        SetRollTool((RollTool)Prefs.NoteTool,false);
        row.Put(Divider());
    }
    void RollHint()=>Status(SequencerNotes!=null?"歌声の表示中　｜　ダブルクリックで音符を編集します。":
        EditingVocaloid?"VOCALOID7　｜　ダブルクリックで歌詞入力　・　Enter で次の音符へ　・　音符の右端をドラッグして長さを調整":
        Roll.Tool==RollTool.Draw?Hint("クリックで入力　・　右クリックで削除　・　再生","play"):PianoRoll.ToolTitle(Roll.Tool)+"　｜　"+PianoRoll.ToolInfo(Roll.Tool));
    public void SetRollTool(RollTool selected,bool save=true)
    {
        Roll.Tool=selected;if(VocalRoll!=null)VocalRoll.Tool=selected;Prefs.NoteTool=(int)selected;
        foreach(var (kind,button,text,icon) in rollButtons)
        {
            string c=kind==RollTool.Erase?Hot:Accent;
            bool on=selected==kind;
            Mark(button,on,c);
            text.Foreground=icon.Stroke=B(on?c:Ink);
        }
        if(save){RefreshVocal();SavePreferences();Status(PianoRoll.ToolTitle(selected)+"　｜　"+PianoRoll.ToolInfo(selected));}
    }
    static void ZoomButtons(StackPanel row,Board b)
    {
        row.Put(Divider());
        row.Put(UI.Icon("\uE71F",()=>b.Zoom(-1),"縮小",29,13,Muted));
        row.Put(UI.Icon("\uE71E",()=>b.Zoom(1),"拡大",29,13,Muted));
        row.Put(UI.Icon("\uE740",()=>b.Zoom(0),"標準倍率",29,13,Muted));
    }
    void ToggleLoop(){if(Recorder?.Active!=true){Audio.Loop=!Audio.Loop;Transport();}}
    void ToggleClick(){if(Recorder?.Active!=true){Audio.Click=!Audio.Click;Transport();}}
    void Transport()
    {
        int pos=PositionTick;SyncSongPosition(pos);PositionChanged?.Invoke(pos);
        time.Text=Position(pos);clock.Text=Song.TimeAt(pos);
        var bar=Song.MeasureAt(pos);
        meterButton.Content=$"{bar.Numerator} / {bar.Denominator}  ▾";
        bpmBtn.Content=Song.TempoAt(pos).ToString();((TextBlock)play.Content).Text=Audio.Playing?"\uE769":"\uE768";
        repeat.IsEnabled=click.IsEnabled=bpmBtn.IsEnabled=meterButton.IsEnabled=Recorder?.Active!=true;
        Mark(repeat,Audio.Loop);Mark(click,Audio.Click);
    }
    void Mixer()
    {
        channels.Children.Clear();meters.Clear();meters.Add(stereo);
        channels.Columns=Song.Tracks.Count+1;channels.MinWidth=channels.Columns*76;
        for(int i=0;i<=Song.Tracks.Count;i++)
        {
            int id=i;
            bool master=i==Song.Tracks.Count;
            var t=master?null:Song.Tracks[id];string tint=t?.Tint??"#DCE2EA";
            bool focus=!master&&Index==id;
            var strip=channels.Put(new DockPanel{Background=B(focus?"#2A343C":master?"#333538":"#2B2D2F"),Margin=new(0,0,1,0)});
            strip.Put(new Border{Height=3,Background=B(tint)},Dock.Top);
            string name=t?.Name??"Master";
            var top=strip.Put(Btn(Label(name,10,tint,true),()=>{if(!master)SelectTrack(id);},name,double.NaN,28),Dock.Top);
            top.Padding=new(1,0,1,0);top.MaxWidth=88;top.ToolTip=name;
            int volume=t?.Volume??Song.Master;
            var text=strip.Put(Label(volume.ToString(),11,Ink,true,Mono),Dock.Bottom);text.HorizontalAlignment=HorizontalAlignment.Center;text.Height=21;
            var actions=strip.Put(Row(),Dock.Bottom);actions.HorizontalAlignment=HorizontalAlignment.Center;actions.Height=28;
            if(t!=null)
            {
                var mute=actions.Put(Btn(Label("M",10,Ink,true),()=>Toggle(id,false),"ミュート",19,19,Edge),margin:1);
                var solo=actions.Put(Btn(Label("S",10,Ink,true),()=>Toggle(id,true),"ソロ",19,19,Edge),margin:1);
                if(t.Mute)Mark(mute,true,Hot);if(t.Solo)Mark(solo,true,"#FFD072");
            }
            else actions.Put(Glyph("\uE767",14,Ink));
            var pan=strip.Put(Label(t==null?"OUT":t.Pan==0?"C":(t.Pan<0?"L ":"R ")+Math.Abs(t.Pan),10,Muted),Dock.Top);
            pan.HorizontalAlignment=HorizontalAlignment.Center;pan.Height=19;
            if(t!=null){
                var balance=strip.Put(new Fader(-100,100,t.Pan,tint){Margin=new(7,0,7,0),MaxWidth=92,Height=19,
                    ToolTip="パン　｜　左右にドラッグ　・　右クリックで中央"},Dock.Top);
                balance.Begin=()=>Checkpoint("パンを調整");
                balance.Changed=v=>{t.Pan=v;pan.Text=v==0?"C":(v<0?"L ":"R ")+Math.Abs(v);Audio.SetSong(Song);};
                balance.Done=Commit;
                balance.MouseRightButtonDown+=(_,e)=>{e.Handled=true;Edit(()=>t.Pan=0);};
            }else strip.Put(Label("STEREO",10,Muted),Dock.Top).HorizontalAlignment=HorizontalAlignment.Center;
            var pair=strip.Put(new Grid{HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,4,0,5),Width=40});
            var meter=pair.Put(new Meter(Audio,master?64:id,false){Width=8,Margin=new(0,7,1,7),HorizontalAlignment=HorizontalAlignment.Right});
            meters.Add(meter);
            var f=pair.Put(new Fader(0,100,volume,tint,true){HorizontalAlignment=HorizontalAlignment.Left});
            f.Begin=()=>Checkpoint(t==null?"マスター音量を調整":"トラック音量を調整");f.Changed=n=>{if(t!=null)t.Volume=n;else Song.Master=n;text.Text=n.ToString();Audio.SetSong(Song);};f.Done=Commit;
        }
    }
}
public sealed class Meter(Synth audio,int channel,bool horizontal):FrameworkElement
{
    protected override void OnRender(DrawingContext d)
    {
        int total=horizontal?19:Math.Max(1,(int)ActualHeight/5);
        for(int j=0;j<2;j++)
        {
            float level=audio.Peaks[channel==64?channel+j:channel];
            double k=Math.Clamp((20*Math.Log10(Math.Max(.001,level))+48)/48,0,1);
            for(int i=0;i<total;i++)
            {
                string c=i<total*k?(i>total*.9?"#FF927D":i>total*.77?"#FFCE75":Accent):"#39434B";
                if(horizontal)d.Rect(c,ActualWidth*i/total,j*10,ActualWidth/total-1,7,.6);
                else d.Rect(c,j*4,ActualHeight-i*5-4,3,4);
            }
        }
    }
}
