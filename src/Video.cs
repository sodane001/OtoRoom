using System.Diagnostics;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using static System.Math;
namespace OtoRoom;

internal sealed record FilmSettings(int Scene=0,int Aspect=0,int Size=1280,int Rate=30,VisualStyle? Visuals=null,bool OnlyCurrent=false)
{
    internal static readonly string[] Shapes=["横長  16:9","縦長  9:16","正方形  1:1"];
    internal static readonly string[] Scenes=["ピアノロールビュー",..VisualStyle.Modes];
    internal static readonly int[] Sizes=[960,1280,1920],Rates=[24,30,60];
    internal int Width=>Aspect==0?Size:Size*9/16;
    internal int Height=>Aspect==1?Size:Size*9/16;
    internal string Dimensions=>$"{Width} × {Height}";
    internal VisualStyle Design=>(Visuals??new()) with{Mode=Max(0,Scene-1)};
    internal void Validate()
    {
        if(Scene<0||Scene>=Scenes.Length||Aspect is <0 or >2||!Sizes.Contains(Size)||!Rates.Contains(Rate)||!Design.Valid())
            throw new InvalidDataException("動画の映像、解像度、フレームレートを確認してください。");
    }
    internal long ApproximateBytes(double seconds)=>(long)(seconds*(((long)Width*Height>=1080*1080?10000000:Width*Height>=720*720?6000000:3500000)*(Rate==60?1.5:1)+192000)/8);
}

internal sealed class FilmSurface
{
    readonly FallingView? piano;
    readonly SpectralArt? visual;
    readonly FrameworkElement body;
    readonly RenderTargetBitmap target;
    readonly Song song;
    readonly FilmSettings options;
    readonly string title;
    readonly int first,total;
    readonly SongMarker[] markers;
    readonly FilmScript? subtitles;
    internal byte[] Pixels{get;}
    internal FilmSurface(Studio owner,Song snapshot,FilmSettings movie,Preferences prefs,string name,int firstSample,int samples,int? focus,int selected,FilmScript? script=null)
    {
        subtitles=script;
        options=movie;title=name;song=snapshot;first=firstSample;total=samples;
        markers=movie.Design.Sections?song.Markers.OrderBy(m=>m.Tick).ToArray():[];
        int width=options.Width,height=options.Height;
        if(movie.Scene==0){
            piano=new FallingView(owner,song,prefs,focus,selected){Single=movie.OnlyCurrent||focus!=null};
            piano.SetCaptions(movie.Design.Lyrics,subtitles);body=piano;
        }else{
            visual=new SpectralArt();visual.SetPalette(options.Design);body=visual;
        }
        body.Measure(new Size(width,height));body.Arrange(new Rect(0,0,width,height));
        target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        Pixels=new byte[width*height*4];
    }
    internal void Picture(int frame,SpectrumFrame? spectrum)
    {
        int at=(int)((long)frame*Synth.Rate/options.Rate);
        double tick=song.Clock.Tick(first+(double)at);
        if(visual!=null){
            spectrum!.CopyDisplayTo(visual.Sound);
            string mark=markers.LastOrDefault(m=>m.Tick<=tick)?.Name??"";
            visual.Picture(title,mark,(double)at/Max(1,total-Synth.Rate/options.Rate),at/(double)Synth.Rate,subtitles?.Cue(first+at)??default);
        }else piano!.DrawFrame(tick);
        // WPF composites subpixel glyph edges into the existing bitmap.
        // Clear first so the same frame has no residue from a slot's last job.
        body.UpdateLayout();target.Clear();target.Render(body);target.CopyPixels(Pixels,options.Width*4,0);
    }
}

