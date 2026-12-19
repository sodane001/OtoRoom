global using System.IO;
global using static OtoRoom.Music;
using System.Text.Json;
using System.Text.Json.Serialization;
using NAudio.Midi;

namespace OtoRoom;

public static class Music
{
    public const int Beat = 96, Whole = Beat*4, MaxBars = 512;
    public static readonly string[] Names = ["C","C♯","D","D♯","E","F","F♯","G","G♯","A","A♯","B"];
    public static readonly string[] Sounds = Instruments.All.Select(t=>t.Name).ToArray();
    public static readonly int[] Programs = Instruments.All.Select(t=>t.Program).ToArray();
    public static readonly (int N,int D)[] Meters = [(2,2),(3,2),(2,4),(3,4),(4,4),(5,4),(6,4),(7,4),(3,8),(5,8),(6,8),(7,8),(9,8),(12,8),(5,16),(7,16)];
    public static bool ValidMeter(int n,int d)=>n is >=1 and <=16 && d is 2 or 4 or 8 or 16;
    public static string[] Tags(string text)=>text.Split([' ', '　', ',', '、', '#', '\n','\t'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public static readonly string[] Colors = ["#52DDC4","#A998FF","#64B5FF","#FFBE70","#F1829F","#7CD884","#F38D6A","#D993EF"];
    public static readonly string[] StageColors=[..Colors,"#AAE2FF","#E6F287","#FF7470","#F9A4ED","#35D9F0","#A5F498","#FFDD6F","#FFFFFF"];
    public static readonly string[] DrumNames=[
        "バスドラム","キック","リムショット","スネア","手拍子","電子スネア","ロー・フロアタム",
        "閉ハイハット","ハイ・フロアタム","ペダルハイハット","ロータム","開ハイハット","ロー・ミドルタム",
        "ハイ・ミドルタム","クラッシュ 1","ハイタム","ライド 1","チャイナ","ライドベル","タンバリン","スプラッシュ",
        "カウベル","クラッシュ 2","ビブラスラップ","ライド 2","ハイボンゴ","ローボンゴ","ミュートコンガ",
        "オープンコンガ","ローコンガ","ハイティンバレス","ローティンバレス","ハイアゴゴ","ローアゴゴ",
        "カバサ","マラカス","短いホイッスル","長いホイッスル","短いギロ","長いギロ","クラベス",
        "ウッドブロック 高","ウッドブロック 低","クイーカ 閉","クイーカ 開","トライアングル 閉","トライアングル 開"];
    public static string KeyName(int p, bool drums=false) => drums ? p is >=35 and <=81?DrumNames[p-35]:"打楽器 "+p : Names[p%12]+(p/12-1);
    public static int Snap(int tick,int grid) => (int)Math.Round(tick/(double)grid, MidpointRounding.AwayFromZero)*grid;
    public static void Atomic(string path,Action<string> write)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {write(tmp); File.Move(tmp,path,true);} finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
}

public sealed partial class Note
{
    public int Tick {get;set;}
    public int Pitch {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Flat {get;set;}
    public int Length {get;set;}
    public int Velocity {get;set;}=94;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Lyric {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int Detune {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int Vibrato {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int Slide {get;set;}
    [JsonIgnore] public int End => Tick+Length;
    public Note Copy() => (Note)MemberwiseClone();
}
public sealed class Track
{
    public string Name {get;set;}="ピアノ";
    public List<MusicItem> Items {get;set;}=[new()];
    [JsonIgnore] public int ActiveItem;
    [JsonIgnore] public MusicItem Item=>Items[Math.Clamp(ActiveItem,0,Items.Count-1)];
    [JsonIgnore] public IEnumerable<Note> AllNotes=>Items.SelectMany(m=>m.Notes);
    [JsonIgnore] public int Sound {get=>Item.Sound;set=>Item.Sound=value;}
    [JsonIgnore] public List<Effect> Effects {get=>Item.Effects;set=>Item.Effects=value;}
    [JsonIgnore] public List<Note> Notes {get=>Item.Notes;set=>Item.Notes=value;}
    // Only used to read projects through 0.0.3.
    [JsonPropertyName("Sound"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? LegacySound {get=>null;set{if(value is {} v)Sound=v;}}
    [JsonPropertyName("Effects"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public List<Effect>? LegacyEffects {get=>null;set{if(value is {} v)Effects=v;}}
    [JsonPropertyName("Notes"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public List<Note>? LegacyNotes {get=>null;set{if(value is {} v)Notes=v;}}
    public int Color {get;set;}
    public string? CustomColor {get;set;}
    public int ViewColor {get;set;}=-1;
    public bool ViewLight {get;set;}=true;
    [JsonIgnore] public string StageTint=>ViewColor<0?Tint:StageColors[ViewColor];
    public int Volume {get;set;}=75;
    public int Pan {get;set;}
    public bool Mute {get;set;}
    public bool Solo {get;set;}
    // Version 0.01 stored two send levels instead of an ordered effect rack.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? Reverb {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? Delay {get;set;}
    public string Tags {get;set;}="";
    public List<AudioClip> Clips {get;set;}=[];
    [JsonIgnore] public bool Drums => Item.Drums;
    [JsonIgnore] public string Tint => CustomColor??Music.StageColors[Color];
    public void Add(int tick,int pitch,int length,int velocity=94)
    {
        if(tick>=0 && pitch is >=0 and <=127)
            Notes.Add(new(){Tick=tick,Pitch=pitch,Length=Math.Max(length,1),Velocity=Math.Clamp(velocity,1,127)});
    }
    public Track Copy()
    {
        var t=(Track)MemberwiseClone();
        t.Clips=Clips.Select(c=>c.Copy()).ToList();
        t.Items=Items.Select(m=>m.Copy()).ToList();
        return t;
    }
}

public sealed partial class Song
{
    public int Format {get;set;}=3;
    public int Bpm {get;set;}=112;
    public int Numerator {get;set;}=4;
    public int Denominator {get;set;}=4;
    public int Master {get;set;}=80;
    public int Bars {get;set;}=16;
    public List<Track> Tracks {get;set;}=[new()];
    [JsonIgnore] public int Pulse => Whole/Denominator;
    [JsonIgnore] public int Bar => Pulse*Numerator;
    [JsonIgnore] public int Duration => Bars*Bar;
    [JsonIgnore] public int Limit => MaxBars*Bar;
    [JsonIgnore] public double FramesPerTick => Synth.Rate*60.0/(Beat*Bpm);
    public int Frame(int tick)=>(int)Math.Round(tick*FramesPerTick);
    public int Ticks(int frames)=>(int)Math.Ceiling(frames/FramesPerTick);
    public string Position(int tick) => $"{tick/Bar+1:000} . {tick%Bar/Pulse+1} . {tick%Pulse:00}";
    public int GridAt(int position,int grid,bool down=false)
    {
        int tick=Math.Max(position,0),origin=tick/Bar*Bar,within=tick-origin;
        int lower=within/grid*grid,upper=Math.Min(Bar,lower+grid);
        return origin+(down||within-lower<upper-within?lower:upper);
    }
    [JsonIgnore] public int LastTick => Math.Max(Markers.Select(m=>m.Tick).DefaultIfEmpty().Max(),Math.Max(
        Tracks.SelectMany(t=>t.Items).Select(m=>m.ContentEnd).DefaultIfEmpty().Max(),
        Tracks.SelectMany(t=>t.Clips).Select(c=>c.Tick+Ticks(c.Frames)).DefaultIfEmpty().Max()));
    [JsonIgnore] public int RequiredBars => Math.Max(1,(LastTick+Bar-1)/Bar);
    public void FitSongItems()
    {
        foreach(var m in Tracks.SelectMany(t=>t.Items).Where(m=>m.WholeSong))m.Span=Duration;
    }
    public Song Copy() => new(){Bpm=Bpm,Master=Master,Bars=Bars,Numerator=Numerator,Denominator=Denominator,Tracks=Tracks.Select(t=>t.Copy()).ToList(),Materials=Materials.Select(m=>m.Copy()).ToList(),LyricMemo=LyricMemo,Markers=[..Markers]};

    public static Song Demo()
    {
        Track melody=new(){Name="メロディ",Sound=0,Volume=88,Tags="主旋律 ピアノ",Effects=[Effect.Create("room",26),Effect.Create("delay",12)]};
        Track pads=new(){Name="コード",Sound=5,Color=1,Volume=48,Pan=-18,Tags="伴奏 パッド",Effects=[Effect.Create("room",25)]};
        Track bass=new(){Name="ベース",Sound=3,Color=2,Volume=72,Tags="低音 リズム"};
        Track pluck=new(){Name="アルペジオ",Sound=2,Color=3,Pan=27,Volume=57,Tags="伴奏 ギター",Effects=[Effect.Create("room",18)]};
        Track kit=new(){Name="ドラム",Sound=11,Color=4,Volume=78,Tags="リズム ドラム",Effects=[Effect.Create("room",6)]};
        int[][] chords=[[53,57,60,64],[55,59,62,65],[52,55,59,62],[57,60,64,67],[53,57,60,64],[55,59,62,69],[48,52,55,59],[48,52,55,60]];
        int[][] tune=[[69,72,76,74,72,69],[67,71,74,76,74],[67,71,74,72,71,67],[69,72,76,79,76],
            [77,76,72,69,67,69],[71,74,76,79,77],[76,74,72,67,71,74],[72,67,64,67,72]];
        for(int i=0;i<16;i++)
        {
            int at=i*Whole; var chord=chords[i%8];
            int[] line=tune[i%8]; int[] steps=line.Length==6?[0,2,3,4,6,7]:[0,1,2,4,6];
            for(int j=0;j<line.Length;j++)
            {
                int p=i>=8 && j==1 ? line[j]+12 : line[j];
                melody.Add(at+steps[j]*48,p,((j+1==steps.Length?8:steps[j+1])-steps[j])*48-4, j%2==0?104:85);
            }
            foreach(int p in chord) pads.Add(at,p,Whole-8,76);
            foreach(int step in new[]{0,3,4,6})bass.Add(at+step*48,chord[0]-12+(step==3?12:0),step==0?124:42,98);
            if(i is not (0 or 1 or 15)) for(int j=0;j<8;j++) pluck.Add(at+24+j*48,chord[new[]{0,2,3,1,2,3,2,1}[j]]+12,24,j%2==0?76:64);
            if(i<4)continue;
            AddBeat(kit,at,4,4,i%4==3);
        }
        var song=new Song{Tracks=[melody,pads,bass,pluck,kit]};
        song.GroupLegacyNotes();
        return song;
    }
    public static void AddBeat(Track kit,int at,int numerator,int denominator,bool fill=false)
    {
        int pulse=Whole/denominator, length=numerator*pulse;
        int step=Math.Min(pulse,Beat/2);
        bool compound=denominator==8 && numerator>=6 && numerator%3==0;
        int group=compound?3*pulse:pulse;
        for(int offset=0;offset<length;offset+=step)
        {
            int j=offset/step;
            kit.Add(at+offset,offset+step==length&&fill?46:42,Math.Min(step,24),offset%group==0?72:48);
            if(offset%group==0)
            {
                bool kick=(offset/group)%2==0;
                kit.Add(at+offset,kick?36:38,Math.Min(kick?36:30,length-offset),kick?110:93);
            }
            if(numerator==4 && denominator==4 && j==3)kit.Add(at+offset,36,36,94);
            if(fill && offset+step==length && offset%group!=0)kit.Add(at+offset,38,Math.Min(30,step),93);
        }
    }
}

public static class MidiIO
{
    public static void Save(Song s,string path)
    {
        var data=new MidiEventCollection(1,Beat);
        data.AddTrack();
        data.AddEvent(new TempoEvent(60000000/s.Bpm,0),0);
        data.AddEvent(new TimeSignatureEvent(0,s.Numerator,(int)Math.Log2(s.Denominator),96/s.Denominator,8),0);
        int channel=0,i=0;
        foreach(var t in s.Tracks)
        foreach(var group in t.Items.Where(m=>m.Notes.Count>0).GroupBy(m=>(m.Sound,m.Instrument,m.Drums)))
        {
            var part=group.First();int ch=part.Drums?10:(channel++%15+1);
            if(!part.Drums && ch>=10)ch++;
            data.AddTrack();
            data.AddEvent(new TextEvent(t.Name.All(char.IsAscii)?t.Name:$"Track {i+1}",MetaEventType.SequenceTrackName,0),i+1);
            data.AddEvent(new PatchChangeEvent(0,ch,Programs[part.Sound]),i+1);
            data.AddEvent(new ControlChangeEvent(0,ch,MidiController.MainVolume,t.Volume*127/100),i+1);
            data.AddEvent(new ControlChangeEvent(0,ch,MidiController.Pan,(t.Pan+100)*127/200),i+1);
            foreach(var n in group.SelectMany(m=>m.Notes).OrderBy(n=>n.Tick))
            {
                var ev=new NoteOnEvent(n.Tick,ch,n.Pitch,n.Velocity,n.Length);
                data.AddEvent(ev,i+1);data.AddEvent(ev.OffEvent,i+1);
            }
            i++;
        }
        data.PrepareForExport();
        Atomic(path,p=>MidiFile.Export(p,data));
    }

    public static Song Read(string path)
    {
        if(new FileInfo(path).Length>16000000)throw new InvalidDataException("MIDIファイルが大きすぎます。");
        var f=new MidiFile(path,false);
        if(f.DeltaTicksPerQuarterNote is <=0 or >32767)throw new InvalidDataException("SMPTE形式には未対応です。");
        var song=new Song{Tracks=[],Bpm=120};
        var all=f.Events.SelectMany(t=>t);
        var tempo=all.OfType<TempoEvent>().OrderBy(t=>t.AbsoluteTime).FirstOrDefault();
        if(tempo!=null)song.Bpm=Math.Clamp((int)Math.Round(tempo.Tempo),30,300);
        var meter=all.OfType<TimeSignatureEvent>().OrderBy(t=>t.AbsoluteTime).FirstOrDefault();
        if(meter!=null)
        {
            if(meter.Denominator is <1 or >4 || !ValidMeter(meter.Numerator,1<<meter.Denominator))
                throw new InvalidDataException("このMIDIの拍子には対応していません。");
            song.Numerator=meter.Numerator;song.Denominator=1<<meter.Denominator;
        }
        int Scale(long tick)=>checked((int)Math.Round(tick*(double)Beat/f.DeltaTicksPerQuarterNote));
        foreach(var seq in f.Events)
        {
            var lyrics=seq.OfType<TextEvent>().Where(e=>e.MetaEventType==MetaEventType.Lyric&&e.Data.Length<=512)
                .GroupBy(e=>e.AbsoluteTime).ToDictionary(g=>g.Key,g=>new Queue<string>(g.Select(e=>VocaloidMidi.Decode(e.Data))));
            foreach(var group in seq.OfType<NoteOnEvent>().Where(e=>e.Velocity>0).GroupBy(e=>e.Channel))
            {
                var changes=seq.OfType<PatchChangeEvent>().Where(p=>p.Channel==group.Key).OrderBy(p=>p.AbsoluteTime).ToArray();
                int control(MidiController cc,int fallback)=>seq.OfType<ControlChangeEvent>().FirstOrDefault(p=>p.Channel==group.Key&&p.Controller==cc)?.ControllerValue??fallback;
                var raw=seq.OfType<TextEvent>().FirstOrDefault(e=>e.MetaEventType==MetaEventType.SequenceTrackName)?.Text;
                int patch=changes.FirstOrDefault(p=>p.AbsoluteTime<=group.First().AbsoluteTime)?.Patch??0;
                int Voice(int patch)=>group.Key==10?Enumerable.Range(0,Sounds.Length).FirstOrDefault(i=>Instruments.All[i].Kit&&Programs[i]==patch,11):Enumerable.Range(0,Sounds.Length).Where(k=>!Instruments.All[k].Kit).MinBy(k=>Math.Abs(Programs[k]-patch));
                int index=Voice(patch),change=0;
                var t=new Track{Sound=index,Name=!string.IsNullOrWhiteSpace(raw)&&raw.Length<=100&&!raw.Contains('?')?raw:Sounds[index]+" "+(song.Tracks.Count+1),Color=song.Tracks.Count%Music.Colors.Length,
                    Volume=(int)Math.Round(control(MidiController.MainVolume,95)*100.0/127),Pan=(int)Math.Round((control(MidiController.Pan,64)-64)*100.0/64)};
                foreach(var e in group)
                {
                    int old=patch;
                    while(change<changes.Length&&changes[change].AbsoluteTime<=e.AbsoluteTime)patch=changes[change++].Patch;
                    int current=old==patch?t.Sound:Voice(patch);
                    if(current!=t.Sound){
                        if(t.Notes.Count>0){t.Items.Add(new MusicItem{Sound=current});t.ActiveItem++;}
                        else t.Sound=current;
                    }
                    int at=Scale(e.AbsoluteTime),len=e.OffEvent==null?Beat:Math.Max(1,Scale(e.NoteLength));
                    if(at<0 || at>=song.Limit || len>song.Limit-at)throw new InvalidDataException("512 小節を超えています。");
                    t.Add(at,e.NoteNumber,len,e.Velocity);
                    if(lyrics.TryGetValue(e.AbsoluteTime,out var queue)&&queue.TryDequeue(out var lyric)&&lyric.Length is >0 and <=128)
                        t.Notes[^1].Lyric=lyric;
                }
                t.ActiveItem=0;song.Tracks.Add(t);
            }
        }
        if(song.Tracks.Count is 0 or >64)throw new InvalidDataException("ノートを含むトラックが 1〜64 本必要です。");
        song.Bars=song.RequiredBars;return song;
    }
}
