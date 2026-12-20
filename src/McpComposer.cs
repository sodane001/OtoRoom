using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    async Task McpCompose(string op,JsonObject a,CancellationToken token)
    {
        switch(op){
            case "memo":
                SetLyricMemo(a.Str("lyrics",null,Song.MemoLimit));return;
            case "setMarker":{
                int i=a.ContainsKey("marker")?a.Id("marker",Song.Markers.Count):-1;
                SongMarker? old=i<0?null:Song.Markers[i];
                int at=a.Int("tick",old?.Tick??PositionTick,0,Song.Duration);
                var name=a.Str("name",old?.Name,64);var color=a.Str("color",old?.Color??"#75D5C5",7);
                if(old!=new SongMarker(at,name,color))Require(PlaceMarker(name,at,color,false,i),"Invalid or duplicate marker");
                return;
            }
            case "deleteMarker":Require(RemoveMarker(a.Id("marker",Song.Markers.Count)),"Marker not found");return;
            case "jumpMarker":JumpToMarker(Song.Markers[a.Id("marker",Song.Markers.Count)]);return;
        }
        FocusTarget(a);
        if(op=="lyrics"){
            Require(AssignLyrics(a.Str("lyrics",null,8000))>0,"Select a melodic item with notes");return;
        }
        if(op=="batchLyrics"){
            var scope=a.Str("scope","selection") switch{"track"=>LyricScope.Track,"item"=>LyricScope.Item,_=>LyricScope.Selection};
            var mode=a.Str("mode","sequence") switch{"replace"=>LyricMode.Replace,"same"=>LyricMode.Same,_=>LyricMode.Sequence};
            var plan=PlanLyrics(scope,mode,a.Str("lyrics",null,64000),a.Str("find",""),a.Flag("keepRests",true));
            Require(plan.Error=="",plan.Error);
            Require(plan.Left==0,"More syllables than notes. Unassigned: "+plan.Left);
            Require(await ChangeLyrics(plan,token)>0,"Could not apply lyrics");return;
        }
        if(op=="synth"){
            Require(CanDesign,"Choose an editable built-in synth first");
            var t=a.Flag("reset")?SynthTone.Original:Item.Tone??SynthTone.Original;
            int? Env(string field,int? value,int low,int high)=>a.ContainsKey(field)?a.Int(field,0,low,high):value;
            SetDesign(t with{
                Wave=a.Int("wave",t.Wave,0,19),Harmonics=a.ContainsKey("wave")?null:t.Harmonics,
                Blend=a.Int("blend",t.Blend,0,100),Spread=a.Int("spread",t.Spread,0,48),
                Octave=a.Int("octave",t.Octave,-2,2),Fine=a.Int("fine",t.Fine,-100,100),Filter=a.Int("filter",t.Filter,0,4),
                Cutoff=a.Int("cutoff",t.Cutoff,30,19000),Resonance=a.Int("resonance",t.Resonance,0,100),
                Rate=a.Int("rateTenths",t.Rate,1,180),Depth=a.Int("depth",t.Depth,0,100),Drive=a.Int("drive",t.Drive,0,100),
                Volume=a.Int("volume",t.Volume,-24,12),Attack=Env("attack",t.Attack,1,4000),Decay=Env("decay",t.Decay,1,6000),
                Sustain=Env("sustain",t.Sustain,0,100),Release=Env("release",t.Release,5,4000)
            },true);
            return;
        }
        int tick=a.Int("tick",PositionTick,0,Limit-1);
        if(op=="beat"){
            var local=Song.MeasureAt(tick);
            if(new[]{"preset","kit","bars","step","swing","separate","advance"}.Any(a.ContainsKey)){
                int preset=a.Int("preset",a.Flag("fill")?14:0,0,BeatSequence.Presets.Length-1);
                int kit=a.Int("kit",Item.Drums?Item.Sound:11,0,Sounds.Length-1);
                int bars=a.Int("bars",1,1,32);
                var grid=BeatSequence.Preset(preset,local.Numerator,local.Denominator);
                int step=a.Int("step",grid.Step,12,96);
                Require(BeatSequence.Steps.Contains(step)&&Instruments.All[kit].Kit,"Use a drum sound and a step from catalog/beats");
                grid=grid.Regrid(step,a.Int("swing",grid.Swing,50,75));
                var output=a.Flag("separate")?BeatDestination.NewTrack:BeatDestination.Current;
                Require(PlaceBeat(grid,kit,tick,bars,BeatSequence.Presets[preset],output,a.Flag("advance")),"Cannot place beat at the requested position");
                return;
            }
            Require(Current.Drums&&tick+local.Pulse*local.Numerator<=Limit,"Choose a drum kit and leave one bar free");
            Edit(()=>{
                int start=Item.Notes.Count;
                Song.AddBeat(Current,tick,local.Numerator,local.Denominator,a.Flag("fill"));
                Selected=[..Item.Notes.Skip(start)];
            });
            Roll.Center();return;
        }
        Require(op is "chord" or "arpeggio","Unsupported composition action");
        int length=a.Int("length",Math.Min(Song.BarSpan(tick,1),Limit-tick),1,Limit-tick);
        int velocity=a.Int("velocity",DefaultVel,1,127);
        int root=a.Int("pitch",60,0,127);
        int[] keys;
        string title="コード";
        ChordSpec? chord=null;
        if(a["intervals"]!=null){
            Require(!a.ContainsKey("chordType")&&!a.ContainsKey("inversion"),"Use either intervals or a chord type");
            var intervals=a["intervals"]!.AsArray();
            Require(intervals.Count is >0 and <=128,"Invalid interval count");
            var offsets=intervals.Select(v=>v!.GetValue<int>()).ToArray();
            Require(offsets.All(x=>x>=-root&&x<=127-root),"Chord outside range");
            keys=offsets.Select(x=>root+x).ToArray();
        }else{
            int type=a.Id("chordType",ChordSpec.Kinds.Length,0);
            int inversion=a.Id("inversion",ChordSpec.Kinds[type].Tones.Length,0);
            chord=new(root%12,type,root/12-1,inversion);
            keys=chord.Keys();
            Require(keys.Length!=0,"Chord outside supported octave range");
            title=chord.Symbol;
        }
        bool arp=op=="arpeggio";
        List<Note> phrase;
        if(arp){
            var pattern=new ArpSettings(a.Int("step",48,6,192),a.Id("order",ArpSettings.Directions.Length,2),
                a.Int("octaves",1,1,4),a.Int("gate",82,5,100),a.Int("swing",0,0,75),a.Int("accent",0,0,40));
            Require(pattern.Valid,"Use a step in catalog arpeggios");
            phrase=pattern.Generate(keys,length,velocity);title+=" アルペジオ";
        }else phrase=keys.Select(k=>new Note{Pitch=k,Velocity=velocity,Length=length}).ToList();
        Require(InsertHarmony(phrase,tick,length,title,a.Flag("advance"),a.Flag("separate")),"Invalid placement or pitch range");
        if(chord!=null)SetChord(chord);
    }
}
