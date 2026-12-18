using System.Diagnostics;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
namespace OtoRoom;

public partial class Studio
{
    internal async void ExportMovie()
    {
        if(loading!=null||rendering!=null)return;
        var dlg=new SaveFileDialog{Title="ピアノロールビュー　・　音声付き動画を保存",FileName=title,
            Filter=$"MP4 動画　{Prefs.VideoWidth} × {Prefs.VideoWidth*9/16}　{Prefs.VideoRate} fps|*.mp4",DefaultExt=".mp4"};
        if(!SetExportDirectory(dlg)||dlg.ShowDialog(this)!=true)return;
        try{await WriteMovie(dlg.FileName);}
        catch(OperationCanceledException){Status("動画の書き出しを中止しました");}
        catch(Exception ex){Error(ex);}
    }
    public async Task WriteMovie(string path,CancellationToken token=default)
    {
        if(loading!=null||rendering!=null)throw new InvalidOperationException("別の処理が実行中です。");
        if(!FlushVst())throw new IOException(CaptureIssue);
        var song=Song.Copy();
        var catalog=Audio.Plugins.Catalog.Copy();
        var options=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(Prefs))!;
        int width=options.VideoWidth,height=width*9/16,fps=options.VideoRate;
        if(width is not (960 or 1280 or 1920)||fps is not (24 or 30 or 60))throw new InvalidDataException("解像度またはフレームレートを確認してください。");
        string tmp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,"."+Guid.NewGuid().ToString("N")+".mp4");
        // The live view and playhead stay independent of the export snapshot.
        var view=new FallingView(this,song,options);
        view.Measure(new Size(width,height));view.Arrange(new Rect(0,0,width,height));
        var surface=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        byte[] pixels=new byte[width*height*4];
        using var cts=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);cancelBtn.Visibility=Visibility.Visible;
        var cancel=cts.Token;
        int frames=(int)Math.Ceiling(((long)song.Frame(song.Duration)+Synth.Rate*2)*fps/(double)Synth.Rate);
        int progress=-1;
        void Picture(int frame)
        {
            int percent=(int)(frame*100L/frames);
            if(progress!=percent){progress=percent;Status($"ピアノロールビュー　動画を書き出し中　{percent}%　{width} × {height}　{fps} fps");}
            view.DrawFrame(frame*(Beat*song.Bpm/60.0)/fps);
            view.UpdateLayout();surface.Render(view);surface.CopyPixels(pixels,width*4,0);
        }
        try
        {
            await RenderWithEditors(song,editors=>Task.Run(async ()=>{
                using var synth=new Synth();
                synth.SetupExport(song,catalog,cancel,editors);
                var args=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OtoRoom.Video.exe")){
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true
                };
                foreach(var value in new[]{tmp,width.ToString(),height.ToString(),fps.ToString(),frames.ToString()})args.ArgumentList.Add(value);
                using var proc=Process.Start(args)??throw new IOException("動画エンコーダーを起動できません。");
                using var quit=cancel.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch{}});
                var error=proc.StandardError.ReadToEndAsync();
                var pipe=proc.StandardInput.BaseStream;
                var samples=new float[2*(Synth.Rate/fps+1)];
                var pcm=new byte[samples.Length*2];
                try
                {
                    for(int i=0;i<frames;i++){
                        cancel.ThrowIfCancellationRequested();
                        int frame=i;
                        var draw=Dispatcher.InvokeAsync(()=>Picture(frame),DispatcherPriority.Background,cancel);
                        int count=(int)(((long)(i+1)*Synth.Rate/fps-(long)i*Synth.Rate/fps)*2);
                        synth.Read(samples,0,count);
                        for(int k=0;k<count;k++){
                            short n=(short)(Math.Clamp(samples[k],-1,1)*32767);
                            pcm[k*2]=(byte)n;pcm[k*2+1]=(byte)(n>>8);
                        }
                        await draw.Task.ConfigureAwait(false);
                        pipe.Write(pixels);pipe.Write(pcm,0,count*2);
                    }
                    pipe.Close();
                    await proc.WaitForExitAsync(cancel).ConfigureAwait(false);
                    if(proc.ExitCode!=0)throw new IOException();
                }
                catch(IOException ex)
                {
                    cancel.ThrowIfCancellationRequested();
                    if(proc.WaitForExit(2000))throw new IOException("MP4 を保存できません。保存先の空き容量と Windows のメディア機能を確認してください。\n"+await error.ConfigureAwait(false),ex);
                    throw;
                }
                finally
                {
                    if(!proc.HasExited){proc.Kill();proc.WaitForExit();}
                }
            },cancel));
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp,path,true);
            await Dispatcher.InvokeAsync(()=>Status("ピアノロールビューを保存しました　"+path));
        }
        finally
        {
            await Dispatcher.InvokeAsync(()=>{rendering=null;cancelBtn.Visibility=Visibility.Collapsed;});
            if(File.Exists(tmp))File.Delete(tmp);
        }
    }
}
