using OtoRoom;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using NAudio.Midi;
using static ExtendedChecks;

static partial class Studio14Checks
{
    static void Patterns()
    {
        Check(BeatSequence.Rows.Length==47&&BeatSequence.Rows.Order().SequenceEqual(Enumerable.Range(35,47))&&
            BeatSequence.Presets.Length==16,"GM percussion rows and beat presets");
        for(int num=1;num<=16;num++)foreach(int den in new[]{2,4,8,16}){
            var song=new Song{Numerator=num,Denominator=den};
            for(int i=0;i<BeatSequence.Presets.Length;i++){
                var p=BeatSequence.Preset(i,num,den);
                Require(p.Count>0&&p.Bar==song.Bar,"empty beat preset");
                foreach(int step in BeatSequence.Steps){
                    var q=p.Regrid(step,75);
                    int[] ticks=Enumerable.Range(0,q.Columns).Select(q.At).ToArray();
                    Require(ticks[0]==0&&ticks[^1]<q.Bar&&ticks.Distinct().Count()==ticks.Length&&
                        ticks.Select(q.Nearest).SequenceEqual(Enumerable.Range(0,q.Columns)),"grid at bar edge");
                    var notes=q.Notes(2,23);
                    Require(notes.Count==2*q.Count&&notes.All(n=>n.Tick>=23&&n.Length>0&&(n.Tick-23)%q.Bar+n.Length<=q.Bar&&
                        n.Pitch is >=35 and <=81&&n.Velocity is >=1 and <=127),"note outside beat grid");
                    var part=new MusicItem{Sound=11,BeatGrid=new(step,q.Swing),Notes=notes,Tick=23,Span=q.Bar*2};
                    var back=BeatSequence.Read(song,part);
                    Require(q.Count==back.Count&&notes.Take(q.Count).All(n=>back.Velocity(n.Pitch,back.Nearest(n.Tick-23))==n.Velocity),"swing round trip");
                }
            }
        }
        Check(true,"64 meters × 16 beat presets × 6 divisions, swing at 75%, reads and boundaries");
        var kits=Enumerable.Range(0,Instruments.All.Length).Where(i=>Instruments.All[i].Kit).ToArray();
        Check(kits.Length==26&&kits.Skip(14).SequenceEqual(Enumerable.Range(256,12))&&kits.All(i=>Patches.All[i] is DrumPatch)&&
            kits.Select(i=>((DrumPatch)Patches.All[i]).Style).Distinct().Count()==26,"26 kits, stable registration and distinct drum styles");
        var work=new float[8192];
        var fingerprints=new HashSet<string>();
        foreach(int sound in kits){
            var patch=Patches.All[sound];
            using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            foreach(int key in BeatSequence.Rows){
                Array.Clear(work);
                var hit=patch.Begin(250,key,.87,5500,137,.26*patch.Gain,24);
                hit.Render(work,0,0,work.Length/2);
                Require(work.All(float.IsFinite)&&work.Max(Math.Abs)>.00001f&&work.Max(Math.Abs)<5,"inaudible or unstable drum: "+sound+" "+key);
                hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(work.AsSpan()));
            }
            fingerprints.Add(Convert.ToHexString(hash.GetHashAndReset()));
        }
        foreach(int kit in new[]{11,257})foreach(int close in new[]{42,44}){
            var song=new Song{Bpm=120};var track=song.Tracks[0];track.Sound=kit;
            track.Add(0,46,24);track.Add(18,close,24);
            double Ring(bool grid,bool seek){
                using var test=new Synth();
                track.Item.BeatGrid=grid?new BeatLayout(24,50):null;
                test.SetSong(song);int at=song.Frame(88);
                if(seek)test.Seek(88);
                test.Playing=true;
                if(!seek)test.Read(new float[at*2],0,at*2);
                float[] data=new float[1200];test.Read(data,0,data.Length);
                return data.Max(Math.Abs);
            }
            Require(Ring(true,false)<.00001&&Ring(true,true)<.00001,"closed hat still ringing after play/seek "+kit+" "+close);
            Require(Ring(false,false)<.00001&&Ring(false,true)<.00001,"preserve original hat articulation without a beat "+kit+" "+close);
        }
        Check(true,"closed and pedal hats stop open hats after a seek, with legacy sound preserved");
        Check(fingerprints.Count==26,"1,222 individual drum hits audible & finite, distinct kits under identical seeds");
        using var a=new Synth();var grid=new BeatSequence(4,4);
        grid.Set(46,15,118);
        a.ListenBeat(grid,257,120,false);
        const int frames=88200;
        var buffer=new float[2*frames];
        a.Read(buffer,0,buffer.Length);
        Check(a.BeatPosition(grid.Bar)==0&&buffer.Max(Math.Abs)>.01,"live pattern wraps on the exact sample");
        a.Read(buffer,0,4000);
        Check(buffer.Take(4000).Max(Math.Abs)>.0001,"ringing open hat continues into next bar");
        grid.Set(42,1,100);
        int before=a.BeatPosition(grid.Bar);
        a.ListenBeat(grid,257,120,false,true);
        Check(before>0&&a.BeatPosition(grid.Bar)==before,"editing during audition preserves beat position");
        a.Read(buffer,0,buffer.Length);
        Check(a.BeatPosition(grid.Bar)==before,"multiple wraps stay aligned");
        a.StopPreview();
        grid.Clear();a.ListenBeat(grid,257,120,false);
        Check(a.BeatPosition(grid.Bar)==-1&&!a.Audible,"empty grid has no endless audition");
    }
    static void Beats(Studio s,Action<string> view)
    {
        s.New();s.Width=1440;s.Height=900;
        Check(s.RunGesture(Key.B,ModifierKeys.None)&&s.Workspace.IsCurrent("beat"),"B opens beat window");
        var b=s.BeatTool;var f=b.Surface;
        view("Beat");
        Check(b.IsVisible&&f.ActualWidth>=500&&b.KitChoices().Items.Count==26&&b.Presets().Items.Count==16,"beat controls in dock");
        b.ChoosePreset(7);b.SetKit(263);b.Regrid(12,59);view("BeatTrap");
        b.Edit(()=>b.Pattern.Clear());
        bool StartAt(int col,ModifierKeys mod=ModifierKeys.None,MouseButton button=MouseButton.Left)=>f.Begin(f.Cell(36,col),button,mod);
        Require(StartAt(0),"first beat cell");f.Drag(f.Cell(36,6));f.Finish();
        Check(b.Pattern.Count==7&&b.Pattern.Velocity(36,4)==96,"drag paints every crossed cell");
        b.History(false);Check(b.Pattern.Count==0,"single undo for painted phrase");b.History(true);
        StartAt(4,ModifierKeys.Control);f.Finish();StartAt(1,ModifierKeys.Shift);f.Finish();
        Check(b.Pattern.Velocity(36,1)==122&&b.Pattern.Velocity(36,4)==46&&f.Adjust(f.Cell(36,1),10)&&b.Pattern.Velocity(36,1)==127,"accents, ghost notes, wheel adjustment");
        StartAt(6,button:MouseButton.Right);f.Drag(f.Cell(36,4));f.Finish();
        Check(b.Pattern.Count==4&&b.Pattern.Velocity(36,4)==0,"right drag erases");
        StartAt(0);f.Finish();
        Check(!s.Modified&&s.Item.Notes.Count==0&&b.Pattern.Count==3,"beat scratch edits stay separate from song");
        b.Listen();view("");
        Check(s.Audio.PreviewSound==Synth.BeatPreview,"loop audition started from panel");
        s.Workspace.Activate("roll");view("");
        Check(s.Audio.PreviewSound!=Synth.BeatPreview,"hiding beat window stops loop");
        s.Workspace.Activate("beat");view("");
        b.ChoosePreset(5);b.SetKit(256);s.Seek(0);
        s.Edit(()=>s.Current.Add(0,60,96));int initial=s.Current.Items.Count;
        b.Insert();view("BeatPlaced");
        Check(s.Item.Drums&&s.Item.Sound==256&&s.Item.BeatGrid.Swing==56&&s.PositionTick==s.Song.Bar&&
            s.Current.Items.Count==initial+1&&s.Current.Items.Any(i=>!i.Drums&&i.Notes.Count==1),"placement overlaps existing music and advances playhead");
        s.Undo();Check(s.Current.Items.Count==initial&&s.Item.Notes.Single().Pitch==60,"beat insertion undo preserves previous item");
        s.Undo(true);Check(s.Item.Drums&&s.Item.Sound==256,"redo restores drum selection");
        s.Edit(()=>{s.Item.Effects.Add(Effect.Create("room",44));s.Item.Pan=17;});
        b.ChoosePreset(13);b.SetKit(260);b.DestinationTo(BeatDestination.Replace);b.Insert();
        Check(s.Item.Sound==260&&s.Item.Pan==17&&s.Item.Effects.Count==1&&s.Current.Items.Count==initial+1&&s.Item.From==0,
            "replace selected drum notes retains effects, position and pan");
        s.Undo();b.ReadSelection();
        Check(b.Kit==256&&b.Pattern.Swing==56&&b.Pattern.Count==s.Item.Notes.Count&&b.Destination==BeatDestination.Current,"read selected beat with swing and safe default destination");
        int count=s.Song.Tracks.Count;
        Check(s.PlaceBeat(b.Pattern,267,192,3,"シネマ",BeatDestination.NewTrack,false)&&s.Song.Tracks.Count==count+1&&s.Item.Sound==267&&
            s.Item.From==192&&s.Item.End==192+3*s.Song.Bar&&s.Item.Notes.Count==3*b.Pattern.Count,"repeat three bars on a new track");
        Check(!s.PlaceBeat(b.Pattern,267,s.Song.Limit-1,1,"終端",BeatDestination.Current,true)&&!s.PlaceBeat(b.Pattern,0,0,1,"ピアノ",BeatDestination.Current,true),"reject wrong kit and placement beyond timeline");
        s.Song.Save(Folder+"Beat.otoroom");
        var loaded=Song.Load(Folder+"Beat.otoroom");
        Check(loaded.Tracks.Last().Item.Sound==267&&loaded.Tracks.Last().Item.BeatGrid==s.Item.BeatGrid,"project saves new drums and swing");
        MidiIO.Save(loaded,Folder+"Beat.mid");
        var midi=new MidiFile(Folder+"Beat.mid",false);
        var events=Enumerable.Range(0,midi.Tracks).SelectMany(i=>midi.Events[i]).OfType<NoteOnEvent>().Where(e=>e.Channel==10&&e.Velocity!=0).ToArray();
        Check(events.Length==4*b.Pattern.Count&&events.All(e=>e.NoteNumber is >=35 and <=81)&&MidiIO.Read(Folder+"Beat.mid").Tracks.Any(t=>t.Drums),"MIDI channel 10 for all beat hits");
        s.Width=1100;s.Height=684;s.Workspace.Activate("beat");view("BeatCompact");
        s.Workspace.Float("beat");view("");
        Check(s.Workspace.Floating("beat")&&b.IsVisible,"beat floats");
        s.Workspace.Place("beat","roll","中央");view("");
        Check(!s.Workspace.Floating("beat")&&b.IsVisible,"beat re-docks");
        s.Width=1440;s.Height=900;s.Workspace.Activate("roll");view("BeatRoll");
    }
}
