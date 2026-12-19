using System.Text.Json.Serialization;
namespace OtoRoom;

// A MIDI clip normally follows the score. Keep its original conductor data
// for audition and for an explicit "place with tempo map" operation.
public sealed record MaterialTiming(int Numerator,int Denominator,TempoChange[] Changes,int Duration)
{
    internal static MaterialTiming Read(Song song)=>new(song.Numerator,song.Denominator,song.Changes.ToArray(),song.Duration);
    internal TempoClock Map(int bpm)=>new(bpm,Numerator,Denominator,Changes);
    internal bool Valid(int bpm)
    {
        if(Changes==null||Duration<=0)return false;
        var map=Map(bpm);
        return Duration<=map.BarStart(MaxBars)&&(Changes.Length==0||Changes[^1].Tick<Duration);
    }
    // Model all changes off-line. Do not write any project state until every
    // existing audio clip and all of the new notes fit the candidate clock.
    internal Song Overlay(Song source,int bpm,int start,int span,bool insertMeter=true)
    {
        if(!Valid(bpm)||start<0||start>=source.Limit||span<1||span>MaxBars*16*(Whole/2))
            throw new InvalidDataException("素材のテンポマップを確認してください。");
        int end=start+span;
        var target=source.TimingCopy();
        var merged=new SortedDictionary<int,TempoChange>();
        foreach(var p in source.Changes){
            if(p.Tick<start||p.Tick>=end)merged[p.Tick]=p;
            else if(!insertMeter&&p.Numerator!=null)merged[p.Tick]=p with{Bpm=null};
        }
        void Apply(int tick,int? speed,int? n,int? d){
            if(tick==0){
                if(speed is int b)target.Bpm=b;
                if(n is int numerator&&d is int denominator){target.Numerator=numerator;target.Denominator=denominator;}
            }else{
                var p=merged.GetValueOrDefault(tick)??new TempoChange(tick);
                merged[tick]=p with{Bpm=speed??p.Bpm,Numerator=n??p.Numerator,Denominator=d??p.Denominator};
            }
        }
        Apply(start,bpm,insertMeter?Numerator:null,insertMeter?Denominator:null);
        foreach(var e in Changes){
            if(e.Tick>=span)break;
            if(e.Bpm!=null||insertMeter)Apply(start+e.Tick,e.Bpm,insertMeter?e.Numerator:null,insertMeter?e.Denominator:null);
        }
        // A region in the middle of a song ends with the previous clock. A
        // song built entirely from this import needs no extra, empty bar.
        if(source.LastTick>end||source.LastChange>end){
            var prior=source.MeasureAt(end);
            var here=Map(bpm).At(span-1);
            bool meter=insertMeter&&(prior.Numerator!=here.Numerator||prior.Denominator!=here.Denominator||prior.Start==end);
            Apply(end,source.TempoAt(end),meter?prior.Numerator:null,meter?prior.Denominator:null);
        }
        target.TempoMap=merged.Values.ToArray();
        target.Tracks=source.Tracks;target.Markers=source.Markers;
        if(target.RequiredBars>MaxBars||end>target.Limit)
            throw new InvalidDataException("テンポを適用すると 512 小節を超えます。配置先かテンポマップを確認してください。");
        return target;
    }
    internal static void Install(Song current,Song map)
    {
        current.Bpm=map.Bpm;current.Numerator=map.Numerator;current.Denominator=map.Denominator;current.TempoMap=map.TempoMap;
    }
}

public sealed partial class MediaItem
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public MaterialTiming? Timing{get;set;}
}

public partial class Studio
{
    internal ContextMenu MidiPlacement(int id)
    {
        int at=Song.GridAt(PositionTick,GridTicks);
        var entry=Song.Materials[id];
        var map=entry.Timing;
        string meter=map==null?"":$"　{map.Numerator}/{map.Denominator}";
        return MenuOf(("曲のテンポに合わせて配置",Song.Position(at),()=>PlaceMaterial(id,Index,at)),
            ("テンポ・拍子も一緒に配置",$"{entry.Bpm} BPM{meter}",map==null?null:()=>PlaceMaterial(id,Index,at,true)));
    }
}
