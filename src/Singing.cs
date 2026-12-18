using static System.Math;
namespace OtoRoom;

// Prepared samples and pitch periods are immutable. The playback callback does
// not open files, search aliases or allocate a full-song buffer.
internal sealed partial class VocalTake
{
    public const int Rate=Synth.Rate;
    public readonly float[] Wave;
    public readonly int Fixed,Pre,Overlap,Anchor;
    public readonly double Period;
    readonly double[]? epochs;
    static readonly Dictionary<(VoiceAlias,long),VocalTake> cache=[];
    static readonly Dictionary<string,VocalTake> demo=[];
    static int size;
    static int Ms(double value)=>(int)Round(value*Rate/1000);
    VocalTake(float[] wave,int fixedTime,int pre,int overlap,double period=0)
    {
        Wave=wave;Pre=Clamp(pre,0,wave.Length-1);Overlap=Clamp(overlap,-Rate,Pre);
        Fixed=Clamp(Max(Pre,fixedTime),0,(int)(wave.Length*.76));
        Period=period>0?period:Detect(wave,Fixed);
        int start=Min(wave.Length/2,Max(Fixed,(int)Period));
        int end=Min(wave.Length,start+(int)Period);
        Anchor=start;
        for(int i=start;i<end;i++)if(wave[i]>wave[Anchor])Anchor=i;
        if(period<=0&&wave.Length>4*Period)epochs=TrackPeriods(wave,Anchor,Period);
    }
    // Follow slow changes in a recorded singer's fundamental. Peak-to-peak
    // spacing can jump between harmonics, so match adjacent cycles instead.
    static double[] TrackPeriods(float[] wave,int anchor,double period)
    {
        var centers=new List<double>{anchor};
        int half=(int)(period*.44);
        double estimate=period;
        for(double cursor=anchor;cursor>=half;){
            int center=(int)Round(cursor);
            int lag=(int)Round(estimate),next=center+lag;
            if(next+half>=wave.Length)break;
            int radius=Max(4,lag/7),best=lag;
            double score=.34;
            for(int d=Max(40,lag-radius);d<=lag+radius&&center+d+half<wave.Length;d+=2){
                double xy=0,xx=0,yy=0;
                for(int j=center-half;j<=center+half;j+=5){
                    double x=wave[j],y=wave[j+d];xy+=x*y;xx+=x*x;yy+=y*y;
                }
                double sim=xy/Sqrt(1e-14+xx*yy)-Abs(d-estimate)/lag*.11;
                if(sim>score){score=sim;best=d;}
            }
            double step=best;
            if(score>.34&&center+best+half+2<wave.Length){
                // Refine the lag between samples so fractional periods don't drift.
                double Error(int shift){
                    double total=0;
                    for(int j=center-half;j<=center+half;j+=3){
                        double d=wave[j]-wave[j+shift];total+=d*d;
                    }
                    return total;
                }
                double left=Error(best-2),middle=Error(best),right=Error(best+2);
                double k=left-2*middle+right;
                if(k>1e-12)step+=Clamp((left-right)/k,-2,2);
            }else step=estimate;
            cursor+=step;centers.Add(cursor);
            estimate=Clamp(.75*estimate+.25*step,period*.74,period*1.34);
        }
        return centers.ToArray();
    }
    public double Mark(double position)
    {
        if(epochs==null)return Anchor+Round((position-Anchor)/Period)*Period;
        int lo=0,hi=epochs.Length-1;
        while(lo<hi){
            int mid=(lo+hi)/2;
            if(epochs[mid]+epochs[mid+1]<position*2)lo=mid+1;else hi=mid;
        }
        return epochs[lo];
    }
    static double Detect(float[] signal,int fixedSize)
    {
        // Normalised autocorrelation in a central voiced region. Prefer the first
        // strong peak over a nearly equivalent two- or three-period lag.
        int start=Min(fixedSize+Rate/35,signal.Length/2);
        int length=Min(3200,signal.Length-start-640);if(length<280)return Rate/220.0;
        Span<double> scores=stackalloc double[640];
        double peak=0;
        for(int lag=46;lag<=632;lag+=2){
            double cross=0,x=0,y=0;
            for(int j=start;j<start+length;j+=3){
                double a=signal[j],b=signal[j+lag];cross+=a*b;x+=a*a;y+=b*b;
            }
            double c=cross/Sqrt(1e-20+x*y);
            scores[lag]=c;peak=Max(peak,c);
        }
        if(peak<.35)return Rate/220.0;
        for(int k=48;k<632;k+=2)if(scores[k]>=peak*.93&&scores[k]>=scores[k-2]&&scores[k]>scores[k+2]){
            double a=scores[k-2],b=scores[k],c=scores[k+2];
            return k+Clamp((a-c)/(a-2*b+c),-1,1);
        }
        return Rate/220.0;
    }
    public static VocalTake Read(VoiceAlias alias)
    {
        var key=(alias,File.GetLastWriteTimeUtc(alias.File).Ticks);
        lock(cache)if(cache.TryGetValue(key,out var existing))return existing;
        var asset=AudioAsset.Read(alias.File,default,64L*1024*1024);
        int offset=Max(0,Ms(alias.Offset)),cut=Ms(alias.Cutoff);
        int length=Min(Rate*15,Min(asset.Frames-offset,cut<0?-cut:asset.Frames-cut-offset));
        if(length<200)throw new InvalidDataException("原音の有効範囲が短すぎます。");
        var clip=AudioClip.Create(asset,alias.Alias);clip.In=offset;clip.Frames=length;
        float[] both=new float[length*2],wave=new float[length];
        asset.Mix(clip,both,0,0,length);double total=0;
        for(int n=0;n<length;n++){wave[n]=(both[n*2]+both[n*2+1])*.5f;total+=wave[n];}
        float mean=(float)(total/length),peak=0;
        for(int n=0;n<length;n++)peak=Max(peak,Abs(wave[n]-=mean));
        float gain=.69f/Max(.075f,peak);
        for(int n=0;n<length;n++)wave[n]*=gain;
        var take=new VocalTake(wave,Ms(alias.Fixed),Ms(alias.Pre),Ms(alias.Overlap));
        lock(cache){
            if(size+length>Rate*900){cache.Clear();size=0;}
            cache[key]=take;size+=length;
        }
        return take;
    }
}

