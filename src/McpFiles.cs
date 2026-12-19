using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    static readonly string[] supportedFiles=[".mid",".midi",".wav",".mp3",".ust",".otoroom",".otoloom",".mp4"];
    async Task<object> McpFile(string action,JsonObject args,CancellationToken token)
    {
        string folder=mcpFolder??throw new InvalidOperationException("Choose a work folder in MCP 接続");
        if(action=="list"){
            return new{files=Directory.EnumerateFiles(folder).Where(path=>supportedFiles.Contains(Path.GetExtension(path).ToLowerInvariant())
                &&!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)).Take(2048).Select(Path.GetFileName).ToArray()};
        }
        string name=args.Str("name",null,226);
        Require(name==name.Trim()&&!name.StartsWith('.')&&name.Length>0&&name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&
            !Path.IsPathRooted(name)&&Path.GetFileName(name)==name,"Only a plain filename within the allowed folder is accepted");
        string ext=Path.GetExtension(name).ToLowerInvariant();
        var path=Path.GetFullPath(name,folder);
        Require(string.Equals(Path.GetDirectoryName(path),Path.TrimEndingDirectorySeparator(folder),StringComparison.OrdinalIgnoreCase),"Invalid folder");
        if(action is "import" or "open" or "ust"){
            Require(File.Exists(path)&&!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint),"File missing or linked");
            if(action=="import"){
                Require(ext is ".mid" or ".midi" or ".wav" or ".mp3","Unsupported material");
                int count=await ImportMaterials([path]);Require(count>0,"Already imported or unreadable");return new{ok=true,material=Song.Materials.Count-1};
            }
            if(action=="ust"){
                Require(ext==".ust","Expected .ust");
                var singer=ImportSinger;
                var m=Ust.Load(path,singer,out int bpm,out var time);
                int at=PositionTick;
                var clock=args.Flag("useTempo")&&(bpm>0||time.Changes.Length>0)?
                    time.Overlay(Song,bpm>0?bpm:Song.TempoAt(at),at,m.Span,false):null;
                long stamp=revision;
                await KeepOriginal(path,token);
                Require(revision==stamp&&!Recorder.Active,"The song has changed");
                AddPartWithMap(m,at,clock);
                return new{ok=true,item=Current.ActiveItem,sourceTempo=bpm,tempoChanges=time.Changes.Length};
            }
            Require(ext is ".otoroom" or ".otoloom","Expected an OtoRoom project");
            Require(!Recorder.Pending,"Finish or discard the current recording first");
            Require(FlushVst(),CaptureIssue);Require(saved==revision,"Save the current song first");
            var song=await Task.Run(()=>Song.Load(path,token),token);
            Require(saved==revision&&!Recorder.Pending&&folder==mcpFolder&&mcpEdit&&!token.IsCancellationRequested,"The project or access changed");
            Reset(song,Path.GetFileNameWithoutExtension(path),ext==".otoroom"&&!song.IsBackup?path:null,song.IsBackup?null:song.LoadedFrom);
            RememberProject();return new{ok=true,title};
        }
        Require(action switch{"save"=>ext==".otoroom","midi" or "vocalMidi"=>ext is ".mid" or ".midi","saveUst"=>ext==".ust","wav"=>ext==".wav","mp3"=>ext==".mp3","mp4"=>ext==".mp4",_=>false},
            "The filename extension must match the requested export format");
        Require(!File.Exists(path)&&!Directory.Exists(path),"Choose a new filename");
        if(action=="vocalMidi")Require(ClipSelection==null&&Item.Notes.Count>0,"Select a music item with notes first");
        Require(FlushVst(),CaptureIssue);long before=revision;
        string tmp=Path.Combine(folder,".otoroom-"+Guid.NewGuid().ToString("N")+ext);
        try{
            if(action=="mp4"){
                var tracks=args["tracks"]?.AsArray().Select(t=>t!.GetValue<int>()).ToArray();
                var film=new FilmSettings(args.Id("scene",FilmSettings.Scenes.Length,0),args.Id("aspect",FilmSettings.Shapes.Length,0),
                    args.Int("size",Prefs.VideoWidth),args.Int("fps",Prefs.VideoRate),Song.Visuals,args.Flag("onlyCurrent",tracks==null&&View.Single));
                var options=new AudioExportOptions(Output:tracks==null?TrackOutput.Mix:TrackOutput.Selected,Tracks:tracks,
                    RespectMix:args.Flag("respectMix"),Start:args.Int("start",0),End:args.Int("end",Song.Duration),
                    TailMs:args.Int("tailMs",2000),UseMastering:args.Flag("mastering",true));
                await WriteFilm(tmp,film,options,token);
            }
            else if(action is "wav" or "mp3"){
                bool mp3=action=="mp3";
                Require(!args.ContainsKey(mp3?"bitDepth":"bitRate"),"Choose bitDepth for WAV or bitRate for MP3");
                var tracks=args["tracks"]?.AsArray().Select(t=>t!.GetValue<int>()).ToArray();
                int ch=args.Int("channels",2,1,2);
                var format=mp3?AudioEncoding.Mp3:args.Int("bitDepth",16) switch{
                    16=>AudioEncoding.Wave16,24=>AudioEncoding.Wave24,32=>AudioEncoding.WaveFloat,
                    _=>throw new ArgumentException("Expected bitDepth 16, 24 or 32")
                };
                var options=new AudioExportOptions(format,args.Int("rate",44100),ch,args.Int("bitRate",ch==1?128:192),
                    tracks==null?TrackOutput.Mix:TrackOutput.Selected,tracks,args.Flag("respectMix"),
                    args.Int("start",0),args.Int("end",Song.Duration),args.Int("tailMs",2000),args.Flag("normalize"),args.Flag("mastering",true));
                await WriteAudio(tmp,options,token);
            }
            else{
                var song=Song.Copy();var part=Item.Copy();
                using var cancel=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);
                cancelBtn.Visibility=Visibility.Visible;
                try{
                    await Task.Run(()=>{
                        switch(action){
                            case "save":song.Save(tmp);break;
                            case "saveUst":Ust.Save(tmp,part,song);break;
                            case "midi":MidiIO.Save(song,tmp);break;
                            case "vocalMidi":VocaloidMidi.Save(tmp,song,part.Notes);break;
                        }
                    },cancel.Token);
                    cancel.Token.ThrowIfCancellationRequested();
                }finally{rendering=null;cancelBtn.Visibility=Visibility.Collapsed;}
            }
            token.ThrowIfCancellationRequested();
            Require(mcpFolder==folder&&mcpEdit,"File access changed");
            File.Move(tmp,path,false);
            if(action=="save"&&revision==before&&Work==null){file=path;title=Path.GetFileNameWithoutExtension(path);saved=revision;UpdateFolderButton();UpdateTitle();RememberProject();}
            return new{ok=true,name,bytes=new FileInfo(path).Length};
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
