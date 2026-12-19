using static System.Math;
namespace OtoRoom;

internal static class VocalBreath
{
    internal static bool Is(Note n)
    {
        string? raw=n.Lyric?.Trim();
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
