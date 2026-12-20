using System.Diagnostics;
using System.Windows.Threading;
using static OtoRoom.ToolsUI;
using static System.Math;
namespace OtoRoom;

// The render thread never waits for the UI. The monitor is switched off
// when its dock is hidden. Budget misses are not an estimate of dropouts.
internal sealed class AudioMetering
{
    internal volatile bool Enabled;
    long work,frames,calls,over,peak;
    internal void Observe(long ticks,int length)
    {
        if(length<=0)return;
        long ratio=(long)(ticks*10000d*Synth.Rate/(Stopwatch.Frequency*1d*length));
        Interlocked.Add(ref work,ticks);Interlocked.Add(ref frames,length);Interlocked.Increment(ref calls);
        if(ratio>10000)Interlocked.Increment(ref over);
        long prior=Interlocked.Read(ref peak);
        while(prior<ratio){
            long result=Interlocked.CompareExchange(ref peak,ratio,prior);
            if(result==prior)break;
            prior=result;
        }
    }
    internal readonly record struct Sample(long Blocks,long Over,double Average,double Peak);
    internal Sample Take()
    {
        long n=Interlocked.Exchange(ref frames,0),elapsed=Interlocked.Exchange(ref work,0);
        return new(Interlocked.Exchange(ref calls,0),Interlocked.Exchange(ref over,0),
            n>0?elapsed*100d*Synth.Rate/(n*(double)Stopwatch.Frequency):0,Interlocked.Exchange(ref peak,0)*.01);
    }
}

public sealed partial class Synth
{
    internal readonly AudioMetering LoadMeter=new();
    public int Read(float[] buffer,int offset,int count)
    {
        if(!LoadMeter.Enabled)return ReadAudio(buffer,offset,count);
        long begin=Stopwatch.GetTimestamp();
        int read=ReadAudio(buffer,offset,count);
        LoadMeter.Observe(Stopwatch.GetTimestamp()-begin,read/2);
        return read;
    }
}

public partial class Studio
{
    internal PerformancePanel MonitorPanel {get;private set;}=null!;
    void BuildMonitor()
    {
        MonitorPanel=new(this);
        Workspace.AddTool("monitor","パフォーマンスモニター","\uE9D9",MonitorPanel,"track");
        Closed+=(_,_)=>MonitorPanel.Dispose();
    }
}

