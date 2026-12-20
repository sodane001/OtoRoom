using static System.Math;
namespace OtoRoom;

public partial class Studio
{
    internal SynthDesigner Designer {get;private set;}=null!;
    void BuildSynthTool()
    {
        Designer=new(this);
        PositionChanged+=_=>Designer.FollowAutomation();
        Workspace.AddPanel("synth","シンセサイザー","\uE9D9",Designer,Row());
    }
    void RefreshSynthTool()=>Designer.Refresh();
    internal bool CanDesign=>ClipSelection==null&&!Item.Vocal&&Item.Generator==null&&SynthTone.Supports(Item.Sound);
    internal void SelectDesign(int sound,bool create)
    {
        if(!SynthTone.Supports(sound))return;
        Audio.StopPreview();
        if(create||ClipSelection!=null||Item.Vocal||Item.Generator!=null||Item.Drums||(!Item.Listed&&Item.Tone==null&&Item.Effects.Count==0)){
            int at=Math.Min(Limit-1,Song.GridAt(PositionTick,GridTicks));
            AddPart(new MusicItem{Sound=sound,Tone=CanDesign&&Item.Sound==sound?Item.Tone:null,Span=Math.Min(Song.BarSpan(at,Prefs.ItemBars),Limit-at)},at);
        }else ApplySound(sound,false);
        Workspace.Activate("synth");Designer.Refresh(true);
    }
    internal void SetDesign(SynthTone tone,bool checkpoint)
    {
        if(!CanDesign||!tone.Valid()||tone==(Item.Tone??SynthTone.Original))return;
        if(checkpoint)Checkpoint();
        Item.Tone=tone==SynthTone.Original?null:tone;
        Audio.UpdateTone(Item);UpdateTitle();
        if(checkpoint)Designer.Refresh(true);
    }
    internal void DesignParameter(Knob knob,int value,Func<SynthTone,int,SynthTone> change)
    {
        var original=Item.Tone??SynthTone.Original;
        var panel=new ParameterPanel(knob,value,n=>SetDesign(change(original,n),false),"このアイテムの音だけを調整します。");
        var dialog=Dialog("シンセサイザー　｜　"+knob.Name,panel,389);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        panel.ValidityChanged+=valid=>ok.IsEnabled=valid;
        bool accepted=false;
        try{accepted=dialog.ShowDialog()==true&&panel.InputOk;}
        finally{SetDesign(original,false);}
        if(accepted&&panel.Value!=value)SetDesign(change(original,panel.Value),true);
    }
    internal void HearDesign(int pitch=-1)
    {
        if(!CanDesign)return;
        if(pitch<0&&Audio.PreviewSound==Synth.DesignPreview){Audio.StopPreview();return;}
        var t=pitch<0?Instruments.Phrase(Item.Sound):new Track{Sound=Item.Sound,Volume=83};
        if(pitch>=0)t.Add(0,pitch,Beat*2,99);
        t.Item.Tone=Item.ToneAt(PositionTick);
        int tempo=SynthBank.Synced(Item.Sound)?Song.TempoAt(PositionTick):120;
        try{Audio.ListenDesign(Item,t,pitch==-1?4*Beat:2*Beat,tempo,!testing);}
        catch(Exception ex){Status("試聴できません　"+ex.Message);}
    }
    int lastListenId=int.MinValue;
    void SyncToolPreviews()
    {
        int id=Audio.PreviewSound;
        if(id==lastListenId)return;
        lastListenId=id;Designer?.Listening(id==Synth.DesignPreview);
        chords?.TransportPreview(id==Synth.HarmonyPreview);arpeggios?.TransportPreview(id==Synth.HarmonyPreview);
    }
}

