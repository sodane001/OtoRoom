using static System.Math;
namespace OtoRoom;

internal enum AudioEncoding { Wave16,Wave24,WaveFloat,Mp3 }
internal enum TrackOutput { Mix,Selected,Separate }
internal sealed record AudioExportOptions(
    AudioEncoding Format=AudioEncoding.Wave16,int Rate=Synth.Rate,int Channels=2,int BitRate=192,
    TrackOutput Output=TrackOutput.Mix,int[]? Tracks=null,bool RespectMix=false,
    int Start=0,int? End=null,int TailMs=2000,bool Normalize=false,bool UseMastering=true)
{
    internal bool Mp3=>Format==AudioEncoding.Mp3;
    internal string Extension=>Mp3?".mp3":".wav";
    internal string Name=>Mp3?"MP3":"WAV";
    internal int Bits=>Format switch{AudioEncoding.Wave24=>24,AudioEncoding.WaveFloat=>32,_=>16};
    internal int Tail=>checked((int)Round(TailMs*(Synth.Rate/1000.0)));
    internal double Seconds(Song s)=>(s.Frame(End??s.Duration)-s.Frame(Start)+Tail)/(double)Synth.Rate;
    internal long Frames(Song s)=>(long)Round(Seconds(s)*Rate);
    internal long Bytes(Song s)=>Mp3?(long)Ceiling(Seconds(s)*BitRate*125):Frames(s)*Channels*(Bits/8)+46;
    internal static bool Audible(Track t,bool solo)=>!t.Mute&&(!solo||t.Solo)&&t.Volume>0;
    internal int[] Selected(Song s)
    {
        bool solo=s.Tracks.Any(t=>t.Solo);
        if(Output==TrackOutput.Mix)return Enumerable.Range(0,s.Tracks.Count).Where(i=>Audible(s.Tracks[i],solo)).ToArray();
        if(Tracks==null||Tracks.Any(i=>i<0||i>=s.Tracks.Count))throw new InvalidDataException("トラックの指定を確認してください。");
        return Tracks.Distinct().Order().Where(i=>!RespectMix||Audible(s.Tracks[i],solo)).ToArray();
    }
    internal int[] Validate(Song s)
    {
        if(!Enum.IsDefined(Format)||!Enum.IsDefined(Output)||Rate is not (44100 or 48000)||Channels is not (1 or 2)||
            Mp3&&!BitRates(Channels).Contains(BitRate))
            throw new InvalidDataException("出力形式と音質の組み合わせを確認してください。");
        int to=End??s.Duration;
        if(Start<0||Start>=to||to>s.Duration||TailMs is <0 or >10000)
            throw new InvalidDataException("曲の範囲内で、終了を開始より後にしてください。");
        if(s.Clock.Sample(to)+Tail>int.MaxValue-Synth.Rate*2||Frames(s)>int.MaxValue)
            throw new InvalidDataException("書き出す時間が長すぎます。範囲を短くしてください。");
        if(!Mp3&&Bytes(s)>=uint.MaxValue-100)
            throw new InvalidDataException("WAV の上限 4 GB を超えます。範囲を短くしてください。");
        int[] ids=Selected(s);
        if(ids.Length==0)throw new InvalidDataException("出力するトラックがありません。選択とミュート・ソロを確認してください。");
        return ids;
    }
    internal static int[] BitRates(int channels)=>channels==1?[96,128]:[96,128,160,192,224,256,320];
}

internal readonly record struct AudioProgress(int File,int Count,string Name,int Percent)
{
    internal int Overall=>(int)(((File-1)*100L+Percent)/Count);
}

