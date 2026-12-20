using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    void McpEffect(string op,JsonObject a)
    {
        FocusTarget(a,true);var list=Chain;
        if(op is "add" or "duplicate")Require(list.Count<32,"Rack is full");
        if(op=="savePreset"){
            string key=a.Str("key",null,32);
            Require(!Library.Presets.ContainsKey(key)&&key.Trim()!=""&&list.Count is >0 and <=32,"Choose a new preset name and a non-empty rack");
            Require(FlushVst(),CaptureIssue);
            Library.Presets[key]=aiPresets[key]=list.Select(f=>f.Copy()).ToList();return;
        }
        if(op=="preset"){
            var preset=Library.Presets[a.Str("key")];Require(preset.Count+list.Count<=32,"Rack is full");
            AppendEffects(preset);return;
        }
        int index=op=="add"?list.Count:a.Id("effect",list.Count,SelectedEffect==null?-1:list.IndexOf(SelectedEffect));
        var fx=op=="add"?OtoRoom.Effect.Create(a.Str("key")):list[index];
        if(op=="delete"){Edit(()=>list.RemoveAt(index));return;}
        if(op=="move"){MoveEffect(index,a.Id("to",list.Count));return;}
        if(op=="select"){ChooseEffect(fx);return;}
        if(op=="reset"){ResetEffect(fx);return;}
        if(op=="recipe"){
            Require(fx.External==null,"Built-in effects only");
            var pair=fx.Recipes();
            SetEffectControls(fx,a.Id("choice",2)==0?pair.Item1.Setting:pair.Item2.Setting);return;
        }
        if(op=="duplicate")fx=fx.Copy();
        int mix=a.Int("mix",fx.Mix,0,100);
        int first=fx.External==null?a.Int("a",fx.A,fx.Info.A.Low,fx.Info.A.High):fx.A;
        int second=fx.Info.B is {} b?a.Int("b",fx.B,b.Low,b.High):fx.B;
        Require(fx.Info.B!=null||!a.ContainsKey("b"),"This effect has no B control");
        string tags=a.Str("tags",fx.Labels,100);
        Edit(()=>{
            fx.Mix=mix;fx.A=first;fx.B=second;fx.Enabled=a.Flag("enabled",fx.Enabled);fx.Labels=tags;
            if(op=="add")list.Add(fx);if(op=="duplicate")list.Insert(index+1,fx);
        });
        CloseEffectsList();ChooseEffect(fx,Prefs.AutoPanel&&op=="add");
    }
    async Task McpPlugin(string op,JsonObject a,CancellationToken token)
    {
        FocusTarget(a,true);
        if(op=="attach"){
            var reg=Catalog.Find(a.Str("id",null,256))??throw new ArgumentException("Choose a plug-in registered in OtoRoom");
            Require(await UseVst(reg,a.Flag("duplicate"),false,token)!=null,"Cannot start plug-in");return;
        }
        var f=a.ContainsKey("effect")?Chain[a.Id("effect",Chain.Count)]:ClipSelection==null?Item.Generator:null;
        if(f?.External==null)throw new ArgumentException("Select an external instrument or effect");
        if(op=="remove"){Edit(()=>{if(f==Item.Generator)Item.Generator=null;else Chain.Remove(f);});return;}
        if(op=="edit"){
            int mix=a.Int("mix",f.Mix,0,100);
            Edit(()=>{f.Enabled=a.Flag("enabled",f.Enabled);f.Mix=mix;});return;
        }
        var host=Audio.Plugins.Get(f)??throw new InvalidOperationException("Plug-in is offline");
        if(op=="external"){
            Require(Vocaloid7.IsEditor(f)&&host.Healthy,"Choose a connected VOCALOID7 instrument");
            await ShowOutsideDock();return;
        }
        if(op=="close"){
            if(dockSession==host&&Workspace.Visible("vocaloid"))Workspace.Toggle("vocaloid");
            host.CloseEditor();return;
        }
        if(op is "show" or "controls"){await ShowVst(f,op=="controls");return;}
        uint id=a["parameter"]?.GetValue<uint>()??throw new ArgumentException("Parameter id required");
        double value=a["value"]?.GetValue<double>()??-1;
        Require(value is >=0 and <=1&&host.Controls.Any(c=>c.Id==id),"Unknown parameter or invalid normalized value");
        host.Set(id,value);host.Refresh();RecordVst(f,false);RefreshVstPanel();
    }
    void McpMaterial(string op,JsonObject a)
    {
        int i=a.Id("material",Song.Materials.Count);var m=Song.Materials[i];
        switch(op){
            case "remove":Edit(()=>Song.Materials.Remove(m));break;
            case "rename":string name=a.Str("name");Edit(()=>m.Name=name);break;
            case "preview":if(m.Audio!=null)Audio.AuditionClip(m.Audio,!testing);else Audio.TryMidi(m,!testing);break;
            case "place":Require(PlaceMaterial(i,Target(a),a.Int("tick",PositionTick,0,Limit-1),a.Flag("useTempo")),"Cannot place material here");break;
        }
    }
    void McpLabels(JsonObject a)
    {
        var id=a.Str("id");
        Require(Instruments.All.Select((v,i)=>"i."+i).Contains(id)||Effects.All.Any(e=>"f."+e.Key==id),"Unknown library id");
        if(a.ContainsKey("tags")){
            var value=string.Join(" ",Tags(a.Str("tags",null,100)));
            aiLabels.Set(id,Library.Labels.GetValueOrDefault(id),value);
            Library.Labels[id]=value;
        }
        if(a.ContainsKey("favorite")){
            bool mark=a.Flag("favorite");aiStars.Set(id,Library.Stars.Contains(id),mark);
            if(mark)Library.Stars.Add(id);else Library.Stars.Remove(id);
        }
        SoundBrowser.Refresh(true);FxBrowser.Refresh(true);Inspector();
    }
    void McpPlay(string op,JsonObject a)
    {
        int tick=a.Int("tick",PositionTick,0,Song.Duration);
        int pitch=a.Int("pitch",60,0,127),velocity=a.Int("velocity",DefaultVel,1,127);
        int sound=a.Id("sound",Sounds.Length,Item.Sound);
        Audio.Loop=a.Flag("loop",Audio.Loop);Audio.Click=a.Flag("click",Audio.Click);
        if(a.ContainsKey("tick")||op=="seek")Seek(tick);
        switch(op){
            case "play":if(!Audio.Playing)PlayPause();break;
            case "pause":if(Audio.Playing)PlayPause();break;
            case "stop":Stop();break;
            case "silence":Audio.StopPreview();break;
            case "audition":Audio.Audition(sound,!testing,Song.TempoAt(PositionTick));break;
            case "preview":Audio.Preview(Current,pitch,velocity,!testing,Selected.FirstOrDefault());break;
        }
        Transport();
    }
    void McpSong(string op,JsonObject a)
    {
        Require(op=="set","Only the open project can be edited");
        int n=a.Int("numerator",Song.Numerator,1,16),d=a.Int("denominator",Song.Denominator,2,16);
        int master=a.Int("master",Song.Master,0,100),bpm=a.Int("bpm",Song.Bpm,30,300);
        Require(ValidMeter(n,d),"Invalid meter");
        var copy=Song.Copy();copy.Bpm=bpm;copy.Numerator=n;copy.Denominator=d;
        int bars=a.Int("bars",Math.Max(copy.RequiredBars,Song.Bars),copy.RequiredBars,MaxBars);
        Edit(()=>{Song.Bpm=bpm;Song.Numerator=n;Song.Denominator=d;Song.Bars=bars;Song.Master=master;});
    }
    void McpWindow(string op,JsonObject a)
    {
        if(op=="layout"){
            int preset=a.Id("preset",LayoutPresets.Factory.Length);
            ApplyPreset(LayoutPresets.Make(Workspace,preset),LayoutPresets.Factory[preset].Label);return;
        }
        if(op=="reset"){Workspace.Restore();return;}
        if(op=="showAll"){Workspace.ShowAll();return;}
        if(op=="view"){View.Single=a.Flag("single");Workspace.Activate("view");return;}
        if(op=="score"){
            if(a.ContainsKey("clef"))Score.Clef(a.Int("clef",0,0,3));
            if(a.ContainsKey("page"))Score.Turn(a.Int("page",0,-512,512));
            if(a.ContainsKey("zoom"))Score.Scale(a.Int("zoom",2,0,6));
            Workspace.Activate("score");return;
        }
        var id=a.Str("id");Require(id!="mcp"&&Workspace.All.Any(t=>t.Id==id),"Unknown or protected window");
        switch(op){
            case "show":Workspace.Activate(id);break;
            case "hide":if(Workspace.Visible(id))Workspace.Toggle(id);break;
            case "float":Workspace.Activate(id);Workspace.Float(id);break;
            case "enlarge":
                Require(id=="vocaloid","Choose the VOCALOID7 editor");
                bool enlarge=a.Flag("enabled",true);
                if(enlarge&&!Workspace.IsCurrent(id))Workspace.Activate(id);
                if(enlarge!=Workspace.Enlarged(id))Workspace.ToggleEnlarge(id);
                break;
            case "dock":
                string target=a.Str("target");
                Require(target!="mcp"&&Workspace.All.Any(t=>t.Id==target),"Unknown or protected target");
                string zone=a.Str("zone","center") switch{"top"=>"上","bottom"=>"下","left"=>"左","right"=>"右",_=>"中央"};
                Workspace.Place(id,target,zone);break;
            case "navigate":
                Board view=id switch{"roll"=>Roll,"arrange"=>Timeline,"utau"=>VocalRoll,_=>throw new ArgumentException("Choose roll, arrange or utau")};
                if(a.ContainsKey("tick"))view.Start=a.Int("tick",0,0,Song.Duration);
                if(a.ContainsKey("zoom"))view.Zoom(a.Int("zoom",0,-30,30));
                if(view is PianoRoll roll)roll.Top=a.Int("top",roll.Top,0,127);
                view.InvalidateVisual();Workspace.Activate(id);break;
        }
    }
    // New shortcuts must be reviewed before becoming remotely callable.
    // File dialogs, registration, clipboard access outside the score and
    // switching projects are never routed through an application shortcut.
    static bool AiCommand(string id)=>id.StartsWith("roll.",StringComparison.Ordinal)||id is
        "play" or "stop" or "home" or "end" or "back" or "forward" or "loop" or "click" or
        "undo" or "redo" or "redo2" or "all" or "copy" or "cut" or "paste" or "duplicate" or "delete" or "split" or
        "clear" or "up" or "down" or "octaveUp" or "octaveDown" or "left" or "right" or "quantize" or "variation" or
        "previousLyric" or "nextLyric" or "item" or "track" or "mute" or "solo" or "arp" or "addStamp" or "beat" or
        "visual" or "progression" or "scale" or "master" or "motion" or "tempo" or "synth" or "lyrics" or "stamps" or
        "utau" or "tune" or "expression" or "history" or "clipReverse" or "center" or
        "sounds" or "fxpanel" or "actions" or "view" or "score" or "settings" or "media" or "roll" or "mix" or "props" or "timeline";
    void McpCommand(JsonObject a)
    {
        var command=Shortcuts.SingleOrDefault(s=>s.Id==a.Str("id"))??throw new ArgumentException("Unknown command id");
        Require(AiCommand(command.Id),"Use a current-project command from catalog/commands");
        if(a.ContainsKey("gesture")){
            Require(AssignShortcut(command.Id,a.Str("gesture"),out var why),why);return;
        }
        command.Execute();
    }
    void McpSettings(JsonObject a)
    {
        int grid=a.Int("grid",GridTicks),length=a.Int("length",LengthTicks),velocity=a.Int("velocity",DefaultVel,1,127);
        int width=a.Int("videoWidth",Prefs.VideoWidth),rate=a.Int("videoRate",Prefs.VideoRate),row=a.Int("rowHeight",Prefs.RowHeight,0,144);
        Require(Units.Contains(grid)&&Units.Contains(length),"Use tick lengths 384,192,96,48,32,24,16 or 12");
        Require(width is 960 or 1280 or 1920&&rate is 24 or 30 or 60,"Invalid video preset");Require(row==0||row>=32,"Use 0 or 32..144 px");
        int beats=a.Int("viewBeats",Prefs.ViewBeats,2,24),range=a.Int("viewRange",Prefs.ViewRange,0,2),brightness=a.Int("viewBrightness",Prefs.ViewBrightness,0,100);
        int size=a.Int("itemBars",Prefs.ItemBars,1,16),tool=a.Int("noteTool",(int)Roll.Tool,0,4),wheel=a.Int("wheel",Prefs.Wheel,0,4);
        Prefs.VideoRate=rate;Prefs.VideoWidth=width;Prefs.Wheel=wheel;Prefs.ItemBars=size;
        Prefs.Grid=GridTicks=grid;Prefs.Length=LengthTicks=length;Prefs.Velocity=DefaultVel=velocity;
        Prefs.ViewBeats=beats;Prefs.ViewRange=range;Prefs.ViewBrightness=brightness;
        Prefs.Follow=a.Flag("follow",Prefs.Follow);Prefs.Preview=a.Flag("preview",Prefs.Preview);
        Prefs.Glow=a.Flag("glow",Prefs.Glow);Prefs.LightKeys=a.Flag("lightKeys",Prefs.LightKeys);Prefs.ShowNames=a.Flag("showNames",Prefs.ShowNames);
        Prefs.ScoreAutoScroll=a.Flag("scoreAutoScroll",Prefs.ScoreAutoScroll);ShowGhost(a.Flag("showGhost",Prefs.ShowGhost));
        Prefs.ShowLyrics=a.Flag("showLyrics",Prefs.ShowLyrics);Prefs.AutoPanel=a.Flag("autoPanel",Prefs.AutoPanel);
        SetHeight(row);SetRollTool((RollTool)tool,false);
        SetPreferencesTab(shortcutsOpen);RefreshAll();
    }
}