public partial class Studio
{
    internal void ExportMovie()=>ExportVideoSettings(true);
    internal void ExportVideoSettings(bool piano)=>OpenOutput(piano?0:(Song.Visuals??new()).Mode+1);
    internal async Task SelectMovieDestination(FilmSettings film,AudioExportOptions sound)
    {
        string path;
        if(sound.Output==TrackOutput.Separate){
            var folder=new OpenFolderDialog{Title="トラック別の動画保存先を選択　｜　この中に新しいフォルダーを作成します"};
            if(Work!=null)folder.InitialDirectory=Work.ExportDirectory;
            if(folder.ShowDialog(this)!=true)return;
            path=AudioExportPlan.AvailableFolder(folder.FolderName,title+" 動画");
        }else{
            var dlg=new SaveFileDialog{Title=FilmSettings.Scenes[film.Scene]+"　・　音声付き動画を保存",FileName=AudioExportPlan.SafeName(title),
                Filter=$"MP4 動画　{film.Dimensions}　{film.Rate} fps|*.mp4",DefaultExt=".mp4",OverwritePrompt=true};
            if(!SetExportDirectory(dlg)||dlg.ShowDialog(this)!=true)return;
            path=dlg.FileName;
            if(!Path.GetExtension(path).Equals(".mp4",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("ファイル名の末尾は .mp4 にしてください。");
        }
        await WriteFilm(path,film,sound);
    }
    public Task WriteMovie(string path,CancellationToken token=default)=>
        WriteFilm(path,new(Size:Prefs.VideoWidth,Rate:Prefs.VideoRate,OnlyCurrent:View.Single),new(),token);
    internal async Task WriteFilm(string path,FilmSettings film,AudioExportOptions sound,CancellationToken token=default)
    {
        if(loading!=null||rendering!=null||Recorder.Active)throw new InvalidOperationException("別の処理が実行中です。");
        film.Validate();
        if(!FlushVst())throw new IOException(CaptureIssue);
        var plan=new AudioExportPlan(Song,sound with{Format=AudioEncoding.Wave16,Rate=Synth.Rate,Channels=2,Normalize=false});
        var catalog=Audio.Plugins.Catalog.Copy();
        var prefs=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(Prefs))!;
        string name=FilmTitle;
        using var cts=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);cancelBtn.Visibility=Visibility.Visible;
        var cancel=cts.Token;
        string full=Path.GetFullPath(path),parent=Path.GetDirectoryName(full)!;
        string tmp=Path.Combine(parent,".otoroom-"+Guid.NewGuid().ToString("N")+(plan.Separate?"":".mp4"));
        var created=new List<string>();bool published=false;
        int selected=Index;
        try{
            cancel.ThrowIfCancellationRequested();
            if(plan.Separate){
                if(File.Exists(full)||Directory.Exists(full))throw new IOException("同名のファイルまたはフォルダーがあります。");
                Directory.CreateDirectory(tmp);
            }
            Status("動画を書き出す準備をしています。");
            await RenderWithEditors(plan.Snapshot,editors=>Task.Run(async ()=>{
                for(int job=0;job<plan.Count;job++){
                    cancel.ThrowIfCancellationRequested();
                    string file=plan.Separate?Path.Combine(tmp,Path.ChangeExtension(plan.TrackFile(job),".mp4")):tmp;
                    created.Add(file);
                    int? focus=plan.Separate?plan.Indices[job]:film.OnlyCurrent?selected:null;
                    var mix=plan.Mix(job);
                    var borrowed=editors==null?null:VstRack.Effects(mix).Where(editors.ContainsKey).ToDictionary(f=>f,f=>editors[f]);
                    var label=plan.Separate?plan.Snapshot.Tracks[plan.Indices[job]].Name:name;
                    await RenderFilm(file,film,plan,mix,prefs,label,focus,selected,job,catalog,borrowed,cancel).ConfigureAwait(false);
                }
            },cancel));
            cancel.ThrowIfCancellationRequested();
            if(plan.Separate)Directory.Move(tmp,full);else File.Move(tmp,full,true);
            published=true;
            await Dispatcher.InvokeAsync(()=>Status($"{FilmSettings.Scenes[film.Scene]} を {plan.Count} ファイル保存しました　｜　{path}"));
        }
        finally{
            await Dispatcher.InvokeAsync(()=>{rendering=null;cancelBtn.Visibility=Visibility.Collapsed;});
            if(!published){
                foreach(string file in created)if(File.Exists(file))File.Delete(file);
                if(plan.Separate&&Directory.Exists(tmp))Directory.Delete(tmp,false);
            }
        }
    }
    async Task RenderFilm(string path,FilmSettings film,AudioExportPlan plan,Song mix,Preferences prefs,string name,int? focus,int selected,int job,
        VstCatalog catalog,IReadOnlyDictionary<Effect,VstSession>? editors,CancellationToken cancel)
    {
        var sound=plan.Options;
        int fps=film.Rate;
        int first=mix.Frame(sound.Start),samples=mix.Frame(sound.End??mix.Duration)+sound.Tail-first;
        int frames=(int)Ceiling(samples*(double)fps/Synth.Rate);
        using var synth=new Synth();
        synth.SetupExport(mix,catalog,cancel,editors,sound.Tail);
        var buffer=new float[Max(8192,2*(Synth.Rate/fps+1))];
        // Render the pre-roll without encoding it. Delays, automation, singing
        // and tempo-synced plug-ins retain the state they had at this time.
        for(int pos=0;pos<first;){
            cancel.ThrowIfCancellationRequested();
            int n=Min(buffer.Length/2,first-pos);
            synth.Read(buffer,0,n*2);pos+=n;
        }
        var style=film.Design;
        var subtitles=style.Lyrics is {} words?new FilmScript(plan.Snapshot,words,focus):null;
        FilmSurface NewSurface()=>new(this,plan.Snapshot,film,prefs,name,first,samples,focus,selected,subtitles);
        var analyzer=film.Scene==0?null:new SpectrumFrame();
        var args=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OtoRoom.Video.exe")){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true
        };
        foreach(var value in new[]{path,film.Width.ToString(),film.Height.ToString(),fps.ToString(),frames.ToString()})args.ArgumentList.Add(value);
        using var proc=Process.Start(args)??throw new IOException("動画エンコーダーを起動できません。");
        using var quit=cancel.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch{}});
        var error=proc.StandardError.ReadToEndAsync();
        var pipe=proc.StandardInput.BaseStream;
        int progress=-1;
        try{
            int width=FilmPainter.Parallelism(frames);
            using var painters=new FilmPainters(width,NewSurface,buffer.Length);
            // Spectrum and sound advance in order. Up to four independent
            // surfaces draw in parallel, then submit the oldest frame to the
            // encoder before the corresponding buffer may be recycled.
            for(int i=0;i<frames+width;i++){
                cancel.ThrowIfCancellationRequested();
                var slot=painters[i%width];
                if(i>=width){
                    await slot.WriteTo(pipe,cancel).ConfigureAwait(false);
                    int pct=(int)((i-width+1)*100L/frames);
                    if(pct!=progress){
                        progress=pct;
                        await Dispatcher.InvokeAsync(()=>Status($"{FilmSettings.Scenes[film.Scene]}　動画を書き出し中　{pct}%　｜　{job+1}/{plan.Count}　　{film.Dimensions}　{fps} fps"),
                            DispatcherPriority.Background,cancel).Task.ConfigureAwait(false);
                    }
                }
                if(i>=frames)continue;
                int at=(int)((long)i*Synth.Rate/fps);
                int count=(int)(((long)(i+1)*Synth.Rate/fps-at)*2);
                int real=Min(count,(samples-at)*2);
                synth.Read(buffer,0,real);
                Array.Clear(buffer,real,count-real);
                if(analyzer!=null){
                    analyzer.Feed(buffer,count);
                    analyzer.Analyze(style,at/(double)Synth.Rate,1d/fps);
                }
                slot.Paint(i,analyzer,buffer,count);
            }
            pipe.Close();
            await proc.WaitForExitAsync(cancel).ConfigureAwait(false);
            if(proc.ExitCode!=0)throw new IOException();
        }catch(IOException ex){
            cancel.ThrowIfCancellationRequested();
            if(proc.WaitForExit(2000))throw new IOException("MP4 を保存できません。保存先の空き容量と Windows のメディア機能を確認してください。\n"+await error.ConfigureAwait(false),ex);
            throw;
        }finally{
            if(!proc.HasExited){proc.Kill();proc.WaitForExit();}
        }
    }
}