// Mix routing is applied to a private song. Keep the complete rack order until
// the studio has matched any live VOCALOID editors, then build isolated buses.
internal sealed class AudioExportPlan
{
    internal Song Snapshot {get;}
    internal AudioExportOptions Options {get;}
    internal int[] Indices {get;}
    internal bool Separate=>Options.Output==TrackOutput.Separate;
    internal int Count=>Separate?Indices.Length:1;
    internal AudioExportPlan(Song source,AudioExportOptions options)
    {
        Options=options;
        Indices=options.Validate(source);
        Snapshot=source.Copy();
        if(!options.UseMastering)Snapshot.Mastering=null;
        int to=options.End??source.Duration;
        for(int i=0;i<Snapshot.Tracks.Count;i++){
            var t=Snapshot.Tracks[i];t.Solo=false;
            t.Mute=!Indices.Contains(i);
            if(t.Mute||to==source.Duration)continue;
            // Never admit notes beyond the cutoff into a reverb/delay tail.
            foreach(var part in t.Items){
                if(part.From>=to){part.Mute=true;continue;}
                if(part.End>to){
                    // Export cuts only visible notes, even if the piano roll has
                    // since extended the visible bounds past a trimmed edge.
                    part.ClearCrop();
                    part.Resize(part.From,to,keepLeft:false,keepRight:false);
                }
            }
            foreach(var c in t.Clips){
                if(c.Tick>=to)c.Mute=true;
                else if(source.Frame(to)-source.Frame(c.Tick)<c.Frames)
                    c.SlicePlayback(0,source.Frame(to)-source.Frame(c.Tick));
            }
        }
    }
    internal Song Mix(int job)
    {
        var s=Snapshot;
        var mix=s.TimingCopy();
        foreach(int i in Separate?[Indices[job]]:Indices){
            var t=s.Tracks[i];
            var bus=new Track{Name=t.Name,Volume=t.Volume,Pan=t.Pan,
                Items=t.Items.Where(m=>!m.Mute&&m.Audible&&t.Volume>0).ToList(),
                Clips=t.Clips.Where(c=>!c.Mute&&c.Audible&&t.Volume>0).ToList()};
            if(bus.Items.Count==0)bus.Items.Add(new());
            mix.Tracks.Add(bus);
        }
        return mix;
    }
    internal static string SafeName(string name)
    {
        string safe=new(name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).ToArray());
        safe=safe.Trim().TrimEnd('.',' ');
        if(safe.Length>56)safe=safe[..(char.IsHighSurrogate(safe[55])?55:56)].TrimEnd('.',' ');
        return safe.Length==0?"無題":safe;
    }
    internal string TrackFile(int job)
    {
        int i=Indices[job];
        return $"{i+1:00} - {SafeName(Snapshot.Tracks[i].Name)}{Options.Extension}";
    }
    internal static string AvailableFolder(string parent,string title)
    {
        string name=SafeName(title)+" - トラック別";
        for(int i=1;i<10000;i++){
            string candidate=Path.Combine(parent,i==1?name:$"{name} ({i})");
            if(!Directory.Exists(candidate)&&!File.Exists(candidate))return candidate;
        }
        throw new IOException("新しい出力フォルダーを作成できません。");
    }
    internal void Write(string destination,VstCatalog? catalog,IReadOnlyDictionary<Effect,VstSession>? editors,
        IProgress<AudioProgress>? progress,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        string full=Path.GetFullPath(destination);
        void Render(int job,string path){
            var mix=Mix(job);
            var borrowed=editors==null?null:VstRack.Effects(mix).Where(editors.ContainsKey).ToDictionary(f=>f,f=>editors[f]);
            int previous=-1;
            string label=Separate?TrackFile(job):Path.GetFileName(full);
            void Report(int pct){
                if(previous==pct)return;
                previous=pct;progress?.Report(new(job+1,Count,label,pct));
            }
            Report(0);
            AudioFileRenderer.Write(mix,path,Options,catalog,borrowed,Report,cancel);
            cancel.ThrowIfCancellationRequested();Report(100);
        }
        if(!Separate){
            Atomic(full,tmp=>{Render(0,tmp);cancel.ThrowIfCancellationRequested();});return;
        }
        if(Directory.Exists(full)||File.Exists(full))throw new IOException("同名のファイルまたはフォルダーがあります。");
        string staging=Path.Combine(Path.GetDirectoryName(full)!,".otoroom-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var written=new List<string>();
        bool published=false;
        try{
            for(int j=0;j<Count;j++){
                cancel.ThrowIfCancellationRequested();
                string file=Path.Combine(staging,TrackFile(j));
                written.Add(file);Render(j,file);
            }
            cancel.ThrowIfCancellationRequested();
            Directory.Move(staging,full);published=true;
        }finally{
            if(!published){
                foreach(string path in written)if(File.Exists(path))File.Delete(path);
                if(Directory.Exists(staging))Directory.Delete(staging,false);
            }
        }
    }
}
