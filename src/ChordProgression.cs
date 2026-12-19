using static System.Math;
namespace OtoRoom;

internal sealed record ChordBlock(int Start,int End,ChordStep Step,int[] Notes)
{
    internal int Length=>End-Start;
}
internal static class Progressions
{
    internal static readonly (string Name,int[] Degrees)[] Templates=[
        ("王道進行　IV – V – iii – vi",[3,4,2,5]),
        ("カノン進行　8 小節",[0,4,5,2,3,0,3,4]),
        ("ポップス　I – V – vi – IV",[0,4,5,3]),
        ("小室進行　vi – IV – V – I",[5,3,4,0]),
        ("循環進行　I – vi – ii – V",[0,5,1,4]),
        ("ツー・ファイブ・ワン",[1,4,0,0]),
        ("バラード　I – iii – IV – V",[0,2,3,4]),
        ("ロック　I – IV – V – IV",[0,3,4,3]),
        ("下降ベース　8 小節",[0,6,5,4,3,2,1,4]),
        ("五度進行　8 小節",[5,1,4,0,3,6,2,5]),
        ("ブルース　12 小節",[0,0,0,0,3,3,0,0,4,3,0,4])
    ];
    internal static readonly string[] Styles=["白玉コード","ストローク","分散和音","裏拍","刻み","ワルツ"];
    internal static ChordStep[] Template(int index,ScaleGuide guide,bool seventh=false)
    {
        // Non-heptatonic guides still use a seven-degree harmonic backing.
        var key=guide.Steps.Length==7?guide:new ScaleGuide(guide.Root,guide.Minor?1:0);
        return Templates[index].Degrees.Select(d=>ChordStep.From(key.Chord(d,seventh)) with{
            Type=index==10?2:key.Chord(d,seventh).Type
        }).ToArray();
    }
    internal static int[] Voicing(ChordStep chord,int[] previous,bool smooth,int? ceiling=null)
    {
        int[] plain=chord.Chord.Keys();
        if(!smooth||plain.Length==0)return plain;
        // Keep explicit slash basses. Try the remaining inversions in adjacent
        // octaves and minimize the path travelled by each sorted voice.
        double best=double.MaxValue;int[] chosen=plain;
        double center=Min(ceiling-6??110,12*(chord.Octave+1)+10);
        for(int i=0;i<plain.Length;i++){
            if(chord.Inversion!=0&&chord.Inversion!=i)continue;
            for(int o=Max(0,chord.Octave-2);o<=Min(7,chord.Octave+1);o++){
                var v=(chord.Chord with{Octave=o,Inversion=i}).Keys();
                if(v.Length==0)continue;
                double score=Abs(v.Average()-center)*.7+(i==chord.Inversion?0:.75);
                score+=Max(0,v[^1]-(ceiling??105))*2+Max(0,38-v[0])*6;
                if(previous.Length>0){
                    double movement=0;
                    for(int k=0;k<v.Length;k++){
                        int p=previous[(int)Round((double)k*(previous.Length-1)/Max(1,v.Length-1))];
                        movement+=Abs(v[k]-p)+.15*Max(0,Abs(v[k]-p)-4)*Max(0,Abs(v[k]-p)-4);
                    }
                    score+=movement*3/v.Length;
                }
                if(score<best){best=score;chosen=v;}
            }
        }
        return chosen;
    }
    internal static List<ChordBlock> Layout(Song song,IEnumerable<ChordStep> steps,int at,bool smooth,int? end=null,int? ceiling=null)
    {
        List<ChordBlock> blocks=[];int[] previous=[];
        foreach(var step in steps){
            if(at>=(end??song.Limit)||!step.Valid())break;
            int next=step.End(song.Clock,at);
            if(end!=null)next=Min(next,end.Value);
            if(next>song.Limit)break;
            var notes=Voicing(step,previous,smooth,ceiling);
            blocks.Add(new(at,next,step,notes));at=next;previous=notes;
        }
        return blocks;
    }
    internal static List<Note> Play(Song song,IEnumerable<ChordBlock> blocks,int style,int velocity=84,int gate=92)
    {
        var result=new List<Note>();
        foreach(var chord in blocks){
            int[] keys=chord.Notes;
            void Strike(int time,int next,int pitch,int intensity,int release){
                int span=Clamp(next-time,1,chord.End-time);
                result.Add(new Note{Pitch=pitch,Tick=time,Length=Clamp((int)Round(span*release*.01),1,span),Velocity=Clamp(intensity,1,127)});
            }
            int roll=Min(4,Max(0,(chord.Length-1)/Max(1,keys.Length*5)));
            if(style is 0 or 1){
                for(int i=0;i<keys.Length;i++)
                    Strike(chord.Start+(style==1?roll*i:0),chord.End,keys[i],velocity-(i>0?6:0),gate);
                continue;
            }
            int at=chord.Start,hit=0;
            while(at<chord.End){
                var measure=song.MeasureAt(at);int beat=measure.Pulse;
                bool compound=measure.Denominator==8&&measure.Numerator>=6&&measure.Numerator%3==0;
                if(compound)beat*=3;
                int step=style==5?beat:compound?beat/3:beat/2;
                int next=Min(Min(measure.End,chord.End),at+Max(1,step));
                int slot=hit%Max(2,2*(keys.Length-1));
                if(style==2){
                    int pos=slot>=keys.Length?2*(keys.Length-1)-slot:slot;
                    Strike(at,next,keys[pos],velocity-(hit%4)*4,gate);
                }else if(style==5){
                    if(hit%3==0)Strike(at,next,keys[0],velocity,gate);
                    else for(int i=1;i<keys.Length;i++)Strike(at,next,keys[i],velocity-10,Min(85,gate));
                }else if(style==4||(hit&1)==1||hit==0&&next==chord.End){
                    for(int i=0;i<keys.Length;i++)Strike(at,next,keys[i],velocity-((hit&1)*7)-i*2,Min(gate,75));
                }
                at=next;hit++;
            }
        }
        return result;
    }
}

