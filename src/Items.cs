using System.Text.Json.Serialization;
namespace OtoRoom;

// Ticks stay in project time, so moving a whole item keeps all its notes in sync
// with the timeline, piano roll, score and the audio engine.
public sealed partial class MusicItem
{
    // Runtime identity is preserved by undo snapshots, never written into the file.
    internal object ClipboardId {get;set;}=new();
    public string Name {get;set;}="";
    public string Tags {get;set;}="";
    public int Tick {get;set;}
    public int Span {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool FollowSong {get;set;}
    [JsonIgnore] public bool WholeSong=>FollowSong&&Tick==0&&Vocaloid7.IsEditor(Generator);
    [JsonIgnore] internal int ContentEnd=>WholeSong?Notes.Select(n=>n.End).DefaultIfEmpty().Max():End;
    public int Gain {get;set;}=100;
    public int Pan {get;set;}
    public int Sound {get;set;}
    public int ViewColor {get;set;}=-1;
    public bool? ViewLight {get;set;}
    public bool Mute {get;set;}
    public string Singer {get;set;}="";
    public string SingerName {get;set;}="";
    public Effect? Generator {get;set;}
    public List<Effect> Effects {get;set;}=[];
    public List<Note> Notes {get;set;}=[];
    [JsonIgnore] public bool Vocal=>Singer.Length>0;
    [JsonIgnore] public bool Drums=>!Vocal&&Generator==null&&Instruments.All[Sound].Kit;
    [JsonIgnore] public string Instrument=>Vocal?"UTAU · "+SingerName:Generator?.External?.Name??Tone?.Plugin?.Name??Sounds[Sound];
    [JsonIgnore] public string Title=>Name.Length==0?Instrument:Name;
    [JsonIgnore] public bool Listed=>Notes.Count>0||Span>0||Vocal||Generator!=null;
    [JsonIgnore] public int From=>Notes.Count==0?Tick:Span>0?Math.Min(Tick,Notes.Min(n=>n.Tick)):Notes.Min(n=>n.Tick);
    [JsonIgnore] public int End=>Math.Max(Tick+Span,Notes.Select(n=>n.End).DefaultIfEmpty().Max());
    public string Tint(Track track)=>ViewColor<0?track.StageTint:StageColors[ViewColor];
    public MusicItem Copy(){
        var m=(MusicItem)MemberwiseClone();
        m.ClipboardId=new();m.Automation=Automation.CopyLanes();
        if(Crop!=null)m.Crop=Crop with{Hidden=Crop.Hidden.Select(n=>n.Copy()).ToList()};
        m.Notes=Notes.Select(n=>n.Copy()).ToList();
        m.Effects=Effects.Select(f=>f.Copy()).ToList();
        m.Generator=Generator?.Copy();return m;
    }
    public void Move(int time){
        int delta=time-From;
        if(delta!=0)FollowSong=false;
        Tick=Span==0?time:Tick+delta;
        foreach(var n in Notes)n.Tick+=delta;
    }
    public bool Valid(int duration)=>this.ValidMotion()&&VoicePressure is >=0 and <=VocalPressure.Maximum&&Name is {Length:<=128}&&Tags is {Length:<=100}&&
        (Tone==null||Tone.Valid())&&(Humanize?.Valid()??true)&&Enum.IsDefined(VoiceStyle)&&Expression is null or >=0 and <=150&&
        Singer is {Length:<=150}&&SingerName is {Length:<=128}&&Sound>=0&&Sound<Sounds.Length&&
        ViewColor>=-1&&ViewColor<StageColors.Length&&Tick>=0&&Tick<=duration&&Span>=0&&Span<=duration-Tick&&
        Gain is >=0 and <=200&&Pan is >=-100 and <=100&&
        (Generator==null||Generator.Valid()&&Generator.External?.Instrument==true&&!Vocal)&&
        Effects is {Count:<=64}&&Effects.All(f=>f!=null&&f.Valid()&&f.External?.Instrument!=true)&&
        (BeatGrid?.Valid??true)&&ValidCrop()&&Notes!=null&&Notes.All(n=>n!=null&&n.ValidFields()&&n.Tick>=0&&n.Tick<duration&&n.Length<=duration-n.Tick);
}

public sealed partial class Song
{
    internal void GroupLegacyNotes()
    {
        foreach(var track in Tracks){
            var old=track.Item;
            if(old.Effects.Count>0)
                foreach(var clip in track.Clips)clip.Effects.AddRange(old.Effects.Select(f=>f.Copy()));
            if(old.Notes.Count==0){if(track.Clips.Count>0)old.Effects.Clear();continue;}
            var parts=new List<MusicItem>();
            // Stateful third-party plug-ins must not be instantiated once per four bars.
            int unit=old.Effects.Any(f=>f.External!=null)?Duration:4*Bar;
            foreach(var g in old.Notes.GroupBy(n=>n.Tick/unit).OrderBy(g=>g.Key)){
                int from=g.Min(n=>n.Tick)/Bar*Bar;
                int to=(g.Max(n=>n.End)+Bar-1)/Bar*Bar;
                parts.Add(new(){Tick=from,Span=to-from,Sound=old.Sound,Notes=g.ToList(),Tags=track.Tags,
                    Effects=old.Effects.Select(f=>f.Copy()).ToList()});
            }
            track.Items=parts;
        }
    }
}
