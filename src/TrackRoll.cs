namespace OtoRoom;

// Notes keep their project ticks and their original item. A multi-item
// selection is a set of references, never a merged MIDI part.
public partial class Studio
{
    internal bool OnlyActivePart {get;private set;}
    internal MusicItem? NoteOwner(Note note)=>Current.Items.FirstOrDefault(m=>m.Notes.Contains(note));
    internal void FocusRollItem(MusicItem owner,bool clear=false)
    {
        int index=Current.Items.IndexOf(owner);
        if(index<0)return;
        if(clear)Selected.Clear();
        ItemFocus=false;
        if(index==Current.ActiveItem&&ClipSelection==null){UpdateSelection();return;}
        int top=Roll.Top,start=Roll.Start,vtop=VocalRoll.Top,vstart=VocalRoll.Start;
        ClipSelection=null;Current.ActiveItem=index;
        CloseEffectsList();
        // Focus changes do not restart DSP or retrigger a playing instrument.
        RefreshAll(false);
        Roll.Top=top;Roll.Start=start;
        VocalRoll.Top=vtop;VocalRoll.Start=vstart;
        Roll.InvalidateVisual();VocalRoll.InvalidateVisual();Timeline.InvalidateVisual();
        Status($"{index+1:00}　{Item.Title}　｜　{Item.Instrument}　・　{Item.Notes.Count} 音");
    }
    internal void RollScope(bool single)
    {
        OnlyActivePart=single;
        if(single)Selected.IntersectWith(Item.Notes);
        UpdateSelection();
        Status(single?"選択中のアイテムだけを編集します。":"同じトラックの音符をまとめて編集できます。");
    }
    void AddRollScope(ContextMenu menu)
    {
        void Add(string text,bool single){
            var row=new MenuItem{Header=text,IsChecked=OnlyActivePart==single};
            row.Click+=(_,_)=>RollScope(single);menu.Items.Add(row);
        }
        Add("同じトラック全体を編集",false);Add("選択中のアイテムだけを編集",true);
        menu.Items.Add(new Separator());
    }
    void SelectRollNotes(bool single=false)
    {
        ItemFocus=false;if(ClipSelection!=null)SelectAudio(null);
        Selected.Clear();
        if(single)Selected.UnionWith(Item.Notes);
        else{
            var roll=VocalRoll.IsKeyboardFocusWithin||(!Roll.IsVisible&&VocalRoll.IsVisible)?VocalRoll:Roll;
            foreach(var part in roll.EditableItems())Selected.UnionWith(part.Notes);
        }
        if(Selected.Count>0&&!Item.Notes.Any(Selected.Contains))FocusRollItem(Current.Items.First(m=>m.Notes.Any(Selected.Contains)));
        else UpdateSelection();
    }
    readonly Dictionary<Note,object> copiedOwners=[];
    void CopySelectedNotes()
    {
        clipboard=[];copiedOwners.Clear();
        foreach(var part in Current.Items)
            foreach(var n in part.Notes.Where(Selected.Contains)){
                var copy=n.Copy();clipboard.Add(copy);copiedOwners.Add(copy,part.ClipboardId);
            }
        // A single-part copy can be pasted into another instrument as usual.
        if(copiedOwners.Values.Distinct().Take(2).Count()<2)copiedOwners.Clear();
    }
    void PasteIntoOwners(List<Note> notes,int delta,bool duplicate)
    {
        var map=copiedOwners;
        if(duplicate){
            var input=notes.ToHashSet();map=[];
            foreach(var part in Current.Items)
                foreach(var n in part.Notes.Where(input.Contains))map.Add(n,part.ClipboardId);
        }
        var existing=Current.Items.ToDictionary(m=>m.ClipboardId);
        foreach(var n in notes){
            var owner=map.TryGetValue(n,out var target)&&existing.TryGetValue(target,out var source)?source:Item;
            var copy=n.Copy();copy.Tick+=delta;owner.Notes.Add(copy);Selected.Add(copy);
        }
    }
}