public sealed partial class Synth
{
    internal const int BandPreview=-9;
    sealed partial class Channel
    {
        internal Channel(IEnumerable<Track> band,TempoClock clock,int first,int end)
        {
            Index=64;left=right=.70710678f;volume=.8f;clips=[];effects=[];
            int origin=clock.Frame(first);
            var list=new List<Voice>();
            foreach(var t in band)foreach(var m in t.Items){
                var patch=DesignedPatch.For(m);
                foreach(var n in m.Notes.Where(n=>n.Tick>=first&&n.Tick<end)){
                    var v=Make(m.Sound,n,clock.Frame(n.Tick)-origin,clock.Frame(n.End)-clock.Frame(n.Tick),patch,clock);
                    list.Add(v with{Velocity=v.Velocity*t.Volume/80});
                }
            }
            events=list.OrderBy(e=>e.Start).ToArray();
        }
    }
    internal void ListenBand(Song song,IEnumerable<Track> tracks,int start,int end,bool live)
    {
        if(Capturing)return;
        if(PreviewSound==BandPreview){StopPreview();return;}
        int stop=Min(end,song.Clock.AtOrAfter(song.Frame(start)+Rate*45d));
        var next=new Channel(tracks,song.Clock,start,stop);
        if(live)Device();
        lock(gate){
            preview=next;designTarget=null;previewTime=0;
            previewFrames=Min(Rate*45,song.FrameSpan(start,stop)+Rate/2);previewSound=BandPreview;
        }
    }
}

public partial class Studio
{
    internal ProgressionPanel ProgressionTool {get;private set;}=null!;
    void BuildProgression()
    {
        ProgressionTool=new(this);
        Workspace.AddTool("progression","コード進行","\uE8F1",ProgressionTool);
        ModelChanged+=ProgressionTool.Sync;
        PositionChanged+=ProgressionTool.UpdatePosition;
    }
    internal bool PlaceProgression(int first,bool leading,int style,bool newTrack,int velocity,int gate)
    {
        var steps=Song.Progression??[];
        var blocks=Progressions.Layout(Song,steps,first,leading);
        if(blocks.Count==0||blocks.Count!=steps.Length){Status("コード進行と配置できる曲の長さを確認してください。");return false;}
        var notes=Progressions.Play(Song,blocks,style,velocity,gate);
        int span=blocks[^1].End-first;
        if(newTrack){
            var p=new MusicItem{Tick=first,Span=span,Sound=MelodyItem?Item.Sound:0,Tone=MelodyItem?Item.Tone:null,Name="コード進行",Notes=notes};
            if(!PlaceTracks([new Track{Name="コード進行",Volume=62,Items=[p]}]))return false;
        }else{
            foreach(var n in notes)n.Tick-=first;
            if(!InsertHarmony(notes,first,span,"コード進行",false,true))return false;
        }
        Timeline.Follow(first);Roll.Follow(first);Status($"コード進行を配置しました　｜　{steps.Length} コード　・　{notes.Count} 音");
        return true;
    }
    internal bool PlaceTracks(IReadOnlyList<Track> add)
    {
        if(add.Count==0||add.Count+Song.Tracks.Count>64){Status("トラックは 64 本までです。追加するパートを減らしてください。");return false;}
        if(add.Any(t=>t.Items.Count==0||t.Items.Any(m=>!m.Valid(Song.Limit)))){Status("生成した音域・長さが配置可能な範囲を超えました。");return false;}
        Checkpoint();Index=Song.Tracks.Count;ClipSelection=null;Selected.Clear();ItemFocus=true;
        foreach(var t in add){
            t.Color=Song.Tracks.Count%Music.Colors.Length;
            Song.Tracks.Add(t);
        }
        Commit();Timeline.Reveal();Timeline.Follow(Item.From);Roll.Follow(Item.From);Roll.Center();return true;
    }
    internal void HearBand(IReadOnlyList<Track> tracks,int start,int end)
    {
        if(Recorder?.Active==true){Status("録音を終了してから試聴してください。");return;}
        if(tracks.Count==0||start>=end||end>Song.Limit)return;
        try{
            Audio.ListenBand(Song,tracks,start,end,!testing);
            Status(Audio.PreviewSound==Synth.BandPreview?"試聴中　｜　最大 45 秒　・　もう一度押すと停止します。":"試聴を停止しました。");
        }catch(Exception ex){Status("試聴できません　"+ex.Message);}
    }
}
