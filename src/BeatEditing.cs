namespace OtoRoom;

public sealed partial class Synth
{
    internal const int BeatPreview=-8;
    internal int BeatPosition(int ticks)
    {
        lock(gate)return preview!=null&&previewSound==BeatPreview?(int)((long)previewTime*ticks/previewFrames):-1;
    }
    internal void ListenBeat(BeatSequence sequence,int kit,int bpm,bool live,bool update=false)
    {
        if(sequence.Count==0){if(PreviewSound==BeatPreview)StopPreview();return;}
        if(!Instruments.All[kit].Kit)throw new ArgumentException("ドラムを選んでください。");
        var t=new Track{Sound=kit,Notes=sequence.Notes(1),Volume=85};
        t.Item.BeatGrid=new(sequence.Step,sequence.Swing);
        int Clock(int tick)=>PreviewFrames(tick,bpm);
        var next=new Channel(64,t,Clock,_=>[],t.Item);
        if(live)Device();
        lock(gate){
            bool keep=update&&preview!=null&&previewSound==BeatPreview&&previewFrames==Clock(sequence.Bar);
            if(keep)next.TakeOver(preview!,previewTime);
            else previewTime=0;
            preview=next;previewSound=BeatPreview;previewFrames=Clock(sequence.Bar);
            designTarget=null;
        }
    }
}

internal enum BeatDestination { Current,NewTrack,Replace }

public partial class Studio
{
    internal BeatEditor BeatTool {get;private set;}=null!;
    void BuildBeat()
    {
        BeatTool=new(this,testing);
        Workspace.AddPanel("beat","ビート","\uE80A",BeatTool,Row());
    }
    internal bool PlaceBeat(BeatSequence pattern,int kit,int start,int bars,string name,BeatDestination output,bool advance)
    {
        if(!Enum.IsDefined(output)||kit<0||kit>=Sounds.Length||!Instruments.All[kit].Kit||pattern.Bar!=Bar||
           pattern.Numerator!=Song.Numerator||pattern.Count==0||bars is <1 or >32||name.Length>128||loading!=null||rendering!=null)
            return false;
        if(output==BeatDestination.NewTrack&&Song.Tracks.Count>=64){Status("トラックは 64 本までです。");return false;}
        if(output==BeatDestination.Replace){
            if(ClipSelection!=null||!Item.Drums){Status("更新するドラムアイテムを選択してください。");return false;}
            start=Item.From;
        }
        if(start<0||start>Limit-Bar*bars){Status("512 小節を超えます。配置位置か繰り返し回数を変更してください。");return false;}
        var notes=pattern.Notes(bars,start);
        if(Audio.PreviewSound==Synth.BeatPreview)Audio.StopPreview();
        Checkpoint();past[^1]=past[^1] with{Selection=SelectionIndices()};
        if(output==BeatDestination.NewTrack){
            Index=Song.Tracks.Count;
            Song.Tracks.Add(new Track{Name=Sounds[kit],Color=Index%Music.Colors.Length});
        }
        if(output!=BeatDestination.Replace)PutPart(Current,new MusicItem());
        ClipSelection=null;ItemFocus=true;Selected.Clear();
        var part=Item;
        part.Sound=kit;part.Tick=start;part.Span=Bar*bars;part.Crop=null;part.Tone=null;
        part.BeatGrid=new(pattern.Step,pattern.Swing);
        if(output!=BeatDestination.Replace||part.Name=="")part.Name=name;
        part.Notes=notes;
        Commit();Roll.Center();Timeline.Reveal();
        if(advance)Seek(start+part.Span);else Timeline.Follow(start);
        Status($"{part.Title}　｜　{Position(start)} から {bars} 小節　{notes.Count} 音　・　ピアノロールで個別に編集できます。");
        return true;
    }
}
