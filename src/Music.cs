global using System.IO;
global using static OtoLoom.Music;
using System.Text.Json;
using System.Text.Json.Serialization;
using NAudio.Midi;

namespace OtoLoom;

public static class Music
{
    public const int Beat = 96, Bar = Beat * 4, Limit = Bar * 512;
    public static readonly string[] Names = ["C","C♯","D","D♯","E","F","F♯","G","G♯","A","A♯","B"];
    public static readonly string[] Sounds = ["グランドピアノ","エレピ","ナイロンギター","ベース","ストリングス","ウォームパッド","シンセリード","ベル","マリンバ","オルガン","フルート","ドラムキット"];
    public static readonly int[] Programs = [0,4,24,33,48,89,80,10,12,16,73,0];
    public static readonly string[] Colors = ["#52DDC4","#A998FF","#64B5FF","#FFBE70","#F1829F","#7CD884","#F38D6A","#D993EF"];
    public static string KeyName(int p, bool drums=false) => drums ? p switch
    {
        35 or 36 => "Kick", 38 or 40 => "Snare", 39 => "Clap", 42 => "Hi-Hat", 46 => "Open", 49 => "Crash", 51 => "Ride",
        _ => KeyName(p)
    } : Names[p%12]+(p/12-1);
    public static string Position(int tick) => $"{tick/Bar+1:000} . {tick%Bar/Beat+1} . {tick%Beat:00}";
    public static int Snap(int tick,int grid) => (int)Math.Round(tick/(double)grid, MidpointRounding.AwayFromZero)*grid;
    public static void Atomic(string path,Action<string> write)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {write(tmp); File.Move(tmp,path,true);} finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
}

public sealed class Note
{
    public int Tick {get;set;}
    public int Pitch {get;set;}
    public int Length {get;set;}
    public int Velocity {get;set;}=94;
    [JsonIgnore] public int End => Tick+Length;
    public Note Copy() => (Note)MemberwiseClone();
}
public sealed class Track
{
    public string Name {get;set;}="ピアノ";
    public int Sound {get;set;}
    public int Color {get;set;}
    public int Volume {get;set;}=75;
    public int Pan {get;set;}
    public bool Mute {get;set;}
    public bool Solo {get;set;}
    public int Reverb {get;set;}=12;
    public int Delay {get;set;}
    public List<Note> Notes {get;set;}=[];
    [JsonIgnore] public string Tint => Music.Colors[Color];
    public void Add(int tick,int pitch,int length,int velocity=94)
    {
        if(tick>=0 && tick<Limit && pitch is >=0 and <=127)
            Notes.Add(new(){Tick=tick,Pitch=pitch,Length=Math.Clamp(length,1,Limit-tick),Velocity=Math.Clamp(velocity,1,127)});
    }
    public Track Copy()
    {
        var t=(Track)MemberwiseClone();
        t.Notes=Notes.Select(n=>n.Copy()).ToList();
        return t;
    }
}

public sealed class Song
{
    public int Format {get;set;}=1;
    public int Bpm {get;set;}=112;
    public int Master {get;set;}=80;
    public int Bars {get;set;}=16;
    public List<Track> Tracks {get;set;}=[new()];
    [JsonIgnore] public int Duration => Bars*Bar;
    [JsonIgnore] public int RequiredBars => Math.Max(1,(Tracks.SelectMany(t=>t.Notes).Select(n=>n.End).DefaultIfEmpty().Max()+Bar-1)/Bar);
    public Song Copy() => new(){Bpm=Bpm,Master=Master,Bars=Bars,Tracks=Tracks.Select(t=>t.Copy()).ToList()};
    public void Save(string file) => Atomic(file,p=>File.WriteAllText(p,JsonSerializer.Serialize(this)));
    public static Song Load(string file)
    {
        if(new FileInfo(file).Length>64000000)throw new InvalidDataException("ファイルが大きすぎます。");
        var s=JsonSerializer.Deserialize<Song>(File.ReadAllText(file))??throw new InvalidDataException();
        if(s.Format!=1 || s.Bpm is <30 or >300 || s.Bars is <1 or >512 || s.Master is <0 or >100 ||
           s.Tracks is not {Count:>=1 and <=64} || s.Tracks.Any(t=>t==null || t.Name is not {Length:<=80} ||
           t.Color<0 || t.Color>=Music.Colors.Length || t.Sound<0 || t.Sound>=Sounds.Length || t.Volume is <0 or >100 ||
           t.Pan is <-100 or >100 || t.Reverb is <0 or >100 || t.Delay is <0 or >100 || t.Notes==null ||
           t.Notes.Any(n=>n==null || n.Tick<0 || n.Tick>=s.Duration || n.Length<1 || n.Length>s.Duration-n.Tick ||
           n.Pitch is <0 or >127 || n.Velocity is <1 or >127)))throw new InvalidDataException("対応していないプロジェクトです。");
        return s;
    }

