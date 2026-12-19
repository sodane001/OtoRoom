using OtoRoom;
using static ExtendedChecks;
using static System.Math;
using System.IO;
using System.Windows.Controls;

static partial class Studio16Checks
{
    static void MaterialTempo(Studio s,Action<string> view)
    {
        var source=new Song{Bpm=120,Bars=3,Numerator=3,TempoMap=[new(96,60),new(288,145,7,8),new(620,98)]};
        source.Tracks[0].Add(0,69,45);
        source.Tracks[0].Add(192,70,35);
        source.Tracks[0].Add(730,72,50);
        var dest=new Song{Bpm=108,Bars=8,TempoMap=[new(400,99),new(1440,110,3,4)]};
        dest.Tracks[0].Add(1700,41,96);
        var e=dest.RememberMidi(source,"変拍子の素材");
        var copy=dest.Copy();
        e.Timing.Changes[0]=new(96,97);
        Check(copy.Materials[0].Timing.Changes[0].Bpm==60,"independent material time map snapshot");
        var file=Root+"MaterialTempo.otoroom";copy.Save(file);copy=Song.Load(file);
        var entry=copy.Materials[0];
        Check(entry.Timing.Changes.SequenceEqual(source.Changes)&&entry.Timing.Numerator==3,"preserve original BPM and meter changes in bin");
        using(var synth=new Synth()){
            synth.TryMidi(entry,false);
            var data=new float[44100*4];synth.Read(data,0,data.Length);
            Check(Rms(data,45000,51000)<.001&&Rms(data,68000,75000)>.01,"material audition uses original tempo after first beat");
        }
        Reset(s,copy);s.Workspace.Activate("media");view("TempoMedia");
        var map=s.Song.Changes.ToArray();
        Check(s.PlaceMaterial(0,0,384)&&map.SequenceEqual(s.Song.Changes)&&s.Song.TempoAt(480)==99,"regular placement keeps host tempo");
        s.Undo();s.Seek(384);
        var menu=s.MidiPlacement(0);
        var item=(MenuItem)menu.Items[1];item.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent,item));view("");
        int end=384+source.Duration;
        Check(s.Song.TempoAt(383)==108&&s.Song.TempoAt(384)==120&&s.Song.TempoAt(480)==60&&s.Song.TempoAt(672)==145&&s.Song.TempoAt(1004)==98&&
            s.Song.MeasureAt(384).Numerator==3&&s.Song.MeasureAt(672).Signature=="7/8","opt-in placement shifts map with part and replaces covered changes");
        Check(s.Song.TempoAt(end)==99&&s.Song.MeasureAt(end).Signature=="4/4"&&s.Song.MeasureAt(1440).Signature=="3/4"&&
            s.Song.TempoAt(1440)==110&&s.Song.Tracks[0].Items.Count==2,"return to original tempo and meter when other music follows");
        s.Undo();Check(map.SequenceEqual(s.Song.Changes)&&s.Song.Tracks[0].Items.Count==1,"one undo for material and conductor changes");
        bool error=false;
        var malformed=s.Song.Copy();
        malformed.Materials[0].Timing.Changes[0]=new(-4,630);
        try{malformed.Save(file+".bad");}catch(InvalidDataException){error=true;}
        Check(error,"reject corrupted tempo data inside a material");
        var blank=new Song{Bars=1};blank.RememberMidi(source,"新規テンポ");Reset(s,blank);
        Check(s.PlaceMaterial(0,0,0,true)&&s.Song.Changes.SequenceEqual(source.Changes)&&s.Song.Bpm==source.Bpm&&s.Song.Duration==source.Duration,
            "import into blank score does not append an extra tempo or measure");
        var prior=s.Song.Tracks.Count;var previous=s.Song.Changes.ToArray();
        Check(!s.PlaceMaterial(0,0,s.Song.Limit-10,true)&&s.Song.Tracks.Count==prior&&s.Song.Changes.SequenceEqual(previous),"out-of-bounds import is atomic");
        Reset(s);
        var song=VoiceExample16();
        var item16=song.Tracks[0].Item;
        item16.Span=1008;item16.Move(384);item16.Notes[1].Emotion=EmotionCurve.Rise();
        song.TempoMap=[new(150,135),new(392,143),new(456,112),new(480,96),new(484,99),new(498,102),
            new(698,109),new(828,122),new(840,null,3,4),new(1800,131)];
        var ust=Root+"Tempo.ust";
        Ust.Save(ust,item16,song);
        var voice=Ust.Load(ust,new(VoiceLibrary.Demo,VoiceLibrary.DemoName,""),out int bpm,out var original);
        Check(bpm==135&&original.Changes.Select(c=>c.Tick).SequenceEqual(new[]{8,72,96,100,114,314,444}),
            "UST carries initial local BPM, rests, note boundaries and in-note changes");
        Check(voice.Span==item16.Span&&voice.Notes.Select(n=>(n.Tick,n.Pitch,n.Length,n.Emotion)).SequenceEqual(
            item16.Notes.Select(n=>(n.Tick-item16.From,n.Pitch,n.Length,n.Emotion))),"tempo splits preserve one original lyric and gesture per note");
        var accelerando=new TempoRamp(384,1200,30,300,MotionKind.Linear).Build(song);
        Ust.Save(Root+"Curve.ust",item16,accelerando);
        var vocal=Ust.Load(Root+"Curve.ust",new(VoiceLibrary.Demo,VoiceLibrary.DemoName,""),out int startBpm,out var dense);
        Check(startBpm==30&&dense.Changes.Length==270&&vocal.Span==item16.Span&&
            vocal.Notes.Select(n=>(n.Tick,n.Length,n.Pitch,n.Lyric,n.Emotion)).SequenceEqual(item16.Notes.Select(n=>(n.Tick-item16.From,n.Length,n.Pitch,n.Lyric,n.Emotion))),
            "dense tempo curve in UST preserves notes, lyrics and emotion");
        var current=new Song{Bars=8,TempoMap=[new(400,70,3,4),new(620,null,6,8)]};
        var overlay=original.Overlay(current,bpm,384,voice.Span,false);
        Check(overlay.TempoAt(384)==135&&overlay.TempoAt(400)==143&&overlay.TempoAt(456)==112&&
            overlay.MeasureAt(400).Signature=="3/4"&&overlay.MeasureAt(620).Signature=="6/8",
            "UST import keeps all destination meter events in place");
        Reset(s,current);
        s.AddPartWithMap(voice,384,overlay);
        Check(s.Item.Vocal&&s.Song.TempoAt(480)==96,"atomic UST+tempo placement");
        s.Undo();Check(!s.Item.Vocal&&s.Song.TempoAt(480)==70,"undo UST and tempo together");
        Reset(s);
    }
}
