namespace OtoRoom;

public partial class Studio
{
    readonly List<Button> pencilButtons=[];
    internal bool DrawingPitch {get;private set;}
    internal bool CanDrawPitch=>ClipSelection==null&&(Item.Vocal||EditingVocaloid);
    const string PitchTip="音符の上でドラッグして音程を描く　・　右クリックでその音のカーブを消す　・　Esc で取り消し";
    void AddVoicePencil(StackPanel row)
    {
        var label=Label("ピッチ",12,Muted,true);
        var button=row.Put(Btn(label,()=>SetVoicePencil(!DrawingPitch),PitchTip,58,27));
        System.Windows.Automation.AutomationProperties.SetName(button,"ピッチカーブを描く");
        pencilButtons.Add(button);
        button.Visibility=Visibility.Collapsed;
        AddTuneAction(row);
    }
    internal void SetVoicePencil(bool enabled)
    {
        if(enabled&&!CanDrawPitch)return;
        DrawingPitch=enabled;RefreshVoicePencil();
        Status(enabled?PitchTip:PianoRoll.ToolInfo(Roll.Tool));
        Roll.InvalidateVisual();VocalRoll?.InvalidateVisual();
    }
    void RefreshVoicePencil()
    {
        bool available=CanDrawPitch;
        DrawingPitch&=available;
        foreach(var action in tuneActions){
            action.Visibility=available?Visibility.Visible:Visibility.Collapsed;
            action.IsEnabled=CanAutoTune;
        }
        foreach(var button in pencilButtons){
            button.Visibility=available?Visibility.Visible:Visibility.Collapsed;
            Mark(button,DrawingPitch,"#FFB75C");
        }
        foreach(var (kind,button,text,icon) in rollButtons){
            string color=kind==RollTool.Erase?Hot:Accent;
            bool on=kind==Roll.Tool&&!DrawingPitch;
            Mark(button,on,color);
            text.Foreground=icon.Stroke=B(on?color:Ink);
        }
    }
    internal void ApplyPitchStroke(MusicItem owner,Dictionary<Note,PitchEnvelope?> strokes)
    {
        if(owner!=Item||!CanDrawPitch||!strokes.Keys.All(owner.Notes.Contains))return;
        var changes=strokes.Where(p=>!Equals(p.Key.Tune.Pitch,p.Value)).ToArray();
        if(changes.Length==0)return;
        Edit(()=>{
            Selected.Clear();
            foreach(var (note,pitch) in changes){
                note.ApplyTuning(note.Tune with{Pitch=pitch});
                if(note.Vocaloid!=null)note.Vocaloid=note.Vocaloid with{CurveKnown=true};
                Selected.Add(note);
            }
        },"ピッチカーブを編集");
        Status($"ピッチカーブ　｜　{changes.Length} 音を変更しました。");
    }
}

public sealed partial class PianoRoll
{
    bool Pencil=>S.DrawingPitch&&S.CanDrawPitch&&!Mirrored&&!DrumMode&&(this==S.Roll||T.Item.Vocal);
    readonly Dictionary<Note,PitchEnvelope?> stroke=[];
    MusicItem? strokeOwner;
    bool pitchEraser;
    internal static string NoteLabel(int pitch,MusicItem item)=>Vocaloid7.IsEditor(item.Generator)
        ?Vocaloid7.KeyLabel(pitch):KeyName(pitch,item.Drums);
    bool StartStroke(Point p,MouseButton button)
    {
        stroke.Clear();strokeOwner=T.Item;pitchEraser=button==MouseButton.Right;
        mode="pitch";DrawStroke(p,p);return true;
    }
    void DrawStroke(Point a,Point b)
    {
        if(strokeOwner==null||T.Item!=strokeOwner||!Pencil)return;
        if(a.X>b.X)(a,b)=(b,a);
        double D(double x)=>a.X==b.X?b.Y:a.Y+(b.Y-a.Y)*(x-a.X)/(b.X-a.X);
        foreach(var note in strokeOwner.Notes){
            if(VoiceCurve.Rest(note)||VocalBreath.Is(note))continue;
            double start=X(note.Tick),stop=X(note.End);
            if(a.X>=stop||b.X<start||stop<=start)continue;
            double x0=Math.Max(start,a.X),x1=Math.Min(stop,b.X);
            double mid=Y(note.Pitch)+RowH*.5;
            if(Math.Min(Math.Abs(D(x0)-mid),Math.Abs(D(x1)-mid))>RowH*12&&
               Math.Sign(D(x0)-mid)==Math.Sign(D(x1)-mid))continue;
            if(pitchEraser){stroke[note]=null;continue;}
            int At(double x)=>Math.Clamp((int)Math.Round((x-start)*1000/(stop-start)),0,1000);
            int l=At(x0),r=At(x1);
            var previous=stroke.GetValueOrDefault(note,note.Tune.Pitch);
            var points=previous?.Points.Where(p=>p.At<l||p.At>r).ToList()??[];
            int steps=Math.Clamp((int)Math.Ceiling((x1-x0)*.5),1,192);
            for(int j=0;j<=steps;j++){
                double x=x0+(x1-x0)*j/steps;
                int offset=Math.Clamp((int)Math.Round((mid-D(x))*100/RowH),-1200,1200);
                points.Add(new(At(x),offset));
            }
            stroke[note]=VocalPitch.Reduce(points);
        }
        S.Status(pitchEraser?$"カーブを消去　｜　{stroke.Count} 音":$"ピッチ　｜　{stroke.Count} 音　・　横にドラッグして描画　・　Esc で取り消し");
        InvalidateVisual();
    }
    void EndStroke(bool cancel)
    {
        var owner=strokeOwner;strokeOwner=null;mode="";
        try{if(!cancel&&owner!=null)S.ApplyPitchStroke(owner,stroke);}
        finally{stroke.Clear();InvalidateVisual();}
    }
    void PaintPitch(DrawingContext d)
    {
        if(!Singing||Mirrored||(!Pencil&&!Vocaloid7.IsEditor(T.Item.Generator)))return;
        d.PushClip(new RectangleGeometry(new Rect(Gutter,GridTop,Math.Max(0,W-Gutter),Math.Max(0,Line-GridTop))));
        var edge=new Pen(B("#B52F1C0D"),Pencil?3.9:2.6);
        var ink=new Pen(B(Pencil?"#FFBE61":"#FFAC51"),Pencil?2.15:1.45);
        var guide=new Pen(B("#78A06925"),1){DashStyle=DashStyles.Dash};
        foreach(var n in T.Notes){
            if(n.End<=Start||n.Tick>=Last||VoiceCurve.Rest(n)||VocalBreath.Is(n))continue;
            var curve=stroke.GetValueOrDefault(n,n.Tune.Pitch);
            var x=X(n.Tick);var w=n.Length*Pixels;var y=Y(n.Pitch)+RowH*.5;
            if(Pencil)d.DrawLine(guide,new(x,y),new(x+w,y));
            if(curve==null||w<2)continue;
            var path=new StreamGeometry();
            using(var c=path.Open()){
                int count=Math.Clamp((int)Math.Ceiling(w),8,480);
                for(int i=0;i<=count;i++){
                    double f=i/(double)count;
                    var p=new Point(x+w*f,y-curve.Evaluate(f)*RowH/100);
                    if(i==0)c.BeginFigure(p,false,false);else c.LineTo(p,true,false);
                }
            }
            d.DrawGeometry(null,edge,path);d.DrawGeometry(null,ink,path);
        }
        d.Pop();
    }
}
