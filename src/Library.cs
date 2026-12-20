using System.Text.Json;
namespace OtoRoom;

// Labels and favorites are library preferences, not part of a particular song.
public sealed class LibraryPreferences
{
    public HashSet<string> Stars {get;set;}=[];
    public Dictionary<string,string> Labels {get;set;}=[];
    public Dictionary<string,List<Effect>> Presets {get;set;}=[];
    static string Config=>Path.Combine(Studio.SettingsFolder,"library.json");
    public static LibraryPreferences Read()
    {
        try
        {
            if(File.Exists(Config)&&JsonSerializer.Deserialize<LibraryPreferences>(File.ReadAllText(Config)) is {Stars:not null,Labels:not null,Presets:not null} saved &&
                saved.Presets.All(p=>p.Value is {Count:>=1 and <=32}&&p.Value.All(f=>f!=null&&f.Valid())) &&
                saved.Labels.Values.All(v=>v!=null))
                return saved;
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){}
        return new();
    }
    public void Save()
    {
        Directory.CreateDirectory(Studio.SettingsFolder);
        Atomic(Config,path=>File.WriteAllText(path,JsonSerializer.Serialize(this)));
    }
}

public sealed record LibraryItem(string Id,string Name,string Category,string Keywords,string Description,int Index)
{
    internal string? Package {get;init;}
    internal PluginEntry? Extension {get;init;}
}

