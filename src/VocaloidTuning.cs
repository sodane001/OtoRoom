namespace OtoRoom;

public partial class Studio
{
    internal void TuneVocaloid()
    {
        if(!EditingVocaloid)return;
        var selected=VocalTargets(LyricScope.Selection);
        if(selected.Length==0){
            var ordered=VocalOrder();
            var at=ordered.FirstOrDefault(n=>n.End>PositionTick)??ordered.LastOrDefault();
            if(at==null){Status("調声したい音符を入力してください。");return;}
            FocusLyric(at,null);selected=[at];
        }
        var patch=Item.Generator!.External!;
        var part=VocaloidSequence.TryRead(patch.DraftBase??patch.State)?.Find(patch.EditTarget);
        var view=new VocaloidTuningView(selected,part);
        var dialog=Dialog("VOCALOID7　｜　音符の調声",view,462);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        ok.IsEnabled=false;view.CanApply=valid=>ok.IsEnabled=valid;
        if(dialog.ShowDialog()==true&&view.Valid&&selected.All(Item.Notes.Contains))
            Edit(()=>{foreach(var n in selected)n.Vocaloid=view.Apply(n);},"VOCALOID7 の調声を変更");
    }
}

internal sealed class VocaloidTuningView:StackPanel
{
    internal readonly TextBox Sound=new(){MaxLength=128,Height=27,FontFamily=Mono};
    internal readonly List<TextBox> Values=[];
    readonly string initial;
    readonly string[] defaults=new string[6];
    internal Action<bool>? CanApply;
    bool ChangedSound=>Sound.Text.Trim()!=initial;
    internal bool Valid=>!Sound.Text.Any(char.IsControl)&&
        Values.All(v=>v.Text==""||int.TryParse(v.Text,out var number)&&number is >=0 and <=100)&&
        (ChangedSound||Values.Where((v,i)=>v.Text!=""&&v.Text!=defaults[i]).Any());
    internal VocaloidTuningView(Note[] selected,VocaloidSequence.Part? part)
    {
        var first=selected[0];
        var title=selected.Length==1?$"「{first.Lyric??"あ"}」　{Vocaloid7.KeyLabel(first.Pitch)}　・　{first.Length} tick":$"選択した {selected.Length} 音";
        this.Put(Label(title,14,Accent,true)).Margin=new(1,0,0,9);
        initial=selected.Length==1?(part?.Phoneme(first)??first.Vocaloid?.Phoneme??VocaloidKana.Sound(first.Lyric??"あ")??"").Trim():"";
        if(selected.Length==1){
            var line=this.Put(new DockPanel{Height=34});
            line.Put(Label("発音記号",12,Ink,true)).Width=145;
            line.Put(Btn("かなから",()=>Sound.Text=VocaloidKana.Sound(first.Lyric??"あ")??"",
                "歌詞から発音記号を作成します",73,25,Edge),Dock.Right,2);
            line.Put(Sound);Sound.Text=initial;
            Sound.TextChanged+=(_,_)=>CanApply?.Invoke(Valid);
            this.Put(Label("例　そ → s o　　きょ → k' o　　ら → 4 a",11.5,Muted)).Margin=new(1,3,0,10);
        }
        if(part is {Ai:false}){
            this.Put(Label("AI の調声は VOCALOID:AI パートを選ぶと使えます。",12,Muted)).TextWrapping=TextWrapping.Wrap;
            return;
        }
        var head=this.Put(new DockPanel{Height=33});
        var reset=head.Put(Btn("標準に戻す",()=>{foreach(var field in Values)field.Text="50";},"6 つの項目を 50 にします",93,23,Edge),Dock.Right);
        head.Put(Label("VOCALOID:AI　　0 ～ 100",12,Ink,true));
        void Line(string name,string key,Func<VocaloidNote,int?> pending,string tint){
            int Value(Note n)=>(n.Vocaloid is {} info?pending(info):null)??part?.Adjustment(n,key)??50;
            int value=Value(first);
            var row=this.Put(new DockPanel{Height=32});
            row.Put(Label(name,12)).Width=145;
            var text=row.Put(new TextBox{Width=45,Height=24,MaxLength=3,FontFamily=Mono,TextAlignment=TextAlignment.Center},Dock.Right,3);
            var fader=row.Put(new Fader(0,100,value,tint),margin:4);
            defaults[Values.Count]=text.Text=selected.All(n=>Value(n)==value)?value.ToString():"";
            Values.Add(text);
            text.TextChanged+=(_,_)=>{
                bool ok=int.TryParse(text.Text,out var x)&&x is >=0 and <=100;
                text.Foreground=B(ok||text.Text==""?Ink:Hot);
                if(ok){fader.Value=x;fader.InvalidateVisual();}
                CanApply?.Invoke(Valid);
            };
            fader.Changed=x=>text.Text=x.ToString();
            fader.Done=()=>text.Text=fader.Value.ToString();
        }
        Line("音程の微調整","pitchFine",n=>n.Fine,Accent);
        Line("声量","amplitudeWhole",n=>n.Power,Accent);
        Line("歌い始めの強さ","amplitudeStart",n=>n.Attack,"#F1BB86");
        Line("歌い終わりの強さ","amplitudeEnd",n=>n.Release,"#F1BB86");
        Line("前半のビブラート","vibratoLeadingDepth",n=>n.StartDepth,"#B49AEA");
        Line("後半のビブラート","vibratoFollowingDepth",n=>n.EndDepth,"#B49AEA");
        var tip=this.Put(Label(selected.Length==1?"標準は 50 です。決定すると、この音符だけに反映されます。":
            "値が異なる項目は空欄です。変更した項目だけを選択中の音符すべてに反映します。",12,Muted));
        tip.TextWrapping=TextWrapping.Wrap;tip.Margin=new(1,8,0,0);
    }
    internal VocaloidNote Apply(Note note){
        var a=note.Vocaloid??new();
        int? Set(int index,int? old)=>index<Values.Count&&Values[index].Text!=defaults[index]&&int.TryParse(Values[index].Text,out int x)?x:old;
        return a with{
            Phoneme=ChangedSound?string.IsNullOrWhiteSpace(Sound.Text)?VocaloidKana.Sound(note.Lyric??"あ"):Sound.Text.Trim():a.Phoneme,
            Fine=Set(0,a.Fine),Power=Set(1,a.Power),Attack=Set(2,a.Attack),Release=Set(3,a.Release),
            StartDepth=Set(4,a.StartDepth),EndDepth=Set(5,a.EndDepth)
        };
    }
}
