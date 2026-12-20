using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    async Task<object> McpMaster(string action,JsonObject a,CancellationToken token)
    {
        if(action=="analyze"){
            var r=await AnalyzeMaster(token);
            return new{peakDb=r.Peak,truePeakDb=r.TruePeak,peakTick=Song.Clock.FloorTick(r.PeakFrame),rmsDb=r.Rms,lufs=r.Loudness,rangeLu=r.Range,correlation=r.Correlation,silent=r.Silent};
        }
        var preset=MasterPanel.Presets;
        var start=a.ContainsKey("preset")?preset[a.Id("preset",preset.Length)].Tone:Song.Mastering??new();
        var value=new MasterTone(a.Flag("enabled",start.Enabled),a.Int("highPass",start.HighPass,0,160),a.Int("low",start.Low,-120,120),
            a.Int("mid",start.Mid,-120,120),a.Int("high",start.High,-120,120),a.Int("width",start.Width,0,180),a.Int("bassMono",start.BassMono,0,350),
            a.Int("threshold",start.Threshold,-48,0),a.Int("ratio",start.Ratio,10,100),a.Int("attack",start.Attack,1,100),a.Int("release",start.Release,20,1200),
            a.Int("drive",start.Drive,0,100),a.Int("gain",start.Gain,-180,240),a.Int("ceiling",start.Ceiling,-180,0));
        MasterChange(value);
        return new{ok=true,revision,settings=McpData(value)};
    }

    VisualStyle McpVisuals(JsonObject a)
    {
        var s=Song.Visuals??new();
        string color=a.Str("color",s.Color??"",7);
        string mode=a.Str("captions",s.Lyrics==null?"off":s.Lyrics.Follow?"karaoke":"plain");
        Require(mode is "off" or "plain" or "karaoke","Invalid caption mode");
        FilmLyrics? captions=null;
        if(mode!="off"){
            var words=s.Lyrics??new();
            int index=a.Int("captionTrack",words.Track,-1,Song.Tracks.Count-1);
            if(a.ContainsKey("captionTrack"))words=words.Choose(Song,index);
            captions=words with{Follow=mode=="karaoke",Size=a.Int("captionSize",words.Size,60,155),
                Plate=a.Flag("captionPlate",words.Plate),Lines=a.Str("captionText",words.Lines,FilmLyrics.MaxText)};
        }
        var next=new VisualStyle(a.Id("mode",VisualStyle.Modes.Length,s.Mode),a.Id("palette",VisualStyle.Palettes.Length,s.Palette),
            a.Int("sensitivity",s.Sensitivity,10,300),a.Int("smoothing",s.Smoothing,0,100),a.Int("density",s.Density,12,160),
            a.Flag("glow",s.Glow),a.Flag("particles",s.Particles),a.Flag("showTitle",s.ShowTitle),a.Flag("progress",s.Progress),
            a.Flag("sections",s.Sections),a.Str("title",s.Title,100),a.Str("artist",s.Artist,100),color==""?null:color,captions);
        Require(next.Valid(),"Invalid visualizer options");return next;
    }

    static IEnumerable<PresetEntry> AiPresets(AiArea? area)
    {
        if(area==null)yield break;
        using var pin=area.Pin();
        foreach(string path in Directory.EnumerateFiles(area.Folder,"*"+PresetFiles.Suffix)){
            if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out var id))continue;
            PresetEntry entry;
            try{
                using var input=area.HoldInput(Path.GetFileName(path));
                var p=PresetFiles.Read(path);
                entry=new(id,p.Kind,p.Name,p.Description,p.Moves,File.GetLastWriteTimeUtc(path));
            }catch(Exception e)when(e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException){continue;}
            yield return entry;
        }
    }
    object McpShelf(AiAccess access,string action,JsonObject a)
    {
        var area=access.Area??throw new InvalidOperationException("AI連携でプリセットの保存先を指定してください。");
        using var pin=area.Pin();
        if(action=="save"){
            var kind=McpChoice<PresetKind>(a,"kind","");
            if(kind!=PresetKind.Master)FocusTarget(a,true);
            Require(!a.ContainsKey("id"),"Only new preset files can be created");
            var preset=CapturePreset(kind,a.Str("name",null,80),a.Flag("includeMotion",true));
            Require(!AiPresets(area).Any(p=>p.Kind==kind&&string.Equals(p.Name,preset.Name,StringComparison.OrdinalIgnoreCase)),
                "This name is already taken");
            var id=Guid.NewGuid();
            string path=area.FilePath(id.ToString("N")+PresetFiles.Suffix);
            string temp=path+".tmp";
            try{PresetFiles.Write(temp,preset);File.Move(temp,path,false);}
            finally{if(File.Exists(temp))File.Delete(temp);}
            return new{ok=true,id=id.ToString("N"),name=preset.Name};
        }
        Require(Guid.TryParseExact(a.Str("id"),"N",out var key),"Choose a preset id from the shelf catalog");
        string name=key.ToString("N")+PresetFiles.Suffix;
        using var input=area.HoldInput(name);
        var chosen=PresetFiles.Read(area.FilePath(name));
        if(chosen.Kind!=PresetKind.Master)FocusTarget(a,true);
        Require(RecallPreset(chosen,a.Flag("extra"),a.Flag("resize",true)),"Could not apply preset");
        return new{ok=true,selection=McpSelection(),revision};
    }
}
