using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    static readonly string[] supportedFiles=[".mid",".midi",".wav",".mp3",".ust",".mp4",".lrc",".srt",".vtt",".txt"];
    async Task<object> McpFile(AiAccess access,string action,JsonObject args,CancellationToken token)
    {
        var area=access.Area??throw new InvalidOperationException("AI連携で現在のプロジェクト内の作業領域を指定してください。");
        using var pinned=area.Pin();
        string folder=area.Folder;
        if(action=="list"){
            return new{files=Directory.EnumerateFiles(folder).Select(p=>Path.GetFileName(p))
                .Where(n=>supportedFiles.Contains(Path.GetExtension(n).ToLowerInvariant())&&area.Readable(n)).Take(2048).ToArray()};
        }
        if(action=="saveCurrent"){
            Require(!args.ContainsKey("name")&&area.ProjectRoot&&Work!=null&&file==Work.FilePath,
                "To save the open project, authorize its root folder and omit name.");
            Require(FlushVst(),CaptureIssue);
            var work=Work!;
            var snapshot=Song.Copy();long stamp=revision;
            using var cts=loading=CancellationTokenSource.CreateLinkedTokenSource(token);
            Busy(true);
            try{
                await Task.Run(()=>work.Write(snapshot,token:cts.Token),cts.Token);
                access.Check();
                work.Bind(Song);backupRevision=saved=stamp;UpdateTitle();
                return new{ok=true,revision=stamp};
            }finally{loading=null;Busy(false);}
        }
        string name=args.Str("name",null,226);
        string ext=Path.GetExtension(name).ToLowerInvariant();
        var path=area.FilePath(name);
        if(action is "import" or "ust"){
            using var input=area.HoldInput(name);
            if(action=="import"){
                Require(ext is ".mid" or ".midi" or ".wav" or ".mp3","Unsupported material");
                int count=await ImportMaterials([path],token,area.ProjectRoot);Require(count>0,"Already imported or unreadable");return new{ok=true,material=Song.Materials.Count-1};
            }
            Require(ext==".ust","Expected .ust");
            var m=Ust.Load(path,ImportSinger,out int bpm,out var time);
            int at=PositionTick;
            var clock=args.Flag("useTempo")&&(bpm>0||time.Changes.Length>0)?
                time.Overlay(Song,bpm>0?bpm:Song.TempoAt(at),at,m.Span,false):null;
            long stamp=revision;
            if(area.ProjectRoot)await KeepOriginal(path,token);
            token.ThrowIfCancellationRequested();access.Check();
            Require(revision==stamp&&!Recorder.Active,"The song has changed");
            AddPartWithMap(m,at,clock);
            return new{ok=true,item=Current.ActiveItem,sourceTempo=bpm,tempoChanges=time.Changes.Length};
        }
        Require(action switch{"save"=>ext==".otoroom","midi" or "vocalMidi"=>ext is ".mid" or ".midi","saveUst"=>ext==".ust","wav"=>ext==".wav","mp3"=>ext==".mp3","mp4"=>ext==".mp4",
            "lyrics"=>ext is ".txt" or ".lrc" or ".srt" or ".vtt","memo"=>ext==".txt",_=>false},
            "The filename extension must match the requested export format");
        Require(!File.Exists(path)&&!Directory.Exists(path),"Choose a new filename");
        if(action=="vocalMidi")Require(ClipSelection==null&&Item.Notes.Count>0,"Select a music item with notes first");
        Require(FlushVst(),CaptureIssue);
        string tmp=Path.Combine(folder,".otoroom-"+Guid.NewGuid().ToString("N")+ext);
        try{
            if(action is "lyrics" or "memo"){
                var words=Song.Visuals?.Lyrics??new FilmLyrics();
                if(args.ContainsKey("track"))words=words.Choose(Song,args.Id("track",Song.Tracks.Count));
                if(args.ContainsKey("lyrics"))words=words with{Lines=args.Str("lyrics",null,FilmLyrics.MaxText)};
                LyricFiles.Write(tmp,action=="memo"?null:new FilmScript(Song,words,all:true),Song.LyricMemo);
            }else if(action=="mp4"){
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
            access.Check();
            Require(access.Area==area&&access.Write,"File access changed");
            File.Move(tmp,path,false);
            Status("AI連携で保存しました　"+name);
            return new{ok=true,name,bytes=new FileInfo(path).Length};
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
