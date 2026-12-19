using static System.Math;
namespace OtoRoom;

internal static class VocalBreath
{
    internal static bool Is(Note n)=>Named(n.Lyric);
    internal static bool Named(string? lyric)
    {
        string? raw=lyric?.Trim();
        if(string.IsNullOrEmpty(raw)||raw.Length>18)return false;
        var s=raw.AsSpan().TrimStart('_');
        if(s.StartsWith("- "))s=s[2..];
        int length=s.Length;
        while(length>0&&s[length-1] is >= '0' and <= '9' or >= '０' and <= '９')length--;
        var name=s[..length];
        return name is "息" or "息継ぎ" or "ブレス" or "ぶれす"||
            name.Equals("breath",StringComparison.OrdinalIgnoreCase)||name.Equals("br",StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed partial class VocalTake
{
    // Explicitly generated breaths can work without a recorded inhale.
    // This cache never enters pitched resynthesis. Noise passes through
    // two broad mouth resonances with a slow three-stage breath envelope.
    static readonly Lazy<VocalTake> artificial=new(()=>{
        int count=Ms(375);var pcm=new float[count];
        double a=0,b=0,c=0,d=0;
        var dice=new Random(560031);
        for(int i=0;i<count;i++){
            double u=i/(double)count,white=2*dice.NextDouble()-1;
            a+=.54*(white-a);b+=.32*(a-b);c+=.128*(b-c);d+=.061*(c-d);
            double wind=1.4*(b-c)+.57*(c-d)+.13*(a-b);
            double shape=VoiceCurve.Ease(u/.28)*VoiceCurve.Ease((1-u)/.45);
            pcm[i]=(float)(wind*shape*(.89+.11*Sin(Tau*(1.4*u+.14))));
        }
        return new(pcm,0,0,0,-1);
    });
    internal static VocalTake ArtificialBreath=>artificial.Value;

    // A named, unvoiced inhale carries the singer's room tone and timing.
    // Retain the recording instead of creating pitched excitation for it.
    // Short equal-power grains change the length without transposing the hiss.
    void Inhale(float[] output,VoiceCurve curve)
    {
        int count=output.Length;
        int span=Min(Ms(58),wave.Length/2),hop=span/2;
        if(Abs(count-wave.Length)<Ms(2))Array.Copy(wave,output,Min(count,wave.Length));
        else{
            for(int at=-hop;at<count;at+=hop){
                double u=Clamp((at+hop)/(double)count,0,1);
                int origin=(int)Round(u*(wave.Length-span));
                int first=Max(0,-at),last=Min(span,count-at);
                for(int i=first;i<last;i++)
                    output[at+i]+=wave[origin+i]*(float)Sin(PI*(i+.5)/span);
            }
        }
        double weight=Clamp(curve.Auto*1.25,0,1);
        double attack=Min(count*.30,Ms(42)),release=Min(count*.39,Ms(64));
        double sum=0,peak=0,low=0;
        for(int i=0;i<count;i++){
            double x=output[i];
            low+=.305*(x-low);
            x-=(.36+.34*weight)*(x-low);
            x*=VoiceCurve.Ease(i/attack)*VoiceCurve.Ease((count-1-i)/release);
            output[i]=(float)x;sum+=x*x;peak=Max(peak,Abs(x));
        }
        double style=curve.Style switch{VoiceStyle.Strong=>.12,VoiceStyle.Soft=>-.18,_=>0};
        double target=.113*(1-.60*weight)*(1+style*weight);
        double gain=Min(.51/Max(.001,peak),Min(target/Max(.001,Sqrt(sum/count)),1.50));
        gain*=(curve.LocalPower??100)*.01;
        for(int j=0;j<count;j++)output[j]*=(float)gain;
    }
}