public sealed class LibraryView:DockPanel
{
    readonly Studio owner;
    readonly bool sounds;
    readonly LibraryItem[] factory;
    LibraryItem[] catalog=[];
    internal IEnumerable<LibraryItem> Extensions=>catalog.Skip(factory.Length);
    internal void ReloadPlugins()
    {
        var all=new List<LibraryItem>(factory);
        foreach(var pack in owner.RoomPlugins.Active){
            IEnumerable<PluginEntry> entries=sounds?pack.Instruments:pack.Effects;
            foreach(var entry in entries){
                string id=(sounds?"i.":"f.")+"otoroomp:"+pack.Id+"/"+entry.Id;
                string keywords=string.Join(" ",entry.Tags,pack.Name,pack.Author,pack.Id,entry.Id,"otoroomp");
                all.Add(new(id,entry.Name,RoomPlugin.Category,keywords,entry.Description==""?pack.Name:entry.Description,all.Count)
                    {Package=pack.Id,Extension=entry});
            }
        }
        catalog=all.ToArray();
        if(category==RoomPlugin.Category&&catalog.Length==factory.Length)category="";
    }
    internal LibraryItem At(int index)=>catalog[index];
    string Role(LibraryItem item)=>sounds&&item.Extension==null?Instruments.All[item.Index].Role:"";
    readonly StackPanel rows=new();
    readonly TextBox search;
    readonly Button filter,star,latest;
    const string Additions="0.0.17";
    internal void FilterAdditions()=>SelectCategory(category==Additions?"":Additions);
    readonly Button? newSynths,synthGroup;
    readonly ScrollViewer scroll;
    readonly TextBlock caption=Label("",12,Muted);
    readonly Dictionary<int,Button> listen=[];
    readonly Dictionary<int,Border> rowById=[];
    string category="";
    string synthRole="";
    bool favorites,newOnly;
    int lastPreview=-1;
    public LibraryView(Studio studio,bool instruments)
    {
        owner=studio;sounds=instruments;
        factory=sounds?
            Instruments.All.Select((s,i)=>new LibraryItem("i."+i,s.Name,s.Category,s.Keywords,
                s.Detail.Length>0?s.Detail:"試聴して音色名をクリックすると選択中のアイテムに適用します。",i)).ToArray():
            Effects.All.Select((f,i)=>new LibraryItem("f."+f.Key,f.Name,f.Category,f.Tags,f.Description,i)).ToArray();
        ReloadPlugins();
        var head=this.Put(new DockPanel{Height=27,Background=B(Header)},Dock.Top);
        if(!sounds)head.Put(Icon("\uE72B",owner.CloseEffectsList,"エフェクトの編集に戻る",29,13));
        head.Put(caption,margin:7);
        var query=this.Put(new DockPanel{Height=27,Margin=new(5,5,5,4)},Dock.Top);
        star=query.Put(Icon("\uE734",()=>{favorites=!favorites;Refresh();},"お気に入りだけを表示",27,14),Dock.Right);
        filter=query.Put(UI.Drop("全分類 ▾",GroupMenu,"カテゴリ・タグで絞り込む"),Dock.Right);
        filter.Background=B(Edge);filter.Width=94;filter.Height=26;filter.Padding=new(4,0,4,0);
        latest=query.Put(Btn(Label("新着",11.5,Accent,true),FilterAdditions,Additions+" で加わった"+(sounds?"楽器":"エフェクト")+"だけを表示 / 解除",40,25,Edge),Dock.Right,2);
        var find=query.Put(new Grid{Margin=new(0,0,4,0)});
        search=find.Put(new TextBox{FontFamily=Face,FontSize=12.5,Height=26,MaxLength=70,Padding=new(5,0,19,0)});
        var prompt=find.Put(Label("名前・タグを検索",11.5,Muted));
        prompt.Margin=new(6,0,20,0);prompt.IsHitTestVisible=false;
        var clear=find.Put(Icon("\uE8BB",()=>{search.Clear();owner.Focus();},"検索を解除",20,10,Muted));
        clear.HorizontalAlignment=HorizontalAlignment.Right;clear.Visibility=Visibility.Collapsed;clear.Height=22;
        search.TextChanged+=(_,_)=>{
            clear.Visibility=search.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
            prompt.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Refresh();
        };
        search.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){search.Clear();owner.Focus();e.Handled=true;}
            else if(e.Key==Key.Enter){owner.Focus();e.Handled=true;}
        };
        if(sounds)
        {
            var help=this.Put(new DockPanel{Height=26,Margin=new(5,0,5,4)},Dock.Top);
            newSynths=help.Put(Btn(Label($"追加シンセ {SynthBank.Entries.Length}",11.5),()=>{
                newOnly=!newOnly;
                category=newOnly||synthRole!=""?"シンセ":"";
                Refresh();
            },"追加したシンセだけを表示 / 解除",94,25));
            synthGroup=help.Put(UI.Drop("シンセ ▾",SynthMenu,"シンセを用途で絞り込む"),margin:3);
            synthGroup.Width=82;synthGroup.Height=25;synthGroup.Padding=new(1);
            help.Put(Label("▷ 試聴　＋ 追加",11,Muted),margin:2).ToolTip="▷ で試聴 / 停止　音色名で適用　＋ で新規アイテム";
        }
        scroll=this.Put(new ScrollViewer{Content=rows,Focusable=false,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Refresh();
    }
    static string ShortRole(string role)=>role switch{
        SynthBank.Steps=>"アルペジオ等",SynthBank.Bell=>"ベル・FX",SynthBank.Keys=>"コード系",_=>role
    };
    ContextMenu SynthMenu()
    {
        var menu=new ContextMenu();
        void Option(string title,string role,int count)
        {
            bool active=category=="シンセ"&&synthRole==role;
            var opt=new MenuItem{Header=title,InputGestureText=(active?"✓  ":"")+count+" 音色"};
            opt.Click+=(_,_)=>{category="シンセ";synthRole=role;Refresh();};
            menu.Items.Add(opt);
        }
        var available=Instruments.All.Skip(newOnly?SynthBank.Start:0).Where(s=>s.Role.Length!=0).ToArray();
        Option(newOnly?"追加シンセすべて":"シンセすべて","",available.Length);
        menu.Items.Add(new Separator{Opacity=.3});
        foreach(string role in SynthBank.Roles)Option(role,role,available.Count(s=>s.Role==role));
        menu.Items.Add(new Separator{Opacity=.3});
        var reset=new MenuItem{Header="全音色に戻る"};
        reset.Click+=(_,_)=>{SelectCategory("");};
        menu.Items.Add(reset);
        return menu;
    }
    void SelectCategory(string key)
    {
        category=key;newOnly=false;synthRole="";Refresh();
    }
    ContextMenu GroupMenu()
    {
        var menu=new ContextMenu();
        void Option(string text,string key)
        {
            var opt=new MenuItem{Header=text,InputGestureText=category==key?"✓":""};
            opt.Click+=(_,_)=>SelectCategory(key);
            menu.Items.Add(opt);
        }
        Option("すべての分類","");
        Option(Additions+" の新着",Additions);
        Option("0.0.16 の追加分","0.0.16");
        foreach(var group in catalog.Select(item=>item.Category).Distinct())Option(group,group);
        var custom=catalog.SelectMany(i=>Tags(owner.Library.Labels.GetValueOrDefault(i.Id,""))).Distinct().ToArray();
        if(custom.Length>0)menu.Items.Add(new Separator{Opacity=.3});
        foreach(var tag in custom)Option("#"+tag,"#"+tag);
        return menu;
    }
    public IEnumerable<LibraryItem> Matching(string query)
    {
        string[] terms=Tags(query);
        foreach(var item in catalog)
        {
            string labels=owner.Library.Labels.GetValueOrDefault(item.Id,"");
            if(favorites&&!owner.Library.Stars.Contains(item.Id))continue;
            if(category is Additions or "0.0.16"){
                if(!item.Keywords.EndsWith(" "+category,StringComparison.Ordinal))continue;
            }
            else if(category!=""&&category!=item.Category&&!(category.StartsWith('#')&&Tags(labels).Contains(category[1..])))continue;
            if(newOnly&&!SynthBank.Contains(item.Index))continue;
            string role=Role(item);
            if(synthRole!=""&&role!=synthRole)continue;
            var text=string.Join(" ",item.Name,item.Category,role,item.Keywords,labels,item.Description);
            if(terms.All(term=>text.Contains(term,StringComparison.OrdinalIgnoreCase)))yield return item;
        }
    }
    public void OnTrack()
    {
        string target=sounds?owner.ClipSelection==null?owner.ItemLabel:"新規アイテム":owner.FxTarget;
        caption.Text=sounds?$"適用先  {target}　｜　{rows.Children.Count} / {catalog.Length} 音色":$"追加先  {target}　｜　{rows.Children.Count} / {catalog.Length} 件";
        caption.Foreground=B(owner.Current.Tint);
        if(!sounds)return;
        int current=SelectedSound;
        foreach(var (id,row) in rowById)
        {
            bool active=id==current;
            row.Background=B(active?"#314644":Bg);
            row.BorderBrush=B(active?Accent:"#414346");
        }
    }
    int SelectedSound=>owner.ClipSelection!=null||owner.Item.Vocal||owner.Item.Generator!=null?-1:
        owner.Item.Tone?.Plugin is {} origin?Extensions.FirstOrDefault(i=>i.Id=="i.otoroomp:"+origin.Key)?.Index??-1:owner.Current.Sound;
    public void FocusSound()
    {
        OnTrack();
        if(sounds&&rowById.TryGetValue(SelectedSound,out var row))row.BringIntoView();
    }
    public void UpdatePreview()
    {
        if(!sounds)return;
        int current=owner.Audio.PreviewSound;if(current==lastPreview)return;
        lastPreview=current;
        foreach(var (key,btn) in listen)
        {
            bool on=key==current;btn.Content=Glyph(on?"\uE71A":"\uE768",13,on?Dark:Accent);
            btn.Background=B(on?Accent:"#383C40");
        }
    }
    public void Refresh(bool keep=false)
    {
        double y=scroll.VerticalOffset;
        rows.Children.Clear();listen.Clear();rowById.Clear();
        filter.Content=Label((category==""?"全分類":category)+"  ▾",12);
        if(newSynths!=null&&synthGroup!=null){
            Mark(newSynths,newOnly);
            string title=synthRole!=""?ShortRole(synthRole):category=="シンセ"?"用途別":"シンセ";
            synthGroup.Content=Label(title+" ▾",11.5);
            Mark(synthGroup,synthRole!="");
            if(!newOnly)newSynths.Background=B(Edge);
            if(synthRole=="")synthGroup.Background=B(Edge);
        }
        Mark(latest,category==Additions);
        star.Content=Glyph(favorites?"\uE735":"\uE734",14,favorites?"#F8CA6D":Muted);
        foreach(var item in Matching(search.Text))
        {
            int idx=item.Index;
            var row=new DockPanel{Height=sounds?46:64,LastChildFill=true,Margin=new(3,0,3,0)};
            var frame=Box(row,Bg);
            frame.BorderThickness=new(2,0,0,1);frame.BorderBrush=B(Edge);
            rows.Put(frame);rowById[idx]=frame;
            if(sounds)
                listen[idx]=row.Put(Btn(Glyph("\uE768",13,Accent),()=>owner.PreviewPhrase(idx),"試聴 / 停止　"+item.Name,29,28,Edge),margin:3);
            else row.Put(Icon("\uE710",()=>owner.InsertEffect(idx),"追加　"+item.Name,29,14,Accent),margin:2);
            bool favorite=owner.Library.Stars.Contains(item.Id);
            var fav=row.Put(Icon(favorite?"\uE735":"\uE734",()=>{owner.Favorite(item.Id);Refresh(true);},
                favorite?"お気に入りから削除":"お気に入りに追加",24,13,favorite?"#FFCE70":Muted),Dock.Right);
            if(sounds)row.Put(Icon("\uE710",()=>owner.ApplySound(idx,true),"この音源でアイテムを追加　"+item.Name,23,12,Muted),Dock.Right);
            row.Put(Btn(Label("#",15,Muted),()=>{owner.EditLibraryTags(item);Refresh(true);},"自分のタグを編集",21,25),Dock.Right);
            var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var name=body.Put(new DockPanel());
            string role=Role(item);
            name.Put(Label(role==""?item.Category:ShortRole(role),10.5,"#A2CFCB"),Dock.Right,3);
            name.Put(Label(item.Name,12.5,Ink,true));
            string custom=owner.Library.Labels.GetValueOrDefault(item.Id,"");
            var keywords=Tags(custom+" "+item.Keywords);
            string tags=string.Join("  ",keywords.Select(t=>"#"+t));
            if(!sounds)body.Put(Label(item.Description,11.5,"#D6DCE3")).ToolTip=item.Description;
            var summary=sounds&&idx>=SynthBank.Start?string.Join("  ",keywords.Take(3).Select(t=>"#"+t)):tags;
            body.Put(Label(summary,10.5,Muted));
            var choose=row.Put(Btn(body,()=>{if(sounds)owner.ApplySound(idx,false);else owner.InsertEffect(idx);},item.Name+"　"+item.Description+"\n"+tags,double.NaN,sounds?43:61));
            choose.Padding=new(4,1,3,1);choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        }
        OnTrack();lastPreview=int.MinValue;UpdatePreview();
        if(rows.Children.Count==0)
        {
            var message=rows.Put(Label(favorites?"該当するお気に入りがありません":"該当する項目がありません",12,Muted));
            message.Margin=new(10,10,5,6);
            rows.Put(Btn("絞り込みを解除",()=>{favorites=false;search.Clear();SelectCategory("");},null,126,25,Edge));
        }
        scroll.ScrollToVerticalOffset(keep?y:0);
    }
}

