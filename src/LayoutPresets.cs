using System.Text.Json;
using static OtoRoom.Partition;
namespace OtoRoom;

internal static class LayoutPresets
{
    internal static readonly (string Label,string Hint,Func<Partition> Make)[] Factory=[
        ("標準","初期配置",Partition.Default),
        ("作曲","コード・ピアノロール",()=>Split(
            Split(Leaf("arrange","progression","tempo"),Leaf("roll","score","beat"),false,.38),
            Split(Leaf("chord","arp","backing","scale"),Leaf("track","sounds"),false,.54),true,.685)),
        ("ボーカル編集","録音・調声・歌詞",()=>Split(
            Split(Leaf("arrange","record","expression"),Leaf("utau","roll","vocaloid"),false,.38),
            Split(Leaf("tune","track","fx"),Leaf("lyrics","stamps"),false,.57),true,.69)),
        ("録音・ピッチ補正","波形・ピアノロール",()=>Split(
            Split(Leaf("arrange","mix"),Leaf("roll","motion"),false,.36),
            Split(Leaf("record","media"),Leaf("track","fx"),false,.56),true,.69)),
        ("音作り","シンセ・エフェクト",()=>Split(
            Split(Leaf("synth","roll","arrange"),Leaf("fxpanel","motion"),false,.52),
            Split(Leaf("sounds","presets"),Leaf("fx","track"),false,.5),true,.72)),
        ("ミックス","ミキサー・音量・負荷",()=>Split(
            Split(Leaf("arrange","motion"),Leaf("mix","master","fxpanel"),false,.44),
            Split(Leaf("monitor","track"),Leaf("fx","history"),false,.53),true,.708)),
        ("映像・歌詞","ビジュアライザー",()=>Split(
            Split(Leaf("visual","view"),Leaf("arrange","mix"),false,.66),
            Split(Leaf("lyrics","track"),Leaf("stamps","media"),false,.61),true,.733))
    ];
    internal static WorkspaceState Make(DockWorkspace workspace,int which)
    {
        var root=Factory[which].Make();
        if(which==0)return workspace.ParseLayout(JsonSerializer.Serialize(new WorkspaceState()));
        var hidden=workspace.All.Select(t=>t.Id).Except(root.Keys()).ToHashSet();
        // Every hidden panel retains a real slot for a later Tools command.
        foreach(string id in hidden){
            string anchor=id is "history" or "fx" or "monitor" or "actions" or "sounds" or "scale" or "lyrics"?"track":"roll";
            (root.Find(anchor)??root.Find("arrange"))!.Tabs.Add(id);
        }
        return workspace.ParseLayout(JsonSerializer.Serialize(new WorkspaceState{Root=root,Hidden=hidden}));
    }
    internal static string FilePath=>Path.Combine(Studio.SettingsFolder,"layouts.json");
    internal static SortedDictionary<string,string> Load()
    {
        var all=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(FilePath))return all;
        if(new FileInfo(FilePath).Length>4*1024*1024)throw new InvalidDataException("レイアウト一覧が大きすぎます。");
        using var data=JsonDocument.Parse(File.ReadAllText(FilePath));
        foreach(var p in data.RootElement.EnumerateObject())
            if(Valid(p.Name)&&p.Value.ValueKind==JsonValueKind.Object)all[p.Name]=p.Value.GetRawText();
            else throw new InvalidDataException("レイアウト一覧の形式を確認してください。");
        return all;
    }
    internal static bool Valid(string name)=>!string.IsNullOrWhiteSpace(name)&&name.Length<=40&&!name.Any(char.IsControl);
    internal static void Write(SortedDictionary<string,string> layouts)
    {
        var content=JsonSerializer.Serialize(layouts.ToDictionary(p=>p.Key,p=>JsonSerializer.Deserialize<JsonElement>(p.Value)));
        if(System.Text.Encoding.UTF8.GetByteCount(content)>4*1024*1024)throw new InvalidDataException("プリセットが多すぎます。不要なものを整理してください。");
        Directory.CreateDirectory(Studio.SettingsFolder);
        Atomic(FilePath,tmp=>File.WriteAllText(tmp,content));
    }
}

