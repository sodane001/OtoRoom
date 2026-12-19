using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using NAudio.Wave;
using static System.Math;
namespace OtoRoom;

// Consume the actual mix in real time order, including the lead-in on a
// subrange. This keeps oscillator state, delay lines and VST transport intact.
internal static class AudioFileRenderer
{
    const int Block=4096;
    sealed class WindowedMix(Synth engine,int remaining):ISampleProvider
    {
        public WaveFormat WaveFormat=>engine.WaveFormat;
        public int Read(float[] samples,int offset,int count)
        {
            int frames=Min(remaining,count/2);
            if(frames>0)engine.Read(samples,offset,frames*2);
            remaining-=frames;
            // WDL may need a few extra frames of filter history.
            if(frames*2<count)Array.Clear(samples,offset+frames*2,count-frames*2);
            return count;
        }
    }
    internal static void Write(Song song,string path,AudioExportOptions options,VstCatalog? catalog,
        IReadOnlyDictionary<Effect,VstSession>? editors,Action<int> progress,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var engine=new Synth();
        engine.SetupExport(song,catalog,cancel,editors,options.Tail);
        int first=song.Frame(options.Start),last=song.Frame(options.End??song.Duration)+options.Tail;
        int total=checked((int)options.Frames(song));
        var samples=new float[Block*2];
        int share=options.Normalize?74:98;
        for(int at=0;at<first;){
            cancel.ThrowIfCancellationRequested();
            int n=Min(first-at,Block);
            engine.Read(samples,0,n*2);at+=n;
            progress((int)((long)at*share/last));
        }
        ISampleProvider source=new WindowedMix(engine,last-first);
        if(options.Rate!=Synth.Rate)source=new AlignedResampler(source,options.Rate,total);
        void Mix(Action<float[],int> accept){
            int until=(int)((long)first*share/last);
            for(int frame=0;frame<total;){
                cancel.ThrowIfCancellationRequested();
                int n=Min(total-frame,Block);
                if(source.Read(samples,0,n*2)!=n*2)throw new EndOfStreamException("音声の変換が途中で終了しました。");
                if(options.Channels==1)
                    for(int i=0;i<n;i++)samples[i]=(samples[i*2]+samples[i*2+1])*.5f;
                accept(samples,n*options.Channels);
                frame+=n;progress(until+(int)((long)frame*(share-until)/total));
            }
        }
        void WriteFile(Action<Action<float[],int>> feed){
            if(options.Mp3){EncodeMp3(path,options,total,feed,cancel);return;}
            var format=options.Format==AudioEncoding.WaveFloat?WaveFormat.CreateIeeeFloatWaveFormat(options.Rate,options.Channels):
                new WaveFormat(options.Rate,options.Bits,options.Channels);
            using var writer=new WaveFileWriter(path,format);
            feed((data,n)=>writer.WriteSamples(data,0,n));
        }
        if(!options.Normalize){WriteFile(Mix);return;}
        // Do not re-run live sequencers or non-deterministic effects for the
        // peak pass. This stream is private and deleted even on cancellation.
        string scratch=Path.Combine(Path.GetDirectoryName(path)!,"."+Guid.NewGuid().ToString("N")+".pcm");
        using var raw=new FileStream(scratch,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,
            65536,FileOptions.SequentialScan|FileOptions.DeleteOnClose);
        float peak=0;
        Mix((data,n)=>{
            for(int i=0;i<n;i++)peak=Max(peak,Abs(data[i]));
            raw.Write(MemoryMarshal.AsBytes(data.AsSpan(0,n)));
        });
        raw.Position=0;
        float target=song.Mastering is {Enabled:true} tone?Min(-1,tone.Ceiling*.1f):-1;
        float gain=peak>1e-7f?MathF.Pow(10,target/20f)/peak:1;
        cancel.ThrowIfCancellationRequested();
        WriteFile(accept=>{
            for(int at=0;at<total;){
                cancel.ThrowIfCancellationRequested();
                int frames=Min(total-at,Block),n=frames*options.Channels;
                raw.ReadExactly(MemoryMarshal.AsBytes(samples.AsSpan(0,n)));
                for(int i=0;i<n;i++)samples[i]*=gain;
                accept(samples,n);at+=frames;
                progress(share+(int)((long)at*(98-share)/total));
            }
        });
    }

    static void EncodeMp3(string path,AudioExportOptions options,int frames,Action<Action<float[],int>> feed,CancellationToken cancel)
    {
        var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OtoRoom.Video.exe")){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true
        };
        info.ArgumentList.Add("--mp3");info.ArgumentList.Add(path);
        foreach(int n in new[]{options.Rate,options.Channels,options.BitRate,frames})info.ArgumentList.Add(n.ToString(CultureInfo.InvariantCulture));
        using var encoder=Process.Start(info)??throw new IOException("MP3 エンコーダーを起動できません。");
        var error=encoder.StandardError.ReadToEndAsync();
        void Stop(){
            try{if(!encoder.HasExited)encoder.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        using var registration=cancel.Register(Stop);
        try{
            var pcm=new short[Block*2];
            using(var input=encoder.StandardInput.BaseStream){
                feed((data,count)=>{
                    for(int i=0;i<count;i++)pcm[i]=(short)MathF.Round(Clamp(data[i],-1f,1f)*32767f);
                    input.Write(MemoryMarshal.AsBytes(pcm.AsSpan(0,count)));
                });
            }
            if(!encoder.WaitForExit(30000))throw new IOException("MP3 の変換がタイムアウトしました。");
            cancel.ThrowIfCancellationRequested();
            if(encoder.ExitCode!=0||!File.Exists(path)||new FileInfo(path).Length==0)
                throw new IOException("MP3 の変換に失敗しました。Windows のメディア機能と出力設定を確認してください。　"+error.GetAwaiter().GetResult().Trim());
            Mp3Timing.Stamp(path,options,frames);
        }catch(Exception ex){
            Stop();encoder.WaitForExit(5000);cancel.ThrowIfCancellationRequested();
            if(ex is IOException&&error.IsCompletedSuccessfully&& !string.IsNullOrWhiteSpace(error.Result)&&!ex.Message.Contains(error.Result.Trim()))
                throw new IOException("MP3 に変換できませんでした。Windows のメディア機能を確認してください。　"+error.Result.Trim(),ex);
            throw;
        }
    }
}
