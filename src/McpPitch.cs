using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    object ReadPitch(JsonObject a,AudioClip clip)
    {
        var pitch=clip.Correction;
        int Tick(int frame){
            int pos=Math.Clamp(frame-clip.In,0,clip.Frames);
            return (int)Math.Round(Song.Clock.Tick(Song.Clock.Sample(clip.Tick)+(clip.Reverse?clip.Frames-pos:pos)));
        }
        var regions=(pitch?.Regions??[]).Select((part,index)=>(part,index)).Where(v=>v.part.Meets(clip))
            .Select(v=>new{v.index,start=Tick(clip.Reverse?v.part.End:v.part.Start),end=Tick(clip.Reverse?v.part.Start:v.part.End),
                centerCents=v.part.Center,targetCents=v.part.Target,shift=v.part.Shift,tighten=v.part.Strength,
                selected=clip==ClipSelection&&PitchEditor.Graph.Selected.Contains(v.index)});
        return new{analyzed=pitch!=null,bypass=pitch?.Bypass??false,regions=Page(a,regions)};
    }
    async Task McpPitch(string op,JsonObject a,CancellationToken token)
    {
        FocusTarget(a,true);
        var clip=ClipSelection??throw new ArgumentException("Choose an audio clip");
        if(op=="analyze"){
            var previous=clip.Correction;
            Require(previous==null||a.Flag("replace"),"Use replace=true to reanalyze and discard existing edits");
            await AnalyzePitch(token);
            token.ThrowIfCancellationRequested();
            Require(clip.Correction!=null&&clip.Correction!=previous&&ClipSelection==clip,"Could not detect pitches in this clip");
            return;
        }
        var pitch=clip.Correction??throw new ArgumentException("Analyze this clip first");
        if(op=="bypass"){PitchEditor.Change(pitch with{Bypass=a.Flag("enabled",true)});return;}
        HashSet<int> selected=[];
        if(a["indices"] is JsonArray list){
            foreach(var entry in list){
                int index=entry?.GetValue<int>()??-1;
                Require(index>=0&&index<pitch.Regions.Length&&pitch.Regions[index].Meets(clip),"Invalid pitch region");
                selected.Add(index);
            }
            Require(selected.Count>0||op=="select","Choose at least one pitch region");
        }
        SingerPitch change=pitch;
        switch(op){
            case "tune":
                int amount=a.Int("amount",90,0,100),tighten=a.Int("tighten",18,0,100);
                var guide=a.Flag("guide")?Song.Guidance??throw new ArgumentException("Set a scale first"):null;
                change=pitch.Edit(selected,clip,n=>n.Tune(guide,amount,tighten));break;
            case "shift":
                int shift=a.Int("cents",-1201,-1200,1200);
                change=pitch.Edit(selected,clip,n=>n with{Shift=shift});break;
            case "reset":change=pitch.Edit(selected,clip,n=>n with{Shift=0,Strength=0});break;
            case "split":
                Require(selected.Count==1,"Select one pitch region to split");
                int tick=a.Int("tick",PositionTick,clip.Tick,Song.ClipEnd(clip));
                int local=Song.Frame(tick)-Song.Frame(clip.Tick);
                int at=clip.In+(clip.Reverse?clip.Frames-local:local);
                int id=selected.Single();
                change=pitch.Split(id,at)??throw new ArgumentException("Split closer to the middle of the selected region");
                selected.Add(id+1);break;
        }
        var graph=PitchEditor.Graph;
        graph.Selected.Clear();graph.Selected.UnionWith(selected);
        PitchEditor.Change(change);PitchEditor.SelectionInfo();graph.InvalidateVisual();
        if(op=="preview")HearPitch();
    }

    void McpHistory(string op,JsonObject a)
    {
        if(op=="goto"){
            long id=a.Int("revision",-1);
            Require(History().Any(h=>h.Id==id),"Unknown revision");
            GoToHistory(id);
            Require(revision==id,"Could not restore revision");
        }else{
            long before=revision;
            GoToHistory(null,op=="redo");
            Require(revision!=before,"No further history in that direction");
        }
    }
}
