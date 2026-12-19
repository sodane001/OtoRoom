using OtoRoom;
using static ExtendedChecks;
using static System.Math;

static partial class Studio14Checks
{
    static void PlaybackChecks()
    {
        var source=new float[Synth.Rate*2];
        var rng=new Random(491);
        for(int k=0;k<source.Length;k++)
            source[k]=(float)((.3*Sin(k*.13)+.12*Sin(k*.931)+(rng.NextDouble()-.5)*.037)*(.6+.4*Sin(k*.0002)));
        foreach(var id in Effects.ByKey.Keys){
            var u=new EffectUnit(Effect.Create(id,100));
            var a=(float[])source.Clone();var b=(float[])source.Clone();
            u.Process(a,a.Length,0);u.Clear();u.Process(b,b.Length,0);
            Require(a.AsSpan().SequenceEqual(b)&&a.All(float.IsFinite),"effect retained state on restart "+id);
        }
        Check(true,"all "+Effects.ByKey.Count+" built-in effects restart sample-accurately");
        var song=new Song{Bpm=123,Bars=4,Tracks=[new(),new(),new(),new()]};
        int i=0;
        foreach(int sound in new[]{200,223,234,14}){
            var track=song.Tracks[i++];track.Sound=sound;
            track.Add(12+i*13,60+i,87);track.Add(139+i,67,30);track.Add(889+i,62+i,45);
            track.Item.Effects=[Effect.Create("duckverb",25),Effect.Create("ping",19)];
        }
        using var synth=new Synth();
        float[] Render(params int[] chunks){
            synth.SetSong(song);synth.Seek(0);synth.Playing=true;
            int frames=6*Synth.Rate;
            var data=new float[2*frames];
            for(int at=0,n=0;at<frames;n++){
                int block=Min(chunks[n%chunks.Length],frames-at);
                Require(synth.Read(data,at*2,block*2)==block*2,"incomplete callback");
                at+=block;
            }
            return data;
        }
        var reference=Render(4096);
        Require(reference.Max(Abs)>.01&&reference.All(float.IsFinite),"empty playback");
        Check(reference.AsSpan().SequenceEqual(Render(1147)),"audio device and offline blocks produce the same mix");
        Check(reference.AsSpan().SequenceEqual(Render(55,129,1021,441,1877,211,984,400,1999)),
            "variable block sizes preserve pitch, effects and silent gaps");

        // Silence between an input pulse and its echo is not the end of the tail.
        foreach(var key in new[]{"delay","ping","slap","duckverb"}){
            var unit=new EffectUnit(Effect.Create(key,100));
            var block=new float[256];block[0]=block[1]=.8f;
            unit.Process(block,block.Length,0);
            double peak=0;
            for(int frame=128;frame<Synth.Rate;frame+=128){
                Array.Clear(block);
                unit.Process(block,block.Length,frame);
                peak=Max(peak,block.Max(Abs));
            }
            Require(peak>1e-5,"lost echo "+key);
        }
        Check(true,"silent callbacks preserve the delayed wet signal");
    }
}
