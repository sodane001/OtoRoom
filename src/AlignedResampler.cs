using NAudio.Dsp;
using NAudio.Wave;

namespace OtoRoom;

// Offline export and re-import of our own timed MP3 stems share a centred
// sinc filter. Supply the filter's look-ahead without adding it to the file.
internal sealed class AlignedResampler:ISampleProvider
{
    readonly WdlResampler converter=new();
    readonly ISampleProvider input;
    int remaining;
    public WaveFormat WaveFormat {get;}
    internal AlignedResampler(ISampleProvider source,int rate,int outputFrames)
    {
        input=source;remaining=outputFrames;
        WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat(rate,source.WaveFormat.Channels);
        converter.SetMode(false,0,true,96,128);
        converter.SetFeedMode(false);
        converter.SetRates(source.WaveFormat.SampleRate,rate);
    }
    public int Read(float[] buffer,int offset,int count)
    {
        int channels=WaveFormat.Channels,requested=Math.Min(remaining,count/channels);
        if(requested<=0)return 0;
        int need=converter.ResamplePrepare(requested,channels,out var temp,out int at);
        int length=need*channels;
        for(int n=0;n<length;){
            int used=input.Read(temp,at+n,length-n);
            if(used<=0){Array.Clear(temp,at+n,length-n);break;}
            n+=used;
        }
        int got=converter.ResampleOut(buffer,offset,need,requested,channels);
        if(got<=0)throw new EndOfStreamException("サンプルレートを変換できませんでした。");
        remaining-=got;return got*channels;
    }
}
