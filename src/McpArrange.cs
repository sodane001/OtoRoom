using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    void McpArrange(string op,JsonObject a)
    {
        var guide=Song.Guide;
        if(op is "scale" or "estimate"){
            if(op=="estimate"){
                var melody=MelodyOf(Song.Tracks[Target(a)]);
                Require(melody.Length!=0,"Choose a track with a melody");
                guide=ScaleGuide.Estimate(Song,melody);
            }
            SetScale(new ScaleGuide(a.Id("root",12,guide.Root),a.Id("mode",ScaleGuide.Scales.Length,guide.Mode),
                a.Flag("visible",Song.Guidance?.Visible??true),a.Flag("snap",Song.Guide.Snap)));
            return;
        }
        if(op=="align"){
            FocusTarget(a);
            Require(Selected.Count>0,"Select notes first");AlignNotes();return;
        }
        if(op=="progression"){
            Require(a.ContainsKey("template")!=a.ContainsKey("steps"),"Use steps or template");
            if(a["steps"] is JsonArray steps){
                Require(steps.Count<=1024,"A progression supports at most 1024 chords");
                var entries=steps.Select(node=>{
                    var step=McpRow(node,"root","chordType","octave","inversion","beats");
                    var chord=new ChordStep(step.Id("root",12),step.Id("chordType",ChordSpec.Kinds.Length),step.Int("octave",3,0,7),
                        step.Int("inversion",0,0,6),step.Int("beats",0,-1,32));
                    Require(chord.Valid(),"Invalid voicing");return chord;
                }).ToArray();
                SetProgression(entries);
            }else SetProgression(Progressions.Template(a.Id("template",Progressions.Templates.Length),guide,a.Flag("sevenths")));
            return;
        }
        if(op=="place"){
            FocusTarget(a);
            Require(Song.Progression is {Length:>0},"Define a progression first");
            Require(PlaceProgression(a.Int("tick",PositionTick,0,Limit-1),a.Flag("smooth",true),a.Id("style",Progressions.Styles.Length,0),
                a.Flag("separate",true),a.Int("velocity",84,1,127),a.Int("gate",92,5,100)),"Could not place chord progression");return;
        }
        int index=Target(a);
        var line=MelodyOf(Song.Tracks[index]);
        Require(line.Length>0,"Choose a track with melody notes");
        int first=a.Int("firstBar",Song.MeasureAt(line.Min(n=>n.Tick)).Index+1,1,Song.Bars);
        int last=a.Int("lastBar",Math.Max(first,Song.MeasureAt(line.Max(n=>n.End)-1).Index+1),first,Song.Bars);
        int Sound(string key)=>a.Int(key,-1,-1,Instruments.All.Length-1);
        var opt=new BackingOptions(index,first-1,last-1,a.Id("genre",BackingOptions.Styles.Length,0),a.Flag("useGuide")||a.Flag("existing"),
            a.Flag("existing"),a.Flag("halfBar"),a.Flag("sevenths"),a.Flag("chords",true),a.Flag("bass",true),a.Flag("arpeggio"),
            a.Flag("drums",true),a.Int("variation",0,0,31),a.Int("humanize",14,0,100),
            Sound("chordSound"),Sound("bassSound"),Sound("drumSound"),Sound("arpSound"));
        var plan=Backing.Build(Song,opt);
        if(op=="infer"){
            Require(!opt.Existing&&plan.Blocks.Count<=1024,"Use melody inference and at most 1024 chords");
            SetProgression(plan.Blocks.Select(b=>b.Step));
        }else Require(PlaceTracks(plan.Parts),"No room to add the generated tracks");
    }
    async Task<object> McpSing(string op,JsonObject a,CancellationToken token)
    {
        FocusTarget(a);
        bool whole=a.Str("scope","selection")=="item",remove=a.Flag("remove");
        VoiceDirection direction;
        switch(op){
            case "tune":{
                Require(!remove&&CanAutoTune,"Select a UTAU item or an editable VOCALOID:AI part");
                var targets=TuneScope(whole);
                Require(targets.Length>0,"Select singing notes or set scope to item");
                var advice=VoiceAdvice.For(McpChoice<VoiceStyle>(a,"style","natural"));
                var plan=new AutoTuning(Song,Item,targets,advice with{
                    Power=a.Int("level",advice.Power,0,100),Attack=a.Int("attack",advice.Attack,0,100),
                    Release=a.Int("release",advice.Release,0,100),Vibrato=a.Int("depth",advice.Vibrato,0,100),
                    Scoop=a.Int("scoop",advice.Scoop,-120,120),Fall=a.Int("fall",advice.Fall,-120,120),
                    Crescendo=a.Int("crescendo",advice.Crescendo,-30,30)
                },a.Int("strength",100,1,100),a.Flag("preservePitch",true));
                int count=await CommitAutoTuning(plan,token);
                return new{ok=true,changed=count>0,count,preserved=plan.Preserved,selection=McpSelection(),revision};
            }
            case "emotion":{
                EmotionCurve? curve=null;
                if(!remove){
                    var low=McpChoice<VoiceStyle>(a,"low","whisper");var high=McpChoice<VoiceStyle>(a,"high","strong");
                    curve=a.ContainsKey("points")?new(low,high,McpPoints(a,1000,0,100,EmotionCurve.MaxPoints)):EmotionCurve.Rise(low,high);
                }
                direction=new(DirectionMode.Emotion,whole,remove,curve,a.Flag("across"));break;
            }
            case "humanize":
                direction=new(DirectionMode.Humanize,whole,remove,Human:new(a.Int("timing",13,0,55),a.Int("pitch",8,0,40),a.Int("seed",1,0,99999)));break;
            case "breath":{
                var opt=new BreathOptions(a.Int("lengthMs",235,85,620),a.Int("power",60,20,150),a.Int("intervalMs",2200,0,16000),
                    a.Flag("shorten"),a.ContainsKey("alias")?a.Str("alias"):null,a.Flag("marksOnly"),a.Flag("adaptive",true));
                Require(opt.Valid(),"Invalid breath settings");
                direction=new(DirectionMode.Breath,whole,remove,Breaths:opt);break;
            }
            default:{
                Require(!remove,"Remove a generated harmony by deleting the added track or using undo");
                var opt=new ChorusOptions(a.Id("pattern",ChorusOptions.Patterns.Length,0),a.Int("volume",60,1,100),a.Int("spread",36,0,100),
                    a.Flag("smooth",true),a.Flag("followChords"),a.Int("seed",17,0,99999),a.ContainsKey("singer")?a.Str("singer"):null);
                Require(opt.Singer==null||Singers.Any(v=>v.Id==opt.Singer),"Select a registered singer");
                direction=new(DirectionMode.Harmony,whole,Harmony:opt);break;
            }
        }
        long previous=revision;
        string message=await ApplyVoice(direction,token);
        return new{ok=true,changed=previous!=revision,message,selection=McpSelection(),revision};
    }
}