public sealed partial class PianoRoll
{
    // The UTAU window shows the vocal parts of this track. Other tracks
    // are drawn separately as read-only ghosts in both editors.
    bool Eligible(MusicItem part)=>this==S.Roll||part.Vocal;
    bool Included(MusicItem part)=>Eligible(part)&&(!S.OnlyActivePart||part==T.Item);
    bool BandVisible=>H>125&&T.Items.Count>1&&(this==S.Roll||T.Items.Count(m=>m.Vocal)>1);
    double GridTop=>Ruler+(BandVisible?21:0);
    internal Point PartCell(int tick)=>new(X(tick),Ruler+10);
    internal Point VelocityCell(int tick,int value)=>new(X(tick)+3,H-(H-Line-9)*value/127.0);
    internal IEnumerable<MusicItem> EditableItems()
    {
        foreach(var part in T.Items)
            if(Included(part)&&Projection(part)==null)yield return part;
    }
    sealed class ProjectionCache
    {
        internal byte[]? State;
        internal VocaloidReference? Reference;
        internal int From,End,Limit;
        internal Note[]? Score;
    }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<MusicItem,ProjectionCache> projections=new();
    IReadOnlyList<Note>? Projection(MusicItem part)
    {
        if(part==T.Item)return this==S.Roll?S.SequencerNotes:null;
        if(!Vocaloid7.IsEditor(part.Generator)||part.Generator?.External is not {} plugin)return null;
        if(plugin.EditTarget!=null&&plugin.ScoreReference==null)return null;
        var cache=projections.GetOrCreateValue(part);
        if(cache.State!=plugin.State||cache.Reference!=plugin.ScoreReference||cache.From!=part.From||cache.End!=part.End||cache.Limit!=Song.Duration){
            cache.From=part.From;cache.End=part.End;cache.Limit=Song.Duration;
            cache.State=plugin.State;cache.Reference=plugin.ScoreReference;
            var score=cache.Reference?.Restore()??VocaloidScore.ReadState(plugin.State);
            cache.Score=score?.Project(part,Song.Duration);
        }
        return cache.Score is {Length:>0}?cache.Score:null;
    }
    internal IReadOnlyList<Note> NotesFor(MusicItem part)=>Projection(part)??part.Notes;
    IEnumerable<MusicItem> InPaintOrder(bool headers=false)
    {
        foreach(var m in T.Items)if(m!=T.Item&&(headers?Eligible(m):Included(m)))yield return m;
        if(Eligible(T.Item))yield return T.Item;
    }
    string PartColor(MusicItem part)
    {
        if(part.ViewColor>=0)return part.Tint(T);
        if(T.Items.Count==1)return T.Tint;
        int i=T.Items.IndexOf(part);
        if(i==0)return T.Tint;
        var c=Music.Colors[(T.Color+i)%Music.Colors.Length];
        return c==T.Tint?Music.Colors[(T.Color+i+1)%Music.Colors.Length]:c;
    }
    bool Covers(MusicItem part,int tick)=>tick>=part.From&&tick<part.End;
    // Hit-testing must be consistent even when three or more items fully overlap.
    // Repeated Alt-clicks walk the underlying track order and wrap at the start.
    IEnumerable<MusicItem> HitOrder(bool cycle,bool headers=false)
    {
        bool CanHit(MusicItem m)=>headers?Eligible(m):Included(m);
        var active=T.Item;
        if(!cycle&&CanHit(active))yield return active;
        int count=T.Items.Count,start=cycle?T.ActiveItem:count;
        for(int k=1;k<=count;k++){
            var m=T.Items[(start-k+count)%count];
            if((cycle||m!=active)&&CanHit(m))yield return m;
        }
    }
    MusicItem? PartAt(int tick,bool header=false,bool cycle=false)
    {
        foreach(var part in HitOrder(cycle,header))
            if(Covers(part,tick)&&(header||Projection(part)==null))return part;
        return null;
    }
    void DrawStrip(DrawingContext d)
    {
        if(!BandVisible)return;
        d.Rect("#1B1E21",0,Ruler,W,21);
        d.Rect("#31363B",0,Ruler,Gutter-1,20);
        d.Txt(S.OnlyActivePart?"単独 ▾":"全体 ▾",9,Ruler+10,11,Accent,true);
        d.PushClip(new RectangleGeometry(new Rect(Gutter,Ruler,Math.Max(0,W-Gutter),21)));
        foreach(var m in InPaintOrder(true)){
            if(m.End<=Start||m.From>=Last)continue;
            double x=Math.Max(Gutter,X(m.From)),width=Math.Min(W,X(m.End))-x-1;
            if(width<=0)continue;
            bool active=m==T.Item;
            string tint=PartColor(m);
            d.Rect(active?"#39444B":"#2D3136",x,Ruler,width,20);
            d.Rect(tint,x,Ruler,active?3:2,20);
            if(active)d.Rect(tint,x,Ruler+18,width,2);
            if(width>23)d.Txt($"{T.Items.IndexOf(m)+1:00}   {m.Title}",x+7,Ruler+9.5,11,active?Ink:Included(m)?tint:Muted,active,max:width-10);
        }
        d.Pop();
    }
    internal (MusicItem? Part,Note? Note) NoteAt(Point p,bool cycle=false,bool editableOnly=false)
    {
        int pitch=Pitch(p.Y),tick=Time(p.X);
        foreach(var part in HitOrder(cycle)){
            if(editableOnly&&Projection(part)!=null)continue;
            var notes=NotesFor(part);
            for(int i=notes.Count-1;i>=0;i--){
                var note=notes[i];
                if(note.Pitch==pitch&&(DrumMode&&part.Drums?InColumn(note,DrumAt(p.X)):note.Tick<=tick&&X(note.End)+1>=p.X))return (part,note);
            }
        }
        return default;
    }
    (MusicItem? Part,Note? Note) VelocityAt(Point p)
    {
        double best=10;
        (MusicItem?,Note?) result=default;
        foreach(var part in InPaintOrder()){
            if(Projection(part)!=null)continue;
            foreach(var n in part.Notes){
                double dx=Math.Abs(X(n.Tick)+3-p.X);
                if(dx>=10||dx>best)continue;
                best=dx;result=(part,n);
            }
        }
        return result;
    }
    MusicItem? dragPart;
    void FinishOwner(bool hasSelection)
    {
        if(hasSelection&&S.Selected.Count>0){
            // Choose an item that owns part of the resulting selection.
            if(dragPart==null||!dragPart.Notes.Any(S.Selected.Contains)){
                dragPart=T.Item.Notes.Any(S.Selected.Contains)?T.Item:
                    T.Items.FirstOrDefault(m=>m.Notes.Any(S.Selected.Contains));
            }
        }
        if(dragPart!=null&&dragPart!=T.Item)S.FocusRollItem(dragPart);
        dragPart=null;
    }
    void PaintItem(DrawingContext d,MusicItem owner)
    {
        if(DrumMode&&owner.Drums){DrawHits(d,owner);return;}
        var projection=Projection(owner);
        bool projected=projection!=null;
        var notes=projection??owner.Notes;
        string tint=PartColor(owner);
        var voice=owner.Vocal?S.Audio.VoiceOf(owner):null;
        foreach(var n in notes)
        {
            if(n.Tick>=Last||n.End<Start||Y(n.Pitch)<GridTop||Y(n.Pitch)>Line)continue;
            double x=X(n.Tick)+.5,y=Y(n.Pitch)+1,w=Math.Max(3,n.Length*Pixels-1.5);
            bool sel=S.Selected.Contains(n);
            bool missing=voice?.Missing.Contains(n)==true;
            d.Rect(sel?"#F5FAFF":missing?"#F39B91":projected?owner==T.Item?S.SequencerColor(n):"#B6CFF9":owner.Vocal&&VoiceCurve.Rest(n)?"#929AA5":tint,x,y,w,RowH-2,2.5);
            if(owner!=T.Item&&!sel)d.Rect("#230C1720",x,y,w,RowH-2);
            if(T.Items.Count>1)d.Rect(sel?tint:owner==T.Item?"#E2FFF7":"#95334850",x,y,Math.Min(w,2),RowH-2);
            if(!owner.Drums&&Song.Guidance is {Visible:true} guide&&!guide.Has(n.Pitch))d.Rect("#FFAD55",x,y,w,2);
            if(missing)d.Rect("#D33036",x,y+RowH-4,w,2,0);
            d.Rect("#48081120",x,y+RowH-4,w,2,1);
            if(owner.Vocal&&w>5&&!VoiceCurve.Rest(n)&&(!Pencil||owner!=T.Item)){
                var detail=voice?.Curves.GetValueOrDefault(n);
                var curve=detail is {Curve.Duration:>0}?detail.Value.Curve:VoiceCurve.Create(owner,n,null,null,Song.Frame(n.End)-Song.Frame(n.Tick));
                if(S.Tuner!=null)curve=S.Tuner.Shown(n,curve);
                if(curve.Auto>0||n.Detune!=0||n.Vibrato!=0||n.Slide!=0||n.Tuning!=null||curve.Tune.Pitch!=null||curve.PitchMotion!=null){
                    double seconds=curve.Duration/(double)Synth.Rate;
                    double pre=detail is {Joined:true}?Math.Min(curve.GlideSeconds,detail.Value.Early/(double)Synth.Rate):0;
                    var path=new StreamGeometry();
                    using(var context=path.Open()){
                        int segments=Math.Clamp((int)Math.Ceiling(w*.65),6,360);
                        for(int i=0;i<=segments;i++){
                            double t=(seconds+pre)*i/segments-pre;
                            double shift=curve.TotalCents(t,pre>0);
                            double py=y+RowH*.74-Math.Clamp(shift*.01,-12,12)*RowH;
                            var point=new Point(x+w*t/seconds,py);
                            if(i==0)context.BeginFigure(point,false,false);else context.LineTo(point,true,false);
                        }
                    }
                    d.DrawGeometry(null,new Pen(B("#B5FFB5DA"),2.1),path);
                    d.DrawGeometry(null,new Pen(B("#D59A2255"),1.05),path);
                }
            }
            bool lyrics=projected||Vocaloid7.IsEditor(owner.Generator)||owner.Vocal&&S.Prefs.ShowLyrics;
            if(owner.Vocal&&n.Delivery is {} delivery&&!VoiceCurve.Rest(n)){
                d.Rect(delivery.Color,x,y,w,2);
                if(w>=((n.Lyric?.Length??1)==1?58:72)&&RowH>=13&&(n.Lyric?.Length??1)<=2){
                    d.Rect(delivery.Color,x+w-41,y,14,RowH-2);
                    d.Txt(delivery.Mark,x+w-39,y+(RowH-2)*.49,10,"#FFFFFF",true,max:12);
                }
            }
            if(owner.Vocal&&n.Emotion is {} mood&&!VoiceCurve.Rest(n)&&!VocalBreath.Is(n)){
                double ratio=w*.5;
                d.Rect(VocalDelivery.Of(mood.Low).Color,x,y+RowH-4,ratio,2);
                d.Rect(VocalDelivery.Of(mood.High).Color,x+ratio,y+RowH-4,ratio,2);
            }
            if(owner.Vocal&&n.PhraseBreak)d.Rect("#A23F18",x+w-3,y,2,RowH-2);
            if(owner.Vocal&&n.LongVowel&&voice?.Curves.GetValueOrDefault(n).Curve.Held==true)
                d.Rect("#144C76",x-2,y+RowH-5,Math.Min(23,w+1),2);
            if(lyrics&&w>=8&&w<23){
                string word=n.Lyric??"あ";
                if(word.Length>0)d.Txt(System.Globalization.StringInfo.GetNextTextElement(word),x+1,y+(RowH-2)*.47,Math.Min(12,w-2),Dark,true,max:w-1);
            }else if(w>=20){
                bool named=lyrics&&w>=((n.Lyric?.Length??1)<=1?49:66);
                d.Txt(lyrics?n.Lyric??"あ":KeyName(n.Pitch,owner.Drums),x+4,y+(RowH-2)*.47,lyrics?12:10,Dark,true,max:w-(named?33:6));
                if(named)d.Txt(NoteLabel(n.Pitch,owner),x+w-27,y+(RowH-2)*.48,10,"#394853",true,max:25);
            }
        }
    }
    void PaintVelocities(DrawingContext d,MusicItem owner)
    {
        var projection=Projection(owner);
        string tint=PartColor(owner);
        foreach(var n in projection??owner.Notes)if(n.Tick>=Start&&n.Tick<Last)
        {
            double h=(H-Line-9)*n.Velocity/127;
            d.Rect(S.Selected.Contains(n)?Ink:projection!=null&&owner==T.Item?S.SequencerColor(n):tint,X(n.Tick)+1,H-h,5,h,2);
        }
    }
}
