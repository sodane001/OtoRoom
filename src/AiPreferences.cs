using System.Text.Json;
using System.Text.Json.Nodes;
namespace OtoRoom;

public partial class Studio
{
    // Only revert fields still carrying their AI-assigned value. A later
    // manual edit to another preference must still be saved normally.
    sealed class Overrides<T>:Dictionary<string,(T Original,T Assigned)>
    {
        internal void Set(string key,T before,T after)
        {
            if(EqualityComparer<T>.Default.Equals(before,after))return;
            T original=Resolve(key,before);
            if(EqualityComparer<T>.Default.Equals(original,after))Remove(key);
            else this[key]=(original,after);
        }
        internal T Resolve(string key,T current)=>TryGetValue(key,out var pair)&&
            EqualityComparer<T>.Default.Equals(current,pair.Assigned)?pair.Original:current;
    }
    static void RestoreDictionary(Overrides<string?> changes,Dictionary<string,string> values)
    {
        foreach(string key in changes.Keys){
            var original=changes.Resolve(key,values.GetValueOrDefault(key));
            if(original==null)values.Remove(key);else values[key]=original;
        }
    }
    readonly Overrides<string?> aiOptions=new(),aiBindings=new(),aiLabels=new();
    readonly Overrides<bool> aiStars=new();
    readonly Dictionary<string,List<Effect>> aiPresets=[];
    readonly Overrides<string> aiLayout=new();
    bool applyingAiOptions;

    void WithLocalLayout(Action change)
    {
        string before=Workspace.CaptureLayout();
        try{change();}
        finally{aiLayout.Set("workspace",before,Workspace.CaptureLayout());}
    }
    internal string GlobalLayout(string current)=>aiLayout.Resolve("workspace",current);

    JsonObject Options()=>JsonSerializer.SerializeToNode(Prefs)!.AsObject();
    void WithLocalPreferences(Action change)
    {
        var before=Options();
        applyingAiOptions=true;
        try{change();}
        finally{
            applyingAiOptions=false;
            var after=Options();
            foreach(var (key,value) in after){
                if(key==nameof(Preferences.Bindings)){
                    var old=before[key]!.AsObject();var next=value!.AsObject();
                    foreach(var id in old.Select(v=>v.Key).Union(next.Select(v=>v.Key)))
                        aiBindings.Set(id,old[id]?.ToString(),next[id]?.ToString());
                }else aiOptions.Set(key,before[key]?.ToJsonString(),value?.ToJsonString());
            }
        }
    }
    internal Preferences GlobalPreferences()
    {
        if(aiOptions.Count==0&&aiBindings.Count==0)return Prefs;
        var data=Options();
        foreach(string key in aiOptions.Keys)data[key]=JsonNode.Parse(aiOptions.Resolve(key,data[key]!.ToJsonString())!);
        var result=data.Deserialize<Preferences>()!;
        RestoreDictionary(aiBindings,result.Bindings);
        return result;
    }
    internal LibraryPreferences GlobalLibrary()
    {
        if(aiLabels.Count==0&&aiStars.Count==0&&aiPresets.Count==0)return Library;
        var result=new LibraryPreferences{Labels=new(Library.Labels),Stars=new(Library.Stars),Presets=new(Library.Presets)};
        RestoreDictionary(aiLabels,result.Labels);
        foreach(string key in aiStars.Keys){
            if(aiStars.Resolve(key,result.Stars.Contains(key)))result.Stars.Add(key);else result.Stars.Remove(key);
        }
        foreach(var (id,preset) in aiPresets)if(result.Presets.GetValueOrDefault(id)==preset)result.Presets.Remove(id);
        return result;
    }
    void RestoreAiPreferences()
    {
        if(aiLayout.Count>0){
            string now=Workspace.CaptureLayout(),original=GlobalLayout(now);
            aiLayout.Clear();
            if(now!=original)Workspace.ApplyLayout(Workspace.ParseLayout(original));
        }
        if(aiOptions.Count!=0||aiBindings.Count!=0){
            Prefs=GlobalPreferences();aiOptions.Clear();aiBindings.Clear();
            GridTicks=Prefs.Grid;LengthTicks=Prefs.Length;DefaultVel=Prefs.Velocity;
            SetRollTool((RollTool)Prefs.NoteTool,false);ShowGhost(Prefs.ShowGhost);
            RefreshUnits();Reindex();UpdateHints();RefreshKeyList();RefreshOperations();
            SetPreferencesTab(shortcutsOpen);View.Refresh();
        }
        if(aiLabels.Count!=0||aiStars.Count!=0||aiPresets.Count!=0){
            Library=GlobalLibrary();aiLabels.Clear();aiStars.Clear();aiPresets.Clear();
            SoundBrowser.Refresh(true);FxBrowser.Refresh(true);
        }
    }
}
