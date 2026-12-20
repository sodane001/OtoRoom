using static System.Math;
namespace OtoRoom;

// Piano roll for recorded audio. All hit tests share the same source to
// timeline transform as the trace and waveform, including tempo ramps.
internal sealed class PitchGrid:Board
{
    readonly PitchPanel parent;
    AudioClip? clip;
    internal readonly HashSet<int> Selected=[];
    readonly HashSet<int> prior=[];
    protected override double Gutter=>62;
    protected override double Scale=>Max(176,(W-Gutter)/Min(2.7,Max(1,Song.Bars)))*zoom;
    const double RowHeight=19;
    double zoom=1;
    int top=75,drag;
    Point? origin;
    Point pointer;
    int hit=-1;
    int Rows=>Max(1,(int)((Bottom-Ruler)/RowHeight));
    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if(info.NewSize.Height>0&&info.PreviousSize.Height<48&&clip!=null)CenterPitch();
    }
    double Bottom=>Max(Ruler,H-Min(48,Max(0,H*.21)));
    internal PitchGrid(Studio studio,PitchPanel panel):base(studio)
    {
        parent=panel;IsVisibleChanged+=(_,_)=>{if(IsVisible)CenterPitch();};
        ToolTipService.SetInitialShowDelay(this,290);
    }
    internal static string NoteLabel(int value)
    {
        int key=Clamp((int)Round(value*.01,MidpointRounding.AwayFromZero),0,127);
        int cents=value-key*100;
        return KeyName(key)+(cents==0?"":$" {cents:+0;-0}¢");
    }
    internal void SetClip(AudioClip? current)
    {
        if(current!=clip){
            Cancel();Selected.Clear();clip=current;CenterPitch();
        }
        if(clip?.Correction is {} p)Selected.RemoveWhere(i=>i<0||i>=p.Regions.Length||!p.Regions[i].Meets(clip));
        else Selected.Clear();
    }
    internal void CenterPitch()
    {
        if(clip==null)return;
        var notes=clip.Correction?.Regions.Where(n=>n.Meets(clip)).ToArray();
        int mid=notes is {Length:>0}?(notes.Min(n=>n.Target)+notes.Max(n=>n.Target)+100)/200:63;
        top=Clamp(mid+Rows/2,Min(127,Rows-1),127);
        Start=Max(0,clip.Tick-Song.Pulse/2);InvalidateVisual();
    }
    public override void Zoom(int steps){zoom=steps==0?1:Clamp(zoom*Pow(1.31,steps),.35,22);InvalidateVisual();}
    protected override void Scroll(int steps){top=Clamp(top+steps*3,Min(127,Rows-1),127);InvalidateVisual();}
    double Y(double cents)=>Ruler+(top+.5-cents*.01)*RowHeight;
    double At(double frame)
    {
        double pos=frame-clip!.In;
        return X(Song.Clock.Tick(Song.Clock.Sample(clip.Tick)+(clip.Reverse?clip.Frames-pos:pos)));
    }
    int AtTick(int tick)
    {
        int local=Song.Frame(tick)-Song.Frame(clip!.Tick);
        return clip.In+(clip.Reverse?clip.Frames-local:local);
    }
    internal Rect Bounds(PitchRegion note,int offset=0)
    {
        double a=At(Max(note.Start,clip!.In)),b=At(Min(note.End,clip.In+clip.Frames));
        return new(Min(a,b),Y(note.Target+offset)-RowHeight*.43,Max(3,Abs(a-b)-1),RowHeight*.86);
    }
    IEnumerable<(int Id,PitchRegion Note,Rect Box)> Visible()
    {
        if(clip?.Correction is not {} pitch)yield break;
        int lo=Max(clip.In,Min(AtTick(Start),AtTick(Last))),hi=Min(clip.In+clip.Frames,Max(AtTick(Start),AtTick(Last)));
        int a=0,b=pitch.Regions.Length;
        while(a<b){int m=(a+b)/2;if(pitch.Regions[m].End<=lo)a=m+1;else b=m;}
        for(int i=a;i<pitch.Regions.Length&&pitch.Regions[i].Start<hi;i++){
            var n=pitch.Regions[i];
            yield return(i,n,Bounds(n,Selected.Contains(i)?drag:0));
        }
    }
    protected override void Paint(DrawingContext d)
    {
        if(clip==null||H<=Ruler||W<Gutter)return;
        top=Clamp(top,Min(127,Rows-1),127);
        d.Txt("音程",12,12,11);
        d.PushClip(new RectangleGeometry(new Rect(0,Ruler,W,Bottom-Ruler)));
        for(int i=top;i>=Max(0,top-Rows-1);i--){
            double y=Y(i*100)-RowHeight*.5;
            bool black=i%12 is 1 or 3 or 6 or 8 or 10;
            int degree=Song.Guidance is {Visible:true} g?g.Degree(i):-2;
            d.Rect(degree==0?"#214444":degree>=1?"#2D3638":black?"#202326":"#2B2E32",0,y,W,RowHeight-1);
            d.Rect("#D3D9E1",0,y,Gutter-1,RowHeight-1);
            if(black)d.Rect("#343A44",0,y,Gutter-16,RowHeight-1);
            d.Txt(KeyName(i),7,y+RowHeight/2,10.8,black?"#EEF4FA":"#273649",i%12==0);
        }
        VerticalLines(d,Bottom,S.GridTicks);
        d.PushClip(new RectangleGeometry(new Rect(Gutter,Ruler,W-Gutter,Bottom-Ruler)));
        double start=X(clip.Tick),finish=X(Song.Clock.Tick(Song.Clock.Sample(clip.Tick)+clip.Frames));
        d.Rect("#8F111518",Gutter,Ruler,start-Gutter,Bottom-Ruler);
        d.Rect("#8F111518",Max(Gutter,finish),Ruler,W-finish,Bottom-Ruler);
        var color=S.Current.Tint;
        d.Rect(color,start,Ruler,1,Bottom-Ruler);d.Rect(color,finish-1,Ruler,1,Bottom-Ruler);
        if(clip.Correction==null){
            var caption="ボーカルの MP3・WAV を選択中";
            double x=Gutter+Max(15,(W-Gutter-310)/2),y=Ruler+(Bottom-Ruler)/2;
            d.Rect("#D220262C",x-11,y-30,332,60);
            d.Txt(caption,x,y-10,13.5,Accent,true);
            d.Txt("左上の「音程を解析」で編集を始められます。",x,y+11,12,Ink);
        }else{
            foreach(var (id,n,b) in Visible()){
                bool sel=Selected.Contains(id);
                string tint=clip.Correction.Bypass?Muted:sel?"#FFCB74":color;
                d.Rect(Alpha(tint,sel?"67":"38"),b.X,b.Y,b.Width,b.Height);
                d.DrawRectangle(null,new Pen(B(tint),sel?1.65:.8),b);
                double delta=sel?drag:0;
                void Trace(bool corrected){
                    int first=Max(0,(clip.In-n.Start)/PitchRegion.Hop);
                    int until=Min(n.Trace.Length,(clip.In+clip.Frames-n.Start+PitchRegion.Hop-1)/PitchRegion.Hop);
                    if(until<=first)return;
                    var path=new StreamGeometry();
                    using(var g=path.Open()){
                        for(int j=first;j<until;j++){
                            double xf=At(n.Start+(j+.5)*PitchRegion.Hop);
                            double yf=Y(corrected?n.Corrected(j)+delta:n.Trace[j]);
                            if(j==first)g.BeginFigure(new(xf,yf),false,false);
                            else g.LineTo(new(xf,yf),true,false);
                        }
                    }
                    path.Freeze();
                    d.DrawGeometry(null,new Pen(B(corrected?tint:"#A6B3BDC5"),corrected?1.65:1),path);
                }
                if(n.Changed||delta!=0)Trace(false);
                Trace(true);
                if(b.Width>=48){
                    string label=NoteLabel(n.Target+(int)delta);
                    double width=Min(b.Width-4,9+label.Length*6);
                    d.Rect("#E71C2026",b.X+2,b.Y+1,width,b.Height-2);
                    d.Txt(label,b.X+5,b.Y+b.Height/2,10.7,Ink,true,max:width-4);
                }
            }
            if(origin is {} point&&hit<0)d.DrawRectangle(B("#2855D0BE"),new Pen(B(Accent),1),new Rect(point,pointer));
        }
        d.Pop();d.Pop();
        d.Rect("#171A1F",0,Bottom,W,H-Bottom);
        double center=(H+Bottom)*.5;
        d.Txt(clip.Reverse?"◀ 波形":"波形",10,center,11,Muted);
        for(double x=Max(start,Gutter);x<Min(W,finish);x+=1.5){
            int Local(double v)=>(int)(Song.Clock.Sample(Start+(v-Gutter)/Pixels)-Song.Clock.Sample(clip.Tick));
            int a=Clamp(Local(x),0,clip.Frames-1),b=Clamp(Local(x+1.5),a+1,clip.Frames);
            double y=Max(.6,Sqrt(clip.Peak(a,b))*(H-Bottom)*.475);
            d.Rect(Alpha(color,"C2"),x,center-y,1.1,y*2);
        }
    }
    internal void SelectAll()
    {
        Selected.Clear();
        if(clip?.Correction is {} p)for(int i=0;i<p.Regions.Length;i++)if(p.Regions[i].Meets(clip))Selected.Add(i);
        Changed();
    }
    void Changed(){parent.SelectionInfo(drag);InvalidateVisual();}
    internal void SplitHere()=>SplitAt(S.PositionTick);
    internal void SplitAt(int tick)
    {
        if(clip?.Correction is not {} p||Selected.Count!=1)return;
        int id=Selected.First();
        if(p.Split(id,AtTick(tick)) is not {} updated){
            S.Status("分割したい音の中央付近に赤線を移動してください。");return;
        }
        Selected.Add(id+1);parent.Change(updated);Changed();
    }
    int Hit(Point p)=>p.X<Gutter||p.Y>=Bottom?-1:Visible().Where(n=>n.Box.Contains(p)).Select(n=>n.Id).FirstOrDefault(-1);
    protected override bool Empty(Point p)=>clip?.Correction==null||p.Y>=Bottom;
    protected override void Down(Point p,MouseButtonEventArgs e)=>Begin(p,e.ChangedButton,Keyboard.Modifiers,e.ClickCount);
    internal void Begin(Point p,MouseButton button,ModifierKeys mods,int clicks=1)
    {
        if(p.X<Gutter||p.Y<Ruler||clip?.Correction is not {} map)return;
        int id=Hit(p);
        prior.Clear();prior.UnionWith(Selected);
        if(mods.HasFlag(ModifierKeys.Control)&&id>=0&&Selected.Remove(id)){Changed();return;}
        if(!mods.HasFlag(ModifierKeys.Control)&&(id<0||!Selected.Contains(id)))Selected.Clear();
        if(id>=0)Selected.Add(id);
        Changed();
        if(button==MouseButton.Right){
            int at=Time(p.X);
            ShowMenu(this,MenuOf(("自動補正","",parent.Auto),("選択した音を試聴","",S.HearPitch),
                ("ここで音を分割","",id>=0&&Selected.Count==1?()=>SplitAt(at):null),
                ("補正を解除","",parent.ResetPitch),("すべて選択","",SelectAll)),true);return;
        }
        if(clicks==2&&id>=0){parent.Auto();return;}
        if(!mods.HasFlag(ModifierKeys.Control)&&id<0)prior.Clear();
        hit=id;pointer=p;origin=p;drag=0;CaptureMouse();
    }
    protected override void MovePoint(Point p)=>Move(p,Keyboard.Modifiers);
    internal void Move(Point p,ModifierKeys mods)
    {
        if(clip?.Correction is not {} map)return;
        if(origin==null){
            int id=Hit(p);Cursor=id>=0?Cursors.SizeNS:Cursors.Cross;
            ToolTip=id<0?null:NoteLabel(map.Regions[id].Center)+"　→　"+NoteLabel(map.Regions[id].Target)+"　｜　Shift＋ドラッグで 1 cent 単位、右クリックで分割";
            return;
        }
        pointer=p;
        if(hit>=0){
            double pixels=origin.Value.Y-p.Y;
            var n=map.Regions[hit];
            // Shift makes one device-independent pixel one cent. For a
            // semitone drag, snap the target pitch instead of the offset.
            drag=mods.HasFlag(ModifierKeys.Shift)?(int)Round(pixels):
                Abs(pixels)<2?0:(int)Round(n.Target/100d+pixels/RowHeight)*100-n.Target;
            drag=Clamp(drag,-1200-Selected.Min(i=>map.Regions[i].Shift),1200-Selected.Max(i=>map.Regions[i].Shift));
        }else{
            var rect=new Rect(origin.Value,p);
            Selected.Clear();Selected.UnionWith(prior);
            foreach(var n in Visible())if(rect.IntersectsWith(n.Box))Selected.Add(n.Id);
        }
        Changed();
    }
    protected override void Finish()
    {
        if(origin==null)return;
        bool seek=hit<0&&(pointer-origin.Value).Length<4;
        int delta=drag;
        origin=null;drag=0;hit=-1;
        if(seek)S.Seek(Time(pointer.X),this);
        if(delta!=0)parent.Nudge(delta);
        Changed();
    }
    internal void Cancel()
    {
        origin=null;drag=0;hit=-1;
        if(IsMouseCaptured)ReleaseMouseCapture();
        InvalidateVisual();
    }
    internal bool Command(string id)
    {
        if(!IsKeyboardFocusWithin||!IsVisible)return false;
        if(IsMouseCaptured&&id is not ("play" or "stop"))return true;
        switch(id){
            case "all":SelectAll();break;
            case "up":parent.Nudge(100);break;
            case "down":parent.Nudge(-100);break;
            case "octaveUp":parent.Nudge(1200);break;
            case "octaveDown":parent.Nudge(-1200);break;
            case "delete":if(Selected.Count>0)parent.ResetPitch();break;
            case "split":SplitHere();break;
            case "quantize":parent.Auto();break;
            case "center":CenterPitch();break;
            case "copy" or "paste" or "cut" or "left" or "right" or "duplicate" or "velocity" or "chord" or "pattern" or "variation":break;
            default:return false;
        }
        return true;
    }
}
