using System.Text;
using static System.Math;
namespace OtoRoom;

internal sealed partial class DeliveryEditor
{
    internal sealed class Amount:DockPanel
    {
        readonly Fader bar;
        readonly TextBox number;
        bool setting;
        internal bool Valid {get;private set;}=true;
        internal Action? Edited;
        internal int Value=>bar.Value;
        internal Amount(string label,int minimum,int value,string tip)
        {
            Height=31;ToolTip=tip;
            this.Put(Label(label,12)).Width=109;
            this.Put(Label(" %",12,Muted),Dock.Right).Width=20;
            number=this.Put(new TextBox{Text=value.ToString(),Width=68,Height=24,MaxLength=3,Padding=new(3,0,3,0),
                HorizontalContentAlignment=HorizontalAlignment.Right,VerticalContentAlignment=VerticalAlignment.Center},Dock.Right);
            bar=this.Put(new Fader(minimum,150,value,Accent){Margin=new(0,0,12,0)});
            bar.Changed=v=>{Set(v);Edited?.Invoke();};
            number.TextChanged+=(_,_)=>{
                if(setting)return;
                Valid=int.TryParse(number.Text.Normalize(NormalizationForm.FormKC),out int n)&&n>=minimum&&n<=150;
                if(Valid){bar.Value=n;bar.InvalidateVisual();}
                number.Foreground=B(Valid?Ink:Hot);Edited?.Invoke();
            };
            number.GotKeyboardFocus+=(_,_)=>number.SelectAll();
            PreviewMouseWheel+=(_,e)=>{
                Set(Clamp(Value+Sign(e.Delta),minimum,150));Edited?.Invoke();e.Handled=true;
            };
        }
        internal void Set(int value)
        {
            setting=true;bar.Value=value;bar.InvalidateVisual();
            number.Text=value.ToString();number.Foreground=B(Ink);Valid=true;setting=false;
        }
    }
    readonly Studio studio;
    readonly bool testing,multiple;
    readonly Note[] targets;
    readonly Button after,stop,clear,undo;
    readonly TextBlock info=Label("",12,Muted);
    readonly CheckBox withContext,shorten;
    readonly (VocalDelivery? Direction,Button Button)[] choices;
    readonly DynamicsLane lane;
    internal readonly Amount Expression,First,Last;
    readonly HashSet<Note> vowels;
    readonly List<(bool? Value,Button Button)> readingKeys=[];
    bool? joinVowels;
    internal bool Pronounce(Note n)=>joinVowels switch{false=>false,true=>n.LongVowel||vowels.Contains(n),_=>n.LongVowel};
    void ChooseReading(bool? hold)
    {
        joinVowels=hold;
        if(hold.HasValue)withContext.IsChecked=true;
        foreach(var (value,button) in readingKeys){
            button.Background=B(value==hold?"#275655":Edge);
            ((TextBlock)button.Content).Foreground=B(value==hold?Accent:Ink);
        }
        Sync();
    }
    bool powerEdited;
    VocalDelivery? selected;
    internal Action<bool>? CanApply;
    internal bool Valid=>First.Valid&&Last.Valid&&Expression.Valid;
    internal Dictionary<Note,VocalDelivery?> Plan {get;private set;}=[];
    internal DeliveryEditor(Studio owner,Note[] notes,bool silent)
    {
        studio=owner;targets=notes;testing=silent;
        multiple=notes[0].Tick!=notes[^1].Tick;
        var header=this.Put(new DockPanel{Height=24});
        header.Put(Label($"{notes.Length} 音",13,Accent,true)).Width=82;
        header.Put(Label(owner.Song.Position(notes[0].Tick)+"   –   "+owner.Song.Position(notes.Max(n=>n.End)),12,Muted),Dock.Right);
        header.Put(Label("選択した歌声",13,Ink,true));
        var styles=this.Put(new UniformGrid{Columns=6,Rows=2,Height=62,Margin=new(0,6,0,1)});
        choices=new VocalDelivery?[]{null,VocalDelivery.Soft,VocalDelivery.Natural,VocalDelivery.Strong,VocalDelivery.Whisper,VocalDelivery.Emotional,VocalDelivery.Sad,VocalDelivery.Happy,VocalDelivery.Wistful,VocalDelivery.Angry,VocalDelivery.Straight}
            .Select(d=>(d,styles.Put(Btn(Label(d?.Label??"元の歌い方",12,Ink,true),()=>Choose(d),
                d?.Description??"元の歌い方と自動調声の強さを保ちます。",double.NaN,30,Edge),margin:1))).ToArray();
        var guide=this.Put(new DockPanel{Height=28,Margin=new(1,3,1,0)});
        var readout=guide.Put(Label("",12,Accent,true),Dock.Right,3);
        readout.MaxWidth=244;
        guide.Put(Label("声量　　棒 変更後　／　白線 変更前",11.5,Muted));
        lane=this.Put(new DynamicsLane(notes){Height=124,Margin=new(1,0,1,3)});
        lane.Hint=t=>readout.Text=t;
        lane.Edited=Sync;
        var row=this.Put(new DockPanel{Height=30});
        row.Put(Btn("だんだん弱く",()=>Power(125,75),null,96,24,Edge),Dock.Right,2).IsEnabled=multiple;
        row.Put(Btn("だんだん強く",()=>Power(75,125),null,96,24,Edge),Dock.Right,2).IsEnabled=multiple;
        row.Put(Btn("一定",HoldPower,"先頭と同じ声量にそろえる",50,24,Edge),Dock.Right,2).IsEnabled=multiple;
        undo=row.Put(Btn("↶  戻す",lane.Undo,"最後の手描きを戻す　グラフ上で Ctrl+Z",70,24,Edge),Dock.Left,1);
        clear=row.Put(Btn("手描きを解除",lane.Clear,"手描きを消して、下の声量設定に戻します。",105,24,Edge),Dock.Left,2);
        row.Put(Label("",11.5,Muted));
        int current=notes[0].Delivery?.Power??100;
        Expression=this.Put(new Amount("自動調声の強さ",0,100,"0～150%　スライダーか数値で調整"));
        First=this.Put(new Amount(multiple?"先頭の声量":"声量",20,current,"20～150%　歌い出しの声量を調整"));
        Last=this.Put(new Amount("末尾の声量",20,notes[^1].Delivery?.Power??100,"20～150%　最後まで時間に沿って強弱を変えます。"));
        if(!multiple)Last.Visibility=Visibility.Collapsed;
        First.Edited=Last.Edited=()=>{powerEdited=true;Sync();};Expression.Edited=Sync;
        vowels=owner.VowelCandidates(out string example);
        if(vowels.Count>0||notes.Any(n=>n.LongVowel)){
            var reading=this.Put(new DockPanel{Height=30,Margin=new(0,4,0,0)});
            reading.Put(Label($"長音の発音　{vowels.Count} 音",12)).Width=142;
            var buttons=reading.Put(new UniformGrid{Columns=3});
            void Option(bool? value,string name,string hint){
                var b=buttons.Put(Btn(Label(name,12,Ink,true),()=>ChooseReading(value),hint,double.NaN,26,Edge),margin:1);
                readingKeys.Add((value,b));
            }
            Option(null,"元のまま","現在の発音を保ちます。");
            Option(true,example.Length<=8?"つなぐ　"+example:"つなぐ","同じ母音や「おう」「えい」を歌うときに、その前の母音を伸ばします。");
            Option(false,"1 音ずつ発音","長音の指定を外して、書いたとおりに発音します。");
        }
        this.Put(new Border{Background=B(Edge),Height=1,Margin=new(0,10,0,8)});
        var listen=this.Put(new DockPanel{Height=32});
        listen.Put(Btn("▷ 変更前",()=>_=Listen(false),"現在の歌い方を試聴",90,28,Edge),margin:2);
        after=listen.Put(Btn("▷ 変更後",()=>_=Listen(true),"調整した歌い方を試聴",90,28,"#355251"),margin:2);
        stop=listen.Put(Btn("■ 停止",Stop,"試聴または準備を中止",70,28,Edge),margin:2);
        bool gaps=notes.Zip(notes.Skip(1),(a,b)=>owner.Song.FrameSpan(a.End,b.Tick)).Any(f=>f>Synth.Rate*.75);
        shorten=listen.Put(new CheckBox{Content="無音を短縮",FontSize=12,Foreground=B(Ink),
            Visibility=gaps?Visibility.Visible:Visibility.Collapsed,IsChecked=gaps,VerticalAlignment=VerticalAlignment.Center,
            ToolTip="試聴中だけ、0.75 秒を超える間隔を 0.2 秒に短縮します。音符の位置は変わりません。"},Dock.Right,4);
        shorten.Click+=(_,_)=>Stop();
        withContext=listen.Put(new CheckBox{Content=gaps?"前後も聴く":"つながる前後の音も試聴",VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=HorizontalAlignment.Right,Foreground=B(Ink),FontSize=12,Margin=new(6,0,5,0)});
        withContext.Click+=(_,_)=>Stop();
        this.Put(info).Margin=new(1,5,1,2);
        this.Put(Label("歌詞・手動調声・ベロシティはそのまま残ります。",11.5,Muted));
        playback.Tick+=(_,_)=>UpdateCursor();
        lane.LongVowel=Pronounce;
        Stop();Choose(null);ChooseReading(null);
    }
    internal void Choose(VocalDelivery? preset)
    {
        selected=preset;
        powerEdited=preset!=null;
        Expression.Set(preset?.Style==VoiceStyle.Manual?0:preset?.Strength??100);
        First.Set(preset?.Power??targets[0].Delivery?.Power??100);
        Last.Set(preset?.Power??targets[^1].Delivery?.Power??100);
        foreach(var (d,b) in choices){
            bool on=d==preset;
            b.Background=B(on?"#275655":Edge);
            ((TextBlock)b.Content).Foreground=B(on?Accent:Ink);
        }
        Expression.IsEnabled=preset!=null&&preset.Style!=VoiceStyle.Manual;
        Expression.Opacity=Expression.IsEnabled?1:.42;
        Sync();
    }
    void HoldPower()=>Power(First.Value,First.Value);
    internal void Power(int from,int to)
    {
        First.Set(from);Last.Set(to);powerEdited=true;Sync();
    }
    void Sync()
    {
        if(request!=null||listening==true)Stop();
        int start=targets[0].Tick,duration=Max(1,targets[^1].Tick-start);
        Plan=targets.ToDictionary(n=>n,n=>{
            VocalDelivery? value=selected==null?n.Delivery:selected.Style==VoiceStyle.Manual?selected:selected with{Strength=Expression.Value};
            if(lane.Value(n) is {} drawn)return (value??new()) with{Power=drawn};
            if(!powerEdited)return value;
            int power=(int)Round(First.Value+(Last.Value-First.Value)*((n.Tick-start)/(double)duration));
            return (value??new()) with{Power=power};
        });
        lane.Show(Plan);undo.IsEnabled=lane.CanUndo;clear.IsEnabled=lane.Count>0;
        bool changes=Valid&&Plan.Any(v=>v.Key.Delivery!=v.Value||v.Key.LongVowel!=Pronounce(v.Key));
        after.IsEnabled=changes;CanApply?.Invoke(changes);
        if(listening==null){
            info.Text=!Valid?"自動調声は 0 ～ 150%、声量は 20 ～ 150% で指定してください。":
                lane.Count>0?$"手描きの {lane.Count} 音は下の声量設定より優先します。右ドラッグで個別に解除できます。":
                changes?selected?.Style switch{
                    VoiceStyle.Sad or VoiceStyle.Happy or VoiceStyle.Wistful or VoiceStyle.Angry=>selected.Description,
                    VoiceStyle.Whisper=>"母音に息を混ぜます。自動調声の強さで息の量を調整できます。",
                    VoiceStyle.Emotional=>"声を膨らませ、長く伸ばす音にビブラートを添えます。",
                    _=>"適用する前に歌声だけを聴き比べられます。"}:"歌い方を選ぶか、グラフをドラッグして声量を調整してください。";
            info.Foreground=B(Valid?Muted:Hot);
        }
    }
}
