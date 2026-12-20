namespace OtoRoom;

internal enum LyricScope { Selection, Item, Track }
internal enum LyricMode { Sequence, Same, Replace }
internal sealed record LyricAssignment(Note Note,string Value,bool Break=false);
internal sealed record LyricBatch(Note[] Notes,List<LyricAssignment> Changes,int Assigned,int Left,string Error);

public partial class Studio
{
    internal Note[] VocalTargets(LyricScope scope)
    {
        if(EditingVocaloid)return scope==LyricScope.Selection?VocalOrder().Where(Selected.Contains).ToArray():VocalOrder();
        if(ClipSelection!=null||!Item.Vocal)return [];
        return scope switch{
            LyricScope.Selection=>SelectedVoices(),LyricScope.Item=>VocalOrder(),
            _=>Current.Items.Where(m=>m.Vocal).SelectMany(m=>m.Notes).OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray()
        };
    }
    internal void SelectAllVocals(bool track)
    {
        if(ClipSelection!=null||!Item.Vocal&&!EditingVocaloid){Status("歌声アイテムを選択してください。");return;}
        ItemFocus=false;Selected=VocalTargets(track?LyricScope.Track:LyricScope.Item).ToHashSet();
        UpdateSelection();Status($"歌声 {Selected.Count} 音を選択しました。");
    }
    internal LyricBatch PlanLyrics(LyricScope scope,LyricMode mode,string input,string find="",bool keepRests=true)
    {
        var notes=VocalTargets(scope).Where(n=>EditingVocaloid||!n.GeneratedBreath&&(!keepRests||!VoiceCurve.Rest(n))).ToArray();
        LyricBatch Error(string message)=>new(notes,[],0,0,message);
        if(notes.Length==0)return Error("変更できる歌声ノートがありません。");
        string text=input.Trim();find=find.Trim();
        if(text.Length==0)return Error("歌詞を入力してください。");
        if(mode==LyricMode.Replace&&find=="")return Error("探す歌詞を入力してください。");
        var breaks=new HashSet<int>();
        var words=mode==LyricMode.Sequence?Kana.SingingWords(text,EditingVocaloid?null:Item.ResolveVoice(),notes[0].Pitch,EditingVocaloid?null:breaks):[text];
        if(words.Length==0||words.Any(w=>w.Length==0||w.Length>128||w.Any(char.IsControl)))
            return Error("1 音の歌詞は改行を含めず、1～128 文字で入力してください。");
        var edits=new List<LyricAssignment>();
        int count=0;
        foreach(var n in notes){
            if(mode==LyricMode.Sequence&&count>=words.Length)break;
            if(mode==LyricMode.Replace&&(n.Lyric??"あ")!=find)continue;
            string next=mode==LyricMode.Sequence?words[count]:words[0];
            bool mark=mode==LyricMode.Sequence?breaks.Contains(count):n.PhraseBreak;
            if(n.Lyric!=next||mark!=n.PhraseBreak)edits.Add(new(n,next,mark));
            count++;
        }
        return new(notes,edits,count,mode==LyricMode.Sequence?words.Length-count:0,
            count==0?"一致する歌詞はありません。":edits.Count==0?"変更点はありません。":"");
    }
    internal async Task<int> ChangeLyrics(LyricBatch plan,CancellationToken token=default)
    {
        if(plan.Error!=""||plan.Changes.Count==0||loading!=null||rendering!=null||VstBusy)return 0;
        var all=VocalTargets(LyricScope.Track).ToHashSet();
        if(plan.Notes.Any(n=>!all.Contains(n)))return 0;
        var edits=plan.Changes.ToDictionary(p=>p.Note);
        void Set(Note from,Note to){SetSyllable(to,edits[from].Value);to.PhraseBreak=edits[from].Break;}
        if(Audio.PreviewSound==Synth.PhrasePreview)Audio.StopPreview();
        void Apply(){
            Checkpoint();past[^1]=past[^1] with{Selection=SelectionIndices()};
            Selected=plan.Notes.ToHashSet();ItemFocus=false;
            foreach(var note in edits.Keys)Set(note,note);
            remaining=[];remainingItem=null;
            Commit();RefreshVocal(true);
            Status($"歌詞を {edits.Count} 音で変更しました。"+(plan.Left==0?"":$"　未割り当て {plan.Left} 音分"));
        }
        if(!EditingVocaloid&&edits.Count>=8){if(!await WarmNotes(edits.Keys,Set,Apply,token))return 0;}
        else Apply();
        return edits.Count;
    }

    internal async void OpenBatchLyrics()
    {
        if(!Item.Vocal&&!EditingVocaloid||ClipSelection!=null){Workspace.Activate("utau");Status("歌詞を変更する歌声アイテムを選んでください。");return;}
        if(VocalTargets(LyricScope.Track).Length==0){Status("先に歌声ノートを入力してください。");return;}
        var box=new BatchLyricsView(this);
        var dialog=Dialog((EditingVocaloid?"VOCALOID7":"UTAU")+"　｜　歌詞を一括変更",box,538);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        ok.Content=Label("一括変更",12,Dark,true);ok.IsEnabled=box.Plan.Error=="";
        box.CanApply=v=>ok.IsEnabled=v;
        dialog.Loaded+=(_,_)=>box.FocusText();
        if(dialog.ShowDialog()==true)await ChangeLyrics(box.Plan);
    }
}

