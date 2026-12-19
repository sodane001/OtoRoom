using NAudio.Wave;
using System.Diagnostics;
using System.Windows.Threading;
using static OtoRoom.ToolsUI;
using static System.Math;
namespace OtoRoom;

public partial class Studio
{
    // Use the same selected buses, pre-roll, tails, plug-in snapshots and master
    // as RenderFilm. Never seek, rebuild or resume the user's transport here.
    internal async Task<float[]> TrialMix(AudioExportOptions sound,int job,int skip,CancellationToken token)
    {
        if(loading!=null||rendering!=null||Recorder.Active)throw new InvalidOperationException("別の処理が実行中です。");
        token.ThrowIfCancellationRequested();
        if(!FlushVst())throw new IOException(CaptureIssue);
        var plan=new AudioExportPlan(Song,sound);
        var mix=plan.Mix(job);
        int first=mix.Frame(sound.Start),end=mix.Frame(sound.End??mix.Duration)+sound.Tail;
        if(skip<0||skip>=end-first)throw new InvalidDataException("試写位置を確認してください。");
        first+=skip;
        int length=Min(8*Synth.Rate,end-first);
        var result=new float[length*2];
        var catalog=Audio.Plugins.Catalog.Copy();
        using var cts=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);
        var cancel=cts.Token;
        try{
            if(Audio.Playing)Audio.Pause();
            Audio.StopPreview();Transport();
            await RenderWithEditors(plan.Snapshot,editors=>Task.Run(()=>{
                var sessions=editors==null?null:VstRack.Effects(mix).Where(editors.ContainsKey).ToDictionary(f=>f,f=>editors[f]);
                using var engine=new Synth();
                engine.SetupExport(mix,catalog,cancel,sessions,sound.Tail);
                var work=new float[8192];
                for(int pos=0;pos<first;pos+=4096){
                    cancel.ThrowIfCancellationRequested();
                    engine.Read(work,0,Min(4096,first-pos)*2);
                }
                for(int pos=0;pos<length;pos+=4096){
                    cancel.ThrowIfCancellationRequested();
                    engine.Read(result,pos*2,Min(4096,length-pos)*2);
                }
            },cancel));
            cancel.ThrowIfCancellationRequested();
            return result;
        }finally{
            rendering=null;cancelBtn.Visibility=Visibility.Collapsed;
        }
    }
}