    public static Song Demo()
    {
        Track melody=new(){Name="メロディ",Sound=0,Volume=88,Reverb=26,Delay=8};
        Track pads=new(){Name="コード",Sound=5,Color=1,Volume=48,Pan=-18,Reverb=25};
        Track bass=new(){Name="ベース",Sound=3,Color=2,Volume=72,Reverb=0};
        Track pluck=new(){Name="アルペジオ",Sound=2,Color=3,Pan=27,Volume=57,Reverb=18};
        Track kit=new(){Name="ドラム",Sound=11,Color=4,Volume=78,Reverb=6};
        int[][] chords=[[53,57,60,64],[55,59,62,65],[52,55,59,62],[57,60,64,67],[53,57,60,64],[55,59,62,69],[48,52,55,59],[48,52,55,60]];
        int[][] tune=[[69,72,76,74,72,69],[67,71,74,76,74],[67,71,74,72,71,67],[69,72,76,79,76],
            [77,76,72,69,67,69],[71,74,76,79,77],[76,74,72,67,71,74],[72,67,64,67,72]];
        for(int i=0;i<16;i++)
        {
            int at=i*Bar; var chord=chords[i%8];
            int[] line=tune[i%8]; int[] steps=line.Length==6?[0,2,3,4,6,7]:[0,1,2,4,6];
            for(int j=0;j<line.Length;j++)
            {
                int p=i>=8 && j==1 ? line[j]+12 : line[j];
                melody.Add(at+steps[j]*48,p,((j+1==steps.Length?8:steps[j+1])-steps[j])*48-4, j%2==0?104:85);
            }
            foreach(int p in chord) pads.Add(at,p,Bar-8,76);
            foreach(int step in new[]{0,3,4,6})bass.Add(at+step*48,chord[0]-12+(step==3?12:0),step==0?124:42,98);
            if(i is not (0 or 1 or 15)) for(int j=0;j<8;j++) pluck.Add(at+24+j*48,chord[new[]{0,2,3,1,2,3,2,1}[j]]+12,24,j%2==0?76:64);
            if(i<4)continue;
            AddBeat(kit,at,i%4==3);
        }
        return new Song{Tracks=[melody,pads,bass,pluck,kit]};
    }
    public static void AddBeat(Track kit,int at,bool fill=false)
    {
        for(int j=0;j<8;j++)
        {
            kit.Add(at+j*48,j==7&&fill?46:42,24,j%2==0?66:46);
            if(j is 0 or 3 or 4)kit.Add(at+j*48,36,36,110);
            if(j is 2 or 6 || fill&&j==7)kit.Add(at+j*48,38,30,93);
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
        data.AddEvent(new TimeSignatureEvent(0,4,2,24,8),0);
        int channel=0;
        for(int i=0;i<s.Tracks.Count;i++)
        {
            var t=s.Tracks[i]; int ch=t.Sound==11?10:(channel++%15+1);
            if(t.Sound!=11 && ch>=10)ch++;
            data.AddTrack();
            data.AddEvent(new TextEvent($"Track {i+1}",MetaEventType.SequenceTrackName,0),i+1);
            data.AddEvent(new PatchChangeEvent(0,ch,Programs[t.Sound]),i+1);
            data.AddEvent(new ControlChangeEvent(0,ch,MidiController.MainVolume,t.Volume*127/100),i+1);
            data.AddEvent(new ControlChangeEvent(0,ch,MidiController.Pan,(t.Pan+100)*127/200),i+1);
            foreach(var n in t.Notes.OrderBy(n=>n.Tick))
            {
                var ev=new NoteOnEvent(n.Tick,ch,n.Pitch,n.Velocity,n.Length);
                data.AddEvent(ev,i+1);data.AddEvent(ev.OffEvent,i+1);
            }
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
        int Scale(long tick)=>checked((int)Math.Round(tick*(double)Beat/f.DeltaTicksPerQuarterNote));
        foreach(var seq in f.Events)
        {
            foreach(var group in seq.OfType<NoteOnEvent>().Where(e=>e.Velocity>0).GroupBy(e=>e.Channel))
            {
                int patch=seq.OfType<PatchChangeEvent>().FirstOrDefault(p=>p.Channel==group.Key)?.Patch??0;
                int index=group.Key==10?11:Enumerable.Range(0,11).MinBy(k=>Math.Abs(Programs[k]-patch));
                var t=new Track{Sound=index,Name=Sounds[index]+" "+(song.Tracks.Count+1),Color=song.Tracks.Count%Music.Colors.Length};
                foreach(var e in group)
                {
                    int at=Scale(e.AbsoluteTime),len=e.OffEvent==null?Beat:Math.Max(1,Scale(e.NoteLength));
                    if(at<0 || at>=Limit || len>Limit-at)throw new InvalidDataException("512 小節を超えています。");
                    t.Add(at,e.NoteNumber,len,e.Velocity);
                }
                song.Tracks.Add(t);
            }
        }
        if(song.Tracks.Count is 0 or >64)throw new InvalidDataException("ノートを含むトラックが 1〜64 本必要です。");
        song.Bars=song.RequiredBars;return song;
    }
}

