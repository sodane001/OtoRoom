using Microsoft.Win32;
using System.Globalization;
using System.Text;
namespace OtoRoom;

public static class Ust
{
    public static MusicItem Load(string path,VoiceRef voice,out int bpm)=>Load(path,voice,out bpm,out _);
    internal static MusicItem Load(string path,VoiceRef voice,out int bpm,out MaterialTiming map)
    {
        var changes=new SortedDictionary<int,TempoChange>();
        var m=new MusicItem{Singer=voice.Id,SingerName=voice.Name,Name=Path.GetFileNameWithoutExtension(path)};
        m.Name=m.Name[..Math.Min(64,m.Name.Length)];
        long time=0;int tempo=0;
        var data=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        string title="";
        int Num(string key,int value)=>int.TryParse(data.GetValueOrDefault(key),out var n)?n:value;
        int Tick(long value)=>checked((int)((value*Beat+240)/480));
        T? Decode<T>(string name,int limit=512) where T:class
        {
            if(!data.TryGetValue(name,out var value))return null;
            if(value.Length>limit)throw new InvalidDataException("UST の歌唱表現データが大きすぎます。");
            try{return System.Text.Json.JsonSerializer.Deserialize<T>(value);}
            catch(System.Text.Json.JsonException ex){throw new InvalidDataException("UST の歌唱表現を確認してください。",ex);}
        }
        VocalHumanize? Human()
        {
            var h=Decode<VocalHumanize>("OtoRoomHumanize");
            if(h!=null&&!h.Valid())throw new InvalidDataException("UST の揺らぎの範囲を確認してください。");
            return h;
        }
        void Read()
        {
            if((title.Equals("SETTING",StringComparison.OrdinalIgnoreCase)||int.TryParse(title,out _))&&
                double.TryParse(data.GetValueOrDefault("Tempo"),CultureInfo.InvariantCulture,out double t)&&t>=30&&t<=300){
                int change=Tick(time),rate=(int)Math.Round(t);
                if(change==0)tempo=rate;
                else changes[change]=new(change,rate);
                if(changes.Count>TempoClock.MaxChanges)throw new InvalidDataException("UST にテンポ変更が多すぎます。");
            }
            if(title.Equals("SETTING",StringComparison.OrdinalIgnoreCase)){
                if(Enum.TryParse<VoiceStyle>(data.GetValueOrDefault("OtoRoomVoiceStyle"),true,out var style)&&Enum.IsDefined(style))m.VoiceStyle=style;
                m.Humanize=Human();
                int strength=Num("OtoRoomExpression",-1);
                if(strength is >=0 and <=150)m.Expression=strength;
            }
            if(!int.TryParse(title,out _))return;
            long span=Num("Length",480);
            if(span<=0||span>5*Note.MaxSpan||time+span>5*Note.MaxSpan)throw new InvalidDataException("UST のノート長が範囲外です。");
            int at=Tick(time);time+=span;
            string lyric=data.GetValueOrDefault("Lyric","あ");
            if(lyric.Equals("R",StringComparison.OrdinalIgnoreCase))return;
            if(lyric=="-"&&Num("OtoRoomTempoTie",0)==1&&m.Notes.LastOrDefault() is {} prev&&prev.End==at&&
                prev.Pitch==Num("NoteNum",-1)&&prev.Velocity==Num("Intensity",-1)){
                prev.Length+=Math.Max(1,Tick(time)-at);return;
            }
            if(lyric.Length>128)throw new InvalidDataException("UST の歌詞が長すぎます。");
            int vib=0;
            NoteTuning? controls=null;
            if(data.TryGetValue("VBR",out var vbr)){
                var p=vbr.Split(',');
                if(p.Length>=3&&double.TryParse(p[2],CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)){
                    vib=(int)Math.Round(Math.Clamp(v,0,200));
                    if(double.TryParse(p[0],CultureInfo.InvariantCulture,out double percent)&&percent is >=0 and <=100&&
                       double.TryParse(p[1],CultureInfo.InvariantCulture,out double period)&&period is >=83 and <=500)
                        controls=new(){StartPercent=100-(int)Math.Round(percent),RateTenths=Math.Clamp((int)Math.Round(10000/period),20,120),Straight=vib==0};
                }
            }
            if(data.TryGetValue("OtoRoomTuning",out var payload)){
                if(payload.Length>12000)throw new InvalidDataException("UST の調声データが大きすぎます。");
                controls=System.Text.Json.JsonSerializer.Deserialize<NoteTuning>(payload);
                if(controls!=null&&!controls.Valid())throw new InvalidDataException("UST の調声データを確認してください。");
            }
            VocalDelivery? direction=null;
            if(data.TryGetValue("OtoRoomDelivery",out var local)){
                if(local.Length>512)throw new InvalidDataException("UST の歌い方データが大きすぎます。");
                direction=System.Text.Json.JsonSerializer.Deserialize<VocalDelivery>(local);
                if(direction!=null&&!direction.Valid())throw new InvalidDataException("UST の歌い方データを確認してください。");
            }
            var space=Decode<BreathSpace>("OtoRoomBreathSpace");
            if(space!=null&&!space.Valid())throw new InvalidDataException("UST の息継ぎ位置を確認してください。");
            m.Notes.Add(new(){PhraseBreak=Num("OtoRoomBreak",0)==1,BreathCut=space,Emotion=Decode<EmotionCurve>("OtoRoomEmotion",17000),Humanize=Human(),AutoBreath=Num("OtoRoomBreath",0)==1,LongVowel=Num("OtoRoomLongVowel",0)==1,Delivery=direction,Tuning=controls,Tick=at,Length=Math.Max(1,Tick(time)-at),Pitch=Math.Clamp(Num("NoteNum",60),0,127),Lyric=lyric,
                Velocity=Math.Clamp(Num("Intensity",94),1,127),Vibrato=vib,Detune=Math.Clamp(Num("OtoRoomDetune",0),-1200,1200),
                Slide=Math.Clamp(Num("OtoRoomSlide",0),-1200,1200)});
        }
        foreach(var line in Kana.ReadText(path).Split('\n',StringSplitOptions.TrimEntries)){
            if(line.StartsWith("[#")&&line.EndsWith(']')){
                Read();title=line[2..^1];data.Clear();continue;
            }
            var p=line.Split('=',2);if(p.Length==2)data[p[0].Trim()]=p[1].Trim();
        }
        Read();bpm=tempo;m.Span=Tick(time);
        // UST stores tempo per event, without a bar signature. The placeholder
        // 16/2 is only used for validating the absolute supported tick limit.
        map=new(16,2,changes.Values.Where(p=>p.Tick<m.Span).ToArray(),m.Span);
        if(m.Notes.Count==0)throw new InvalidDataException("UST に歌唱ノートがありません。");
        return m;
    }
    public static void Save(string path,MusicItem item,int bpm)=>Save(path,item,bpm,[]);
    public static void Save(string path,MusicItem item,Song song)=>
        Save(path,item,song.TempoAt(item.From),song.Changes.Where(e=>e.Bpm!=null&&e.Tick>item.From&&e.Tick<item.End).ToArray());
    static void Save(string path,MusicItem item,int bpm,TempoChange[] changes)
    {
        if(!item.Vocal||item.Notes.Count==0)throw new InvalidOperationException("歌声アイテムを選択してください。");
        var text=new StringBuilder("[#VERSION]\r\nUST Version1.2\r\n[#SETTING]\r\nTempo="+bpm+".00\r\nTracks=1\r\nMode2=True\r\n");
        text.AppendLine("OtoRoomVoiceStyle="+item.VoiceStyle);
        if(item.Humanize!=null)text.AppendLine("OtoRoomHumanize="+System.Text.Json.JsonSerializer.Serialize(item.Humanize));
        if(item.Expression.HasValue)text.AppendLine("OtoRoomExpression="+item.Expression);
        int index=0,time=item.From,eventAt=0;
        void Write(int len,Note? n=null){
            if(n!=null&&VoiceCurve.Rest(n))n=null;
            int end=time+len;bool tied=false;
            while(time<end){
                int? tempo=null;
                if(eventAt<changes.Length&&changes[eventAt].Tick==time)tempo=changes[eventAt++].Bpm;
                int to=eventAt<changes.Length?Math.Min(changes[eventAt].Tick,end):end;
                Segment(to-time,n,tempo,tied);
                time=to;tied=n!=null;
            }
        }
        void Segment(int len,Note? n,int? segmentTempo,bool tied){
            string lyric=tied?"-":n?.Lyric??(n==null?"R":"あ");
            text.AppendLine($"[#{index++:0000}]").AppendLine("Length="+len*5).AppendLine("Lyric="+lyric.ReplaceLineEndings(" "));
            text.AppendLine("NoteNum="+(n?.Pitch??60)).AppendLine("Intensity="+(n?.Velocity??100));
            if(segmentTempo is int bpmAtNote)text.AppendLine("Tempo="+bpmAtNote+".00");
            if(n==null)return;
            if(tied){text.AppendLine("OtoRoomTempoTie=1");return;}
            if(n.Vibrato!=0){
                int percent=100-(n.Tuning?.StartPercent??35);
                int period=n.Tuning?.RateTenths is {} rate?(int)Math.Round(10000.0/rate):187;
                text.AppendLine($"VBR={percent},{period},{n.Vibrato},15,15,0,0,0");
            }
            if(n.Tuning!=null||n.Vibrato!=0)text.AppendLine("OtoRoomTuning="+System.Text.Json.JsonSerializer.Serialize(n.Tuning));
            if(n.Humanize!=null)text.AppendLine("OtoRoomHumanize="+System.Text.Json.JsonSerializer.Serialize(n.Humanize));
            if(n.Emotion!=null)text.AppendLine("OtoRoomEmotion="+System.Text.Json.JsonSerializer.Serialize(n.Emotion));
            if(n.PhraseBreak)text.AppendLine("OtoRoomBreak=1");
            if(n.BreathCut!=null)text.AppendLine("OtoRoomBreathSpace="+System.Text.Json.JsonSerializer.Serialize(n.BreathCut));
            if(n.AutoBreath)text.AppendLine("OtoRoomBreath=1");
            if(n.LongVowel)text.AppendLine("OtoRoomLongVowel=1");
            if(n.Delivery!=null)text.AppendLine("OtoRoomDelivery="+System.Text.Json.JsonSerializer.Serialize(n.Delivery));
            if(n.Detune!=0)text.AppendLine("OtoRoomDetune="+n.Detune);
            if(n.Slide!=0)text.AppendLine("OtoRoomSlide="+n.Slide);
        }
        foreach(var n in item.Notes.OrderBy(n=>n.Tick)){
            if(n.Tick<time)throw new InvalidOperationException("UST は単旋律です。重なったノートを別の歌声アイテムに分けてください。");
            if(n.Tick>time)Write(n.Tick-time);Write(n.Length,n);
        }
        if(item.End>time)Write(item.End-time);
        text.AppendLine("[#TRACKEND]");
        var encoding=(Encoding)Kana.Japanese.Clone();encoding.EncoderFallback=EncoderFallback.ExceptionFallback;
        Atomic(path,p=>File.WriteAllText(p,text.ToString(),encoding));
    }
}
public partial class Studio
{
    void ImportUst()=>ImportUst(false);
    void ImportUst(bool useTempo)
    {
        var dlg=new OpenFileDialog{Title="歌詞とメロディを読み込む",Filter="UTAU シーケンス|*.ust"};
        if(dlg.ShowDialog(this)!=true)return;
        LoadUst(dlg.FileName,useTempo);
    }
    async void LoadUst(string file,bool useTempo=false)
    {
        if(loading!=null||rendering!=null||Recorder.Active)return;
        try{
            var r=ImportSinger;
            int at=Song.GridAt(PositionTick,GridTicks);
            using var cts=loading=new();
            Busy(true);Status("歌声を準備中　"+Path.GetFileName(file));
            var (m,bpm,clock)=await Task.Run(()=>{
                var part=Ust.Load(file,r,out int tempo,out var time);
                var map=useTempo&&(tempo>0||time.Changes.Length>0)?time.Overlay(Song,tempo>0?tempo:Song.TempoAt(at),at,part.Span,false):null;
                if(at+part.End-part.From>Limit)throw new InvalidDataException("配置できる範囲を超えています。");
                part.ProjectVoice=Work?.Local(r.Id);part.Move(at);_ = new VocalLine(part,(map??Song).Frame,cts.Token);
                return (part,tempo,map);
            },cts.Token);
            await KeepOriginal(file,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            AddPartWithMap(m,at,clock);Workspace.Activate("utau");
            if(clock!=null)Status("歌声とテンポ変化を取り込みました。拍子は現在の曲の設定を使います。");
            else if(bpm!=0&&bpm!=Song.TempoAt(at))Status($"UST　{bpm} BPM　｜　プロジェクトのテンポ {Song.TempoAt(at)} BPM に合わせました。");
            if(Audio.VoiceWarning is {} warning)Status(warning);
        }catch(OperationCanceledException){Status("UST の読み込みを中止しました。");}
        catch(Exception ex){Error(ex);}
        finally{loading=null;Busy(false);}
    }
    void ExportUst()
    {
        var dlg=new SaveFileDialog{FileName=ItemLabel,Filter="UTAU シーケンス|*.ust",DefaultExt=".ust"};
        if(!SetExportDirectory(dlg)||dlg.ShowDialog(this)!=true)return;
        try{Ust.Save(dlg.FileName,Item,Song);Status("UST を保存しました　"+dlg.FileName);}
        catch(Exception ex){Error(ex);}
    }
}
