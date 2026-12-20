using static System.Math;

namespace OtoRoom;

// The detector works in decoded file frames. Compute the audible interval
// first, then map both ends through the project tempo map independently.
internal sealed record Humming(Note[] Notes,int Filtered,int Outside)
{
    internal static Humming Transcribe(Song song,AudioClip clip,SingerPitch pitch,int grid,int minimumMs,bool keepPitch)
    {
        const int hop=PitchRegion.Hop;
        double origin=song.Frame(clip.Tick);
        int threshold=minimumMs*Synth.Rate/1000,limit=song.Limit,filtered=0,outside=0;
        var notes=new List<Note>();
        int Time(int frame)=>(int)Round(song.Clock.Tick(origin+frame),MidpointRounding.AwayFromZero);
        int Align(int tick)=>grid>0?song.GridAt(tick,grid):tick;
        int previousEnd=0;
        foreach(var part in clip.Reverse?pitch.Regions.Reverse():pitch.Regions.AsEnumerable()){
            if(!part.Meets(clip))continue;
            int lo=Max(clip.In,part.Start),hi=Min(clip.In+clip.Frames,part.End);
            if(hi-lo<threshold){filtered++;continue;}
            int first=(lo-part.Start)/hop,last=(hi-1-part.Start)/hop;
            int start=clip.Reverse?clip.In+clip.Frames-hi:lo-clip.In;
            int end=start+hi-lo;
            int a=Time(start),b=Time(end);
            if(a>=limit||b>limit){outside++;continue;}
            // Recalculate the centre when only one side of a split clip is
            // present. A glissando or an entrance should not bias the key.
            double Value(int i)=>pitch.Bypass?part.Trace[i]:part.Corrected(i);
            int margin=Min(7,(last-first+1)/5);
            var levels=Enumerable.Range(first+margin,last-first+1-2*margin).Select(Value).ToArray();
            Array.Sort(levels);
            double mid=(levels[(levels.Length-1)/2]+levels[levels.Length/2])*.5;
            int key=Clamp((int)Round(mid/100,MidpointRounding.AwayFromZero),0,127);
            int tick=Max(clip.Tick,Align(a)),until=Min(limit,Align(b));
            // A coarse grid can put two quick notes on one line. Keep the
            // attack in real time instead of dropping a syllable or stacking.
            if(tick>=until){tick=a;until=b;}
            if(notes.Count>0&&notes[^1].End>tick){
                var prev=notes[^1];
                if(tick<=prev.Tick)tick=a;
                if(prev.Tick>=tick){prev.Tick=Min(prev.Tick,previousEnd-1);tick=Max(prev.Tick+1,a);}
                prev.Length=tick-prev.Tick;
            }
            if(tick>=limit||until<=tick){filtered++;continue;}
            var note=new Note{Pitch=key,Tick=tick,Length=until-tick,Lyric="あ",
                Velocity=Clamp((int)Round(95+18*Log10(Max(.001,clip.Peak(start,end))/.4)),36,117)};
            if(keepPitch){
                var points=new List<PitchPoint>();
                for(int j=first;j<=last;j++){
                    int i=clip.Reverse?last-(j-first):j;
                    double frame=part.Start+(i+.5)*hop;
                    double local=clip.Reverse?hi-frame:frame-lo;
                    int at=Clamp((int)Round(1000*local/(hi-lo)),0,1000);
                    // Three-sample median rejects isolated octave glitches.
                    double v=Clamp(Value(i),Min(Value(Max(first,i-1)),Value(Min(last,i+1))),
                        Max(Value(Max(first,i-1)),Value(Min(last,i+1))));
                    points.Add(new(at,Clamp((int)Round(v-100*key),-250,250)));
                }
                points.Insert(0,new(0,points[0].Cents));points.Add(new(1000,points[^1].Cents));
                note.ApplyTuning(note.Tune with{Pitch=VocalPitch.Reduce(points),Straight=true,NoScoop=true});
            }
            notes.Add(note);previousEnd=b;
        }
        return new([..notes],filtered,outside);
    }
}