internal sealed class SynthDesigner:DockPanel
{
    internal static readonly string[] WaveNames=["サイン波","ソフト","リード","ノコギリ波","中空波","パルス","細いパルス","オルガン","ワイヤー","チャイム",
        "プリズム","エア","8bit 三角波","ウェーブフォールド","位相歪み","レゾナンス","コーム","グロウル","母音","スパーク"];
    internal static readonly string[] Filters=["オフ","ローパス","ハイパス","バンドパス","ノッチ"];
    readonly Studio s;
    readonly Button sound,play,reset,more;
    readonly DockPanel caption;
    readonly TextBlock target;
    readonly StackPanel controls=new(){Margin=new(5,3,5,4)};
    readonly ScrollViewer scroll;
    readonly SynthDisplay graph;
    readonly SynthKeyboard keys;
    readonly Button[] tabs;
    int page,id=-1;
    MusicItem? selected;
    SynthTone? copied,shown;
    MotionLane[]? shownMotion;
    internal SynthTone Tone=>s.Item.Tone??SynthTone.Original;
    long refreshed;
    internal void FollowAutomation()
    {
        if(!IsVisible||!s.CanDesign||!s.Item.ToneMoves)return;
        long now=Environment.TickCount64;
        if(s.Audio.Playing&&now-refreshed<60)return;
        refreshed=now;graph.InvalidateVisual();
    }
    public SynthDesigner(Studio studio)
    {
        s=studio;Background=B(Bg);
        caption=this.Put(new DockPanel{Height=25,Background=B(Header)},Dock.Top);
        caption.Put(Btn("＋ 新規",()=>s.SelectDesign(s.CanDesign?s.Item.Sound:SynthBank.Start,true),
            "現在の音色を元にシンセアイテムを追加",62,22,Edge),Dock.Right,2);
        caption.Put(Btn("マイ音色",()=>s.OpenShelf(PresetKind.Synth),"この PC に保存したシンセ音色を呼び出し",72,22,Edge),Dock.Right,1);
        caption.Put(UI.Icon("\uE74E",()=>s.OpenShelf(PresetKind.Synth,true),"現在の音色をマイプリセットに保存",26,13),Dock.Right,1);
        target=caption.Put(Label("",11.5,Muted,true),margin:6);
        var header=this.Put(new DockPanel{Margin=new(4,4,4,3)},Dock.Top);
        play=header.Put(Btn("▷ 試聴",()=>s.HearDesign(),"編集した音色を試聴 / 停止",63,26,"#305954"),Dock.Right,2);
        more=header.Put(UI.Drop("⋯",Details,"設定をコピー・貼り付け"),Dock.Right);more.Width=26;more.Height=26;more.Padding=new(0);
        sound=header.Put(UI.Drop("",PresetMenu,"77 音色からシンセを選択"));
        sound.Height=26;sound.HorizontalContentAlignment=HorizontalAlignment.Stretch;sound.Background=B(Field);sound.Padding=new(6,0,4,0);
        var actions=this.Put(new DockPanel{Height=26,Margin=new(5,0,5,3)},Dock.Top);
        reset=actions.Put(Btn("初期化",()=>s.SetDesign(SynthTone.Original,true),"選択した音色の初期設定に戻す",56,24,Edge),Dock.Right,1);
        var row=actions.Put(new UniformGrid{Columns=4});
        tabs=new[]{"波形","音程・出力","音量","フィルター"}.Select((name,i)=>{
            var btn=row.Put(Btn(Label(name,11.5,Ink,true),()=>{page=i;Refresh(true);scroll?.ScrollToTop();},name,double.NaN,24),margin:1);
            btn.Padding=new(0);return btn;
        }).ToArray();
        keys=this.Put(new SynthKeyboard(s){Height=42,Margin=new(6,3,6,5)},Dock.Bottom);
        graph=new SynthDisplay(s){Height=68,Margin=new(1,0,1,3)};
        scroll=this.Put(new ScrollViewer{Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        SizeChanged+=(_,e)=>{
            double height=e.NewSize.Height;bool small=height<280;
            caption.Visibility=small&&s.CanDesign?Visibility.Collapsed:Visibility.Visible;
            graph.Height=Clamp(height-267,32,92);
            keys.Height=small?33:42;
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Refresh(true);};
    }
    internal void Listening(bool on){play.Content=on?"□ 停止":"▷ 試聴";}
    ContextMenu PresetMenu()
    {
        var menu=new ContextMenu();
        foreach(string role in SynthBank.Roles){
            var group=new MenuItem{Header=role,InputGestureText="▶"};
            foreach(int i in Enumerable.Range(0,Instruments.All.Length).Where(i=>Instruments.All[i].Role==role)){
                var inst=Instruments.All[i];
                var opt=new MenuItem{Header=inst.Name,InputGestureText=s.CanDesign&&s.Item.Sound==i?"✓":"",ToolTip=inst.Detail!=""?inst.Detail:inst.Keywords};
                opt.Click+=(_,_)=>{s.SelectDesign(i,false);if(s.Prefs.Preview&&!s.Audio.Playing)s.HearDesign();};group.Items.Add(opt);
            }
            menu.Items.Add(group);
        }
        menu.Items.Add(new Separator{Opacity=.3});
        var choose=new MenuItem{Header="音源一覧を開く…",InputGestureText=s.ShortcutText("sounds")};
        choose.Click+=(_,_)=>s.OpenSounds();menu.Items.Add(choose);
        return menu;
    }
    ContextMenu Details()=>MenuOf(("この音色を保存…","",()=>s.OpenShelf(PresetKind.Synth,true)),("マイ音色を開く","",()=>s.OpenShelf(PresetKind.Synth)),
        ("設定をコピー","",()=>copied=Tone),
        ("設定を貼り付け","",copied==null?null:()=>s.SetDesign(copied,true)),
        ("初期化","",()=>s.SetDesign(SynthTone.Original,true)));
    internal void Refresh(bool force=false)
    {
        if(!IsVisible)return;
        bool usable=s.CanDesign;
        int soundId=usable?s.Item.Sound:-1;
        target.Text=usable?s.Current.Name+"  /  "+s.ItemLabel:"シンセを選択";
        target.Foreground=B(usable?s.Current.Tint:Muted);
        target.ToolTip=target.Text;
        if(!force&&selected==s.Item&&id==soundId&&shown==Tone&&ReferenceEquals(shownMotion,s.Item.Automation))return;
        selected=s.Item;id=soundId;shown=Tone;shownMotion=s.Item.Automation;
        controls.Children.Clear();
        play.IsEnabled=more.IsEnabled=usable;reset.IsEnabled=usable&&Tone!=SynthTone.Original;
        caption.Visibility=ActualHeight<280&&usable?Visibility.Collapsed:Visibility.Visible;
        keys.Visibility=usable?Visibility.Visible:Visibility.Collapsed;
        var title=new DockPanel();title.Put(Glyph("\uE70D",11),Dock.Right);
        title.Put(Label(usable?s.Item.Instrument:"音色を選択…",12.5,Ink,true));
        sound.Content=title;
        for(int i=0;i<tabs.Length;i++){
            tabs[i].IsEnabled=usable;Mark(tabs[i],i==page&&usable);
        }
        if(!usable){
            var guide=controls.Put(Label(s.MelodyItem&&s.Item.Generator==null?
                "上の音色を選ぶと、選択中の楽器のノートを引き継ぎます。別のアイテムで試すには ＋ 新規 を押してください。":
                "音色を選ぶと、同じトラックにシンセアイテムを追加します。",12,Muted));
            guide.TextWrapping=TextWrapping.Wrap;guide.Margin=new(4,8,4,10);
            controls.Put(Btn("＋ モーフリードを追加",()=>s.SelectDesign(SynthBank.Start,true),"別アイテムで音を作る",double.NaN,30,"#305954"));
            return;
        }
        keys.SetBase(Instruments.All[id].BaseNote);
        graph.Page=page switch{2=>1,3=>2,_=>0};controls.Put(graph);graph.InvalidateVisual();
        if(page==0)Option("合成波形",WaveNames,()=>Tone.Harmonics==null?Tone.Wave:-1,(t,n)=>t with{Harmonics=null,Wave=n,Blend=t.Blend==0?55:t.Blend});
        if(page==3)Option("種類",Filters,()=>Tone.Filter,(t,n)=>t with{Filter=n});
        var grid=controls.Put(new UniformGrid{Columns=page<2?3:4,Margin=new(0,3,0,1)});
        var t=Tone;
        void DialCell(Knob spec,int initial,Func<SynthTone,int,SynthTone> change,string color=Accent)
        {
            var cell=grid.Put(new StackPanel{Margin=new(2,1,2,5)});
            var key=Motion.Synth.First(k=>k.Value.Name==spec.Name).Key;
            var motion=MotionControl.For(s,s.Item,key,spec);
            if(motion!=null){initial=motion.Reading;color=motion.Tint;}
            cell.Put(s.MotionLabel(s.Item,key,spec.Name));
            var dial=cell.Put(new Dial(spec,Clamp(initial,spec.Low,spec.High),color){Height=48});
            void Adjust(){if(motion!=null)motion.Number();else s.DesignParameter(spec,dial.Value,change);}
            var num=cell.Put(Btn(spec.Display(dial.Value),Adjust,"数値で調整",double.NaN,22,Field));
            num.FontSize=11.5;num.Foreground=B(color);num.Padding=new(0);

            if(motion!=null){
                motion.Follow(dial,num,dial.Reflect);
                bool wrote=false;
                dial.Begin=()=>{if(motion.Begin()){s.Checkpoint("シンセの音色を編集");wrote=true;}};
                dial.Change=n=>{motion.Write(n);num.Content=spec.Display(n);FollowAutomation();};
                dial.Done=()=>{if(wrote){wrote=false;motion.Done();s.Commit();}};
                return;
            }
            dial.Begin=()=>s.Checkpoint("シンセの音色を編集");
            dial.Change=n=>{
                if(s.Item!=selected||!s.CanDesign)return;
                s.SetDesign(change(Tone,n),false);shown=Tone;num.Content=spec.Display(n);reset.IsEnabled=Tone!=SynthTone.Original;
                graph.InvalidateVisual();
            };
            dial.Done=()=>{
                if(page==3)UpdateOption();
                if(page==0&&spec.Name=="広がり"&&t.Blend==0&&Tone.Blend>0)Refresh(true);
            };
        }
        var env=t.Envelope(Patches.All[id]);
        if(page==0){
            DialCell(new("波形の混合",0,100,0," %"),t.Blend,(a,n)=>a with{Blend=n});
            DialCell(new("広がり",0,48,8," ct"),t.Spread,(a,n)=>a with{Spread=n,Blend=a.Blend==0?45:a.Blend});
            DialCell(new("歪み",0,100,0," %"),t.Drive,(a,n)=>a with{Drive=n},"#FFAD75");
        }else if(page==1){
            DialCell(new("オクターブ",-2,2,0),t.Octave,(a,n)=>a with{Octave=n},"#9EC6FF");
            DialCell(new("微調整",-100,100,0," ct"),t.Fine,(a,n)=>a with{Fine=n},"#9EC6FF");
            DialCell(new("出力",-24,12,0," dB"),t.Volume,(a,n)=>a with{Volume=n},"#FFDC88");
        }else if(page==2){
            int[] values=[(int)Round(env.Attack*1000),(int)Round(env.Decay*1000),(int)Round(env.Sustain*100),(int)Round(env.Release*1000)];
            var e=SynthTone.Original.Envelope(Patches.All[id]);
            DialCell(new("立ち上がり",1,4000,Clamp((int)Round(e.Attack*1000),1,4000)," ms"),values[0],(a,n)=>a with{Attack=n});
            DialCell(new("減衰時間",1,6000,Clamp((int)Round(e.Decay*1000),1,6000)," ms"),values[1],(a,n)=>a with{Decay=n});
            DialCell(new("持続音量",0,100,(int)Round(e.Sustain*100)," %"),values[2],(a,n)=>a with{Sustain=n},"#FFDC88");
            DialCell(new("余韻",5,4000,Clamp((int)Round(e.Release*1000),5,4000)," ms"),values[3],(a,n)=>a with{Release=n},"#FFDC88");
        }else{
            static int Mode(SynthTone tone)=>Max(1,tone.Filter);
            DialCell(new("カットオフ",30,19000,3800," Hz"),t.Cutoff,(a,n)=>a with{Filter=Mode(a),Cutoff=n});
            DialCell(new("共鳴",0,100,12," %"),t.Resonance,(a,n)=>a with{Filter=Mode(a),Resonance=n});
            DialCell(new("揺れの速さ",1,180,8," Hz",.1),t.Rate,(a,n)=>a with{Filter=Mode(a),Rate=n},"#B5A5FF");
            DialCell(new("揺れの深さ",0,100,0," %"),t.Depth,(a,n)=>a with{Filter=Mode(a),Depth=n},"#B5A5FF");
        }
        var help=controls.Put(Label(page switch{
            0=>"元の音に波形を重ねます。混合 0 % は元の音、100 % は追加した波形だけです。",
            1=>"オクターブで音域を、微調整で音程を 1 セントずつ変えられます。出力はこの音色の音量です。",
            2=>"音の立ち上がりから、鍵盤を離した後の余韻までを調整します。",
            _=>"カットオフを周期的に動かすには、揺れの深さを上げます。"
        },11,Muted));help.TextWrapping=TextWrapping.Wrap;help.Margin=new(3,1,3,6);
    }
    Action UpdateOption=()=>{};
    void Option(string name,string[] choices,Func<int> get,Func<SynthTone,int,SynthTone> change)
    {
        var bar=controls.Put(new DockPanel{Height=27,Margin=new(2,0,2,0)});
        bar.Put(Label(name,12,Muted)).Width=72;
        var picker=bar.Put(UI.Drop("",()=>MenuOf(choices.Select<string,(string,string,Action?)>((v,i)=>(v,get()==i?"✓":"",()=>s.SetDesign(change(Tone,i),true))).ToArray())));
        picker.Height=25;picker.Background=B(Field);picker.Padding=new(2,0,2,0);
        UpdateOption=()=>picker.Content=Label((get()<0?"プラグインの倍音":choices[get()])+"   ▾",12);UpdateOption();
    }
}
