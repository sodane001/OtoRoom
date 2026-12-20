using OtoRoom;
using static ExtendedChecks;
using static OtoRoom.Music;
using static Studio16Checks;

// An original eight-bar score made with just the two user-defined instruments
// and the two-knob effect. It doubles as an end-to-end portable-song test.
static partial class Studio18Checks
{
    static void GlassGardenDemo()
    {
        var pack=PluginStore.Read(PluginInstaller.Example).Package;
        Track Voice(string id,string name,int volume,int pan,int color)
        {
            var patch=pack.Instruments.Single(i=>i.Id==id);
            var track=new Track{Name=name,Volume=volume,Pan=pan,Color=color};
            var item=track.Item;item.Sound=patch.BaseSound;item.Tone=patch.Patch(pack.Id);item.Span=8*Whole;item.Gain=145;
            return track;
        }
        var keys=Voice("bell","朝の光",82,-9,0);
        var answer=Voice("bell","水面の反射",56,26,3);
        var pad=Voice("mist","朝もや",60,4,2);
        Effect Echo(int distance,int wobble,int mix)
        {
            var effect=pack.Effects.Single().Create(pack.Id);
            effect.A=distance;effect.B=wobble;effect.Mix=mix;
            return effect;
        }
        // At 112 BPM one eighth is 268 ms. The answer echoes at a dotted eighth.
        keys.Effects=[Echo(37,21,69)];
        answer.Effects=[Echo(65,34,55)];
        int[][] chords=[
            [38,54,57,61,64],[37,52,57,59,64],[35,50,54,57,64],[31,50,55,59,64],
            [40,50,55,59,66],[42,50,57,62,64],[43,50,54,59,64],[38,50,57,59,64,66]
        ];
        // The lead and its softer replies trade places in the second half.
        (int At,int Key,int Hold)[][] tune=[
            [(0,76,3),(3,78,2),(6,81,3),(10,83,2),(12,78,3)],
            [(0,76,4),(6,73,2),(9,71,2),(12,69,3)],
            [(0,71,3),(3,74,2),(6,78,3),(10,81,2),(13,76,2)],
            [(0,74,6),(8,71,3),(12,69,2),(14,66,2)],
            [(0,67,4),(6,71,2),(9,74,2),(12,78,3)],
            [(0,76,3),(3,78,2),(6,81,4),(12,85,2),(14,83,2)],
            [(0,81,3),(3,78,2),(6,76,2),(8,73,3),(12,71,2),(14,69,2)],
            [(0,74,6),(7,76,2),(9,78,2),(12,74,3)]
        ];
        for(int bar=0;bar<8;bar++){
            int at=bar*Whole;
            var chord=chords[bar];
            int end=bar==6?2*Beat:bar==7?3*Beat:Whole;
            for(int k=0;k<chord.Length;k++)
                pad.Add(at+2*k,chord[k],end-2*k-9,k==0?88:63+(bar%3)*4);
            if(bar==6)foreach(int key in new[]{33,52,55,61})pad.Add(at+2*Beat,key,2*Beat-8,73);
            foreach(var (step,pitch,len) in tune[bar])
                keys.Add(at+step*24,pitch,len*24-5,(step==0?104:step%2==0?88:79)+(bar is 5 or 6?6:0));
            int[] reply=bar switch{
                0=>[57,64,69],1=>[52,59,64,69],2=>[54,62,69],3=>[55,62,69,71],
                4=>[59,66,71,74],5=>[57,64,69,74],6=>[59,64,61,64],_=>[50,57,64,69]
            };
            for(int k=0;k<reply.Length;k++){
                int step=bar==7?k*2+1:bar>=4?k*4+2:16-reply.Length*2+k*2;
                answer.Add(at+step*24+3,reply[k],40,k==0?85:68);
            }
        }
        var song=new Song{Bpm=112,Bars=8,Master=100,Tracks=[keys,answer,pad]};
        string file=Output+"GlassGarden.otoroom",wav=Output+"GlassGarden.wav";
        song.Save(file);
        var opened=Song.Load(file);
        foreach(var track in song.Tracks){
            track.Solo=true;var solo=Render(song,512);track.Solo=false;
            double level=20*System.Math.Log10(Rms(solo));
            Check(level is >-54 and <-9,$"demo stem {track.Name} RMS {level:0.00} dB");
        }
        Check(Render(song,167).SequenceEqual(Render(opened,512)),"Glass Garden demo renders identically from saved instrument and effect snapshots");
        Synth.Export(opened,wav);
        var audio=AudioAsset.Read(wav);
        double peak=audio.Peak(0,audio.Frames);
        Check(peak is >.1 and <.98&&audio.Frames>Synth.Rate*17,$"eight-bar plug-in demo WAV peak {peak:0.000}");
    }
}
