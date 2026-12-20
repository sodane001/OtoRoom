using System.Diagnostics;
using System.Text;
using System.Windows.Media.Imaging;

namespace OtoRoom;

// Only explicitly selected MP4 files can be converted. Keep a reference to
// the locked attachment in memory. The serializer only sees the wire fields.
internal sealed class VideoPart(AiAttachment file,string? id)
{
    public string type=>"input_video_reference";
    public string execution=>"server";
    public string file_id=>id??throw new InvalidOperationException("動画を準備できませんでした。");
    internal AiAttachment Movie=>file;
}

internal static class AiVideo
{
    const int Rate=16000;
    static AiApiException Unavailable()=>new("MP4 を読み取れません。H.264 / AAC の動画でお試しください。Windows のメディア機能も確認してください。");
    static byte[] Wav(BinaryReader pipe,int samples)
    {
        byte[] bytes=new byte[44+checked(samples*2)];
        using var output=new BinaryWriter(new MemoryStream(bytes),Encoding.ASCII);
        output.Write("RIFF"u8);output.Write(bytes.Length-8);output.Write("WAVEfmt "u8);output.Write(16);
        output.Write((short)1);output.Write((short)1);output.Write(Rate);output.Write(Rate*2);
        output.Write((short)2);output.Write((short)16);output.Write("data"u8);output.Write(samples*2);
        pipe.BaseStream.ReadExactly(bytes.AsSpan(44));
        return bytes;
    }
    static string Image(BinaryReader pipe)
    {
        int width=pipe.ReadInt32(),height=pipe.ReadInt32();
        if(width is <1 or >640||height is <1 or >640)throw Unavailable();
        byte[] pixels=new byte[width*height*4];pipe.BaseStream.ReadExactly(pixels);
        var bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgr32,null,pixels,width*4);
        var encoder=new JpegBitmapEncoder{QualityLevel=82};
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output=new MemoryStream();encoder.Save(output);
        return "data:image/jpeg;base64,"+Convert.ToBase64String(output.GetBuffer(),0,checked((int)output.Length));
    }
    static void Decode(AiAttachment file,List<object> request,CancellationToken token)
    {
        string path=file.LocalVideo??throw Unavailable();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OtoRoom.Video.exe")){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
        };
        info.ArgumentList.Add("--read-reference");info.ArgumentList.Add(path);
        using var child=Process.Start(info)??throw Unavailable();
        void Stop(){try{if(!child.HasExited)child.Kill();}catch(InvalidOperationException){}}
        using var cancel=timeout.Token.Register(Stop);
        try{
            using var data=new BinaryReader(child.StandardOutput.BaseStream);
            if(data.ReadUInt32()!=0x3156524F)throw Unavailable();
            int duration=data.ReadInt32(),samples=data.ReadInt32();
            if(duration is <0 or >1200000||samples is <0 or >Rate*1200)throw Unavailable();
            object Text(string text)=>new{type="input_text",text};
            request.Add(Text(FormattableString.Invariant($"MP4 reference ({duration/1000d:0.###} seconds). The images below are sampled frames, not continuous video. ")+
                (samples==0?"No audio track.":"The soundtrack is included as mono WAV.")));
            if(samples>0)request.Add(new{type="input_audio",audio_url="data:audio/wav;base64,"+Convert.ToBase64String(Wav(data,samples))});
            int count=0,previous=-1;
            while(true){
                token.ThrowIfCancellationRequested();
                int at=data.ReadInt32();
                if(at==-1)break;
                if(at<0||at<previous||at>duration+1000||++count>16)throw Unavailable();
                request.Add(Text(FormattableString.Invariant($"Frame at {at/1000d:0.###} s")));
                request.Add(new{type="input_image",image_url=Image(data),detail="auto"});
                previous=at;
            }
            child.WaitForExit();
            if(child.ExitCode!=0||count==0)throw Unavailable();
        }catch(EndOfStreamException){
            child.WaitForExit();
            if(child.ExitCode==6)throw new AiApiException("MP4 互換モードでは 20 分以内の動画を選んでください。");
            throw Unavailable();
        }finally{
            Stop();child.WaitForExit();
            token.ThrowIfCancellationRequested();
            if(timeout.IsCancellationRequested)throw new AiApiException("動画の変換がタイムアウトしました。");
        }
    }
    internal static Task<object[]> Expand(object content,CancellationToken token)=>Task.Run(()=>{
        try{
            List<object> parts=[];
            foreach(object item in (object[])content){
                token.ThrowIfCancellationRequested();
                if(item is VideoPart video)Decode(video.Movie,parts,token);else parts.Add(item);
            }
            return parts.ToArray();
        }catch(Exception ex)when(ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException){
            token.ThrowIfCancellationRequested();throw Unavailable();
        }
    },token);
}