internal sealed class BatchLyricsView:StackPanel
{
    readonly Studio studio;
    readonly TextBox text=new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=Face,FontSize=14,
        MaxLength=64000,Height=80,VerticalContentAlignment=VerticalAlignment.Top,Padding=new(7),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly TextBox find=new(){Height=26,MaxLength=128,FontFamily=Face,Margin=new(0,2,0,5)};
    readonly TextBlock hint=Label("",12,Muted),result=Label("",12,Accent,true);
    readonly StackPanel preview=new();
    readonly CheckBox rests=new(){Content="休符（R）を残す",IsChecked=true,Foreground=B(Ink),FontFamily=Face,FontSize=12,Margin=new(0,5,0,5)};
    readonly List<Button> target=[],modes=[];
    LyricScope scope;
    LyricMode mode;
    internal LyricBatch Plan {get;private set;}=null!;
    internal Action<bool>? CanApply;
    internal BatchLyricsView(Studio s)
    {
        studio=s;scope=s.VocalTargets(LyricScope.Selection).Length>0?LyricScope.Selection:LyricScope.Item;
        void Options(string caption,List<Button> buttons,string[] names,Action<int> select){
            var row=this.Put(new DockPanel{Height=32});
            row.Put(Label(caption,12,Muted)).Width=58;
            var group=row.Put(new UniformGrid{Rows=1,Columns=names.Length});
            for(int k=0;k<names.Length;k++){
                int i=k;
                var b=group.Put(Btn(Label(names[i],12),()=>{select(i);Refresh();},names[i],double.NaN,26,Edge),margin:1);
                b.Padding=new(1);buttons.Add(b);
            }
        }
        Options("対象",target,s.EditingVocaloid?["選択した音符","パート全体"]:["選択した音符","アイテム全体","トラックの歌声"],i=>scope=(LyricScope)i);
        Options("変更",modes,["順番に割り当て","同じ歌詞で統一","一致する歌詞を置換"],i=>mode=(LyricMode)i);
        this.Put(hint);hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new(0,6,0,5);
        this.Put(find);find.ToolTip="置換前の歌詞（完全一致）";
        this.Put(text);text.ToolTip="変更する歌詞";
        if(!s.EditingVocaloid)this.Put(rests);
        var bar=this.Put(new DockPanel{Height=25,Background=B(Header)});
        bar.Put(Label("位置",11,Muted),margin:8).Width=106;
        bar.Put(Label("変更前",11,Muted)).Width=152;
        bar.Put(Label("変更後",11,Muted));
        this.Put(new ScrollViewer{Content=preview,Height=130,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        this.Put(result);result.Margin=new(1,5,0,0);
        text.TextChanged+=(_,_)=>Refresh();find.TextChanged+=(_,_)=>Refresh();
        rests.Click+=(_,_)=>Refresh();Refresh();
    }
    internal void FocusText()=>text.Focus();
    void Refresh()
    {
        void MarkSet(List<Button> buttons,int current){
            for(int i=0;i<buttons.Count;i++){Mark(buttons[i],current==i,"#FEA9D2");buttons[i].Background=B(i==current?"#583C50":Edge);}
        }
        MarkSet(target,(int)scope);MarkSet(modes,(int)mode);
        find.Visibility=mode==LyricMode.Replace?Visibility.Visible:Visibility.Collapsed;
        hint.Text=mode switch{
            LyricMode.Sequence when studio.EditingVocaloid=>"かなを音符順に割り当てます。「きょう」は「きょ」「う」の 2 音です。発音記号は「調声」で指定できます。",
            LyricMode.Same when studio.EditingVocaloid=>"すべての対象に同じ歌詞を入れます。かな 1 音分を入力してください。",
            LyricMode.Sequence=>"かなを音符順に割り当てます。[a か] は 1 音。改行・句読点で抑揚を区切り、自動ブレスの目印を付けます。",
            LyricMode.Same=>"すべての対象に同じ歌詞を入れます。例　ら　｜　R で休符に変更できます。",
            _=>"上に探す歌詞、下に新しい歌詞を入力します。1 音の歌詞全体が一致した場合だけ変更します。"
        };
        Plan=studio.PlanLyrics(scope,mode,text.Text,find.Text,rests.IsChecked==true);
        preview.Children.Clear();
        foreach(var row in Plan.Changes.Take(80)){
            var line=preview.Put(new DockPanel{Height=22});
            line.Put(Label(studio.Song.Position(row.Note.Tick),11.5,Muted,false,Mono),margin:8).Width=106;
            line.Put(Label(row.Note.Lyric??"あ",12)).Width=152;
            line.Put(Label(row.Value+(row.Break?"　、":""),12,"#FFB7DB",true));
        }
        if(Plan.Changes.Count>80)preview.Put(Label("先頭 80 件を表示しています。",11,Muted));
        result.TextWrapping=TextWrapping.Wrap;
        result.Foreground=B(Plan.Error==""&&Plan.Left==0?Accent:"#F6BE78");
        result.Text=$"対象 {Plan.Notes.Length} 音　"+(Plan.Error!=""?Plan.Error:$"変更 {Plan.Changes.Count} 音　"+
            (Plan.Left>0?$"末尾 {Plan.Left} 音分は入りません。":"音程・調声は維持されます。"));
        CanApply?.Invoke(Plan.Error=="");
    }
}
