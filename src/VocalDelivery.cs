using System.Text.Json.Serialization;
namespace OtoRoom;

// A local performance direction is independent of hand-drawn tuning and velocity.
// Missing fields inherit the item, including later changes to its default style.
public sealed record VocalDelivery(VoiceStyle? Style=null,int? Strength=null,int Power=100)
{
    internal bool Valid()=>(Style==null||Enum.IsDefined(Style.Value))&&Strength is null or >=0 and <=150&&Power is >=20 and <=150;
    internal static readonly VocalDelivery Strong=new(VoiceStyle.Strong,118,120),
        Whisper=new(VoiceStyle.Whisper,100,78),Emotional=new(VoiceStyle.Emotional,108,104),
        Soft=new(VoiceStyle.Soft,85,72),Natural=new(VoiceStyle.Natural,100),Straight=new(VoiceStyle.Manual);
    internal static readonly VocalDelivery Sad=new(VoiceStyle.Sad,103,84),Happy=new(VoiceStyle.Happy,98,106),
        Wistful=new(VoiceStyle.Wistful,112,94),Angry=new(VoiceStyle.Angry,120,118);
    internal static readonly VocalDelivery[] Expressive=[Whisper,Soft,Natural,Emotional,Strong,Sad,Happy,Wistful,Angry];
    internal static VocalDelivery Of(VoiceStyle style)=>style switch{
        VoiceStyle.Sad=>Sad,VoiceStyle.Happy=>Happy,VoiceStyle.Wistful=>Wistful,VoiceStyle.Angry=>Angry,
        VoiceStyle.Soft=>Soft,VoiceStyle.Strong=>Strong,VoiceStyle.Whisper=>Whisper,
        VoiceStyle.Emotional=>Emotional,VoiceStyle.Manual=>Straight,_=>Natural
    };
    internal string Description=>Style switch{
        VoiceStyle.Sad=>"息まじりの声で、力を抜きながら語尾を下げます。",
        VoiceStyle.Happy=>"明るく弾んだ発音で、音の頭と語尾を少し持ち上げます。",
        VoiceStyle.Wistful=>"ためてから声を膨らませ、深い揺れと余韻を残します。",
        VoiceStyle.Angry=>"鋭く踏み込み、芯の強い発音で短く切ります。",
        VoiceStyle.Whisper=>"母音に息を混ぜます。自動調声の強さで息の量を調整できます。",
        VoiceStyle.Emotional=>"声を膨らませ、長く伸ばす音にビブラートを添えます。",_=>Hint
    };
    internal string Label=>Style switch{
        VoiceStyle.Sad=>"悲しい",VoiceStyle.Happy=>"楽しい",VoiceStyle.Wistful=>"切ない",VoiceStyle.Angry=>"怒り",
        VoiceStyle.Whisper=>"ささやく",VoiceStyle.Emotional=>"感情を込めて",
        VoiceStyle.Strong=>"力強く",VoiceStyle.Soft=>"弱く",VoiceStyle.Natural=>"自然に",VoiceStyle.Manual=>"自動調声オフ",_=>"アイテムの歌い方"};
    internal string Hint=>Label+(Style!=VoiceStyle.Manual&&Strength!=null?$"　調声 {Strength}%":"")+$"　声量 {Power}%";
    internal string Color=>Style switch{VoiceStyle.Sad=>"#495695",VoiceStyle.Happy=>"#BD6817",VoiceStyle.Wistful=>"#874889",VoiceStyle.Angry=>"#B82F29",_=>Style==VoiceStyle.Whisper?"#167482":Style==VoiceStyle.Emotional?"#B53969":Power>100?"#D1530F":Power<100?"#2657C9":Style switch{
        VoiceStyle.Strong=>"#D1530F",VoiceStyle.Soft=>"#2657C9",VoiceStyle.Manual=>"#665780",_=>"#087451"}};
    internal string Mark=>Style switch{VoiceStyle.Sad=>"悲",VoiceStyle.Happy=>"楽",VoiceStyle.Wistful=>"切",VoiceStyle.Angry=>"怒",_=>Style==VoiceStyle.Whisper?"囁":Style==VoiceStyle.Emotional?"情":Power>100?"強":Power<100?"弱":Style switch{
        VoiceStyle.Strong=>"強",VoiceStyle.Soft=>"弱",VoiceStyle.Manual=>"切",_=>"自"}};
}

public sealed partial class Note
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public VocalDelivery? Delivery {get;set;}
}

