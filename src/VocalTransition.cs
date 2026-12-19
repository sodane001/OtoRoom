using System.Buffers;
using static System.Math;

namespace OtoRoom;

internal sealed partial class VocalTake
{
    // Single-note libraries have no recording of the previous vowel
    // turning into the new one. Build only that short transition from the
    // two analyses. The carrier, pitch and vibrato remain one voice.
    int VocalFrame(double wanted)
    {
        int stride=fft+3;
        int first=Min(frames-1,(int)Ceiling(fixedAt/Step)),last=Min(frames-1,(int)(tail/Step));
        if(last-first<3)return -1;
        int start=Clamp((int)Round(wanted),first,last);
        for(int d=0;d<15;d++){
            bool Good(int i)=>i>=first&&i<=last&&packed[stride*i] is >=70 and <=980&&
                packed[stride*i+fft/2+2]<.8;
            if(Good(start+d))return start+d;
            if(Good(start-d))return start-d;
        }
        return -1;
    }

    bool Bridge(TakeKey outgoing,double[] source,double[] hz,float[] output,int early,double[]? air,double[]? tract)
    {
        if(outgoing.Alias==null||early<Ms(34))return false;
        VocalTake other;
        try{other=takes.Get(outgoing.Analysis,()=>Read(outgoing.Alias));}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException){
            // A corrupt preceding sample must not silence a valid vowel.
            return false;
        }
        if(other.fft!=fft)return false;
        int first=other.VocalFrame((other.fixedAt*.34+other.tail*.66)/Step);
        int length=Min(source.Length-2,(int)Round(early/Step));
        int last=VocalFrame(source[length]);
        int rows=length+frames,bins=fft/2+1,stride=fft+3;
        if(first<0||last<0||length<5||rows>3010)return false;
        var data=ArrayPool<float>.Shared.Rent(rows*stride);
        try{
            Array.Copy(packed,0,data,length*stride,frames*stride);
            int a=first*stride,b=last*stride;
            double energyA=0,energyB=0;
            for(int i=1;i<=bins;i++){energyA+=other.packed[a+i];energyB+=packed[b+i];}
            double gain=Clamp(energyB/Max(1e-9,energyA),.25,4);
            for(int j=0;j<length;j++){
                // Start with one stable pitch period, then interpolate the
                // spectral envelope and the per-band noise on the same clock.
                double u=VoiceCurve.Ease((j-2.0)/(length-2));
                int o=j*stride;
                data[o]=packed[b];
                double power=0;
                for(int i=1;i<=bins;i++){
                    double p=other.packed[a+i]*gain,q=packed[b+i];
                    double v=Exp((1-u)*Log(p)+u*Log(q));
                    data[o+i]=(float)v;power+=v;
                    data[o+i+bins]=(float)((1-u)*other.packed[a+i+bins]+u*packed[b+i+bins]);
                }
                double match=Clamp((energyA*gain*(1-u)+energyB*u)/Max(1e-9,power),1,5);
                for(int i=1;i<=bins;i++)data[o+i]*=(float)match;
                source[j]=j;
            }
            for(int i=length;i<source.Length;i++)source[i]+=length;
            if(!Synthesize(data,rows,source,hz,output,air,tract))
                throw new InvalidDataException("単独音の母音を合成できませんでした。");
            return true;
        }finally{ArrayPool<float>.Shared.Return(data);}
    }
}
