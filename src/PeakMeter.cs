using static System.Math;
namespace OtoRoom;

// An offline, four-times oversampled estimate for the analysis window. The
// exact sample values count as phase 0. Three normalized windowed-sinc FIRs
// cover the remaining phases. The monitor itself never adds playback latency.
internal sealed class PeakMeter
{
    const int Size=32,Half=Size/2;
    static readonly double[] quarter=Kernel(.25),middle=Kernel(.5),third=Kernel(.75);
    static double[] Kernel(double phase)
    {
        var a=new double[Size];double total=0;
        for(int j=0;j<Size;j++){
            double t=PI*(j-(Half-1)-phase);
            a[j]=Sin(t)/t*(.42+.50*Cos(t/Half)+.08*Cos(2*t/Half));
            total+=a[j];
        }
        for(int j=0;j<Size;j++)a[j]/=total;
        return a;
    }
    readonly double[] left=new double[2*Size],right=new double[2*Size];
    int frames,live;
    double level;
    int location;
    internal void Feed(double a,double b)
    {
        int slot=frames&(Size-1);
        left[slot]=left[slot+Size]=a;right[slot]=right[slot+Size]=b;
        double sample=Max(Abs(a),Abs(b));
        if(sample>level){level=sample;location=frames;}
        if(sample>1e-10)live=Size;
        int read=slot+1;
        frames++;
        if(live==0)return;
        live--;
        double l1=0,l2=0,l3=0,r1=0,r2=0,r3=0;
        for(int k=0;k<Size;k++){
            double x=left[read+k],y=right[read+k];
            l1+=quarter[k]*x;r1+=quarter[k]*y;
            l2+=middle[k]*x;r2+=middle[k]*y;
            l3+=third[k]*x;r3+=third[k]*y;
        }
        double top=Max(Max(Abs(l1),Abs(r1)),Max(Max(Abs(l2),Abs(r2)),Max(Abs(l3),Abs(r3))));
        if(top>level){level=top;location=Max(0,frames-Half-1);}
    }
    internal (double Db,int Frame) Read()
    {
        // Finish the pending group delay on a copy. Reading results must not
        // mutate the stream or the frame index if a scan continues afterwards.
        var tail=new PeakMeter{frames=frames,level=level,location=location,live=live};
        left.CopyTo(tail.left,0);right.CopyTo(tail.right,0);
        for(int i=0;i<Size;i++)tail.Feed(0,0);
        return(MasterReading.Db(tail.level),Clamp(tail.location,0,Max(0,frames-1)));
    }
}

internal readonly record struct MasterMoment(double Peak,double Momentary,double Short);
internal sealed record MasterTrace(int Frames,MasterMoment[] Points)
{
    internal const int Step=Synth.Rate/10;
    // The inter-percentile spread of audible three-second windows, gated
    // against the mean energy of the song. Ignore the incomplete lead-in.
    internal double Range()
    {
        if(Points.Length<30)return 0;
        var windows=Points.Skip(29).Select(m=>m.Short).Where(x=>x>=-70).Order().ToArray();
        if(windows.Length<2)return 0;
        double gate=10*Log10(windows.Average(x=>Pow(10,x/10)))-20;
        int start=Array.FindIndex(windows,x=>x>=gate);
        double At(double p){
            double i=start+(windows.Length-1-start)*p;int a=(int)i;
            return windows[a]+(windows[Min(a+1,windows.Length-1)]-windows[a])*(i-a);
        }
        return At(.95)-At(.10);
    }
}