public partial class Studio
{
    Button deliveryButton=null!;
    static bool Singable(Note n)=>!VoiceCurve.Rest(n)&&!VocalPhrasing.Stop(n);
    internal Note[] DeliverySelection()=>SelectedVoices().Where(Singable).ToArray();

    internal async Task<int> ApplyDelivery(Func<Note,VocalDelivery?> change,Func<Note,bool>? reading=null)
    {
        if(loading!=null||rendering!=null||VstBusy)return 0;
        var chosen=DeliverySelection();
        if(chosen.Length==0){Status("歌い方を変える音符を選択してください。休符と促音は対象外です。");return 0;}
        var plan=chosen.ToDictionary(n=>n,change);
        if(plan.Values.Any(v=>v!=null&&!v.Valid()))throw new ArgumentOutOfRangeException(nameof(change));
        var held=chosen.ToDictionary(n=>n,n=>reading?.Invoke(n)??n.LongVowel);
        var notes=chosen.Where(n=>n.Delivery!=plan[n]||n.LongVowel!=held[n]).ToArray();
        int vowels=notes.Count(n=>held[n]!=n.LongVowel);
        void Set(Note from,Note to){to.Delivery=plan[from];to.LongVowel=held[from];}
        if(notes.Length==0){Status("選択した音符はすでに指定した歌い方です。");return 0;}
        if(Audio.PreviewSound==Synth.PhrasePreview){Audio.StopPreview();UpdatePhrasePreview();}
        void Apply(){
            Checkpoint();
            past[^1]=past[^1] with{Selection=SelectionIndices()};
            foreach(var note in notes)Set(note,note);
            Commit();RefreshVocal(true);
            string detail=plan.Values.Distinct().Take(2).Count()==1?plan[notes[0]]?.Hint??"アイテムの設定に戻しました":"声量を変更しました";
            if(vowels>0)detail=$"長音の発音を {vowels} 音変更しました";
            Status($"選択調声　｜　{notes.Length} 音　{detail}　・　{ShortcutText("voiceSolo")} で試聴");
        }
        if(notes.Length>=8){if(!await WarmNotes(notes,Set,Apply))return 0;}
        else Apply();
        return notes.Length;
    }
    internal Task<int> RampDelivery(bool louder)
    {
        var notes=DeliverySelection();
        if(notes.Length<2||notes[0].Tick==notes[^1].Tick){
            Status("開始位置の異なる音符を 2 つ以上選んでください。");return Task.FromResult(0);
        }
        // Interpolate by musical time, so simultaneous notes share one level.
        return ApplyDelivery(n=>{
            double mix=(n.Tick-notes[0].Tick)/(double)(notes[^1].Tick-notes[0].Tick);
            int power=(int)Math.Round(75*Math.Pow(125.0/75,louder?mix:1-mix));
            return (n.Delivery??new()) with{Power=power};
        });
    }
    bool TrackHasBreaths()=>ClipSelection==null&&Item.Vocal&&Current.Items.Any(m=>m.Vocal&&m.Notes.Any(VocalBreath.Is));
    internal void SelectBreaths(bool track)
    {
        var set=VocalTargets(track?LyricScope.Track:LyricScope.Item).Where(VocalBreath.Is).ToArray();
        if(set.Length==0){Status("「息1」「ブレス」などの音符がありません。");return;}
        ItemFocus=false;Selected=set.ToHashSet();
        if(!Item.Notes.Any(Selected.Contains)&&NoteOwner(set[0]) is {} first)FocusRollItem(first);
        UpdateSelection();RefreshVocal(true);
        foreach(var roll in new[]{Roll,VocalRoll})if(roll.IsVisible)roll.Reveal(set[0]);
        Status($"ブレス {set.Length} 音を選択しました。　選択調声で声量を変更できます。");
    }
    void BreathMenu(ContextMenu menu)
    {
        if(!TrackHasBreaths())return;
        var all=VocalTargets(LyricScope.Track).Where(VocalBreath.Is).ToArray();
        int here=all.Count(Item.Notes.Contains);
        if(menu.Items.Count!=0)menu.Items.Add(new Separator());
        void Choice(string label,int total,bool track)
        {
            var option=new MenuItem{Header=label,InputGestureText=total+" 音",IsEnabled=total>0};
            option.Click+=(_,_)=>SelectBreaths(track);
            menu.Items.Add(option);
        }
        Choice("ブレスだけを選択",here,false);
        if(here<all.Length)Choice("同じトラックのブレスを選択",all.Length,true);
    }
    void OpenDeliveryMenu()
    {
        if(DeliverySelection().Length==0&&!TrackHasBreaths()){Status("範囲選択で歌い方を変える音符を選んでください。");return;}
        if(deliveryButton.IsVisible)ShowMenu(deliveryButton,DeliveryMenu());
        else ShowMenu(Roll,DeliveryMenu(),true);
    }
    internal ContextMenu DeliveryMenu()
    {
        var selection=DeliverySelection();
        if(selection.Length==0){
            var empty=MenuOf(("範囲選択で音符を選んでください","",null));
            BreathMenu(empty);
            return empty;
        }
        var sample=selection[0].Delivery;
        bool ramp=selection[0].Tick!=selection[^1].Tick;
        void Custom(bool power){
            int current=power?sample?.Power??100:sample?.Strength??Item.Expression??100;
            if(Number(power?"選択した音符の声量（%）":"選択した音符の自動調声の強さ（%）",current,power?20:0,150) is not int value)return;
            _=ApplyDelivery(n=>{
                var d=n.Delivery??new();
                var style=d.Style??NoteOwner(n)?.VoiceStyle??VoiceStyle.Natural;
                return power?d with{Power=value}:d with{Strength=value,Style=style==VoiceStyle.Manual?VoiceStyle.Natural:d.Style};
            });
        }
        var menu=MenuOf(
            ($"選択した {selection.Length} 音だけに適用","手動調声は保持",null),
            ("力強く","強い発音・声量 120%",()=>_=ApplyDelivery(_=>VocalDelivery.Strong)),
            ("弱く","柔らかな発音・声量 72%",()=>_=ApplyDelivery(_=>VocalDelivery.Soft)),
            ("自然に","標準の発音・声量 100%",()=>_=ApplyDelivery(_=>VocalDelivery.Natural)),
            ("ささやく","息を含んだ声・声量 78%",()=>_=ApplyDelivery(_=>VocalDelivery.Whisper)),
            ("感情を込めて","抑揚と余韻・声量 104%",()=>_=ApplyDelivery(_=>VocalDelivery.Emotional)),
            ("自動調声オフ","手動の値で歌う",()=>_=ApplyDelivery(_=>VocalDelivery.Straight)),
            ("悲しい","息まじりの語尾",()=>_=ApplyDelivery(_=>VocalDelivery.Sad)),
            ("楽しい","弾んだ歌い出し",()=>_=ApplyDelivery(_=>VocalDelivery.Happy)),
            ("切ない","深い揺れと余韻",()=>_=ApplyDelivery(_=>VocalDelivery.Wistful)),
            ("怒り","鋭いアタック",()=>_=ApplyDelivery(_=>VocalDelivery.Angry)),
            ("歌唱表現…","感情カーブ・ブレス・ハモリ",()=>OpenExpression()),
            ("-","",null),
            ("だんだん強く","声量 75 → 125%",ramp?()=>_=RampDelivery(true):null),
            ("だんだん弱く","声量 125 → 75%",ramp?()=>_=RampDelivery(false):null),
            ("声量を指定…","20 ～ 150%",()=>Custom(true)),("調声の強さを指定…","0 ～ 150%",()=>Custom(false)),
            ("-","",null),("選択の指定を解除","アイテムの設定に戻す",selection.Any(n=>n.Delivery!=null||n.LongVowel)?()=>_=ApplyDelivery(_=>null,_=>false):null),
            ("-","",null),("調整して聴き比べ…","変更前・変更後",OpenDeliveryEditor),
            ("歌声だけを試聴",ShortcutText("voiceSolo"),PlayVoiceSelection));
        int i=1;
        foreach(var d in new[]{VocalDelivery.Strong,VocalDelivery.Soft,VocalDelivery.Natural,VocalDelivery.Whisper,VocalDelivery.Emotional,VocalDelivery.Straight,VocalDelivery.Sad,VocalDelivery.Happy,VocalDelivery.Wistful,VocalDelivery.Angry}){
            var option=(MenuItem)menu.Items[i++];
            option.IsChecked=selection.All(n=>n.Delivery==d);
        }
        ReadingMenu(menu,selection);
        BreathMenu(menu);
        return menu;
    }
    internal void AddDeliveryMenu(ContextMenu menu)
    {
        if(Selected.Count==0)return;
        int count=DeliverySelection().Length;
        if(count==0)return;
        var option=new MenuItem{Header=$"選択調声　{count} 音",InputGestureText=ShortcutText("delivery")};
        var list=DeliveryMenu().Items;
        while(list.Count>0){var o=list[0];list.RemoveAt(0);option.Items.Add(o);}
        menu.Items.Insert(0,new Separator());menu.Items.Insert(0,option);
    }
}
