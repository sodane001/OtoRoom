namespace OtoRoom;

internal sealed class TuningPanel:Grid
{
    const string Pink="#FFA5CD";
    readonly Studio s;
    readonly StackPanel editor=new(){Margin=new(7,0,7,5),MinWidth=214};
    readonly StackPanel none=new(){Margin=new(10),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly TextBlock title=Label("",13,Ink,true),helper=Label("",11.5,Muted),emptyHint=Label("",12,Muted);
    readonly Button play,scale,pick;
    readonly List<Button> tabs=[];
    readonly StackPanel parameters=new();
    readonly ScrollViewer view;
    readonly DockPanel head,info;
    readonly UniformGrid tabRow,footer;
    readonly Dictionary<VocalControl,TextBox> fields=[];
    bool compact;
    internal readonly PitchEditor Chart;
    internal Note? CurrentNote {get;private set;}
    internal VoiceCurve DisplayCurve {get;private set;}
    MusicItem? owner;
    Note? draft;
    Note[] targets=[];
    int tab;
    bool building;
    string hint="";
    internal TuningPanel(Studio studio)
    {
        s=studio;Background=B(Bg);
        view=this.Put(new ScrollViewer{Content=editor,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        this.Put(none);
        none.Put(Glyph("\uE9D9",25,Pink)).HorizontalAlignment=HorizontalAlignment.Center;
        none.Put(Label("歌声の音符を選択",15,Ink,true)).Margin=new(0,10,0,4);
        none.Children.OfType<TextBlock>().Last().HorizontalAlignment=HorizontalAlignment.Center;
        none.Put(emptyHint).TextAlignment=TextAlignment.Center;emptyHint.TextWrapping=TextWrapping.Wrap;
        pick=none.Put(Btn("音符を選ぶ",s.PickTuningNote,null,172,26,"#3D5256"));
        pick.Margin=new(0,9,0,0);
        head=editor.Put(new DockPanel{Height=31});
        head.Put(UI.Icon("\uE76B",()=>s.NavigateLyric(-1),"前の音符へ",23,12));
        play=head.Put(Btn("試聴",TogglePlay,s.Hint("選択した歌声だけを試聴・停止","voiceSolo")+"\n"+s.Hint("右クリックで手動調声を外して比較","voiceCompare"),68,23,"#30564F"),Dock.Right);
        play.MouseRightButtonUp+=(_,e)=>{s.CompareVoiceSelection();e.Handled=true;};
        head.Put(UI.Icon("\uE76C",()=>s.NavigateLyric(1),"次の音符へ",23,12),Dock.Right,3);
        var words=head.Put(Btn(title,()=>{if(CurrentNote is {} n)s.EditLyric(n);},"歌詞を変更",double.NaN,24,Field));
        words.HorizontalContentAlignment=HorizontalAlignment.Left;words.Padding=new(6,0,3,0);
        info=editor.Put(new DockPanel{Height=22});
        scale=info.Put(UI.Drop("",ScaleMenu,"縦の表示範囲　｜　Ctrl + ホイールで拡大・縮小"),Dock.Right);
        scale.Width=73;scale.Height=21;scale.Padding=new(2);scale.FontSize=11.5;
        info.Put(helper);helper.ToolTip="クリックで点を追加、ドラッグで移動、右クリックで削除。Ctrl で 10 cent 刻み。Esc で取り消し。";
        Chart=editor.Put(new PitchEditor(this){Height=110,Margin=new(0,1,0,4),SnapsToDevicePixels=true});
        System.Windows.Automation.AutomationProperties.SetName(Chart,"ピッチカーブ");
        tabRow=editor.Put(new UniformGrid{Rows=1,Columns=3,Height=25});
        foreach(var text in new[]{"音程","ビブラート","発音・強さ"}){
            int i=tabs.Count;
            var button=tabRow.Put(Btn(text,()=>SelectTab(i),null,double.NaN,24,Header),margin:1);
            button.FontSize=12;button.Padding=new(1,0,1,0);tabs.Add(button);
        }
        editor.Put(parameters);parameters.Margin=new(1,3,1,3);
        footer=editor.Put(new UniformGrid{Rows=1,Columns=3,Height=25});
        var presets=footer.Put(UI.Drop("歌い方 ▾",PresetMenu,"よく使う歌い方を選択範囲に適用"),margin:1);
        presets.Height=23;presets.Background=B("#4A3947");
        footer.Put(Btn("線を戻す",()=>ApplyPitch(null),"手描きの制御点だけを削除します",double.NaN,23,Edge),margin:1);
        footer.Put(Btn("初期化",()=>s.TuneSelected(n=>n.ClearTuning()),"歌詞と強さを残し、手動のピッチ調整をすべて戻します",double.NaN,23,Edge),margin:1);
        foreach(var b in footer.Children.OfType<Button>()){b.FontSize=11.8;b.Padding=new(1,0,1,0);}
        SizeChanged+=(_,_)=>SizeChart();
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Refresh();else CancelGesture();};
        SelectTab(0);
    }
    void TogglePlay()
    {
        if(s.Audio.PreviewSound==Synth.PhrasePreview)s.StopVoiceAudition();
        else s.PlayVoiceSelection();
    }
    void SizeChart()
    {
        view.HorizontalScrollBarVisibility=ActualWidth<229?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
        bool small=ActualHeight<292;
        if(small!=compact){
            compact=small;
            head.Height=small?25:31;info.Height=small?20:22;
            tabRow.Height=footer.Height=small?23:25;
            foreach(var b in tabs.Concat(footer.Children.OfType<Button>()))b.Height=small?22:23;
            parameters.Margin=small?new(1,1,1,1):new(1,3,1,3);
            Chart.Margin=small?new(0,1,0,1):new(0,1,0,4);
            foreach(FrameworkElement row in parameters.Children)row.Height=small?23:26;
        }
        Chart.Height=Math.Clamp(ActualHeight-(compact?171:200),80,540);
    }
    internal void SelectTab(int index)
    {
        tab=index;
        for(int i=0;i<tabs.Count;i++){
            var b=tabs[i];b.Background=B(i==tab?"#574153":Header);
            b.Foreground=B(i==tab?"#FFD2E7":Muted);
            b.FontWeight=i==tab?FontWeights.SemiBold:FontWeights.Normal;
        }
        BuildParameters();
    }
    internal void Refresh()
    {
        if(!IsVisible||building)return;
        var next=s.SelectedVoices();
        Note? n=next.FirstOrDefault(s.Item.Notes.Contains)??next.FirstOrDefault();
        bool changed=CurrentNote!=n||!targets.SequenceEqual(next);
        if(changed)CancelGesture();
        CurrentNote=n;targets=next;owner=n==null?null:s.NoteOwner(n);
        none.Visibility=n==null?Visibility.Visible:Visibility.Collapsed;
        editor.Visibility=n==null?Visibility.Collapsed:Visibility.Visible;
        if(n==null||owner==null){
            bool singing=s.Item.Vocal&&s.ClipSelection==null;
            emptyHint.Text=singing?"ピアノロールか UTAU エディターで\n調整したい音符を選んでください。":"UTAU の歌声アイテムを選んでください。";
            pick.Content=singing&&s.Item.Notes.Any(v=>!VoiceCurve.Rest(v))?"再生位置の近くを選択":"UTAU エディターを開く";
            return;
        }
        title.Text=$"{n.Lyric??"あ"}　{KeyName(n.Pitch)}　{(targets.Length>1?targets.Length+" 音を調整":s.Song.Position(n.Tick))}";
        title.ToolTip=$"{owner.Title}　・　{owner.SingerName}　｜　{n.Length} tick";
        hint=targets.Length>1?$"このカーブを {targets.Length} 音に適用":"左クリックで点を追加　右で削除";
        if(VoiceCurve.Rest(n))hint="休符です。上の歌詞を変更できます";
        Describe(null);
        if(draft==null){
            DisplayCurve=s.NoteCurve(owner,n);
            if(changed)Chart.Fit();
            UpdateScale();BuildParameters();
        }
        RefreshPreview(s.Audio.PreviewSound==Synth.PhrasePreview);
        Chart.InvalidateVisual();
    }
    internal void RefreshPreview(bool active)
    {
        if(!IsVisible)return;
        if(play.Tag is not bool shown||shown!=active){
            play.Tag=active;play.Content=Pair(active?"\uE71A":"\uE768",active?"停止":"試聴",active?Hot:Accent,11.5);
            play.Padding=new(2,0,2,0);
        }
        int t=s.Audio.PhraseTick;
        Chart.SeekMarker(active&&CurrentNote is {} n&&t>=n.Tick&&t<=n.End?(int)((t-n.Tick)*1000L/n.Length):-1);
    }
    internal void Refit(){if(IsVisible&&CurrentNote!=null){Chart.Fit();UpdateScale();}}
    void UpdateScale()=>scale.Content="±"+Chart.Scale+"  ▾";
    internal void ChangeScale(int value){Chart.SetScale(value);UpdateScale();}
    ContextMenu ScaleMenu()
    {
        var options=new List<(string,string,Action?)>{("自動で合わせる","",()=>{Chart.Fit();UpdateScale();})};
        foreach(int v in new[]{25,50,100,200,400,800,1200,2400})
            options.Add(("±"+v+" cent",v==Chart.Scale?"✓":"",()=>ChangeScale(v)));
        return MenuOf(options.ToArray());
    }
    internal void Describe(string? text)=>helper.Text=text??hint;
    void Preview(Action<Note> change)
    {
        if(CurrentNote==null||owner==null)return;
        draft=CurrentNote.Copy();change(draft);
        DisplayCurve=s.NoteCurve(owner,CurrentNote).WithNote(draft);
        Chart.InvalidateVisual();s.Roll.InvalidateVisual();s.VocalRoll.InvalidateVisual();
    }
    internal VoiceCurve Shown(Note n,VoiceCurve normal)=>draft!=null&&CurrentNote==n?DisplayCurve:normal;
    internal void DropDraft()
    {
        draft=null;
        if(CurrentNote!=null&&owner!=null)DisplayCurve=s.NoteCurve(owner,CurrentNote);
        Chart.InvalidateVisual();s.Roll.InvalidateVisual();s.VocalRoll.InvalidateVisual();
    }
    internal bool CancelGesture()
    {
        if(Chart.Dragging){
            Chart.End(true);if(Chart.IsMouseCaptured)Chart.ReleaseMouseCapture();return true;
        }
        if(draft==null)return false;
        DropDraft();BuildParameters();return true;
    }
    internal void PreviewPitch(PitchEnvelope path)=>Preview(n=>n.ApplyTuning(n.Tune with{Pitch=path}));
    internal void ApplyPitch(PitchEnvelope? path)
    {
        DropDraft();
        if(targets.All(n=>Equals(n.Tuning?.Pitch,path)))return;
        s.TuneSelected(n=>n.ApplyTuning(n.Tune with{Pitch=path}));
    }
    internal void Change(VocalSetting setting,int? value)
    {
        DropDraft();s.TuneSelected(n=>setting.Apply(n,value));
        if(value!=null&&CurrentNote!=null&&setting.Id is VocalControl.Pitch or VocalControl.Fall or VocalControl.Scoop or VocalControl.Depth){
            Chart.Fit();UpdateScale();
        }
    }
    internal void ApplyPreset(string kind)
    {
        s.TuneSelected(n=>{
            switch(kind){
                case "flat":
                    n.Slide=n.Vibrato=0;n.ApplyTuning(new(){NoScoop=true,Straight=true,Fall=0});break;
                case "scoop":
                    n.Slide=-110;n.ApplyTuning(n.Tune with{NoScoop=false,AttackMs=110});break;
                case "light":
                    n.Vibrato=22;n.ApplyTuning(n.Tune with{Straight=false,StartPercent=57,RateTenths=52});break;
                case "deep":
                    n.Vibrato=50;n.ApplyTuning(n.Tune with{Straight=false,StartPercent=38,RateTenths=56});break;
                case "fall":n.ApplyTuning(n.Tune with{Fall=-135});break;
                case "lift":n.ApplyTuning(n.Tune with{Fall=72});break;
            }
        });
        if(CurrentNote!=null){Chart.Fit();UpdateScale();}
    }
    Note? copiedTuning;
    internal void CopyTuning()
    {
        copiedTuning=CurrentNote?.Copy();
        if(copiedTuning!=null)s.Status("調声をコピーしました。「歌い方」から別の音符に貼り付けられます。");
    }
    internal void PasteTuning()
    {
        if(copiedTuning is not {} source)return;
        s.TuneSelected(n=>{
            n.Detune=source.Detune;n.Slide=source.Slide;n.Vibrato=source.Vibrato;n.Tuning=source.Tuning;
        });
        if(CurrentNote!=null){Chart.Fit();UpdateScale();}
    }
    ContextMenu PresetMenu()=>MenuOf(("まっすぐ","揺れを抑える",()=>ApplyPreset("flat")),
        ("下からしゃくる","−110 cent",()=>ApplyPreset("scoop")),
        ("浅いビブラート","22 cent",()=>ApplyPreset("light")),
        ("深いビブラート","50 cent",()=>ApplyPreset("deep")),
        ("語尾を下げる","−135 cent",()=>ApplyPreset("fall")),
        ("語尾を上げる","＋72 cent",()=>ApplyPreset("lift")),("-","",null),
        ("調声をコピー","音程・揺れ・カーブ",CopyTuning),
        ("調声を貼り付け","歌詞と強さを保持",copiedTuning==null?null:PasteTuning),
        ("カーブだけ貼り付け","",copiedTuning?.Tune.Pitch is {} pitch?()=>ApplyPitch(pitch):null),
        ("-","",null),("手動調声を外して比較試聴",s.ShortcutText("voiceCompare"),s.CompareVoiceSelection));
    void BuildParameters()
    {
        if(building||CurrentNote==null)return;
        building=true;
        try{
            fields.Clear();parameters.Children.Clear();
            foreach(var setting in VocalSetting.All.Skip(3*tab).Take(3))AddParameter(setting);
            if(tab==2){
                var row=parameters.Put(new DockPanel{Height=compact?23:26});
                row.Put(Label("原音",12,Muted)).Width=68;
                row.Put(Btn("歌声の原音を選択…",()=>{if(owner!=null&&s.Item!=owner)s.FocusRollItem(owner);s.PickAlias();},"歌詞に対応する原音を検索する",double.NaN,22,Edge));
            }
        }finally{building=false;}
    }
    void AddParameter(VocalSetting setting)
    {
        var row=parameters.Put(new DockPanel{Height=compact?23:26});
        var label=row.Put(Label(setting.Label,11.7,Ink));label.Width=tab==2?72:58;label.ToolTip=setting.Help;
        int current=setting.Value(CurrentNote!,DisplayCurve);
        bool auto=setting.Inherits(CurrentNote!);
        var reset=row.Put(UI.Icon("\uE777",()=>Change(setting,null),"この項目だけを初期化",21,11,auto?Accent:Muted),Dock.Right);
        var unit=row.Put(Label(setting.Unit,10.5,Muted),Dock.Right);unit.Width=24;unit.Margin=new(3,0,0,0);
        var number=row.Put(new TextBox{Height=22,Width=49,FontFamily=Mono,FontSize=12.5,Padding=new(3,0,4,0),
            TextAlignment=TextAlignment.Right,Text=setting.Display(current),Foreground=B(auto?Accent:Ink)},Dock.Right);
        System.Windows.Automation.AutomationProperties.SetName(number,setting.Label);
        string tip=setting.Help+"\n"+setting.Display(setting.Low)+" 〜 "+setting.Display(setting.High)+" "+setting.Unit+
            "\nEnter で確定、上下キーやホイールで微調整。右端の矢印で元に戻します。";
        if(auto)tip="自動設定の値です。\n"+tip;
        number.ToolTip=tip;number.GotKeyboardFocus+=(_,_)=>number.SelectAll();
        fields[setting.Id]=number;
        bool committing=false,dirty=false;
        number.TextChanged+=(_,_)=>dirty=true;
        void Confirm(){
            if(committing||building||!number.IsVisible||!dirty||number.Text==setting.Display(current)&&!auto&&targets.Length==1)return;
            if(setting.Parse(number.Text) is not int v){number.Text=setting.Display(current);dirty=false;s.Status("入力範囲　"+setting.Display(setting.Low)+" 〜 "+setting.Display(setting.High)+" "+setting.Unit);return;}
            committing=true;Change(setting,v);
        }
        number.LostKeyboardFocus+=(_,_)=>Confirm();
        void Step(int direction,bool keepFocus=false){
            int v=setting.Parse(number.Text)??current;
            v=Math.Clamp(v+direction*(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1),setting.Low,setting.High);
            number.Text=setting.Display(v);Confirm();
            if(keepFocus&&fields.TryGetValue(setting.Id,out var next)){next.Focus();next.SelectAll();}
        }
        number.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){Confirm();s.Focus();}
            else if(e.Key==Key.Escape){number.Text=setting.Display(current);dirty=false;s.Focus();}
            else if(e.Key is Key.Up or Key.Down)Step(e.Key==Key.Up?1:-1,true);
            else return;
            e.Handled=true;
        };
        number.PreviewMouseWheel+=(_,e)=>{Step(Math.Sign(e.Delta),number.IsKeyboardFocusWithin);e.Handled=true;};
        int extent=setting.Id switch{VocalControl.Pitch=>100,VocalControl.Scoop=>300,VocalControl.Fall=>200,_=>0};
        if(extent!=0)extent=Math.Max(extent,Math.Abs(current));
        var fader=row.Put(new Fader(extent==0?setting.Low:-extent,extent==0?setting.High:extent,current,Pink){Margin=new(0,0,6,0),ToolTip=tip});
        fader.Changed=v=>{number.Text=setting.Display(v);dirty=false;Preview(n=>setting.Apply(n,v));};
        fader.Done=()=>{if(draft!=null)Change(setting,fader.Value);};
        fader.MouseRightButtonDown+=(_,e)=>{Change(setting,null);e.Handled=true;};
    }
}
