namespace OtoRoom;

public partial class Studio
{
    void Heading(StackPanel body,string label)
    {
        var row=body.Put(new DockPanel{Height=22});
        row.Put(Label(label,11.5,Muted,true)).Margin=new(0,0,8,0);
        row.Put(new Border{Background=B("#4C4F52"),Height=1});
    }
    void Parameter(StackPanel panel,Knob knob,int value,Action<int> update,string tint,Func<int,string>? format=null,string? explanation=null,Effect? effect=null,IMotion? source=null,string? lane=null)
    {
        format??=knob.Display;
        if(effect!=null){source=effect;lane=EffectKey(effect,knob);}
        var motion=MotionControl.For(this,source,lane,knob);
        int current=motion?.Reading??value;
        var row=panel.Put(new DockPanel{Height=26});
        if(effect==null){var label=row.Put(Label(knob.Name,12,Ink));label.Width=81;label.ToolTip=knob.Name;}
        else row.Put(MotionLabel(effect,EffectKey(effect,knob),knob.Name,true)).Width=95;
        void Adjust(){if(motion!=null)motion.Number();else EditParameter(knob,value,update,explanation);}
        var number=row.Put(Btn(format(current),Adjust,
            "クリックで調整パネル　｜　ホイールで微調整　｜　右クリックで初期値",75,21,Field),Dock.Right);
        number.FontSize=11.8;
        number.PreviewMouseWheel+=(_,e)=>{
            e.Handled=true;
            int prior=motion?.Reading??value;
            int next=Math.Clamp(prior+Math.Sign(e.Delta)*(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1),knob.Low,knob.High);
            if(prior!=next){if(motion!=null)motion.Apply(next);else Edit(()=>update(next),knob.Name+" を調整");}
        };
        var slider=row.Put(new Fader(knob.Low,knob.High,current,motion?.Tint??tint){Margin=new(0,0,6,0)});
        bool edited=false;
        slider.Begin=()=>edited=false;
        slider.Changed=n=>{
            if(!edited){if(motion!=null&&!motion.Begin())return;Checkpoint(knob.Name+" を調整");edited=true;}
            number.Content=format(n);
            if(motion!=null){motion.Write(n);return;}
            update(n);
            if(effect!=null)Audio.UpdateEffect(Song,effect);else Audio.SetSong(Song);
        };
        slider.Done=()=>{if(edited){edited=false;motion?.Done();Commit();}};
        void Reset(object sender,MouseButtonEventArgs e)
        {
            e.Handled=true;
            if(motion!=null)motion.Apply(knob.Initial);else if(value!=knob.Initial)Edit(()=>update(knob.Initial));
        }
        number.MouseRightButtonDown+=Reset;slider.MouseRightButtonDown+=Reset;
        slider.ToolTip=knob.Display(knob.Low)+" 〜 "+knob.Display(knob.High)+"　｜　右クリックで初期値";
        motion?.Follow(slider,number,n=>{slider.Value=n;slider.InvalidateVisual();},format);
    }
    void TagEditor(StackPanel panel,string label,string text,Action<string> change)
    {
        var row=panel.Put(new DockPanel{Height=26});
        row.Put(Label(label,12,Muted)).Width=56;
        string display=string.Join("  ",Tags(text).Select(s=>"#"+s));
        var edit=row.Put(Btn(Label(display==""?"＋ タグを付ける":display,11.5,display==""?Muted:"#98CEC8"),()=>{
            var result=Prompt("タグ（空白またはカンマで区切る）",text,100);
            if(result!=null)Edit(()=>change(string.Join(" ",Tags(result))));
        },"クリックしてタグを編集　"+display,double.NaN,22,Field));
        edit.HorizontalContentAlignment=HorizontalAlignment.Stretch;
    }
    void Inspector()
    {
        var t=Current;properties.Children.Clear();
        var head=properties.Put(new DockPanel{Height=28});
        var color=head.Put(UI.Drop("",TrackPalette,"トラックカラー　"+t.Tint));
        color.Width=24;color.Height=18;color.Background=B(t.Tint);
        head.Put(UI.Drop("•••",TrackMenu),Dock.Right);
        head.Put(UI.Icon("\uE70F",Rename,Hint("名前を変更","rename"),25,13,Muted),Dock.Right);
        var name=head.Put(Btn(Label($"{Index+1:00}    {t.Name}",13.5,Ink,true),Rename,Hint("名前を変更","rename")));
        name.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        ItemNameBar();properties.Put(noteInspector);RefreshNoteInspector(true);
        if(ClipSelection is AudioClip selected)
        {
            var file=properties.Put(new DockPanel{Height=26});
            file.Put(UI.Icon("\uE8BB",()=>SelectAudio(null),"トラックの設定に戻る",26,12),Dock.Right);
            file.Put(UI.Icon("\uE768",()=>PreviewAudio(selected),"音声を試聴",26,12,Accent),Dock.Right);
            file.Put(Label(selected.Source.Type+"　"+selected.Source.OriginalRate+" Hz　"+selected.Source.Channels+" ch　"+selected.Seconds.ToString("0.00")+" 秒",12,t.Tint,true)).ToolTip=selected.Name;
            var span=properties.Put(new DockPanel{Height=26});
            span.Put(Label("長さ",12,Muted)).Width=81;
            span.Put(Btn($"{selected.Seconds:0.000} 秒　・　{selected.Frames:N0} フレーム",SetItemLength,
                Hint("元の音源の範囲で長さを指定","itemLength"),double.NaN,22,Field));
            var direction=properties.Put(Row());direction.Height=30;
            direction.Put(ToolsUI.Check("逆再生",selected.Reverse,_=>ToggleReverse(),Hint("選択した音声を逆向きに再生","clipReverse")),margin:4);
            direction.Put(Btn("ボーカルのピッチ補正…",OpenPitch,Hint("ピアノロールで音程を解析・補正","clipPitch"),156,24,Edge),margin:4);
            TagEditor(properties,"タグ",selected.Tags,v=>selected.Tags=v);
            Parameter(properties,new("素材の音量",0,200,100," %"),selected.Gain,v=>selected.Gain=v,t.Tint,source:selected,lane:"Gain");
            PressureRow(selected.VoicePressure,n=>selected.VoicePressure=n,t.Tint);
            PanControl(selected.Pan,v=>selected.Pan=v);
            ItemMotion(selected);
            Parameter(properties,new("フェードイン",0,10000,0," ms"),selected.FadeIn,v=>selected.SetFade(true,v),t.Tint);
            Parameter(properties,new("フェードアウト",0,10000,0," ms"),selected.FadeOut,v=>selected.SetFade(false,v),t.Tint);
            var actions=properties.Put(Row());
            actions.Put(Btn(Position(selected.Tick),MoveAudioTo,"小節・拍・tick を指定",79,22,Edge),margin:2);
            actions.Put(Btn("分割",SplitAudio,"再生位置で分割",48,22,Edge),margin:2);
            actions.Put(Btn("複製",()=>Paste(true),"直後に複製",48,22,Edge),margin:2);
            actions.Put(Btn("削除",DeleteNotes,"このクリップを削除",48,22,Edge),margin:2);
        }
        else
        {
            var row=properties.Put(new DockPanel{Height=32});
            row.Put(Label("音源",12,Muted)).Width=56;
            if(Item.Generator==null&&!Item.Vocal)row.Put(UI.Icon("\uE768",()=>{if(CanDesign&&Item.Tone!=null)HearDesign();else PreviewPhrase(t.Sound);},"選択中のアイテムの音色を試聴",29,13,t.Tint),Dock.Right);
            var pick=row.Put(UI.Drop("",QuickSounds,"分類から直接選択"));pick.Height=25;pick.Background=B(Field);
            pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var titleBox=new DockPanel();titleBox.Put(Glyph("\uE70D",11),Dock.Right);
            titleBox.Put(Label("選択",11,Muted),Dock.Right,6);
            titleBox.Put(Label(Item.Instrument,13,Ink,true));pick.Content=titleBox;
            var desc=properties.Put(new DockPanel{Height=19});
            desc.Put(Label("分類",11,Muted)).Width=56;
            var instrument=Instruments.All[t.Sound];
            string family=instrument.Role==""?instrument.Category:instrument.Category+" / "+instrument.Role;
            string details=Item.Generator!=null?"VST3 インストゥルメント":Item.Vocal?"UTAU 歌声アイテム":family+"   "+string.Join("  ",Tags(Library.Labels.GetValueOrDefault("i."+t.Sound,"")+" "+instrument.Keywords).Take(4).Select(tag=>"#"+tag));
            if(Item is {Vocal:false,Generator:null,Tone.Plugin:{} origin})details="プラグイン　"+origin.Key+"　/　"+instrument.Name;
            desc.Put(Label(details,11,Muted)).ToolTip=Item.Generator==null&&!Item.Vocal&&instrument.Detail!=""?instrument.Detail+"\n"+details:details;
            if(Item.Generator is {} vst){
                if(Vocaloid7.IsEditor(vst))VocaloidProperties(vst);else AddVstEditorButton(properties,vst);
            }
            if(Item.Vocal){
                var vocal=properties.Put(new UniformGrid{Columns=2,Height=28});
                vocal.Put(UI.Drop("歌声音源 ▾",SingerMenu),margin:1);
                vocal.Put(Btn("UTAU で編集",()=>Workspace.Activate("utau"),null,double.NaN,24,Edge),margin:1);
                var tuning=properties.Put(new DockPanel{Height=26});
                tuning.Put(Label("自動調声",12,Muted)).Width=81;
                tuning.Put(Btn("手動調声",OpenTuner,"音符単位の歌い方を調整",74,22,"#58384F"),Dock.Right,2);
                string value=StyleName(Item.VoiceStyle)+(Item.VoiceStyle==VoiceStyle.Manual?"":$"　{Item.Expression??100}%");
                var menu=tuning.Put(UI.Drop(value+"  ▾",VoiceStyleMenu,"歌声の自動調声と試聴"));
                menu.Background=B(Field);menu.Height=22;
                var singer=Item;PressureRow(singer.VoicePressure,n=>singer.VoicePressure=n,t.Tint);
            }
            ItemProperties();
        }
        Heading(properties,$"トラック　{Index+1:00}　{t.Items.Count(m=>m.Listed)+t.Clips.Count} アイテム");
        var options=properties.Put(new DockPanel{Height=27});
        options.Put(Btn("ミュート",()=>Toggle(Index,false),null,63,22,t.Mute?"#945850":Edge),Dock.Right,2);
        options.Put(Btn("ソロ",()=>Toggle(Index,true),null,52,22,t.Solo?"#82642E":Edge),Dock.Right,2);
        var tint=options.Put(UI.Drop("■　"+t.Tint+"  ▾",TrackPalette,"トラックの色を選択"));tint.Foreground=B(t.Tint);tint.Background=B(Field);tint.Height=22;
        TagEditor(properties,"タグ",t.Tags,v=>t.Tags=v);
        Parameter(properties,new("音量",0,100,75," %"),t.Volume,v=>t.Volume=v,t.Tint);
        Parameter(properties,new("パン",-100,100,0),t.Pan,v=>t.Pan=v,t.Tint,v=>v==0?"中央":(v<0?"L ":"R ")+Math.Abs(v));
        var commands=properties.Put(new UniformGrid{Columns=2,Margin=new(0,5,0,1)});
        if(CanDesign)commands.Put(Btn("シンセ編集",()=>Workspace.Activate("synth"),Hint("音色を調整","synth"),double.NaN,24,"#305954"),margin:2);
        commands.Put(Btn("音源一覧・試聴…",OpenSounds,Hint("試聴して選ぶ","sounds"),double.NaN,24,Edge),margin:2);
        commands.Put(Btn("エフェクトを追加…",BrowseEffects,Hint("エフェクトの一覧","fx"),double.NaN,24,Edge),margin:2);
    }
    public void MoveEffect(int from,int to)
    {
        var list=Chain;
        if(from==to || from<0||from>=list.Count||to<0||to>=list.Count)return;
        Edit(()=>{var effect=list[from];list.RemoveAt(from);list.Insert(to,effect);});
    }
    ContextMenu EffectOptions(Effect fx,int i)
    {
        var list=Chain;
        return MenuOf(("上へ移動","",i==0?null:()=>MoveEffect(i,i-1)),("下へ移動","",i+1==list.Count?null:()=>MoveEffect(i,i+1)),
            ("複製","",list.Count>=32?null:()=>Edit(()=>list.Insert(i+1,fx.Copy()))),
            ("パラメーターを初期化","",()=>ResetEffect(fx)),
            ("タグを編集…","",()=>{var result=Prompt(fx.Info.Name+" のタグ",fx.Labels,100);if(result!=null)Edit(()=>fx.Labels=string.Join(" ",Tags(result)));}),
            ("削除","",()=>Edit(()=>list.RemoveAt(i))));
    }
    ContextMenu PresetMenu()
    {
        var menu=new ContextMenu();
        void Add(string name,string detail,Action? action)
        {
            var item=new MenuItem{Header=name,InputGestureText=detail,IsEnabled=action!=null};
            item.Click+=(_,_)=>action?.Invoke();menu.Items.Add(item);
        }
        Add("チェーンを保存…","",Chain.Count>0?()=>OpenShelf(PresetKind.Chain,true):null);
        Add("マイプリセットから読込…","",()=>OpenShelf(PresetKind.Chain));
        menu.Items.Add(new Separator());
        void Factory(string name,params Effect[] effects)=>Add(name,effects.Length+" 件",()=>AppendEffects(effects));
        Factory("ボーカルを整える",new Effect{Kind="high",A=95,B=7,Mix=100},OtoRoom.Effect.Create("comp"),OtoRoom.Effect.Create("room",17));
        Factory("古いラジオ",OtoRoom.Effect.Create("band"),OtoRoom.Effect.Create("drive",37),OtoRoom.Effect.Create("crush",35));
        Factory("広がるピアノ",OtoRoom.Effect.Create("chorus",22),OtoRoom.Effect.Create("hall",36),OtoRoom.Effect.Create("ping",14));
        Factory("太い低音",OtoRoom.Effect.Create("bass"),OtoRoom.Effect.Create("drive",20),OtoRoom.Effect.Create("limit"));
        Factory("水中",new Effect{Kind="low",A=650,B=14,Mix=100},OtoRoom.Effect.Create("vibrato",42),OtoRoom.Effect.Create("delay",25));
        menu.Items.Add(new Separator{Opacity=.25});
        foreach(var (name,set) in Library.Presets)
            Add(name,set.Count+" 件",()=>AppendEffects(set));
        Add("従来のセットとして保存…","",Chain.Count==0?null:()=>{
            string? name=Prompt("エフェクトセット名","マイセット "+(Library.Presets.Count+1),32)?.Trim();
            if(string.IsNullOrWhiteSpace(name))return;
            if(Library.Presets.ContainsKey(name)&&MessageBox.Show(this,"同じ名前のセットを上書きしますか？","エフェクト",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
            FlushVst();Library.Presets[name]=Chain.Select(f=>f.Copy()).ToList();SaveLibrary();
        });
        if(Library.Presets.Count!=0)
        {
            var delete=new MenuItem{Header="保存したセットを削除",InputGestureText="▶"};
            foreach(var name in Library.Presets.Keys)
            {
                var item=new MenuItem{Header=name};
                item.Click+=(_,_)=>{
                    if(MessageBox.Show(this,"「"+name+"」を削除しますか？","エフェクト",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                    Library.Presets.Remove(name);SaveLibrary();
                };
                delete.Items.Add(item);
            }
            menu.Items.Add(delete);
        }
        Add("すべて無効にする","",Chain.Count==0?null:()=>Edit(()=>Chain.ForEach(f=>f.Enabled=false)));
        Add("すべて有効にする","",Chain.Count==0?null:()=>Edit(()=>Chain.ForEach(f=>f.Enabled=true)));
        return menu;
    }
    public void AppendEffects(IReadOnlyList<Effect> effects)
    {
        if(Chain.Count+effects.Count>32){Status("エフェクトは各リスト 32 個までです。");return;}
        Edit(()=>Chain.AddRange(effects.Select(f=>f.Copy())));
        Dispatcher.BeginInvoke(()=>fxScroll.ScrollToEnd());
    }
    void EffectRack(bool refreshPanel=true)
    {
        RefreshVstPanel();if(refreshPanel)RefreshEffectPanel();
        fxRows.Children.Clear();var list=Chain;
        fxName.Text=OnClip?FxTarget:$"{Index+1:00}   {FxTarget}";fxName.Foreground=B(Current.Tint);
        fxName.ToolTip="選択中のアイテムに適用　"+FxTarget;
        fxCount.Text=list.Count+" 件";
        if(list.Count==0)
        {
            var invite=fxRows.Put(Btn(Pair("\uE710","エフェクトを追加",Ink),BrowseEffects,Hint("エフェクトの一覧","fx"),double.NaN,33,Edge));
            invite.Margin=new(8,9,8,4);
            fxRows.Put(Label("上から順番に音声に適用されます",12,Muted),margin:10);
        }
        for(int k=0;k<list.Count;k++)
        {
            int i=k;
            var fx=list[i];var info=fx.Info;
            var unit=fxRows.Put(new StackPanel{Background=B("#2D2F32"),Margin=new(4,4,4,0),AllowDrop=true});
            var head=unit.Put(new DockPanel{Height=27,Background=B(SelectedEffect==fx?"#38504F":"#3A3C40")});
            head.Put(UI.Icon(fx.Folded?"\uE76C":"\uE70D",()=>{fx.Folded=!fx.Folded;EffectRack();},"折りたたみ / 展開",23,10,Muted));
            head.Put(UI.Icon(fx.Enabled?"\uE73A":"\uE739",()=>Edit(()=>fx.Enabled=!fx.Enabled),"有効 / 無効",24,14,fx.Enabled?Accent:Muted));
            head.Put(UI.Icon("\uE8BB",()=>Edit(()=>list.RemoveAt(i)),"削除",23,10,Muted),Dock.Right);
            var menu=head.Put(UI.Drop("•••",()=>EffectOptions(fx,i),"複製・初期化・タグを編集"),Dock.Right);menu.Padding=new(3,0,3,0);menu.Height=25;
            head.Put(UI.Icon("\uE74B",()=>MoveEffect(i,i+1),"下へ移動",23,11,Muted),Dock.Right).IsEnabled=i+1<list.Count;
            head.Put(UI.Icon("\uE74A",()=>MoveEffect(i,i-1),"上へ移動",23,11,Muted),Dock.Right).IsEnabled=i>0;
            head.Put(UI.Icon("\uE9D9",()=>ChooseEffect(fx),"エフェクトパネルを開く",24,14,SelectedEffect==fx?Accent:Muted),Dock.Right);
            var grip=head.Put(Label(info.Name,12.5,fx.Enabled?Ink:Muted,true),margin:4);
            grip.Cursor=Cursors.Hand;grip.ToolTip=info.Description+"　｜　クリックでパネルを開く、ドラッグで順序変更";
            const string move="OtoRoom.Rack";
            Point? start=null;
            grip.MouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(grip);grip.CaptureMouse();};
            grip.MouseLeftButtonUp+=(_,_)=>{bool activate=start!=null;grip.ReleaseMouseCapture();start=null;if(activate)ChooseEffect(fx);};
            grip.MouseMove+=(_,e)=>{
                if(start==null||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(grip)-start.Value).Length<5)return;
                grip.ReleaseMouseCapture();start=null;DragDrop.DoDragDrop(grip,new DataObject(move,i.ToString()),DragDropEffects.Move);
            };
            unit.DragOver+=(_,e)=>{if(e.Data.GetDataPresent(move)){head.Background=B("#426662");e.Effects=DragDropEffects.Move;e.Handled=true;}};
            unit.DragLeave+=(_,_)=>head.Background=B("#3A3C40");
            unit.Drop+=(_,e)=>{
                head.Background=B("#3A3C40");
                if(e.Data.GetData(move) is string index&&int.TryParse(index,out int old)){e.Handled=true;MoveEffect(old,i);}
            };
            if(fx.Folded)continue;
            var details=unit.Put(new StackPanel{Margin=new(9,1,8,4),Opacity=fx.Enabled?1:.58});
            var description=details.Put(Label(info.Description,11.7,Ink));description.TextWrapping=TextWrapping.Wrap;description.Margin=new(0,3,0,0);
            string tags=string.Join("  ",Tags(fx.Labels+" "+Library.Labels.GetValueOrDefault("f."+info.Key,"")+" "+info.Category+" "+info.Tags).Select(t=>"#"+t));
            var tag=details.Put(Label(tags,10.5,"#A1C5C1"));tag.Height=18;tag.ToolTip=info.Description+"\n"+tags;
            if(fx.External!=null)AddVstEditorButton(details,fx);
            else Parameter(details,info.A,fx.A,v=>fx.A=v,Accent,explanation:info.Description,effect:fx);
            if(info.B is Knob b)Parameter(details,b,fx.B,v=>fx.B=v,Accent,explanation:info.Description,effect:fx);
            Parameter(details,new("適用量",0,100,info.Mix," %"),fx.Mix,v=>fx.Mix=v,Accent,explanation:"0 % で元の音、100 % で処理後の音になります。",effect:fx);
        }
    }
}