internal sealed class VocalLine
{
    const int Rate=Synth.Rate;
    sealed class Event
    {
        public int Start,End,Transition,FadeIn,FadeOut;
        public double Freq,Slide,FreqDepth,VibOn,Gain;
        public VocalTake Source=null!;
        // A time-dependent phase keeps pitch continuous through slides and
        // vibrato. Two raised-cosine grains overlap at adjacent pitch marks.
        public float Sample(int position)
        {
            int age=position-Start,length=End-Start;
            var data=Source;var wave=data.Wave;
            double gain=Gain*Min(1,age/(double)FadeIn)*Min(1,(length-age)/(double)FadeOut);
            if(age<Transition)return (float)(gain*wave[Min(wave.Length-1,age)]);
            double t=(age-Transition)/(double)Rate;
            const double speed=Tau*5.35;
            double u=Max(0,t-VibOn);
            double cycles=Freq*t+Slide*(1-Exp(-23*t))/23+FreqDepth*(1-Cos(speed*u))/speed;
            double f=Max(16,Freq+Slide*Exp(-23*t)+FreqDepth*Sin(speed*u));
            double phase=cycles-Floor(cycles),period=Rate/f;
            // Outside a few semitones, stretch the grain too. Keeping its original
            // width across an octave can cancel the fundamental in the overlap.
            double grain=Clamp(period,data.Period*.85,data.Period*1.18);
            // Warp only the sustained part. Unvoiced consonants above retain their timing.
            double from=Min(data.Fixed,wave.Length*.4),to=Max(from,wave.Length-Min(Rate*.033,wave.Length*.22));
            double source=from+(to-from)*(age-Transition)/Max(1,length-Transition);
            double scale=(to-from)/Max(1,length-Transition);
            double mark=data.Mark(source-phase*period*scale);
            double second=data.Mark(source+(1-phase)*period*scale);
            double balance=.5-.5*Cos(phase*Tau);
            double outSample=Read(wave,mark+phase*grain)*(1-balance)+Read(wave,second-(1-phase)*grain)*balance;
            if(age<Transition+190){
                double mix=(age-Transition)/190.0;
                outSample=outSample*mix+wave[Min(wave.Length-1,age)]*(1-mix);
            }
            return (float)(gain*outSample);
        }
        static double Read(float[] wave,double p)
        {
            if(p<0||p>=wave.Length-1)return 0;
            int i=(int)p;return wave[i]+(wave[i+1]-wave[i])*(p-i);
        }
    }
    readonly Event[] events;
    int next;
    readonly List<Event> active=[];
    public string? Warning {get;}
    public VocalLine(MusicItem item,Func<int,int> clock,CancellationToken cancel=default)
    {
        var bank=VoiceLibrary.Get(item.Singer);
        if(bank==null&&item.Singer!=VoiceLibrary.Demo){
            events=[];Warning=item.SingerName+" を UTAU エディターの「音源を読み込む」から登録してください。";return;
        }
        var list=new List<Event>();Note? prior=null;string prev="-";
        var missing=new HashSet<string>();
        foreach(var n in item.Notes.OrderBy(n=>n.Tick)){
            cancel.ThrowIfCancellationRequested();
            string lyric=string.IsNullOrWhiteSpace(n.Lyric)?"あ":n.Lyric.Trim();
            if(lyric is "R" or "r" or "休"){prior=null;prev="-";continue;}
            int at=clock(n.Tick),end=clock(n.End);
            bool connected=prior!=null&&n.Tick>=prior.Tick&&n.Tick-prior.End<12;
            if(!connected)prev="-";
            VocalTake source;
            try{
                if(bank==null)source=VocalTake.Example(lyric,n.Pitch,prev);
                else if(bank.Resolve(lyric,n.Pitch,prev) is {} sample)source=VocalTake.Read(sample);
                else {missing.Add(lyric);prior=null;continue;}
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException){missing.Add(lyric);prior=null;continue;}
            int early=Min(at,Min(source.Pre,connected?Max(0,at-clock(prior!.Tick))/2:source.Pre));
            int start=at-early,len=end-start;
            if(connected&&list.Count>0&&prior!.End<=n.Tick+1){
                var last=list[^1];
                int fade=Clamp(source.Overlap,100,Max(100,len/3));
                last.End=Max(last.Start+1,Min(last.End,start+fade));last.FadeOut=fade;
            }
            double f0=440*Pow(2,(n.Pitch-69+n.Detune/100.0)/12);
            list.Add(new(){
                Start=start,End=end,Source=source,Transition=Min(len/2,source.Fixed),
                FadeIn=connected?Clamp(source.Overlap,70,Max(70,len/4)):Min(180,Max(1,len/6)),FadeOut=Min(430,Max(1,len/4)),
                Freq=f0,Slide=f0*(Pow(2,n.Slide/1200.0)-1),FreqDepth=f0*(Pow(2,n.Vibrato/1200.0)-1),
                VibOn=len/(double)Rate*.35,Gain=.69*n.Velocity/127
            });
            if(lyric is not ("ー" or "-"))prev=Kana.Vowel(lyric);
            prior=n;
        }
        events=list.OrderBy(e=>e.Start).ToArray();
        if(missing.Count>0)Warning="原音なし　"+string.Join("・",missing.Take(5))+"　｜　歌詞または音源を確認してください。";
    }
    public void Seek(int at)
    {
        next=0;active.Clear();
        while(next<events.Length&&events[next].Start<at){var e=events[next++];if(e.End>at)active.Add(e);}
    }
    public void Mix(float[] buffer,int from,int stop)
    {
        while(next<events.Length&&events[next].Start<stop)active.Add(events[next++]);
        for(int j=active.Count-1;j>=0;j--){
            var e=active[j];int first=Max(from,e.Start),last=Min(stop,e.End);
            for(int i=first;i<last;i++){
                float a=e.Sample(i);int k=(i-from)*2;buffer[k]+=a;buffer[k+1]+=a;
            }
            if(e.End<=stop)active.RemoveAt(j);
        }
    }
}
