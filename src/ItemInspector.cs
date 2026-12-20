namespace OtoRoom;

public partial class Studio
{
    readonly StackPanel noteInspector=new();
    Note? inspecting;
    internal void ChooseTrackColor()=>ShowMenu(Timeline,TrackPalette(),true);
    ContextMenu TrackPalette()
    {
        var t=Current;
        var menu=new ContextMenu();
        var colors=new UniformGrid{Columns=4,Margin=new(1,4,1,4)};
        for(int i=0;i<StageColors.Length;i++)
        {
            int n=i;
            var b=colors.Put(Btn(Label(StageColors[i]==t.Tint?"✓":"",16,Dark,true),()=>{
                menu.IsOpen=false;Edit(()=>{t.Color=n;t.CustomColor=null;});
            },StageColors[i],48,30,StageColors[i]),margin:1);
            b.Margin=new(1);
        }
        menu.Items.Add(new MenuItem{Header=colors,StaysOpenOnClick=true});
        var hex=new MenuItem{Header="色コードを指定…",InputGestureText=t.Tint};
        hex.Click+=(_,_)=>{
            if(Prompt("トラックの色　#RRGGBB",t.Tint,7)?.Trim().ToUpperInvariant() is not string value)return;
            var code="#"+value.TrimStart('#');
            if(Song.ValidColor(code))Edit(()=>t.CustomColor=code);
            else Status("色は # と 6 桁の 16 進数で入力してください。例　#37C9B7");
        };
        menu.Items.Add(hex);return menu;
    }
    void ItemNameBar()
    {
        var bar=properties.Put(new DockPanel{Height=27,Margin=new(0,1,0,2)});
        bool mute=ClipSelection?.Mute??Item.Mute;
        bar.Put(Btn("M",()=>Edit(()=>{if(ClipSelection is {} c)c.Mute=!c.Mute;else Item.Mute=!mute;}),
            "このアイテムをミュート",26,22,mute?"#945850":Edge),Dock.Right,2);
        bar.Put(UI.Icon("\uE70F",RenameItem,"アイテム名を変更",24,12,Muted),Dock.Right);
        bar.Put(Label("アイテム",11.5,Muted)).Width=56;
        var pick=bar.Put(UI.Drop("",ItemPicker,"同じトラックから選択"));pick.Background=B(Field);pick.Height=23;
        pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var body=new DockPanel();body.Put(Glyph("\uE70D",10,Muted),Dock.Right);
        body.Put(Label(ClipSelection?.Name??ItemLabel,12,Current.Tint,true));pick.Content=body;
    }
    static string PanLabel(int n)=>n==0?"中央":(n<0?"L ":"R ")+Math.Abs(n);
    void PanControl(int pan,Action<int> set,string title="左右")
        =>Parameter(properties,new(title,-100,100,0),pan,set,Current.Tint,PanLabel,source:(IMotion?)ClipSelection??Item,lane:"Pan");
    Button? itemLengthButton;
    MusicItem? lengthTarget;
    string ItemLengthText(MusicItem m)=>$"{Song.BarCount(m.From,m.End):0.##} 小節　{(m==Item?SequencerNotes?.Count:null)??m.Notes.Count} 音";
    void ItemProperties()
    {
        var m=Item;string tint=Current.Tint;
        var buttons=properties.Put(new UniformGrid{Columns=2,Height=26});
        buttons.Put(Btn(Position(m.From),()=>MoveItemTo(m),"開始位置　小節.拍.tick",double.NaN,22,Field),margin:1);
        int length=m.End-m.From;
        lengthTarget=m;
        itemLengthButton=buttons.Put(Btn(ItemLengthText(m),SetItemLength,
            Hint($"長さ {length} tick　｜　タイムラインの両端をドラッグして変更","itemLength"),double.NaN,22,Field),margin:1);
        if(m.Crop is {} crop)properties.Put(Btn($"トリミングを解除　（範囲外 {crop.Hidden.Count} 音）",RestoreItemEdges,
            "端を戻して切り取った音符と音の長さを復元",double.NaN,23,"#314953"),margin:1);
        TagEditor(properties,"タグ",m.Tags,v=>m.Tags=v);
        Parameter(properties,new("音量",0,200,100," %"),m.Gain,v=>m.Gain=v,tint,source:m,lane:"Gain");
        PanControl(m.Pan,v=>m.Pan=v);
        ItemMotion(m);
        var group=properties.Put(new UniformGrid{Columns=3,Height=27});
        group.Put(Btn("分割",SplitPart,Hint("再生位置で分割","split"),double.NaN,22,Edge),margin:1);
        group.Put(Btn("複製",()=>AddPart(m.Copy(),m.End),"直後に複製",double.NaN,22,Edge),margin:1).IsEnabled=m.Listed&&m.End+length<=Limit;
        group.Put(Btn("削除",RemovePart,"このアイテムだけを削除",double.NaN,22,Edge),margin:1);
    }
    void RefreshNoteInspector(bool force=false)
    {
        var n=Selected.Count==1?Selected.First():null;
        if(!force&&inspecting==n)return;
        inspecting=n;noteInspector.Children.Clear();if(n==null)return;
        Heading(noteInspector,"選択ノート　"+Position(n.Tick));
        if(EditingVocaloid&&Item.Notes.Contains(n)){
            var voice=noteInspector.Put(new DockPanel{Height=27});
            voice.Put(Btn("調声…",TuneVocaloid,"発音記号と歌い方を変更",67,22,"#315957"),Dock.Right);
            voice.Put(Label("歌詞",12)).Width=81;
            voice.Put(Btn(n.Lyric??"あ",()=>EditLyric(n),"ピアノロールで歌詞を編集",double.NaN,22,Field));
        }else if(Item.Vocal){
            var line=noteInspector.Put(new DockPanel{Height=27});
            line.Put(Btn("手動調声",OpenTuner,"ピッチカーブと歌い方を編集",74,22,"#58384F"),Dock.Right);
            line.Put(Label("歌詞",12)).Width=81;
            line.Put(Btn((n.Lyric??"あ")+(n.LongVowel?"　（長音）":""),()=>EditLyric(n),"歌詞を変更",double.NaN,22,Field));
            if(Singable(n)){
                var delivery=noteInspector.Put(new DockPanel{Height=26});
                delivery.Put(Label("選択調声",12)).Width=81;
                var local=n.Delivery;
                var d=delivery.Put(UI.Drop(local==null?"アイテムに従う  ▾":$"{local.Label}　声量 {local.Power}%  ▾",DeliveryMenu,local?.Hint??"この音符の歌い方を指定"));
                d.Height=22;d.Background=B(Field);
            }
        }
        else if(!Item.Drums){
            var lyricRow=noteInspector.Put(new DockPanel{Height=26});
            lyricRow.Put(Label("歌詞",12)).Width=81;
            lyricRow.Put(Btn(n.Lyric??"未入力",()=>{
                if(Prompt("歌詞付き MIDI の歌詞",n.Lyric??"",128)?.Trim() is {} text)Edit(()=>n.Lyric=text.Length>0?text:null);
            },"VOCALOID7 用の MIDI に含める歌詞を入力",double.NaN,22,Field));
        }
        Parameter(noteInspector,new(Current.Drums?"打楽器":"音程",0,127,60),n.Pitch,p=>n.Pitch=p,Current.Tint,p=>PianoRoll.NoteLabel(p,Item));
        Parameter(noteInspector,new("ベロシティ",1,127,DefaultVel),n.Velocity,v=>n.Velocity=v,Current.Tint);
        var row=noteInspector.Put(new DockPanel{Height=25});
        row.Put(Label("長さ",12)).Width=81;
        row.Put(Btn(n.Length+" tick",()=>{
            if(Number("ノートの長さ（tick）",n.Length,1,Limit-n.Tick) is int length)Edit(()=>n.Length=length);
        },"長さを指定",double.NaN,21,Field));
    }
    void MoveItemTo(MusicItem part)
    {
        if(AskTime(part.From,part.End-part.From) is not int at)return;
        MovePart(Index,at);Seek(at);
    }
    int? AskTime(int start,int size,int frames=0)
    {
        var text=Prompt("開始位置（小節.拍.tick）",Position(start),20);
        if(text==null)return null;
        var p=text.Split('.',StringSplitOptions.TrimEntries);
        if(p.Length==3&&int.TryParse(p[0],out int bar)&&bar is >=1 and <=MaxBars&&
            int.TryParse(p[1],out int beat)&&int.TryParse(p[2],out int tick)){
            var measure=Song.Clock.Bar(bar-1);
            if(beat>=1&&beat<=measure.Numerator&&tick>=0&&tick<measure.Pulse){
                int at=measure.Start+(beat-1)*measure.Pulse+tick;
                if(at<measure.End&&at+size<=Limit&&(frames==0||Song.Clock.ClipEnd(at,frames)<=Limit))return at;
            }
        }
        Status("開始位置を確認してください。例　001.1.00");return null;
    }
}
