using System.Collections.Concurrent;
using System.Windows.Threading;
using static System.Math;
namespace OtoRoom;

// Each slot has one producer (the audio renderer) and one STA renderer.
// The producer waits only for the oldest outstanding frame. The slot owns
// both pixels and matching PCM until the encoder has consumed them.
internal sealed class FilmPainter:IDisposable
{
    readonly Thread worker;
    readonly BlockingCollection<(int Frame,TaskCompletionSource<byte[]> Signal)> queue=new(1);
    readonly byte[] pcm;
    int bytes;
    SpectrumFrame? state;
    Task<byte[]>? pixels;

    internal static int Parallelism(int frames)
    {
        long limit=GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        int cap=limit<=0||limit<3L*1024*1024*1024?1:limit<6L*1024*1024*1024?2:4;
        return Min(frames,Clamp(Environment.ProcessorCount/3,1,cap));
    }

    internal FilmPainter(Func<FilmSurface> factory,int capacity)
    {
        pcm=new byte[capacity*2];
        worker=new Thread(()=>Run(factory)){IsBackground=true,Name="OtoRoom MP4"};
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }
    void Run(Func<FilmSurface> factory)
    {
        FilmSurface? surface=null;
        try{
            foreach(var (frame,signal) in queue.GetConsumingEnumerable()){
                try{
                    surface??=factory();
                    surface.Picture(frame,state);
                    signal.SetResult(surface.Pixels);
                }catch(Exception ex){signal.SetException(ex);}
            }
        }finally{Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();}
    }
    internal void Paint(int frame,SpectrumFrame? display,float[] sound,int count)
    {
        if(pixels!=null)throw new InvalidOperationException("前のフレームを処理中です。");
        if(display!=null)display.CopyDisplayTo(state??=new());
        for(int k=0;k<count;k++){
            short n=(short)(Clamp(sound[k],-1,1)*32767);
            pcm[k*2]=(byte)n;pcm[k*2+1]=(byte)(n>>8);
        }
        bytes=count*2;
        var signal=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        pixels=signal.Task;
        queue.Add((frame,signal));
    }
    internal async Task WriteTo(Stream pipe,CancellationToken cancel)
    {
        var result=await pixels!.ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        pipe.Write(result);pipe.Write(pcm,0,bytes);
        pixels=null;
    }
    public void Dispose()
    {
        queue.CompleteAdding();
        worker.Join();
        if(pixels?.IsFaulted==true)_=pixels.Exception;
        queue.Dispose();
    }
}

internal sealed class FilmPainters:IDisposable
{
    readonly List<FilmPainter> items=[];
    internal FilmPainter this[int i]=>items[i];
    internal FilmPainters(int count,Func<FilmSurface> factory,int capacity)
    {
        try{for(int i=0;i<count;i++)items.Add(new(factory,capacity));}
        catch{Dispose();throw;}
    }
    public void Dispose()
    {
        foreach(var painter in items)painter.Dispose();
        items.Clear();
    }
}
