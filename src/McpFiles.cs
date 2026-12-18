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
                var m=Ust.Load(path,singer,out int bpm);
                await KeepOriginal(path,token);AddPart(m,PositionTick);
                return new{ok=true,item=Current.ActiveItem,sourceTempo=bpm};
            }
            Require(ext is ".otoroom" or ".otoloom","Expected an OtoRoom project");
            Require(FlushVst(),CaptureIssue);Require(saved==revision,"Save the current song first");
            var song=await Task.Run(()=>Song.Load(path,token),token);
            Require(saved==revision&&folder==mcpFolder&&mcpEdit&&!token.IsCancellationRequested,"The project or access changed");
            Reset(song,Path.GetFileNameWithoutExtension(path),ext==".otoroom"&&!song.IsBackup?path:null,song.IsBackup?null:song.LoadedFrom);
            RememberProject();return new{ok=true,title};
        }
        Require(action switch{"save"=>ext==".otoroom","midi" or "vocalMidi"=>ext is ".mid" or ".midi","saveUst"=>ext==".ust","wav"=>ext==".wav","mp4"=>ext==".mp4",_=>false},
            "The filename extension must match the requested export format");
        Require(!File.Exists(path)&&!Directory.Exists(path),"Choose a new filename");
        if(action=="vocalMidi")Require(ClipSelection==null&&Item.Notes.Count>0,"Select a music item with notes first");
        Require(FlushVst(),CaptureIssue);long before=revision;
        string tmp=Path.Combine(folder,".otoroom-"+Guid.NewGuid().ToString("N")+ext);
        try{
            if(action=="mp4")await WriteMovie(tmp,token);
            else{
                var song=Song.Copy();var catalog=Audio.Plugins.Catalog.Copy();var part=Item.Copy();
                using var cancel=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);
                cancelBtn.Visibility=Visibility.Visible;
                try{
                    if(action=="wav")await RenderWithEditors(song,editors=>Task.Run(()=>Synth.ExportWave(song,tmp,null,cancel.Token,catalog,editors)));
                    else await Task.Run(()=>{
                        switch(action){
                            case "save":song.Save(tmp);break;
                            case "saveUst":Ust.Save(tmp,part,song.Bpm);break;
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
