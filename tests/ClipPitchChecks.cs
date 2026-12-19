using OtoRoom;
using NAudio.Wave;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static void ClipPitchChecks()
    {
        const int rate=44100,length=rate*2;
        var song=new Song{Bars=2,Bpm=120,Master=100};
        var track=song.Tracks[0];track.Volume=80;
        int[] times=[0,8112,22050,44100,66150,87274];
        AudioClip Source(Func<int,double> wave){
            string path=Root+"PitchTest.wav";
            using(var f=new WaveFileWriter(path,new WaveFormat(rate,16,2))){
                for(int i=-2300;i<length+3300;i++){
                    float value=i<0||i>=length?(i%2==0?-.87f:.87f):(float)wave(i);
                    f.WriteSample(value);f.WriteSample(value*-.61f);
                }
            }
            var c=AudioClip.Create(AudioAsset.Read(path),"中間点のある音声");
            c.In=2300;c.Frames=length;track.Clips=[c];return c;
        }
        var clip=Source(i=>{
            double x=(i-times.Last(t=>t<=i))/(double)rate;
            return x>=.020?0:(.145+.25*Cos(Tau*1115*x)+.065*Cos(Tau*2909*x))*Exp(-220*x);
        });
        void Pitched(int value){
            MotionPoint[] points=value==9999?[new(0,0),new(96,-1200,MotionKind.Ease),new(288,1200),new(384,0)]:[new(0,value)];
            clip.Automation=[new("Pitch",points)];
        }
        float[] dry=Render(song,197,until:402);Pitched(0);
        Check(dry.SequenceEqual(Render(song,512,until:402)),"zero-pitch lane is transparent on a trimmed clip");
        foreach(int cents in new[]{-2400,-1200,-500,30,700,1200,2400,9999}){
            Pitched(cents);var output=Render(song,317,until:402);
            foreach(int time in times){
                int first=Max(0,time-1200);
                int at=Enumerable.Range(first,time+2400-first).MaxBy(t=>Abs(output[t*2]));
                if(Abs(at-time)>26||Abs(output[at*2])<.075)throw new Exception($"attack not aligned {cents} {at} {time}");
            }
            // The default monitor applies tanh separately to the two channels.
            double tail=Rms(output,length,length+1900),quiet=Rms(output,5200,8010);
            double difference=Enumerable.Range(0,length).Max(j=>Abs(Atanh(output[j*2+1])+.61*Atanh(output[j*2])));
            Check(tail<1e-6&&quiet<1e-6&&difference<.0001,$"aligned attacks, cut boundaries and stereo phase {cents} - tail {tail:E2}, gap {quiet:E2}, stereo error {difference:E2}");
        }
        clip=Source(i=>{
            int t=i%(rate/2)-11102;
            double hat=t is >=0 and <607?.12*Cos(Tau*3301*t/rate)*Exp(-t/160d):0;
            return .29*Sin(Tau*64*i/rate+.41)+hat;
        });
        foreach(int shift in new[]{-1200,500,1200,9999}){
            Pitched(shift);var data=Render(song,619,until:384);
            double High(int p)=>Abs(data[2*p]-2*data[2*p-2]+data[2*p-4]);
            for(int pulse=11102;pulse<length;pulse+=rate/2){
                double near=Enumerable.Range(pulse-8,72).Max(High);
                double early=Enumerable.Range(pulse-1176,1138).Max(High);
                if(near<.003||early>near*.25)throw new Exception($"soft hat at {pulse} / {shift}: {near} vs {early}");
            }
        }
        Check(true,"detect a quiet high-hat above sustained bass during constant and swept pitch");
        clip=Source(i=>.36*Sin(Tau*220*i/rate+.41));
        foreach(int semitone in new[]{-24,-12,-5,7,12,24}){
            Pitched(semitone*100);var data=Render(song,185,until:384);
            double expected=220*Pow(2,semitone/12d);
            Check(Abs(1200*Log2(ToneHz(data,5000,length-7000)/expected))<3&&Rms(data,0,870)>.06&&Rms(data,length-880,length)>.06,
                "transposed PCM starts immediately and holds pitch "+semitone);
        }
        Pitched(9999);clip.FadeIn=42;clip.FadeOut=50;
        var stable=Render(song,512,until:384);
        using(var audio=new Synth()){
            audio.SetSong(song);audio.Playing=true;
            var refreshed=new float[length*2];
            for(int i=0;i<length;i+=256){
                if(i%9216==0)audio.SetSong(song);
                audio.Read(refreshed,i*2,2*Min(256,length-i));
            }
            Check(stable.SequenceEqual(refreshed),"UI refresh preserves clip phase and pitch handoffs");
            float[] Seek(){
                audio.Seek(109);float[] output=new float[4582];
                audio.Read(output,0,output.Length);return output;
            }
            var a=Seek();var b=Seek();
            Check(a.SequenceEqual(b)&&Rms(a,0,970)>.04,"seek directly into a pitch sweep without warm-up silence");
        }
        Check(stable[0]==0&&stable[^1]==0&&Rms(stable,20,350)<Rms(stable,2450,2760)*.32,"gain fades remain in score time after pitch changes");
        clip=Source(i=>.37*Sin(Tau*8190*i/rate+.44));Pitched(2400);
        Check(Rms(Render(song,223,until:384),8000,77100)<.003,"suppress above-Nyquist content when raising audio by two octaves");
        var rng=new Random(8063);
        for(int trial=0;trial<140;trial++){
            int count=rng.Next(1,7200);if(trial<10)count=trial+1;
            clip.Frames=count;clip.In=rng.Next(0,clip.Source.Frames-count+1);
            Pitched(trial%2==0?2400:rng.Next(-2400,2401));
            var engine=new ClipPitch(clip,clip.Automation.Single(),song.Clock);
            float[] buffer=new float[count*2];engine.Mix(clip,buffer,0,0,count);
            if(!buffer.All(float.IsFinite)||buffer.Max(Abs)>1.9)throw new Exception("short pitch grain at clip end");
        }
        Check(true,"140 pitch settings over short and cross-page audio clips");
    }
}
