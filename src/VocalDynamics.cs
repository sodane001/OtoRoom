using System.Buffers;
using static System.Math;
namespace OtoRoom;

internal static class VocalDynamics
{
    // The mixer leaves 0.77 of full scale for a dry vocal. Preserve the
    // user's relative power while reserving headroom for that last gain.
    internal static void ControlPeaks(float[] samples,double ceiling)
    {
        if(samples.Length==0)return;
        const int block=110;
        int count=(samples.Length+block-1)/block;
        var limits=ArrayPool<float>.Shared.Rent(count);
        try{
            for(int i=0;i<count;i++){
                double peak=0;
                int end=Min(samples.Length,(i+1)*block);
                for(int j=i*block;j<end;j++)peak=Max(peak,Abs(samples[j]));
                limits[i]=peak<=ceiling?1:(float)(ceiling/peak);
            }
            // Short look-ahead, slower recovery. Bound both endpoints by
            // each block's limit. No instantaneous clipping or hard steps.
            for(int i=count-2;i>=0;i--)limits[i]=Min(limits[i],1-(1-limits[i+1])*.66f);
            for(int i=1;i<count;i++)limits[i]=Min(limits[i],1-(1-limits[i-1])*.915f);
            float start=limits[0];
            for(int i=0;i<count;i++){
                float finish=Min(limits[i],limits[Min(count-1,i+1)]);
                if(start<1||finish<1){
                    int end=Min(samples.Length,(i+1)*block);
                    float delta=(finish-start)/(end-i*block);
                    for(int j=i*block;j<end;j++)samples[j]*=start+delta*(j-i*block);
                }
                start=finish;
            }
        }finally{ArrayPool<float>.Shared.Return(limits);}
    }
}
