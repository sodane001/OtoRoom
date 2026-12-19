using OtoRoom;
using System.IO;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static void TempoChecks(Studio s,Action<string> view)
    {
        var song=new Song{Bpm=120,Bars=5,TempoMap=[new(192,60),new(384,150,3,4),new(672,null,7,8),new(1008,98,4,4)]};
        foreach(var shape in TempoRamp.Shapes)foreach(int step in new[]{0,1,2}){
            var request=new TempoRamp(75,1000,196,87,shape,step);
            var changed=request.Build(song);
            Check(changed.Duration==song.Duration&&changed.TempoAt(74)==120&&changed.TempoAt(75)==196&&changed.TempoAt(1000)==87&&
                changed.TempoAt(1008)==98&&changed.MeasureAt(400).Signature=="3/4"&&changed.MeasureAt(870).Signature=="7/8"&&
                Enumerable.Range(75,925).All(t=>changed.TempoAt(t)>=changed.TempoAt(t+1)&&changed.Clock.AtOrAfter(changed.Frame(t))==t),
                "tempo ramp retains meter and later tempo / "+shape+" / "+step);
        }
        var tiny=new TempoRamp(0,1,30,300).Build(song);
        Check(tiny.Bpm==30&&tiny.TempoAt(1)==300&&tiny.Changes.Select(c=>c.Tick).Distinct().Count()==tiny.Changes.Count,
            "one-tick rise respects the two endpoints");
        var entire=new TempoRamp(0,song.Duration-1,300,30).Build(song);
        Check(entire.Changes.Count<280&&entire.TempoAt(799)>entire.TempoAt(999),"fine ritardando uses at most one step per BPM");
        var cleared=new TempoRamp(0,999,120,120,Clear:true).Build(entire);
        Check(cleared.Bpm==300&&cleared.TempoAt(999)==300&&cleared.Changes.Where(p=>p.Tick>999).SequenceEqual(entire.Changes.Where(p=>p.Tick>999))
            &&cleared.MeasureAt(720).Signature=="7/8"&&cleared.Changes.Count(p=>p.Tick<=999)==2,"erase a whole curve and preserve initial speed and all meters");
        var map=song.Clock;
        Check(song.Frame(192)==44100&&song.Frame(384)==132300&&song.Frame(672)==185220,"sample time integrates all tempo regions");
        Check(song.Duration==1776&&song.TempoAt(400)==150&&song.Position(1007)=="003 . 7 . 47"&&
            song.Position(1008)=="004 . 1 . 00","mixed-meter position and duration");
        Check(song.GridAt(654,96)==672&&song.GridAt(1000,96)==1008&&song.GridAt(1040,96,true)==1008&&
            song.Clock.CountTo(1008)==3&&song.Clock.CountTo(1009)==4,"grid and bar counts respect meter boundaries");
        Check(map.ClipEnd(192,44100)==288&&map.ClipEnd(144,55125)==288&&map.LastStart(288,55125)==144,
            "absolute PCM duration is independent of later BPM changes");
        var edit=new LengthEditor(song,192,192,500000,380,true,"Audio");
        edit.NumberAt(2).Text="1";Check(edit.Value==44100,"audio duration from seconds");
        var phrase=new LengthEditor(song,144,120,800,380,false,"MIDI");
        phrase.NumberAt(2).Text="1.25";Check(phrase.Value==144,"linked length fields cross tempo changes");
        using(var a=new Synth()){
            a.SetSong(song);a.Click=true;a.Playing=true;
            var buffer=new float[2*song.Frame(1200)];a.Read(buffer,0,buffer.Length);
            foreach(int tick in song.Beats(0,1199)){
                int f=song.Frame(tick);
                if(Abs(buffer[2*f+10])<.01)throw new Exception("missing metronome "+tick);
            }
            Check(Abs(buffer[2*song.Frame(720)+10])>.01&&Abs(buffer[2*song.Frame(400)+10])<1e-6,
                "metronome uses changed pulse length");
        }
        var rng=new Random(912);
        for(int i=0;i<40;i++){
            var random=new Song{Bpm=rng.Next(30,301),Bars=24,
                TempoMap=Enumerable.Range(1,180).Select(j=>new TempoChange(j*37,rng.Next(30,301),
                    j%12==0?rng.Next(2,12):null,j%12==0?new[]{4,8,16}[rng.Next(3)]:null)).ToArray()};
            var clock=random.Clock;
            for(int k=0;k<200;k++){
                int tick=rng.Next(0,random.Duration);int f=clock.Frame(tick);
                if(clock.FloorTick(f)!=tick||clock.FloorTick(f-1)!=tick-1||clock.AtOrAfter(f)!=tick||
                    clock.AtOrAfter(f+1)!=tick+1||clock.At(tick).Start!=clock.BarStart(clock.BarIndex(tick)))throw new Exception("clock inverse "+tick);
            }
        }
        Check(true,"8,000 inverse-clock and sample rounding checks with pickups");
        song.Tracks[0].Add(135,62,512);song.Tracks[0].Add(868,68,48);
        var original=song.TempoMap;original![0]=new(192,72);
        Check(song.TempoAt(192)==60&&song.Copy().TempoAt(192)==60,"immutable clock snapshot");
        string file=Root+"TimeMap";
        song.Save(file+".otoroom");MidiIO.Save(song,file+".mid");
        foreach(var restored in new[]{Song.Load(file+".otoroom"),MidiIO.Read(file+".mid")})
            Check(restored.Changes.SequenceEqual(song.Changes)&&restored.Frame(1110)==song.Frame(1110),"tempo project or MIDI roundtrip");
        var conductor=new TempoRamp(6,1060,30,300,MotionKind.Accelerate).Build(song);
        conductor.Tracks=song.Tracks;
        MidiIO.Save(conductor,file+"Curve.mid");
        var midi=MidiIO.Read(file+"Curve.mid");
        Check(midi.Changes.SequenceEqual(conductor.Changes)&&midi.Frame(1110)==conductor.Frame(1110)&&midi.Tracks[0].Notes.Select(n=>(n.Tick,n.Length,n.Pitch))
            .SequenceEqual(conductor.Tracks[0].Notes.Select(n=>(n.Tick,n.Length,n.Pitch))),"all dense tempo, meter and note events survive MIDI export and import");
        var plan=new AudioExportPlan(song,new(Output:TrackOutput.Selected,Tracks:[0],Start:191,End:1010,TailMs:0));
        Check(plan.Mix(0).Frame(1010)==song.Frame(1010),"stem retains clock");
        plan.Write(file+".wav",null,null,null,default);
        var clip=AudioAsset.Read(file+".wav");
        Check(clip.Frames==song.FrameSpan(191,1010),"sample-accurate export across BPM and signature changes");
        var held=new Song{Bpm=120,Bars=3,TempoMap=[new(192,60)]};
        held.Tracks[0].Sound=5;held.Tracks[0].Add(96,62,288);
        var y=Render(held,509);
        Check(Rms(y,held.Frame(300),held.Frame(350))>.002&&Rms(y,0,held.Frame(96))==0,"a held instrument follows its end tick");
        using(var synth=new Synth()){
            synth.SetSong(song);synth.Seek(820);song.Bpm=88;synth.SetSong(song);Check(synth.Tick==820,"tempo edit retains current musical position");
        }
        var invalid=song.Copy();invalid.TempoMap=[new(120,90),new(110,80)];
        bool rejected=false;try{invalid.Save(file+".bad");}catch(InvalidDataException){rejected=true;}
        Check(rejected,"out-of-order changes rejected");
        s.New();s.Edit(()=>{
            s.Song.Bpm=120;s.Song.Bars=12;
            for(int i=0;i<18;i++)s.Current.Add(96*i,60+i%6,84);
        });
        s.Workspace.Activate("tempo");view("");
        var editor=s.MapEditor;
        editor.MeasureNumber.Value=3;editor.Bpm.Value=134;Press(Named(editor,"BPM を設定"));
        Check(s.Song.TempoAt(768)==134&&s.Song.Bpm==120,"map button adds a bar tempo without changing initial tempo");
        s.ChangeTime(1152,102,3,4);s.ChangeTime(1728,144,6,8);s.ChangeTime(2304,125,4,4);s.Seek(1152);
        s.Tempo(104);Check(s.Song.TempoAt(1152)==104&&s.Song.Bpm==120,"transport updates current segment only");
        s.Undo();Check(s.Song.TempoAt(1152)==102,"tempo undo");
        s.Undo(true);s.Seek(1199);
        view("Tempo");
        s.Workspace.Activate("score");view("TempoScore");
        s.Workspace.Activate("tempo");s.Workspace.Float("tempo");view("");
        Check(s.Workspace.Floating("tempo"),"tempo floats");s.Workspace.Float("tempo");
        Check(s.ChangeTime(1152,null,null,null,true)&&s.Song.MeasureAt(1152).Numerator==3&&s.Song.TempoAt(1152)==134,
            "remove just the BPM at a combined marker");
        var saved=s.Song.Changes.ToArray();
        s.Seek(768);view("");
        InteractionChecks.InDialog(s,Named(s.MapEditor,"徐々に変更…"),w=>{
            var pane=Find<TempoRampPanel>(w).Single();pane.Opening.Bpm.Value=136;pane.Ending.Bpm.Value=88;
            pane.Ending.Bar.Value=7;pane.Accept();Press(Named(pane,"BPM を反転"));Press(Named(pane,"BPM を反転"));w.UpdateLayout();
            pane.Clear.IsChecked=true;
            Check(pane.Request.Clear&&pane.Request.From==120,"use previous BPM when clearing tempo changes");
            pane.Clear.IsChecked=false;
            var body=(System.Windows.FrameworkElement)w.Content;
            var shot=new System.Windows.Media.DrawingVisual();
            int width=(int)Ceiling(body.ActualWidth)+36,height=(int)Ceiling(body.ActualHeight)+36;
            using(var d=shot.RenderOpen()){
                d.DrawRectangle(w.Background,null,new(0,0,width,height));
                d.DrawRectangle(new System.Windows.Media.VisualBrush(body),null,new(18,18,body.ActualWidth,body.ActualHeight));
            }
            var image=new System.Windows.Media.Imaging.RenderTargetBitmap(width*2,height*2,192,192,System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(shot);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using(var fileOut=File.Create(Root+"RampSettings.png"))encoder.Save(fileOut);
            Press(Named(w,"決定"));
        });
        Check(s.Song.TempoAt(768)==136&&s.Song.TempoAt(s.Song.Clock.BarStart(6))==88&&s.Song.MeasureAt(1728).Signature=="6/8",
            "tempo curve dialog changes only the requested speeds");view("TempoRamp");
        s.Undo();Check(s.Song.Changes.SequenceEqual(saved),"one undo restores the entire map");
        Reset(s);
    }
}
