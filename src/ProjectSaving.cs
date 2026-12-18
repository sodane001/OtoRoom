using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace OtoRoom;

internal sealed partial class ProjectFolder
{
    // The original audio remains in the .otoroom archive too, so losing a
    // material copy never removes an audio track from a song.
    static string Hash(Stream input,CancellationToken token)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer=new byte[128*1024];
        int n;
        while((n=input.Read(buffer))>0){token.ThrowIfCancellationRequested();hash.AppendData(buffer,0,n);}
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    static bool SameFile(string path,string hash,CancellationToken token)
    {
        if(!File.Exists(path))return false;
        using var stream=File.OpenRead(path);
        return Hash(stream,token)==hash;
    }
    internal void AddOriginal(string path,CancellationToken token=default,string? expected=null)
    {
        using var raw=File.OpenRead(path);
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(raw.Length>(ext is ".vprx" or ".vpr"?512L:256L)*1024*1024)
            throw new InvalidDataException("素材が大きすぎます。");
        string hash=Hash(raw,token);
        if(expected!=null&&hash!=expected)throw new InvalidDataException(Path.GetFileName(path)+" が保存時から変更されています。");
        raw.Position=0;
        AddStream(raw,hash,Path.GetFileNameWithoutExtension(path),ext,token);
    }
    internal void AddAudio(AudioAsset audio,string name,CancellationToken token=default)
    {
        using var stream=audio.OriginalStream();
        AddStream(stream,audio.Key[..64],name,Path.GetExtension(audio.Key),token);
    }
    void AddStream(Stream input,string hash,string name,string ext,CancellationToken token)
    {
        lock(gate){
            _=Kind("item"+ext);
            string key=hash+ext;
            var known=sources.FirstOrDefault(f=>Equal(Path.GetExtension(f.Name),ext)&&f.Hash==hash);
            if(known!=null){
                string path=SourcePath(known.Name);
                if(verified.Contains(key)&&File.Exists(path)&&new FileInfo(path).Length==input.Length||SameFile(path,hash,token)){
                    verified.Add(key);return;
                }
                sources.Remove(known);
            }
            string stem=Stem(name);
            if(stem.EndsWith(ext,StringComparison.OrdinalIgnoreCase))stem=Stem(stem[..^ext.Length]);
            var names=sources.Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for(int i=1;i<=100000;i++){
                token.ThrowIfCancellationRequested();
                string file=stem+(i==1?"":" ("+i+")")+ext;
                if(names.Contains(file))continue;
                string dest=SourcePath(file,true);
                if(Directory.Exists(dest))continue;
                if(File.Exists(dest)){
                    if(!SameFile(dest,hash,token))continue;
                }else{
                    string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{
                        using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                            var buf=new byte[128*1024];int n;
                            while((n=input.Read(buf))>0){token.ThrowIfCancellationRequested();output.Write(buf,0,n);}
                        }
                        token.ThrowIfCancellationRequested();
                        File.Move(tmp,dest,false);
                    }finally{if(File.Exists(tmp))File.Delete(tmp);}
                }
                sources.Add(new(file,hash));verified.Add(key);return;
            }
            throw new IOException("同じ名前の素材が多すぎます。");
        }
    }
    internal void AddVoice(VoiceBank voice,CancellationToken token=default)
    {
        lock(gate){
            if(banks.TryGetValue(voice.Ref.Id,out var old)&&Directory.Exists(old.Bank.Ref.Folder))return;
            banks[voice.Ref.Id]=VoiceStorage.CopyToProject(voice,BankRoot,token);
        }
    }
    internal bool HasRecovery{
        get{
            try{
                var f=BackupFile(Recovery);
                return File.Exists(f)&&File.GetLastWriteTimeUtc(f)>File.GetLastWriteTimeUtc(FilePath);
            }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return false;}
        }
    }
    static readonly JsonSerializerOptions Pretty=new(){WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    void Dependencies(Song song)
    {
        var plugins=VstRack.Effects(song).Select(f=>f.External!).Select(p=>new{p.Format,p.Vendor,p.Name,p.Id}).Distinct().ToArray();
        var voices=banks.Values.Select(p=>new{p.Entry.Name,p.Entry.Id,p.Entry.DirectoryName,p.Entry.Waves});
        var data=new{Id,Project=Path.GetFileName(FilePath),UTAU=voices,Plugins=plugins,Materials=sources.Select(s=>Path.Combine(Media,Kind(s.Name),s.Name))};
        Atomic(Setting("プロジェクト.json"),p=>File.WriteAllText(p,JsonSerializer.Serialize(data,Pretty)));
    }
    (DateTime Modified,long Length) stamp;
    (DateTime,long) Stamp(){
        var f=new FileInfo(FilePath);return f.Exists?(f.LastWriteTimeUtc,f.Length):default;
    }
    internal void Write(Song snapshot,bool recovery=false,CancellationToken token=default,bool initial=false)
    {
        lock(gate){
            token.ThrowIfCancellationRequested();
            NoLink(FilePath);
            if(!initial&&Stamp()!=stamp)
                throw new IOException("編集中にプロジェクトファイルが変更または移動されました。「名前を付けて保存」で編集内容を別の場所に保存してください。");
            foreach(var group in snapshot.AllClips.GroupBy(c=>c.AssetKey)){
                var clip=group.First();AddAudio(clip.Source,clip.Name,token);
            }
            var missing=new List<string>();
            foreach(var m in snapshot.Tracks.SelectMany(t=>t.Items).Where(m=>m.Vocal&&m.Singer!=VoiceLibrary.Demo&&m.Singer!=VoiceLibrary.Unassigned.Id).DistinctBy(m=>m.Singer)){
                if(banks.TryGetValue(m.Singer,out var local)&&Directory.Exists(local.Bank.Ref.Folder))continue;
                var v=m.ResolveVoice();
                if(v==null||!Directory.Exists(v.Ref.Folder))v=VoiceLibrary.Get(m.Singer);
                if(v==null||!Directory.Exists(v.Ref.Folder)){missing.Add(m.SingerName);continue;}
                AddVoice(v,token);
            }
            warnings.RemoveAll(s=>s.StartsWith("未保存の音源"));
            if(missing.Count>0)warnings.Add("未保存の音源　"+string.Join("、",missing)+"　｜　再登録すると原音も保存できます。");
            var copy=snapshot.Copy();
            copy.WorkFolder=new(Id,sources.ToArray(),banks.Values.Select(p=>p.Entry).ToArray(),recovery);
            token.ThrowIfCancellationRequested();
            if(recovery){
                copy.Save(BackupFile(Recovery,true));return;
            }
            string tmp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                copy.Save(tmp);
                token.ThrowIfCancellationRequested();
                if(!initial&&Stamp()!=stamp)throw new IOException("ほかのウィンドウで曲が更新されました。別の場所に保存してください。");
                Dependencies(copy);
                if(initial)File.Move(tmp,FilePath,false);
                else{
                    var previous=BackupFile(Previous,true);
                    Atomic(previous,p=>File.Copy(FilePath,p));
                    File.Move(tmp,FilePath,true);
                }
                stamp=Stamp();
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
}
