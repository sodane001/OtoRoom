namespace OtoRoom;
public partial class Studio
{
    MusicItem? copiedItem;
    public bool ItemFocus {get;set;}
    public MusicItem Item=>Current.Item;
    public string ItemLabel=>Item.Name!=""?Item.Name:Item.Instrument+"  "+(Current.ActiveItem+1).ToString("00");
    public void SelectPart(int track,int number,bool focus=true,bool reveal=true)
    {
        if(track<0||track>=Song.Tracks.Count||number<0||number>=Song.Tracks[track].Items.Count)return;
        Index=track;Current.ActiveItem=number;Selected.Clear();ClipSelection=null;ItemFocus=focus;
        CloseEffectsList();RefreshAll();Timeline.Reveal();Roll.Center();
        if(reveal){
            Roll.Start=Song.MeasureAt(SequencerNotes?.FirstOrDefault()?.Tick??(Item.Vocal?Item.Notes.MinBy(n=>n.Tick)?.Tick:null)??Item.From).Start;
            Timeline.Follow(Item.From);
        }
        Status($"アイテム　{ItemLabel}　｜　{Item.Instrument}　{Item.Notes.Count} 音　{Item.Effects.Count} エフェクト");
    }
    void PutPart(Track t,MusicItem part)
    {
        if(t.Items.Count==1&&!t.Item.Listed&&t.Item.Effects.Count==0){
            if(t.Item.Tone==null)t.Items.Clear();
            else t.Item.Span=Math.Min(Song.BarSpan(t.Item.Tick,Prefs.ItemBars),Limit-t.Item.Tick);
        }
        t.Items.Add(part);t.ActiveItem=t.Items.Count-1;
    }
    public void AddPart(MusicItem part,int at,int track=-1,bool reveal=true)=>AddPartWithMap(part,at,null,track,reveal);
    internal void AddPartWithMap(MusicItem part,int at,Song? map,int track=-1,bool reveal=true)
    {
        if(track<0)track=Index;
        if(at<0||track>=Song.Tracks.Count||at+part.End-part.From>(map?.Limit??Limit))throw new InvalidDataException("配置できる範囲を超えています。");
        part.Move(at);
        if(!part.Listed||part.End<=at)part.Span=Math.Min(Song.BarSpan(at,Prefs.ItemBars),Limit-at);
        Checkpoint();
        if(map!=null)MaterialTiming.Install(Song,map);
        Index=track;ClipSelection=null;ItemFocus=true;Selected.Clear();
        PutPart(Current,part);Commit();Roll.Center();
        if(reveal){Roll.Start=Song.MeasureAt(part.Vocal?part.Notes.MinBy(n=>n.Tick)?.Tick??at:at).Start;Timeline.Reveal();Timeline.Follow(at);}
        Status("アイテムを追加　"+ItemLabel+"　"+Position(at));
    }
    public void NewPart(int sound=-1,int? position=null)
    {
        int at=Math.Min(Limit-1,position??Song.GridAt(PositionTick,GridTicks));
        AddPart(new MusicItem{Sound=sound<0?Item.Sound:sound,Span=Math.Min(Song.BarSpan(at,Prefs.ItemBars),Limit-at)},at);
        Workspace.Activate("roll");Workspace.Activate("track");
    }
    public void MovePart(int destination,int at,bool duplicate=false)
    {
        var part=Item;
        if(at<0||at+part.End-part.From>Limit||destination<0||destination>=Song.Tracks.Count)return;
        if(duplicate){AddPart(part.Copy(),at,destination);return;}
        Checkpoint();
        if(destination!=Index){
            Current.Items.Remove(part);EnsurePart(Current);
            Index=destination;PutPart(Current,part);
        }
        part.Move(at);Selected.Clear();ClipSelection=null;ItemFocus=true;
        Commit();Timeline.Reveal();Roll.Start=Song.MeasureAt(at).Start;
    }
    static void EnsurePart(Track track)
    {
        if(track.Items.Count==0)track.Items.Add(new());
        track.ActiveItem=Math.Clamp(track.ActiveItem,0,track.Items.Count-1);
    }
    public void RemovePart()
    {
        if(ClipSelection!=null){DeleteNotes();return;}
        Edit(()=>{Current.Items.Remove(Item);EnsurePart(Current);Selected.Clear();ItemFocus=false;});
        Roll.Center();Status("アイテムを削除しました。");
    }
    public void SplitPart()
    {
        if(ClipSelection!=null){SplitAudio();return;}
        int at=PositionTick;
        var a=Item;
        if(at<=a.From||at>=a.End){Status("アイテムの内側に赤い再生線を移動してください。");return;}
        var b=a.Copy();int start=a.From,end=a.End;
        Edit(()=>{
            a.Resize(start,at,keepRight:false);
            b.Resize(at,end,keepLeft:false);
            Current.Items.Insert(++Current.ActiveItem,b);Selected.Clear();ItemFocus=true;
        });
        Roll.Center();Status("再生位置で 2 つのアイテムに分割しました。");
    }
    void RenameItem()
    {
        var result=Prompt("アイテム名",ClipSelection?.Name??ItemLabel,64)?.Trim();
        if(!string.IsNullOrEmpty(result))Edit(()=>{if(ClipSelection!=null)ClipSelection.Name=result;else Item.Name=result;});
    }
    ContextMenu ItemPicker()
    {
        var menu=new ContextMenu();
        if(Current.Items.Count>1)AddRollScope(menu);
        foreach(var (part,i) in Current.Items.Select((p,i)=>(p,i))){
            var row=new MenuItem{Header=$"{i+1:00}  {part.Title}",InputGestureText=ClipSelection==null&&Item==part?"✓":Position(part.From)};
            row.Click+=(_,_)=>SelectPart(Index,i);menu.Items.Add(row);
        }
        foreach(var clip in Current.Clips){
            var row=new MenuItem{Header="♪  "+clip.Name,InputGestureText=ClipSelection==clip?"✓":Position(clip.Tick)};
            row.Click+=(_,_)=>{SelectAudio(clip);Timeline.Follow(clip.Tick);};menu.Items.Add(row);
        }
        return menu;
    }
    public ContextMenu ItemMenu()=>MenuOf(("アイテム名を変更","",RenameItem),
        ("中間点・移動方法",ShortcutText("motion"),()=>OpenMotion()),
        ("長さを変更…",ShortcutText("itemLength"),SetItemLength),("トリミングを解除","",Item.Crop!=null?RestoreItemEdges:null),("音源を選択…",ShortcutText("sounds"),OpenSounds),
        ("エフェクトを追加…",ShortcutText("fx"),BrowseEffects),("アイテムを分割",ShortcutText("split"),SplitPart),
        ("コピー",ShortcutText("copy"),()=>CopyNotes()),("複製",ShortcutText("duplicate"),()=>Paste(true)),
        ("削除",ShortcutText("delete"),RemovePart),("-","",null),("このトラックのアイテム…","",()=>ShowMenu(Timeline,ItemPicker(),true)));
    void SetHeight(int value)
    {
        if(Prefs.RowHeight!=value){Prefs.RowHeight=value;SavePreferences();}Timeline.Reveal();Timeline.InvalidateVisual();
        rowHeight.Content="高さ "+(value==0?"自動":value.ToString())+" ▾";
    }
    Button rowHeight=null!;
    ContextMenu Heights()=>MenuOf(new[]{0,36,48,60,80,104,144}.Select<int,(string,string,Action?)>(v=>
        (v==0?"自動":v+" px",Prefs.RowHeight==v?"✓":"",()=>SetHeight(v))).ToArray());
}
