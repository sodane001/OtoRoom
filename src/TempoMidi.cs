using NAudio.Midi;
namespace OtoRoom;

public static partial class MidiIO
{
    internal static void WriteTime(MidiEventCollection data,Song song,int ppq,int origin=0)
    {
        void Tempo(int tick,int bpm)=>data.AddEvent(new TempoEvent((int)Math.Round(60000000.0/bpm),(long)(tick-origin)*ppq/Beat),0);
        void Meter(int tick,int n,int d)=>data.AddEvent(new TimeSignatureEvent((long)(tick-origin)*ppq/Beat,n,(int)Math.Log2(d),96/d,8),0);
        var first=song.MeasureAt(origin);
        Tempo(origin,song.TempoAt(origin));Meter(origin,first.Numerator,first.Denominator);
        foreach(var change in song.Changes){
            if(change.Tick<=origin)continue;
            if(change.Bpm is {} bpm)Tempo(change.Tick,bpm);
            if(change.Numerator is {} n)Meter(change.Tick,n,change.Denominator!.Value);
        }
    }

    // MIDI permits a conductor track as well as time events in individual
    // tracks. Merge events quantized to the same OtoRoom tick, in file order.
    static void ReadTime(Song song,MidiFile midi,Func<long,int> scale)
    {
        var points=new SortedDictionary<int,TempoChange>();
        foreach(var e in midi.Events.SelectMany(t=>t).Where(e=>e is TempoEvent or TimeSignatureEvent).OrderBy(e=>e.AbsoluteTime)){
            int at=scale(e.AbsoluteTime);
            if(at<0||at>=MaxBars*16*(Whole/2))throw new InvalidDataException("MIDI のテンポマップが長すぎます。");
            var point=points.GetValueOrDefault(at)??new(at);
            if(e is TempoEvent tempo){
                if(!double.IsFinite(tempo.Tempo)||tempo.Tempo<=0)throw new InvalidDataException("MIDI のテンポが不正です。");
                point=point with{Bpm=(int)Math.Clamp(Math.Round(tempo.Tempo),30,300)};
            }
            if(e is TimeSignatureEvent meter){
                if(meter.Denominator is <1 or >4||!ValidMeter(meter.Numerator,1<<meter.Denominator))
                    throw new InvalidDataException("このMIDIの拍子には対応していません。");
                point=point with{Numerator=meter.Numerator,Denominator=1<<meter.Denominator};
            }
            points[at]=point;
            if(points.Count>TempoClock.MaxChanges+1)throw new InvalidDataException("テンポ変更が多すぎます。");
        }
        if(points.Remove(0,out var start)){
            song.Bpm=start.Bpm??120;song.Numerator=start.Numerator??4;song.Denominator=start.Denominator??4;
        }
        song.TempoMap=points.Values.ToArray();
        if(song.LastChange>song.Limit)throw new InvalidDataException("テンポ変更が 512 小節を超えています。");
    }
}