public partial class Studio
{
    public LibraryPreferences Library {get;private set;}=new();
    public LibraryView SoundBrowser {get;private set;}=null!;
    public LibraryView FxBrowser {get;private set;}=null!;
    readonly Grid fxPage=new();
    readonly DockPanel rack=new();
    readonly StackPanel fxRows=new();
    readonly TextBlock fxName=Label("",12,Ink,true);
    readonly TextBlock fxCount=Label("",11,Muted);
    ScrollViewer fxScroll=null!;
    bool OnClip=>ClipSelection!=null;
    public List<Effect> Chain=>ClipSelection?.Effects??Item.Effects;
    public string FxTarget=>ClipSelection?.Name??ItemLabel;
    void BuildLibraries()
    {
        if(!testing)Library=LibraryPreferences.Read();
        SoundBrowser=new(this,true);FxBrowser=new(this,false);
        Workspace.AddPanel("sounds","音源","\uE8D6",SoundBrowser,Row());
        var bar=rack.Put(new DockPanel{Height=34,Background=B(Header)},Dock.Top);
        bar.Put(HintFor(Btn(Pair("\uE710","追加",Ink,12),BrowseEffects,"エフェクトを追加",67,24,"#465359"),"fx"),Dock.Right,5);
        var presets=bar.Put(UI.Drop("チェーン ▾",PresetMenu,"エフェクトの組み合わせを保存・追加"),Dock.Right);
        presets.Padding=new(4,0,4,0);presets.Height=24;presets.FontSize=12;
        bar.Put(fxCount,Dock.Right,3);
        bar.Put(fxName,margin:5);
        fxScroll=rack.Put(new ScrollViewer{Content=fxRows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
        fxPage.Put(rack);fxPage.Put(FxBrowser);FxBrowser.Visibility=Visibility.Collapsed;
        Workspace.AddPanel("fx","エフェクト","\uE9D9",fxPage,Row());
        Workspace.AddPanel("media","音声素材","\uE8B7",BuildMediaPanel(),Row());
    }
    public void Favorite(string id)
    {
        if(!Library.Stars.Add(id))Library.Stars.Remove(id);SaveLibrary();
    }
    public void EditLibraryTags(LibraryItem item)
    {
        var value=Prompt(item.Name+" のタグ（空白で区切る）",Library.Labels.GetValueOrDefault(item.Id,""),90);
        if(value==null)return;
        Library.Labels[item.Id]=string.Join(" ",Tags(value));
        SaveLibrary();Inspector();EffectRack();
    }
    void SaveLibrary()
    {
        if(testing)return;
        try{GlobalLibrary().Save();}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Status("タグの保存に失敗しました　"+ex.Message);}
    }
    public void OpenSounds()
    {
        Workspace.Activate("sounds");
        Dispatcher.BeginInvoke(()=>SoundBrowser.FocusSound());
    }
    public void PreviewPhrase(int index)
    {
        try
        {
            if(SoundBrowser.At(index) is {Extension:PluginInstrument entry,Package:{} package} row){
                if(Audio.PreviewSound==index)Audio.StopPreview();
                else{
                    var phrase=Instruments.Phrase(entry.BaseSound);
                    phrase.Item.Tone=entry.Patch(package);
                    Audio.TryNotes(phrase,4*Beat,SynthBank.Synced(entry.BaseSound)?Song.TempoAt(PositionTick):120,index,!testing);
                }
                SoundBrowser.UpdatePreview();
                Status(Audio.PreviewSound==index?"試聴中　"+row.Name+"　・　"+row.Description:"試聴を停止しました");
                return;
            }
            Audio.Audition(index,!testing,Song.TempoAt(PositionTick));
            SoundBrowser.UpdatePreview();
            string detail=Instruments.All[index].Detail;
            Status(Audio.PreviewSound==index?$"試聴中　{Sounds[index]}　・　{(detail==""?"もう一度押すと停止":detail)}":"試聴を停止しました");
        }
        catch(Exception ex){Status("試聴できません　"+ex.Message);}
    }
    public void ApplySound(int index,bool add)
    {
        Audio.StopPreview();
        var row=SoundBrowser.At(index);
        var instrument=row.Extension as PluginInstrument;
        var tone=instrument?.Patch(row.Package!);
        int sound=instrument?.BaseSound??index;
        if(add||ClipSelection!=null||instrument!=null&&(Item.Vocal||Item.Generator!=null)){
            if(tone==null)NewPart(index);
            else{
                int at=Math.Min(Limit-1,Song.GridAt(PositionTick,GridTicks));
                AddPart(new MusicItem{Sound=sound,Tone=tone,Span=Math.Min(Song.BarSpan(at,Prefs.ItemBars),Limit-at)},at);
                Workspace.Activate("roll");Workspace.Activate("track");
            }
        }else if(Item.Sound!=sound||Item.Vocal||Item.Generator!=null||Item.Tone?.Plugin!=null||tone!=null)
        {
            Edit(()=>{
                Item.Singer=Item.SingerName="";Item.Generator=null;
                if(Item.Sound!=sound||Item.Tone?.Plugin!=null||tone!=null)Item.Tone=tone;
                Item.Sound=sound;
            },"音源を変更");
            Roll.Center();
        }
        Status(ItemLabel+" の音源を "+row.Name+" に設定しました。");
    }
    public void BrowseEffects()
    {
        Workspace.Activate("fx");rack.Visibility=Visibility.Collapsed;
        FxBrowser.Visibility=Visibility.Visible;FxBrowser.OnTrack();
    }
    public void CloseEffectsList(){FxBrowser.Visibility=Visibility.Collapsed;rack.Visibility=Visibility.Visible;}
    public void InsertEffect(int index)
    {
        if(Chain.Count>=32){Status("エフェクトは各リスト 32 個までです。");return;}
        var row=FxBrowser.At(index);
        var fx=row.Extension is PluginEffect effect?effect.Create(row.Package!):OtoRoom.Effect.Create(Effects.All[index].Key);
        CloseEffectsList();Edit(()=>Chain.Add(fx));ChooseEffect(fx,Prefs.AutoPanel);
        Dispatcher.BeginInvoke(()=>fxScroll.ScrollToEnd());
        Status(fx.Info.Name+" を追加しました。上から順に処理します。");
    }
}