// The still layout updates without opening a device. The play button renders
// at most eight seconds of the actual selected mix into a bounded buffer.
internal sealed class FilmPreview:DockPanel
{
    readonly Studio s;
    readonly bool testing;
    readonly Button play,stem;
    readonly Viewbox display=new(){Stretch=Stretch.Uniform,IsHitTestVisible=false};
    readonly SpectralArt art=new();
    readonly TextBlock clock=Label("",11.2,Muted,false,Mono),badge=Label("",10.5,Muted);
    readonly Fader bar=new(0,1,0,Accent);
    readonly DispatcherTimer timer=new(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(16)};
    readonly Stopwatch elapsed=new();
    WaveOutEvent? device;
    RawSourceWaveStream? source;
    CancellationTokenSource? pending;
    AudioExportPlan? plan;
    FilmSettings film=new();
    SongMarker[] marks=[];
    FilmScript? subtitles;
    internal LyricCue CurrentCaption=>subtitles?.Cue(first+bar.Value)??default;
    int job,first,total,lastPosition,current;
    string title="";
    float[]? buffer;
    internal FallingView? Piano=>display.Child as FallingView;
    internal int Sample=>bar.Value;
    internal int Stem=>job;
    internal int Length=>total;
    internal double Tick=>plan?.Snapshot.Clock.Tick((double)first+bar.Value)??0;
    internal bool Preparing=>pending!=null;
    internal bool Playing=>buffer!=null;
    internal double Level=>art.Sound.Level;
    internal event Action? StateChanged;
    internal event Action? SizeRequested;
    internal bool Expanded{get;private set;}
    readonly Button zoom;
    internal void Expand(bool value)
    {
        if(Expanded==value)return;
        Expanded=value;
        zoom.Content=Glyph(Expanded?"\uE73F":"\uE740",13);
        zoom.ToolTip=Expanded?"トラック一覧に戻る":"試写を拡大";
        SizeRequested?.Invoke();
    }
    internal FilmPreview(Studio studio,bool test)
    {
        s=studio;testing=test;Background=B(Base);
        var strip=this.Put(new DockPanel{Height=31,Background=B(Header)},Dock.Bottom);
        play=strip.Put(Btn("▷ 試写",async ()=>await Play(),"指定した位置から音声付きで最大 8 秒間試写します。",68,25,"#345250"),margin:3);
        stem=strip.Put(Picker(72,StemMenu,"トラック別の試写対象"));
        zoom=strip.Put(Btn(Glyph("\uE740",13),()=>Expand(!Expanded),"試写を拡大",28,26,Edge),Dock.Right,2);
        strip.Put(clock,Dock.Right,5);
        strip.Put(bar,margin:6);
        bar.ToolTip="出力区間内の試写開始位置。編集中の再生位置には影響しません。";
        bar.Begin=Stop;
        bar.Changed=Seek;
        var overlay=this.Put(new Grid{ClipToBounds=true});
        overlay.Put(display);
        overlay.Put(new Border{Child=badge,Background=B("#B2131417"),HorizontalAlignment=HorizontalAlignment.Left,
            VerticalAlignment=VerticalAlignment.Top,Padding=new(5,2,5,2),Margin=new(4)});
        overlay.Cursor=Cursors.Hand;
        overlay.ToolTip="配置見本をクリックすると、実際の曲で試写できます。";
        overlay.MouseLeftButtonDown+=async (_,e)=>{e.Handled=true;await Play();};
        timer.Tick+=(_,_)=>Advance();
        Unloaded+=(_,_)=>Stop();
    }
    internal void Clear()
    {
        Stop();Expand(false);plan=null;display.Child=null;
        stem.Visibility=Visibility.Collapsed;play.IsEnabled=bar.IsEnabled=false;
        clock.Text="--:--";badge.Text="出力するトラックと範囲を指定してください";
    }
    internal void Set(FilmSettings settings,AudioExportOptions sound)
    {
        Stop();
        bool rebuild=plan==null||plan.Options with{Tracks=null}!=sound with{Tracks=null}||
            !(plan.Options.Tracks??[]).SequenceEqual(sound.Tracks??[]);
        film=settings;
        if(rebuild){
            bool reset=plan==null||plan.Options.Start!=sound.Start||plan.Options.End!=sound.End;
            int? old=plan?.Separate==true?plan.Indices[job]:null;
            plan=new AudioExportPlan(s.Song,sound);
            job=plan.Separate&&old.HasValue?Max(0,Array.IndexOf(plan.Indices,old.Value)):0;
            marks=plan.Snapshot.Markers.OrderBy(m=>m.Tick).ToArray();
            first=plan.Snapshot.Frame(sound.Start);
            total=plan.Snapshot.Frame(sound.End??plan.Snapshot.Duration)+sound.Tail-first;
            bar.High=Max(1,total-1);
            if(reset)bar.Value=0;
        }
        play.IsEnabled=bar.IsEnabled=true;
        ChooseStem(job);
    }
    ContextMenu StemMenu()
    {
        var p=plan!;
        return ToolsUI.List(Enumerable.Range(0,p.Count),i=>
            $"{p.Indices[i]+1:00}   {p.Snapshot.Tracks[p.Indices[i]].Name}",job,ChooseStem);
    }
    internal void ChooseStem(int id)
    {
        Stop();
        var p=plan!;
        job=Clamp(id,0,p.Count-1);
        stem.Visibility=p.Separate?Visibility.Visible:Visibility.Collapsed;
        int? track=p.Separate?p.Indices[job]:film.OnlyCurrent?s.Index:null;
        if(p.Separate)ToolsUI.Name(stem,$"Tr. {track+1:00}");
        title=p.Separate?p.Snapshot.Tracks[track!.Value].Name:s.FilmTitle;
        subtitles=film.Design.Lyrics is {} words?new FilmScript(p.Snapshot,words,track):null;
        FrameworkElement stage;
        if(film.Scene==0){
            var keys=new FallingView(s,p.Snapshot,s.Prefs,track){Single=track!=null};
            keys.SetCaptions(film.Design.Lyrics,subtitles);
            stage=keys;
        }
        else{art.SetPalette(film.Design);stage=art;}
        stage.Width=film.Width;stage.Height=film.Height;display.Child=stage;
        Seek(bar.Value);
    }
    void Draw(int sample)
    {
        bar.Value=Clamp(sample,0,total-1);
        bar.InvalidateVisual();
        var time=TimeSpan.FromSeconds(bar.Value/(double)Synth.Rate);
        clock.Text=$"{(int)time.TotalMinutes:00}:{time.Seconds:00}.{time.Milliseconds/100}";
        double tick=Tick;
        if(Piano!=null)Piano.DrawFrame(tick);
        else{
            string section=film.Design.Sections?marks.LastOrDefault(m=>m.Tick<=tick)?.Name??"":"";
            art.Picture(title,section,bar.Value/(double)Max(1,total-Synth.Rate/film.Rate),time.TotalSeconds,CurrentCaption);
        }
    }
    internal void Seek(int sample)
    {
        if(plan==null)return;
        Stop();badge.Foreground=B(Muted);badge.Text=Piano==null?"配置見本":"プレビュー";
        if(Piano==null)art.Sound.Illustration(film.Design);
        Draw(sample);
    }
    internal async Task Play()
    {
        if(pending!=null||Playing){Stop();return;}
        if(plan==null)return;
        using var cts=pending=new CancellationTokenSource();
        badge.ToolTip=null;play.Content="□ 中止";badge.Foreground=B(Accent);badge.Text="試写を準備中…";StateChanged?.Invoke();
        try{
            int start=bar.Value;
            var mix=await s.TrialMix(plan.Options,job,start,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(!testing){
                byte[] bytes=new byte[mix.Length*2];
                for(int i=0;i<mix.Length;i++){
                    short v=(short)(Clamp(mix[i],-1,1)*32767);
                    bytes[2*i]=(byte)v;bytes[2*i+1]=(byte)(v>>8);
                }
                source=new RawSourceWaveStream(bytes,0,bytes.Length,new WaveFormat(Synth.Rate,16,2));
                device=new WaveOutEvent{DesiredLatency=78,NumberOfBuffers=3};
                device.Init(source);device.Play();
            }
            bar.Value=current=start;buffer=mix;lastPosition=0;
            art.Sound.Clear();elapsed.Restart();play.Content="□ 停止";badge.Text="試写中";
            timer.Start();Advance();
        }catch(OperationCanceledException){Stop();}
        catch(Exception ex){Failure(ex);}
        finally{
            pending=null;StateChanged?.Invoke();
        }
    }
    void Advance()
    {
        if(buffer==null)return;
        try{
            if(device?.PlaybackState==PlaybackState.Stopped){Stop();return;}
            int at=(int)(device==null?elapsed.Elapsed.TotalSeconds*Synth.Rate:device.GetPosition()/4);
            at=Clamp(at,0,buffer.Length/2);
            if(Piano==null&&at>lastPosition){
                int count=Min(at-lastPosition,art.Sound.Audio.Length/2)*2;
                var samples=art.Sound.Audio;
                Array.Copy(samples,count,samples,0,samples.Length-count);
                Array.Copy(buffer,at*2-count,samples,samples.Length-count,count);
                art.Sound.Analyze(film.Design,(current+at)/(double)Synth.Rate,(at-lastPosition)/(double)Synth.Rate);
            }
            lastPosition=at;
            if(at==buffer.Length/2){Stop();return;}
            Draw(current+at);
        }catch(Exception ex){Failure(ex);}
    }
    void Failure(Exception ex)
    {
        Stop();badge.Foreground=B(Hot);badge.Text="試写できません　"+ex.Message;badge.ToolTip=ex.Message;
    }
    internal void Stop()
    {
        pending?.Cancel();timer.Stop();
        if(device!=null){
            try{device.Stop();}catch(NAudio.MmException){}
            device.Dispose();device=null;
        }
        source?.Dispose();source=null;
        play.Content="▷ 試写";badge.ToolTip=null;
        if(buffer!=null){
            buffer=null;
            if(plan!=null){
                if(Piano==null)art.Sound.Illustration(film.Design);
                Draw(current);
            }
        }
        if(plan!=null){badge.Text=Piano==null?"配置見本":"プレビュー";badge.Foreground=B(Muted);}
    }
}
