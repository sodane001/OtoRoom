using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

// Cropped events stay out of the playback, score, MIDI and piano-roll lists.
// Coordinates of completely hidden notes are relative to the item start so
// that the item can still be moved to the beginning of the song.
public sealed record NoteCrop(int Before,int After,int Visible);
public sealed record ItemCrop(int First,int Last,List<Note> Hidden);
public sealed partial class Note
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public NoteCrop? Crop {get;set;}
    internal const int MaxSpan=MaxBars*Whole*8;
    internal bool ValidFields()=>Pitch is >=0 and <=127&&Length is >0 and <=MaxSpan&&Velocity is >=1 and <=127&&
        Detune is >=-1200 and <=1200&&Vibrato is >=0 and <=200&&Slide is >=-1200 and <=1200&&
        (BreathCut?.Valid()??true)&&(Humanize?.Valid()??true)&&(Delivery?.Valid()??true)&&(Tuning?.Valid()??true)&&(Vocaloid?.Valid??true)&&Lyric is null or {Length:<=128}&&
        (Crop==null||Crop.Before is >=0 and <=MaxSpan&&Crop.After is >=0 and <=MaxSpan&&
         Crop.Visible is >0 and <=MaxSpan&&Crop.Before+Crop.Visible+Crop.After<=MaxSpan);
}

public sealed partial class MusicItem
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ItemCrop? Crop {get;set;}
    internal bool ValidCrop()=>Crop==null||
        Crop.First is >=-Note.MaxSpan and <=0&&Crop.Last is >0 and <=Note.MaxSpan&&
        Crop.Hidden!=null&&Crop.Hidden.All(n=>n!=null&&n.Crop==null&&n.ValidFields()&&n.Tick>=Crop.First&&n.Tick<Crop.Last&&n.End<=Crop.Last);
    internal void ClearCrop()
    {
        Crop=null;
        foreach(var note in Notes)note.Crop=null;
    }
    internal void Resize(int from,int to,bool keepLeft=true,bool keepRight=true)
    {
        if(from<0||to<=from||to>Note.MaxSpan)throw new ArgumentOutOfRangeException(nameof(to));
        int oldStart=From,oldEnd=End;
        int first=Min(from,Min(oldStart,Tick+(Crop?.First??0)));
        int last=Max(to,Max(oldEnd,Tick+(Crop?.Last??Span)));
        if(Crop==null&&Span==0)first=Min(from,oldStart);
        // A split keeps the recoverable material outside the original
        // item, but the new seam belongs to exactly one half on each side.
        if(!keepLeft)first=from;
        if(!keepRight)last=to;
        var visible=new List<Note>(Notes.Count);
        var hidden=new List<Note>();
        void Slice(Note n,int offset){
            int begin=n.Tick+offset,end=n.End+offset;
            if(Crop!=null&&n.Crop is {} saved&&saved.Visible==n.Length){
                // An explicit manual change to an edge takes precedence.
                if(begin==Tick)begin-=saved.Before;
                if(end==Tick+Span)end+=saved.After;
            }
            n.Crop=null;
            if(!keepLeft)begin=Max(begin,from);
            if(!keepRight)end=Min(end,to);
            if(begin>=end)return;
            if(end<=from||begin>=to){
                n.Tick=begin-from;n.Length=end-begin;hidden.Add(n);return;
            }
            n.Tick=Max(from,begin);n.Length=Min(to,end)-n.Tick;
            if(begin<n.Tick||end>to)n.Crop=new(n.Tick-begin,end-n.End,n.Length);
            visible.Add(n);
        }
        foreach(var n in Notes)Slice(n,0);
        int kept=visible.Count;
        if(Crop!=null)foreach(var n in Crop.Hidden)Slice(n,Tick);
        bool restored=visible.Count>kept;
        // Keep note identities for the inspector. Only re-order on actual restoration.
        Notes=restored?visible.OrderBy(n=>n.Tick).ToList():visible;
        Crop=first<from||last>to?new(first-from,last-from,hidden):null;
        TrimMotion(oldStart-from);
        FollowSong=false;Tick=from;Span=to-from;
    }
}

public partial class Studio
{
    internal bool ResizeItem(MusicItem part,int from,int to)
    {
        if(part!=Item||ClipSelection!=null||from<0||to<=from||to>Limit||from==part.From&&to==part.End)return false;
        Checkpoint();
        past[^1]=past[^1] with{Selection=SelectionIndices()};
        part.Resize(from,to);Selected.Clear();ItemFocus=true;
        Commit();
        string hint=part.Crop==null?"":"　・　端を広げると範囲外の音符を戻せます";
        Status($"{part.Title}　｜　長さ {part.Span} tick　（{Song.BarCount(part.From,part.End):0.##} 小節）"+hint);
        return true;
    }
    internal void RestoreItemEdges()
    {
        if(ClipSelection!=null||Item.Crop is not {} crop)return;
        int from=Max(0,Min(Item.From,Item.Tick+crop.First));
        int to=Min(Limit,Max(Item.End,Item.Tick+crop.Last));
        ResizeItem(Item,from,to);
        if(Item.Crop!=null)Status("曲の範囲に収まる分だけ戻しました。アイテムを移動すると残りの音符も戻せます。");
    }
    internal int MaxAudioFrames(AudioClip clip)=>
        Min(clip.AvailableLength,Song.FrameSpan(clip.Tick,Limit));
    internal bool SetAudioLength(AudioClip clip,int frames)
    {
        if(clip!=ClipSelection||frames<1||frames>MaxAudioFrames(clip)||frames==clip.Frames)return false;
        Edit(()=>clip.SetLength(frames));
        Status($"音声アイテム　｜　{clip.Seconds:0.000} 秒　・　{clip.Frames:N0} フレーム");
        return true;
    }
    internal void SetItemLength()
    {
        var clip=ClipSelection;var target=Item;
        int start=clip?.Tick??target.From;
        int maximum=clip!=null?MaxAudioFrames(clip):Limit-start;
        if(maximum<=0){Status("開始位置を曲の範囲内に移動してください。");return;}
        var edit=new LengthEditor(Song,start,clip?.Frames??Max(1,target.End-start),maximum,PositionTick,clip!=null,clip?.Name??target.Title);
        var dialog=Dialog(clip==null?"アイテムの長さ":"音声アイテムの長さ",edit,510);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        ok.IsEnabled=edit.CanApply;edit.Changed=enabled=>ok.IsEnabled=enabled;
        dialog.Loaded+=(_,_)=>edit.FocusFirst();
        if(dialog.ShowDialog()!=true||!edit.CanApply)return;
        if(clip!=null)SetAudioLength(clip,edit.Value);
        else ResizeItem(target,start,start+edit.Value);
    }
}
