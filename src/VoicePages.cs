using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed partial class VoiceLab
{
    sealed class Level:DockPanel
    {
        readonly Fader fader;
        readonly ValueBox box;
        internal int Amount {
            get=>box.Value;
            set{box.Value=value;fader.Value=box.Value;fader.InvalidateVisual();}
        }
        internal Level(string name,string unit,int low,int high,int value,Action update,string tip)
        {
            Height=32;Margin=new(8,1,8,0);ToolTip=tip;
            this.Put(Label(name,12)).Width=103;
            this.Put(Label(unit,11,Muted),Dock.Right,4).Width=30;
            box=this.Put(new ValueBox(low,high,value,67),Dock.Right);
            fader=this.Put(new Fader(low,high,value,"#77E3D5"){Margin=new(1,0,9,0)});
            fader.Changed=v=>{box.Value=v;update();};box.Edited+=v=>{Amount=v;update();};
        }
    }
    static StackPanel Page(string heading,string cue)
    {
        var p=new StackPanel{Margin=new(5,6,5,5),MaxWidth=900,HorizontalAlignment=HorizontalAlignment.Stretch};
        p.Put(Label(heading,13,Ink,true)).Margin=new(8,2,8,0);
        p.Put(ToolsUI.Note(cue));return p;
    }
    static WrapPanel Line(StackPanel p)
    {
        var row=Flow(p);row.Margin=new(4,4,4,4);row.ItemHeight=30;return row;
    }

    Level timing=null!,pitch=null!,length=null!,strength=null!,interval=null!,volume=null!,pan=null!;
    readonly ValueBox variation=new(0,99999,1,76);
    readonly TextBlock sample=ToolsUI.Note("",Accent),breathStatus=ToolsUI.Note("",Accent),chordInfo=ToolsUI.Note("",Accent);
    readonly WrapPanel pauses=new();
    Button inhale=null!,parts=null!,singer=null!,markPhrase=null!,unmarkPhrase=null!;
    readonly TextBlock phraseInfo=Label("",11.5,Muted);
    bool lead=true,smooth=true,useChords;
    CheckBox shorten=null!,onlyBreaks=null!,adaptive=null!;
    int pattern;
    string? takeName,otherSinger;
    FrameworkElement HumanPage()
    {
        var p=Page("歌い始めと音程に小さな違いを付ける","音符の位置や楽譜は変えません。つながった音では境目を一緒に動かし、手描きのピッチを優先します。");
        void Update(){EditDraft();HumanSummary();}
        var row=Line(p);
        foreach(var (title,h) in new (string,VocalHumanize)[]{("揺れなし",new(0,0)),("控えめ",new(6,4)),
            ("自然に",new()),("ゆったり",new(25,11)),("ダブル向け",new(29,16))}){
            row.Put(Btn(title,()=>{SetHuman(h with{Seed=variation.Value});Update();},h.Hint,92,25,Edge),margin:2);
        }
        timing=p.Put(new Level("発音タイミング","ms",0,55,13,Update,"最大誤差です。速い音符は自動で幅を狭めます。"));
        pitch=p.Put(new Level("音程の揺れ","cent",0,40,8,Update,"100 cent は半音です。音の中心と母音の微細な揺れを変えます。"));
        row=Line(p);Caption(row,"パターン");row.Put(variation,margin:4);
        row.Put(Btn("別のパターン",()=>{variation.Value=(variation.Value+1)%100000;Update();},null,110,24,Edge),margin:3);
        variation.Edited+=_=>Update();
        p.Put(sample);
        return Scroll(p);
    }
    internal void SetHuman(VocalHumanize h)
    {
        variation.Value=h.Seed;timing.Amount=h.Timing;pitch.Amount=h.Pitch;HumanSummary();
    }
    VocalHumanize HumanSettings()=>new(timing.Amount,pitch.Amount,variation.Value);
    void HumanSummary()
    {
        if(chosen.Length==0)return;
        var h=HumanSettings();
        string focus=Whole?"アイテム全体":"個別の音符";
        int local=chosen.Count(n=>n.Humanize!=null);
        sample.Text=$"{focus}　｜　{h.Hint}"+(local>0?$"　・　個別設定済み {local} 音":"");
    }
    FrameworkElement BreathPage()
    {
        var p=Page("フレーズの合間に息継ぎを置く","歌詞入力時の句読点・改行と休符を優先します。配置後は音符として位置・長さ・声量を調整できます。");
        var row=Line(p);
        Caption(row,"息の原音");
        inhale=row.Put(Picker(190,BreathMenu),margin:3);
        void Update(){EditDraft();BreathSummary();}
        onlyBreaks=row.Put(Check("区切り・休符だけ",false,v=>{interval.IsEnabled=!v;Update();}),margin:8);
        adaptive=row.Put(Check("長さと強弱を自動調整",true,_=>Update(),
            "短い休みや静かな歌声には小さな息を置きます。オフで一定の強さにします。"),margin:8);
        shorten=row.Put(Check("必要なときは語尾を短くする",false,_=>Update(),
            "長い語尾の一部を使います。「自動を消す」で未編集の語尾は元に戻ります。"),margin:8);
        length=p.Put(new Level("長さの目安","ms",85,620,235,Update,"子音が入る時間を残して、空きに合わせて調整します。"));
        strength=p.Put(new Level("息の声量","%",20,150,60,Update,"強すぎる場合には 50% 以下を試してください。"));
        interval=p.Put(new Level("最小間隔","ms",0,16000,2200,Update,"改行・句読点・休符を除く自動検出に使います。"));
        p.Put(breathStatus);p.Put(pauses);
        var marks=Line(p);
        markPhrase=marks.Put(Btn("選択末尾で区切る",()=>{Stop();studio.MarkVoiceBreak(true);},
            "選択したまとまりの最後に区切りを付けます。音符や歌詞は残り、抑揚と自動ブレスの候補が変わります。",129,24,Edge),margin:2);
        unmarkPhrase=marks.Put(Btn("選択内の区切りを外す",()=>{Stop();studio.MarkVoiceBreak(false);},
            "選んでいる音符の区切りを外します。配置済みの息継ぎは残ります。",152,24,Edge),margin:2);
        marks.Put(phraseInfo,margin:5);
        return Scroll(p);
    }
    VoiceBank? Bank=>studio.Item.Vocal?studio.Item.ResolveVoice():null;
    ContextMenu BreathMenu()
    {
        string[] names=BreathPlan.Available(Bank);
        return List(names.Prepend(""),n=>n.Length>0?n:"自動で選択",takeName??"",n=>{
            takeName=n.Length==0?null:n;EditDraft();BreathSummary();
        });
    }
    internal void SetBreaths(BreathOptions settings)
    {
        length.Amount=settings.Length;strength.Amount=settings.Power;interval.Amount=settings.Distance;takeName=settings.Alias;
        shorten.IsChecked=settings.Shorten;onlyBreaks.IsChecked=settings.MarksOnly;
        interval.IsEnabled=!settings.MarksOnly;adaptive.IsChecked=settings.Adaptive;BreathSummary();
    }
    BreathOptions BreathSettings()=>new(length.Amount,strength.Amount,interval.Amount,shorten.IsChecked==true,takeName,onlyBreaks.IsChecked==true,adaptive.IsChecked==true);
    void BreathSummary()
    {
        if(!configured||chosen.Length==0)return;
        pauses.Children.Clear();
        markPhrase.IsEnabled=studio.BreakTargets(true).Length>0;
        unmarkPhrase.IsEnabled=studio.BreakTargets(false).Length>0;
        int marked=chosen.Count(n=>n.PhraseBreak);
        phraseInfo.Text=$"区切り {marked} か所　｜　"+(selection.Length==0?"音符を選択すると区切りを変更できます":"赤い縦線が区切りです");
        try{
            var names=BreathPlan.Available(Bank);
            if(takeName!=null&&!names.Contains(takeName))takeName=null;
            ToolsUI.Name(inhale,takeName??(names.Length>0?$"自動で選択　{names.Length} 原音":"合成ブレス"));
            var plans=studio.VoiceGroups(Whole).Select(g=>BreathPlan.Make(g.Item,studio.Song,BreathSettings(),Whole?null:g.Notes.ToHashSet())).ToArray();
            var notes=plans.SelectMany(b=>b.Added).OrderBy(n=>n.Tick).ToArray();
            int auto=plans.Sum(b=>b.Synthetic),skipped=plans.Sum(b=>b.Skipped),modified=plans.Sum(b=>b.Shortened);
            string detail=notes.Length==0?"配置できる場所がありません。区切りや空きを調整してください。":
                $"配置予定 {notes.Length} 音　・　原音 {notes.Length-auto}　合成 {auto}　・　語尾を調整 {modified} 音";
            if(skipped>0)detail+=$"　｜　空き不足 {skipped}";
            breathStatus.Text=detail+(plans.Sum(b=>b.Removed)>0?$"　　自動配置済み {plans.Sum(b=>b.Removed)} 音":"");
            breathStatus.Foreground=B(notes.Length==0?"#FFBF83":Accent);
            foreach(var n in notes.Take(18)){
                var chip=pauses.Put(Btn(studio.Song.Position(n.Tick)+"  "+n.Lyric,()=>studio.Seek(n.Tick),
                    $"予定位置へ移動　｜　{studio.Song.FrameSpan(n.Tick,n.End)*1000/Synth.Rate} ms　強さ {n.Velocity}",141,23,Header),margin:2);
                chip.FontSize=11;
            }
        }catch(Exception ex){breathStatus.Text=ex.Message;breathStatus.Foreground=B(Hot);}
    }
    FrameworkElement HarmonyPage()
    {
        var p=Page("主旋律を残してハモリを追加","歌詞と音符の長さを引き継ぎます。スケールガイドを設定していない場合は主旋律から調を推定します。");
        var row=Line(p);
        Caption(row,"声部");parts=row.Put(Picker(169,()=>List(Enumerable.Range(0,ChorusOptions.Patterns.Length),
            i=>ChorusOptions.Patterns[i].Name,pattern,SetParts)),margin:2);
        Caption(row,"歌声");singer=row.Put(Picker(245,SingerChoices),margin:2);
        row.Put(Btn("スケールガイド",()=>studio.Workspace.Activate("scale"),null,112,25,Edge),margin:4);
        row=Line(p);
        void Update(){EditDraft();HarmonySummary();}
        row.Put(Check("跳躍を抑える",true,v=>{smooth=v;Update();}),margin:5);
        row.Put(Check("コード進行を使う",false,v=>{useChords=v;Update();},
            "選択の最初の小節からコード進行を繰り返し、和音の構成音を優先します。"),margin:7);
        row.Put(Check("主旋律も試聴",true,v=>{lead=v;Update();}),margin:7);
        volume=p.Put(new Level("ハモリの音量","%",1,100,60,EditDraft,"追加するトラックの音量です。"));
        pan=p.Put(new Level("左右の広がり","%",0,100,36,EditDraft,"2 声のときは左右に分けます。"));
        p.Put(chordInfo);
        return Scroll(p);
    }
    internal void SetParts(int index){pattern=index;EditDraft();HarmonySummary();}
    ContextMenu SingerChoices()
    {
        var voices=studio.Singers;
        return List(voices.Select(v=>v.Id).Prepend(""),id=>id.Length==0?"主旋律と同じ":voices.First(v=>v.Id==id).Name,
            otherSinger??"",id=>{otherSinger=id.Length==0?null:id;EditDraft();HarmonySummary();});
    }
    ChorusOptions ChorusSettings()=>new(pattern,volume.Amount,pan.Amount,smooth,useChords,17,otherSinger);
    void HarmonySummary()
    {
        if(!configured||chosen.Length==0)return;
        ToolsUI.Name(parts,ChorusOptions.Patterns[pattern].Name,Accent);
        var v=otherSinger==null?null:studio.Singers.FirstOrDefault(e=>e.Id==otherSinger);
        otherSinger=v?.Id;ToolsUI.Name(singer,v?.Name??"主旋律と同じ");
        if(useChords&&studio.Song.Progression is not {Length:>0}){
            chordInfo.Text="コード進行が空です。「コード進行」で作成するか、チェックを外してください。";
            chordInfo.Foreground=B("#FFBE87");return;
        }
        var order=chosen.Where(VocalHarmony.Melody).ToArray();
        if(order.Length==0){chordInfo.Text="旋律の音符を選択してください。";return;}
        var key=studio.Song.Guidance??ScaleGuide.Estimate(studio.Song,order);
        string source=studio.Song.Guidance==null?"推定":"指定";
        if(key.Steps.Length!=7){key=new(key.Root,key.Minor?1:0);source="7 音に換算";}
        int count=ChorusOptions.Patterns[pattern].Intervals.Length;
        chordInfo.Text=$"{source}　{key.Title}　｜　{order.Length} 音 × {count} トラック　・　{KeyName(order.Min(n=>n.Pitch))} ～ {KeyName(order.Max(n=>n.Pitch))} の旋律";
        chordInfo.Foreground=B(Accent);
    }
}