internal sealed class PerformancePanel:DockPanel,IDisposable
{
    readonly Studio s;
    readonly Process process=Process.GetCurrentProcess();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    readonly Plot plot=new();
    readonly TextBlock cpu=Label("",12,Accent,true),dsp=Label("",12,"#F4BD72",true),ram=Label("",12,Ink,true);
    readonly TextBlock audio=Label("",11.6,Muted),usage=Label("",11.6,Muted),sources=Label("",11.6,Muted),items=Label("",11.6,Muted);
    readonly TextBlock state=Label("",11.5,Muted);
    long previousTime,previousCpu,over;
    double max;
    bool disposed;
    internal AudioMetering.Sample Latest{get;private set;}
    internal double Percent{get;private set;}
    internal long WorkingBytes{get;private set;}
    internal PerformancePanel(Studio studio)
    {
        s=studio;
        var bar=this.Put(new DockPanel{Height=30,Background=B(Header)},Dock.Top);
        bar.Put(Btn("計測をリセット",Reset,"グラフとピーク、超過回数をリセット",108,24,Edge),Dock.Right,4);
        bar.Put(state,margin:7);
        var numbers=this.Put(new UniformGrid{Rows=1,Columns=3,Height=31,Margin=new(4,0,0,0)},Dock.Top);
        numbers.Put(cpu,margin:3);numbers.Put(dsp,margin:3);numbers.Put(ram,margin:3);
        cpu.ToolTip="OtoRoom 本体が使用する CPU 時間を論理プロセッサ数で平均します。";
        dsp.ToolTip="音声の処理にかかった時間 ÷ 音声バッファーの再生時間";
        ram.ToolTip="OtoRoom 本体のワーキングセット。外部のプラグインホストは含みません。";
        var info=this.Put(new UniformGrid{Rows=4,Columns=1,Height=87,Margin=new(7,2,4,4)},Dock.Bottom);
        foreach(var t in new[]{audio,usage,sources,items}){
            t.TextTrimming=TextTrimming.CharacterEllipsis;info.Put(t);
        }
        audio.ToolTip="処理時間が再生時間を超えた回数です。音切れの実測値とは異なります。";
        this.Put(plot);
        timer.Tick+=(_,_)=>Poll();
        IsVisibleChanged+=(_,_)=>UpdateMode();
    }
    void UpdateMode()
    {
        if(disposed)return;
        timer.Stop();s.Audio.LoadMeter.Enabled=IsVisible;
        if(!IsVisible)return;
        Reset();Poll();timer.Start();
    }
    internal void Reset()
    {
        max=0;over=0;plot.Clear();
        s.Audio.LoadMeter.Take();process.Refresh();
        previousTime=Stopwatch.GetTimestamp();previousCpu=process.TotalProcessorTime.Ticks;
    }
    internal void Poll()
    {
        if(disposed)return;
        process.Refresh();long now=Stopwatch.GetTimestamp(),current=process.TotalProcessorTime.Ticks;
        double seconds=(now-previousTime)/(double)Stopwatch.Frequency;
        Percent=seconds<.025?0:Clamp((current-previousCpu)*100d/TimeSpan.TicksPerSecond/seconds/Environment.ProcessorCount,0,100);
        previousTime=now;previousCpu=current;WorkingBytes=process.WorkingSet64;
        Latest=s.Audio.LoadMeter.Take();over+=Latest.Over;max=Max(max,Latest.Peak);
        state.Text=(s.Recorder?.Active==true?"録音中":s.Audio.Audible?"再生中":"待機中")+"　｜　直近 60 秒";
        cpu.Text=$"CPU  {Percent:0.0}%";
        dsp.Text=Latest.Blocks==0?"音声  —":$"音声  {Latest.Average:0.0}%";
        dsp.Foreground=B(Latest.Average>90?Hot:"#F4BD72");
        ram.Text=$"{WorkingBytes/1048576d:N0} MiB";
        audio.Text=$"音声ピーク  {max:0.0}%　　処理時間の超過  {over} 回";
        audio.Foreground=B(over>0?"#FFB86C":Muted);
        usage.Text=$"メモリ  {WorkingBytes/1048576d:N0} MiB　　.NET ヒープ  {GC.GetTotalMemory(false)/1048576d:N0} MiB";
        var all=s.Song.Sources.ToArray();
        sources.Text=$"音声素材  {all.Length} 件　　{all.Sum(a=>a.Cost)/1048576d:N1} / {AudioAsset.MemoryLimit/1048576:N0} MiB";
        int parts=s.Song.Tracks.Sum(t=>t.Items.Count(m=>m.Listed)+t.Clips.Count);
        int fx=s.Song.Tracks.Sum(t=>t.Items.Sum(m=>m.Effects.Count(e=>e.Enabled))+t.Clips.Sum(c=>c.Effects.Count(e=>e.Enabled)));
        items.Text=$"トラック  {s.Song.Tracks.Count}　　アイテム  {parts}　　有効な FX  {fx}";
        foreach(var label in new[]{usage,sources,items})label.ToolTip=label.Text;
        plot.Append(Percent,Latest.Average);
    }
    public void Dispose(){if(disposed)return;disposed=true;timer.Stop();s.Audio.LoadMeter.Enabled=false;process.Dispose();}

    sealed class Plot:FrameworkElement
    {
        const int Samples=120;
        readonly double[] cpu=new double[Samples],audio=new double[Samples];
        internal void Clear(){Array.Clear(cpu);Array.Clear(audio);InvalidateVisual();}
        internal void Append(double pc,double dsp){
            Array.Copy(cpu,1,cpu,0,Samples-1);Array.Copy(audio,1,audio,0,Samples-1);
            cpu[^1]=pc;audio[^1]=dsp;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext d)
        {
            double w=ActualWidth,h=ActualHeight;
            if(w<68||h<23)return;
            double left=40,width=w-left-10;
            double Y(double pc)=>h-5-Clamp(pc,0,100)*.01*(h-12);
            d.Rect(Field,5,0,w-10,h);
            for(int i=0;i<=4;i++){
                double y=Y(i*25);
                d.Rect(i==4?"#89424A":Edge,left,y,width,1);
                if(h>=92||i is 0 or 4)d.Txt(i*25+"%",7,y,10.3,Muted,false,Mono);
            }
            for(int i=0;i<=6;i++)d.Rect(Edge,left+width*i/6,7,1,h-11);
            void Draw(double[] values,string color){
                var path=new StreamGeometry();
                using(var g=path.Open()){
                    g.BeginFigure(new(left,Y(values[0])),false,false);
                    for(int i=1;i<Samples;i++)g.LineTo(new(left+width*i/(Samples-1),Y(values[i])),true,false);
                }
                d.DrawGeometry(null,new Pen(B(color),1.65),path);
                d.DrawEllipse(B(color),null,new(left+width,Y(values[^1])),2.7,2.7);
            }
            Draw(cpu,Accent);Draw(audio,"#F4BD72");
        }
    }
}
