using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    int Target(JsonObject a)=>a.Id("track",Song.Tracks.Count,Index);
    void FocusTarget(JsonObject a,bool allowAudio=false)
    {
        int index=Target(a);
        var t=Song.Tracks[index];
        if(a.ContainsKey("clip")){
            Require(allowAudio&&!a.ContainsKey("item"),"Choose one music item or clip");
            var c=t.Clips[a.Id("clip",t.Clips.Count)];
            if(index!=Index)SelectTrack(index);
            if(ClipSelection!=c)SelectAudio(c);
        }else if(!allowAudio||a.ContainsKey("track")||a.ContainsKey("item")){
            int part=a.Id("item",t.Items.Count,t.ActiveItem);
            if(index!=Index||Current.ActiveItem!=part||ClipSelection!=null)SelectPart(index,part,false,false);
        }
    }
    void McpTrack(string op,JsonObject a)
    {
        int index=Target(a);var track=Song.Tracks[index];
        if(op=="select"){SelectTrack(index);return;}
        if(op=="move"){
            int dest=a.Id("to",Song.Tracks.Count);SelectTrack(index);ShiftTrack(dest-index);return;
        }
        if(op=="delete"){Require(Song.Tracks.Count>1,"Keep at least one track");SelectTrack(index);RemoveTrack();return;}
        bool create=op is "add" or "duplicate";
        if(create)Require(Song.Tracks.Count<64,"Track limit reached");
        var t=op=="add"?new Track{Name="トラック "+(Song.Tracks.Count+1),Color=Song.Tracks.Count%Music.Colors.Length}:op=="duplicate"?track.Copy():track;
        string name=a.Str("name",t.Name),tags=a.Str("tags",t.Tags,100),color=a.Str("color",t.Tint);
        int volume=a.Int("volume",t.Volume,0,100),pan=a.Int("pan",t.Pan,-100,100);
        Require(Song.ValidColor(color)&&name.Trim().Length>0,"Invalid color or name");
        Edit(()=>{
            if(create)Song.Tracks.Add(t);
            t.Name=name;t.Tags=tags;t.Volume=volume;t.Pan=pan;t.Mute=a.Flag("mute",t.Mute);t.Solo=a.Flag("solo",t.Solo);
            if(a.ContainsKey("color"))t.CustomColor=color;
            if(create||Index!=index){Index=create?Song.Tracks.Count-1:index;Selected.Clear();ItemFocus=false;ClipSelection=null;}
        });
        Timeline.Reveal();Roll.Center();
    }
    void McpItem(string op,JsonObject a)
    {
        int index=Target(a);
        if(op!="add")FocusTarget(a);
        if(op=="select"){SelectPart(Index,Current.ActiveItem);return;}
        if(op=="delete"){RemovePart();return;}
        int start=a.Int("tick",op=="add"||op=="split"?PositionTick:op=="duplicate"?Item.End:Item.From,0,Limit-1);
        if(op=="split"){
            Require(Item.From<start&&start<Item.End,"Split must fall inside item");Seek(start);SplitPart();return;
        }
        int dest=a.Id("toTrack",Song.Tracks.Count,index);
        if(op is "move" or "duplicate"){
            Require(start+Item.End-Item.From<=Limit,"Out of range");MovePart(dest,start,op=="duplicate");return;
        }
        bool add=op=="add";
        var m=add?new MusicItem{Tick=start,Span=Math.Min(Limit-start,Song.BarSpan(start,Prefs.ItemBars))}:Item;
        int existing=m.End-m.From;
        int length=a.Int("length",existing,0,Limit-start);
        Require(length>0||existing==0,"Length must be positive");
        string name=a.Str("name",m.Name),tags=a.Str("tags",m.Tags,100);
        int sound=a.Id("sound",Sounds.Length,m.Sound),gain=a.Int("gain",m.Gain,0,200),pan=a.Int("pan",m.Pan,-100,100),
            color=a.Int("viewColor",m.ViewColor,-1,StageColors.Length-1);
        string kind=a.Str("type",a.ContainsKey("singer")?"voice":a.ContainsKey("sound")?"instrument":"keep");
        string singer=a.Str("singer",m.Vocal?m.Singer:defaultSinger);
        var voice=singer==VoiceLibrary.Unassigned.Id?VoiceLibrary.Unassigned:Singers.FirstOrDefault(v=>v.Id==singer);
        if(kind=="voice")Require(voice!=null,"Singer is not registered");
        Require(!a.ContainsKey("voiceStyle")&&!a.ContainsKey("expression")&&!a.ContainsKey("voicePressure")||kind=="voice"||kind=="keep"&&m.Vocal,"Select a UTAU voice item");
        Require(Enum.TryParse<VoiceStyle>(a.Str("voiceStyle",m.VoiceStyle.ToString()),true,out var style)&&Enum.IsDefined(style),"Invalid voice style");
        int? expression=a.ContainsKey("expression")?a.Int("expression",100,0,150):m.Expression;
        int boost=a.Int("voicePressure",m.VoicePressure,0,VocalPressure.Maximum);
        void Change(){
            if(m.Span!=length)m.FollowSong=false;
            m.VoiceStyle=style;m.Expression=expression;m.VoicePressure=boost;
            m.Move(start);
            if(!add&&existing!=length&&length>0){m.Resize(start,start+length);Selected.Clear();ItemFocus=true;}
            else if(add||m.Crop==null){m.Tick=start;m.Span=length;}
            m.Name=name;m.Tags=tags;
            m.Gain=gain;m.Pan=pan;m.Mute=a.Flag("mute",m.Mute);m.ViewColor=color;
            if(a.ContainsKey("light"))m.ViewLight=a.Flag("light");
            if(kind=="voice"){
                m.Generator=null;m.Singer=voice!.Id;m.SingerName=voice.Name;
                foreach(var n in m.Notes)n.Lyric??="あ";
            }else if(kind=="instrument"){m.Generator=null;m.Singer=m.SingerName="";if(m.Sound!=sound||m.Tone?.Plugin!=null)m.Tone=null;m.Sound=sound;}
        }
        if(add){Change();AddPart(m,start,index);}
        else{Edit(Change);Roll.Center();}
    }
    void McpAudio(string op,JsonObject a)
    {
        FocusTarget(a,true);
        var clip=ClipSelection??throw new ArgumentException("Select a clip");
        if(op=="select")return;
        if(op=="delete"){DeleteNotes();return;}
        if(op=="preview"){Audio.AuditionClip(clip,!testing);return;}
        int at=a.Int("tick",op=="duplicate"?Song.ClipEnd(clip):op=="split"?PositionTick:clip.Tick,0,Limit-1);
        if(op=="split"){
            Require(at>clip.Tick&&Song.Frame(at)-Song.Frame(clip.Tick)<clip.Frames,"Split must fall inside audio");
            Seek(at);SplitAudio();return;
        }
        int dest=a.Id("toTrack",Song.Tracks.Count,Index);
        var c=op=="duplicate"?clip.Copy():clip;
        int offset=a.Int("in",c.In,0,c.Source.Frames-1),size=a.Int("frames",c.Frames,1,c.Source.Frames-offset);
        Require(Song.Clock.ClipEnd(at,size)<=Limit,"Audio exceeds song limit");
        int gain=a.Int("gain",c.Gain,0,200),pan=a.Int("pan",c.Pan,-100,100),fadeIn=a.Int("fadeIn",c.FadeIn,0,10000),fadeOut=a.Int("fadeOut",c.FadeOut,0,10000);
        int boost=a.Int("voicePressure",c.VoicePressure,0,VocalPressure.Maximum);
        string name=a.Str("name",c.Name),tags=a.Str("tags",c.Tags,100);
        Edit(()=>{
            if(dest!=Index&&clip==c)Current.Clips.Remove(c);
            if(dest!=Index||clip!=c)Song.Tracks[dest].Clips.Add(c);
            Index=dest;ClipSelection=c;c.Tick=at;c.In=offset;c.Frames=size;c.Gain=gain;c.Pan=pan;
            c.VoicePressure=boost;c.Reverse=a.Flag("reverse",c.Reverse);c.Mute=a.Flag("mute",c.Mute);c.Name=name;c.Tags=tags;
            if(a.ContainsKey("fadeIn"))c.SetFade(true,fadeIn);
            if(a.ContainsKey("fadeOut"))c.SetFade(false,fadeOut);
        });
        Timeline.Reveal();
    }
    Note ReadNote(JsonObject a,Note? original=null)
    {
        var n=original?.Copy()??new Note{Length=LengthTicks,Velocity=DefaultVel,Lyric=Item.Vocal?"あ":null};
        int at=a.Int("tick",original==null?-1:n.Tick,0,Limit-1);
        n.Tick=at;n.Pitch=a.Int("pitch",original==null?-1:n.Pitch,0,127);n.Length=a.Int("length",n.Length,1,Limit-at);
        n.Velocity=a.Int("velocity",n.Velocity,1,127);n.Flat=a.Flag("flat",n.Flat);
        if(a.Flag("resetTuning"))n.ClearTuning();
        if(a.Flag("clearDelivery")){n.Delivery=null;n.LongVowel=false;}
        n.PhraseBreak=a.Flag("phraseBreak",n.PhraseBreak);n.LongVowel=a.Flag("longVowel",n.LongVowel);
        if(a.ContainsKey("voiceStyle")||a.ContainsKey("expression")||a.ContainsKey("power")){
            var d=n.Delivery??new();
            if(a.ContainsKey("voiceStyle")){
                var name=a.Str("voiceStyle");
                if(name=="inherit")d=d with{Style=null};
                else{
                    Require(Enum.TryParse<VoiceStyle>(name,true,out var voice)&&Enum.IsDefined(voice),"Invalid note voice style");
                    d=d with{Style=voice};
                }
            }
            if(a.ContainsKey("expression"))d=d with{Strength=a.Int("expression",100,0,150)};
            n.Delivery=d with{Power=a.Int("power",d.Power,20,150)};
        }
        n.Detune=a.Int("detune",n.Detune,-1200,1200);n.Slide=a.Int("slide",n.Slide,-1200,1200);
        n.Vibrato=a.Int("vibrato",n.Vibrato,0,200);if(a.ContainsKey("lyric"))n.Lyric=a.Str("lyric");
        var tune=n.Tune;
        if(a.ContainsKey("vibrato"))tune=tune with{Straight=n.Vibrato==0};
        if(a.ContainsKey("slide"))tune=tune with{NoScoop=n.Slide==0};
        if(a.ContainsKey("fall"))tune=tune with{Fall=a.Int("fall",0,-1200,1200)};
        if(a.ContainsKey("rateTenths"))tune=tune with{RateTenths=a.Int("rateTenths",53,20,120)};
        if(a.ContainsKey("vibratoStart"))tune=tune with{StartPercent=a.Int("vibratoStart",35,0,100)};
        if(a.ContainsKey("attackMs"))tune=tune with{AttackMs=a.Int("attackMs",100,10,500)};
        if(a.ContainsKey("pitchPoints")){
            var path=a["pitchPoints"]?.AsArray()??throw new ArgumentException("pitchPoints is required");
            Require(path.Count<=PitchEnvelope.MaxPoints,"Too many pitch points");
            var points=path.Select(entry=>{
                var pt=entry?.AsObject()??throw new ArgumentException("Expected pitch point");
                return new PitchPoint(pt.Int("at",-1,0,1000),pt.Int("cents",-1201,-1200,1200));
            }).ToArray();
            tune=tune with{Pitch=points.Length==0?null:new PitchEnvelope(points)};
        }
        n.ApplyTuning(tune);
        return n;
    }
    void McpNotes(string op,JsonObject a)
    {
        FocusTarget(a);
        var notes=Item.Notes;
        if(op is "add" or "replace" or "edit"){
            var input=a["notes"]?.AsArray()??throw new ArgumentException("notes is required");
            Require(input.Count<=10000&&(input.Count>0||op=="replace"),"Use 1..10000 notes per request");
            var data=new List<(int index,Note note)>();
            foreach(var entry in input){
                var row=entry?.AsObject()??throw new ArgumentException("Expected a note");
                int i=op=="edit"?row.Id("index",notes.Count):-1;
                data.Add((i,ReadNote(row,i>=0?notes[i]:null)));
            }
            Require(op!="edit"||data.Select(x=>x.index).Distinct().Count()==data.Count,"Repeated note index");
            Edit(()=>{
                if(op=="replace"){notes.Clear();Item.Crop=null;}
                Selected.Clear();ItemFocus=false;
                foreach(var (i,n) in data){if(i<0)notes.Add(n);else notes[i]=n;Selected.Add(n);}
            });
            Roll.Center();VocalRoll.Center();return;
        }
        var list=new HashSet<Note>();
        if(a["indices"] is JsonArray ids){
            foreach(var id in ids){int i=id!.GetValue<int>();Require(i>=0&&i<notes.Count,"Invalid note index");list.Add(notes[i]);}
        }else if(op=="select"||a.ContainsKey("from")||a.ContainsKey("to")){
            int from=a.Int("from",0,0,Limit),until=a.Int("to",Limit,from,Limit);
            list.UnionWith(notes.Where(n=>n.Tick>=from&&n.Tick<until));
        }else list.UnionWith(notes.Where(Selected.Contains));
        if(op=="select"){Selected=list;ItemFocus=false;UpdateSelection();return;}
        Require(list.Count>0,"Select notes or specify indices first");
        int delta=a.Int("delta",0,-Limit,Limit),value=a.Int("value",DefaultVel,1,127);
        if(op=="transpose")Require(list.All(n=>n.Pitch+delta is >=0 and <=127),"Out of MIDI pitch range");
        if(op=="move")Require(list.All(n=>n.Tick+delta>=0&&n.End+delta<=Limit),"Out of project range");
        Selected=list;ItemFocus=false;
        switch(op){
            case "delete":DeleteNotes();break;
            case "transpose":MoveNotes(0,delta);break;
            case "move":MoveNotes(delta,0);break;
            case "quantize":Quantize();break;
            case "humanize":ChangeNotes(n=>n.Velocity=Math.Clamp(n.Velocity+Random.Shared.Next(-8,9),1,127));break;
            case "velocity":ChangeNotes(n=>n.Velocity=value);break;
        }
    }
}