public partial class Studio
{
    string? previousLayout;
    internal void ApplyPreset(WorkspaceState layout,string name)
    {
        var old=Workspace.CaptureLayout();
        Workspace.ApplyLayout(layout);previousLayout=old;
        Status("レイアウト　｜　"+name);
    }
    internal void RecallLayout(string name)
    {
        var all=LayoutPresets.Load();
        if(!all.TryGetValue(name,out var json))throw new InvalidDataException("保存したレイアウトが見つかりません。");
        ApplyPreset(Workspace.ParseLayout(json),name);
    }
    internal void SaveLayout(string name)
    {
        name=name.Trim();
        if(!LayoutPresets.Valid(name))throw new ArgumentException("レイアウト名は 1 ～ 40 文字で指定してください。");
        var layouts=LayoutPresets.Load();
        layouts[name]=Workspace.CaptureLayout();
        LayoutPresets.Write(layouts);Status("この PC にレイアウトを保存しました　｜　"+name);
    }
    void ManageLayout(string? old,bool delete)
    {
        var layouts=LayoutPresets.Load();
        if(delete&&old!=null){
            if(MessageBox.Show(this,$"保存済みの「{old}」を削除しますか？\n現在の画面配置は変わりません。","レイアウト",
                MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
            layouts.Remove(old);LayoutPresets.Write(layouts);Status("レイアウトを削除しました　｜　"+old);return;
        }
        string? name=Prompt("レイアウトの名前",old??"",40)?.Trim();
        if(name==null||old==name)return;
        if(!LayoutPresets.Valid(name)){Status("レイアウト名を入力してください。");return;}
        if(layouts.ContainsKey(name)&&!string.Equals(old,name,StringComparison.OrdinalIgnoreCase)&&
           MessageBox.Show(this,$"「{name}」を上書きしますか？","レイアウト",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        if(old==null){SaveLayout(name);return;}
        string state=layouts[old];layouts.Remove(old);layouts[name]=state;
        LayoutPresets.Write(layouts);Status("名前を変更しました　｜　"+name);
    }
    internal ContextMenu LayoutMenu()
    {
        var menu=new ContextMenu();
        void Try(Action work){try{work();}catch(Exception e){Error(e);}}
        MenuItem Entry(ItemsControl parent,string name,string hint,Action? action)
        {
            var row=new MenuItem{Header=name,InputGestureText=hint};
            if(action!=null)row.Click+=(_,_)=>Try(action);
            parent.Items.Add(row);return row;
        }
        for(int i=0;i<LayoutPresets.Factory.Length;i++){
            int id=i;var p=LayoutPresets.Factory[id];
            Entry(menu,p.Label,p.Hint,()=>ApplyPreset(LayoutPresets.Make(Workspace,id),p.Label));
        }
        menu.Items.Add(new Separator());
        Entry(menu,"直前の配置と切り替え","",()=>ApplyPreset(Workspace.ParseLayout(previousLayout!),"直前の配置")).IsEnabled=previousLayout!=null;
        Entry(menu,"現在の配置を保存…","この PC",()=>ManageLayout(null,false));
        try{
            var layouts=LayoutPresets.Load();
            if(layouts.Count!=0){
                var edit=Entry(menu,"名前の変更・削除","▶",null);
                menu.Items.Add(new Separator());
                foreach(string name in layouts.Keys){
                    Entry(menu,name,"保存済み",()=>RecallLayout(name));
                    var row=Entry(edit,name,"▶",null);
                    Entry(row,"名前の変更…","",()=>ManageLayout(name,false));
                    Entry(row,"削除…","",()=>ManageLayout(name,true));
                }
            }
        }catch(Exception ex){Status("レイアウトを読み込めません　"+ex.Message);}
        return menu;
    }
}
