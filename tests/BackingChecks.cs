using OtoRoom;
using System.IO;
using static ExtendedChecks;

static partial class Studio16Checks
{
    static void BackingChecks(Studio s,Action<string> view)
    {
        Song song=MelodyExample();
        var options=new BackingOptions(0,0,5,Arpeggio:true,HalfBar:true);
        var plan=Backing.Build(song,options);
        Check(plan.Blocks.Count==12&&plan.Blocks.Last().End==song.Duration,"2 chords per bar in mixed meters");
        Check(plan.Scale.Title==song.Guide.Title&&plan.Blocks[0].Step.Root==0&&plan.Blocks[^1].Step.Root==0,"opening and resolution match melody");
        Check(plan.Parts.Count==4&&plan.Parts.Last().Item.Drums,"arrange all four parts");
        static string Fingerprint(BandPlan p)=>string.Join(',',p.Parts.SelectMany(t=>t.Notes).Select(n=>$"{n.Pitch}.{n.Tick}.{n.Length}.{n.Velocity}"));
        Check(Fingerprint(plan)==Fingerprint(Backing.Build(song,options)),"audition and placement use repeatable voicing and humanization");
        var alt=new Track{Name="別旋律"};
        for(int i=0;i<6;i++){
            var bar=song.Clock.Bar(i);
            alt.Add(bar.Start,65,bar.Length,90);
        }
        song.Tracks.Add(alt);
        var other=Backing.Build(song,options with{Track=1,UseGuide=true});
        Check(!other.Blocks.Select(b=>b.Step.Root).SequenceEqual(plan.Blocks.Select(b=>b.Step.Root)),"different melody changes inferred chords");
        for(int i=0;i<BackingOptions.Styles.Length;i++){
            var band=Backing.Build(song,options with{Genre=i,First=1,Last=4,Humanize=100,Sevenths=true,Variation=i});
            Check(band.First==384&&band.End==1632&&band.Parts.Count==4&&band.Parts.All(p=>p.Notes.Count>0&&p.Item.Valid(song.Limit)&&
                p.Notes.All(n=>n.Tick>=384&&n.End<=1632))&&band.Parts.Count(p=>p.Item.Drums)==1,"4 parts in range / "+BackingOptions.Styles[i].Name);
        }
        var grouping=new Song{Bars=4,Numerator=6,Denominator=8,
            TempoMap=[new(288,110,5,8),new(528,128,7,8),new(864,111,4,4)]};
        int[] starts=[0,144,288,432,528,624,720,864,960,1056,1152];
        Check(BandRhythm.Beats(grouping,0,grouping.Duration).Select(b=>b.Start).SequenceEqual(starts),
            "6/8 3+3, 5/8 3+2, 7/8 2+2+3, back to 4/4");
        grouping.Tracks[0].Add(0,62,grouping.Duration,96);
        var exact=new BackingOptions(0,0,3,Humanize:0,Arpeggio:true);
        var mixed=Backing.Build(grouping,exact);
        Check(mixed.Parts[1].Notes.Select(n=>n.Tick).SequenceEqual(starts),"bass follows all pulse groups");
        var down=mixed.Parts[3].Notes.Where(n=>n.Pitch is 36 or 38).Select(n=>n.Tick).ToArray();
        Check(starts.Take(7).All(down.Contains),"drums and bass share irregular accents");
        Check(mixed.Parts[2].Notes.Count(n=>n.Tick<288)==6&&mixed.Parts[2].Notes.Count(n=>n.Tick>=864)==8,"arpeggio regroups with time signature");
        var swinging=exact with{Genre=7,Humanize=81};
        string Part(Track t)=>string.Join(' ',t.Notes.Select(n=>$"{n.Tick}.{n.Pitch}.{n.Length}.{n.Velocity}"));
        var withAll=Backing.Build(grouping,swinging);
        var fewer=Backing.Build(grouping,swinging with{Arpeggio=false,Chords=false});
        Check(Part(fewer.Parts[0])==Part(withAll.Parts[1])&&Part(fewer.Parts[^1])==Part(withAll.Parts[^1]),
            "disabling other parts preserves the exact bass and drum performance");
        var voice=new Track();voice.Item.Singer="voice";
        foreach(var flow in new[]{"あ","っ","R","ッ","休","い"}){
            voice.Add(voice.Notes.Count*96,60,96);voice.Notes.Last().Lyric=flow;
        }
        Check(Studio.MelodyOf(voice).Length==2,"rests and closures are not harmonic evidence");
        var narrow=MelodyExample();
        narrow.TempoMap=[new(9,130,7,8),new(10,135,1,16),new(34,90,9,8),new(466,110,11,16)];
        foreach(int denominator in new[]{2,4,8,16}){
            for(int numerator=1;numerator<=16;numerator++){
                var custom=new Song{Bars=4,Numerator=numerator,Denominator=denominator};
                custom.Tracks[0].Add(0,65,custom.Duration);
                custom.Progression=[new(0,8,3,1,3),new(7,20,3,1,-1),new(5,23,3,3,1)];
                for(int genre=0;genre<10;genre++){
                    var request=exact with{Genre=genre,Variation=genre*2+1,Humanize=100,Existing=genre%2==0,HalfBar=true};
                    foreach(var test in numerator==1&&denominator==4?new[]{custom,narrow}:new[]{custom}){
                        var band=Backing.Build(test,request with{Existing=test.Progression!=null&&request.Existing});
                        if(band.Parts.Count!=4||band.Parts.Any(t=>!t.Item.Valid(band.End)||t.Notes.Count==0))
                            throw new InvalidDataException("Invalid accompaniment "+numerator+"/"+denominator+" "+genre);
                    }
                }
            }
            Check(true,$"16 meters /{denominator} × 10 genres, triplets, inversions, one-tick pickups and broken bars");
        }
        var irregular=MelodyExample();
        irregular.TempoMap=[new(137,114,4,4),new(138,112,3,4),new(730,130,6,8)];
        var split=Backing.Build(irregular,options);
        Check(split.Blocks[1].End==137&&split.Blocks[2].End==138&&split.End==irregular.Duration,"shortened pickup, one tick meter change");
        song.Progression=[new(5,0),new(7,2),new(0,0)];
        var loop=Backing.Build(song,options with{Existing=true,UseGuide=true,Bass=false,Drums=false,Arpeggio=false,ChordSound=2});
        Check(loop.Parts.Count==1&&loop.Parts[0].Sound==2&&string.Join(" ",loop.Blocks.Select(b=>b.Step.Symbol))=="F G7 C F G7 C","use project progression throughout range");
        bool rejected=false;
        try{Backing.Build(song,options with{DrumSound=1});}catch(InvalidDataException){rejected=true;}
        Check(rejected,"prevent melodic drum source");
        var silent=new Song{Bars=6};
        rejected=false;try{Backing.Build(silent,options);}catch(InvalidDataException){rejected=true;}
        Check(rejected,"empty melody reports actionable error");
        Reset(s,song);
        s.OpenBacking();view("");
        var panel=s.BandTool;panel.SetStyle(4);panel.Choose(0);panel.SetSound(1,3);
        Check(panel.Plan!=null&&panel.Plan.Options.Track==0&&panel.Plan.Parts[1].Sound==3,"pick melody and custom bass");
        view("Backing");
        panel.Preview();var audio=new float[44000];s.Audio.Read(audio,0,audio.Length);
        Check(audio.Max()>.01&&s.Audio.PreviewSound==Synth.BandPreview,"preview band before inserting");
        int notes=s.Current.Notes.Count;panel.Place();view("BackingPlaced");
        Check(s.Song.Tracks.Count==5&&s.Song.Tracks[0].Notes.Count==notes&&s.Audio.PreviewSound!=Synth.BandPreview,"keep melody and create editable tracks");
        Check(panel.Plan.Options.Track==0,"retain selected melody after insert");
        s.Undo();Check(s.Song.Tracks.Count==2,"one undo removes all generated parts");
        s.Workspace.Activate("progression");view("");
        Press(Named(s.ProgressionTool,"伴奏へ ›"));view("");
        Check(panel.IsVisible&&panel.Plan.Options.Existing,"send my chords to backing");
        Reset(s);
    }
}
