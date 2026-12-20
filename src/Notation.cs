namespace OtoRoom;

public sealed partial class ScoreSurface
{
    const string Paper="#FCFBF7",Print="#21242B",StaffInk="#555963",Blue="#1463CF",Quiet="#727986";
    const double Footer=24;
    static readonly int[] diatonic=[0,2,4,5,7,9,11];
    static readonly int[] degree=[0,0,1,1,2,3,3,4,4,5,5,6];
    // From bottom to top: bass drum, toms, snare, hi-hat and cymbals.
    static readonly int[] drumPitches=[35,36,41,43,38,40,45,47,50,42,46,51,49,39];
    static int Natural(int step)
    {
        int octave=(int)Math.Floor(step/7.0);
        return octave*12+diatonic[step-octave*7];
    }
    static int Step(int pitch,bool flat,bool drums)
    {
        if(drums)
        {
            int i=Array.IndexOf(drumPitches,pitch);
            return i<0?Math.Clamp(pitch-34,0,13):i;
        }
        int step=pitch/12*7+degree[pitch%12];
        return flat&&Natural(step)<pitch?step+1:step;
    }
    static int Step(Note n,bool drums)=>Step(n.Pitch,n.Flat,drums);
    readonly record struct StaffBar(int Index,Rect Bounds,double Space,int BottomStep,double BottomY,int Bar,bool Drums,int Staff,int Start,double Inset)
    {
        public bool Accept(int pitch)=>Staff==0||Staff==1&&pitch>=60||Staff==2&&pitch<60;
        public double StartX=>Bounds.Left+1.95*Space+Inset;
        public double Px=>Math.Max(.02,(Bounds.Width-3*Space-Inset)/Bar);
        public double X(int tick)=>StartX+(tick-Start)*Px;
        public double Y(int step)=>BottomY-(step-BottomStep)*.5*Space;
        public double Mid=>BottomY-2*Space;
    }
    static readonly Lazy<GlyphTypeface> bravura=new(()=>new GlyphTypeface(new Uri(Path.Combine(AppContext.BaseDirectory,"Fonts","Bravura.otf"))));
    static readonly Dictionary<int,Geometry> paths=[];
    static Geometry Symbol(int code)
    {
        if(paths.TryGetValue(code,out var g))return g;
        var type=bravura.Value;
        if(!type.CharacterToGlyphMap.TryGetValue(code,out ushort glyph))throw new InvalidDataException($"Bravura U+{code:X4}");
        g=type.GetGlyphOutline(glyph,40,40);g.Freeze();paths.Add(code,g);return g;
    }
    static void Draw(DrawingContext d,int code,double x,double y,double space,string color=Print,bool center=true)
    {
        var g=Symbol(code);double ratio=space/10;
        double offset=center?(g.Bounds.Left+g.Bounds.Width/2)*ratio:0;
        d.PushTransform(new MatrixTransform(ratio,0,0,ratio,x-offset,y));
        d.DrawGeometry(B(color),null,g);d.Pop();
    }
    static void Meter(DrawingContext d,int number,double x,double y,double space)
    {
        var text=number.ToString();
        double gap=space*1.25;
        for(int i=0;i<text.Length;i++)Draw(d,0xE080+text[i]-'0',x+gap*(i-(text.Length-1)*.5),y,space);
    }
    int ComputeClef(out bool bass,out int octave)
    {
        octave=0;bass=false;
        if(T.Drums)return 0;
        if(GrandStaff)return 37;
        double avg=T.Notes.Length==0?66:T.Notes.Average(n=>n.Pitch);
        bass=clefMode==2||clefMode==0&&avg<59;
        int bottom=bass?25:37;
        double fromCenter=Step((int)avg,false,false)-bottom-4;
        if(clefMode==0&&Math.Abs(fromCenter)>7)octave=(int)Math.Round(fromCenter/7.0);
        return bottom+octave*7;
    }
    static void Brace(DrawingContext d,double left,double y,double height,double sp)
    {
        var brace=Symbol(0xE000);var bounds=brace.Bounds;
        double xs=sp*1.15/bounds.Width,ys=height/bounds.Height;
        d.PushTransform(new MatrixTransform(xs,0,0,ys,left-1.38*sp-bounds.Left*xs,y-bounds.Top*ys));
        d.DrawGeometry(B(Print),null,brace);d.Pop();
    }
    bool stampDirty=true;
    DrawingGroup? engraving;
    int engravedFirst;
    Size engravedSize;
    void Engrave(DrawingContext d,double w,double h)
    {
        heads.Clear();measures.Clear();
        double sp=Math.Min(10.4*scales[zoomIndex]*.01,w/40.0);
        double left=Math.Clamp(w*.18,75,150)+sp*1.25,right=w-17;
        double lead=Song.Numerator>=10||Song.Denominator>=10||Song.Clock.MixedMeter?7.7:6.5;
        var sizes=new List<(int bottom,bool bass,int octave,double above,double gap,double height)>();
        double total=0;int density=0;
        for(int index=0;index<staves.Count;index++){
            T=staves[index];
            int bottom=ComputeClef(out bool bass,out int octave);
            int maxStep=bottom+8,minStep=GrandStaff?25:bottom;
            foreach(var n in T.Notes){
                int st=Step(n,T.Drums);maxStep=Math.Max(maxStep,st);minStep=Math.Min(minStep,st);
            }
            int notes=T.Notes.GroupBy(n=>Song.Clock.BarIndex(n.Tick)).Select(g=>g.Select(n=>n.Tick).Distinct().Count()).DefaultIfEmpty().Max();
            density=Math.Max(density,notes);
            double above=Math.Max(7.3,(maxStep-bottom)*.5+2.35),below=Math.Max(3.1,((GrandStaff?25:bottom)-minStep)*.5+2.2);
            double gap=GrandStaff?10.4:0;
            double rowHeight=T.Audio?Math.Max(45,6*sp):Math.Max(68,(above+gap+below+1.25)*sp);
            sizes.Add((bottom,bass,octave,above,gap,rowHeight));
            if(revealStaff==index){
                scrolling=true;
                if(total<Scroll.Value||total+rowHeight>Scroll.Value+h)Scroll.Value=Math.Max(0,total-3);
                scrolling=false;
            }
            total+=rowHeight;
        }
        revealStaff=-1;
        scrolling=true;Scroll.ViewportSize=h;Scroll.LargeChange=h*.85;Scroll.Maximum=Math.Max(0,total-h);
        Scroll.IsEnabled=Scroll.Maximum>0;scrolling=false;
        double extent=Math.Max(21,Math.Max(Math.Min(density,24)*2.1,Math.Min(10,Song.Changes.Select(c=>c.Numerator??0).Append(Song.Numerator).Max())*4.9));
        double head=sp*lead,x0=left+head;
        capacity=Math.Clamp((int)((right-x0)/(extent*sp)),1,Math.Min(8,Song.Bars));
        anchorBar=Math.Clamp(anchorBar,0,Song.Bars-1);
        first=anchorBar/capacity*capacity;
        int start=first,count=VisibleBars;
        double bw=(right-x0)/capacity,y0=-Scroll.Value;
        for(int r=0;r<staves.Count;r++)
        {
            T=staves[r];
            var (bottom,bass,octave,above,gap,rowHeight)=sizes[r];
            if(r>0)y0+=sizes[r-1].height;
            if(y0+rowHeight<=0||y0>=h)continue;
            double upper=y0+above*sp;
            double mid=y0+rowHeight*.5;
            bool active=T.Layer==s.Current;
            d.Rect(active?"#EAF1F5":"#F0F0EB",0,y0,left-2.2*sp,rowHeight);
            d.Rect(T.Layer.Tint,0,y0+1,5,rowHeight-2);
            d.Txt($"{T.Index+1:00}　{T.Layer.Name}",11,mid-9,11.5,Print,true,null,left-sp*2.3-14);
            d.Txt(T.Name,11,mid+10,11,Quiet,false,null,left-sp*2.3-14);
            d.Rect("#DBDBD8",0,y0,w,1);
            if(T.Audio){
                foreach(var clip in T.Layer.Clips){
                    double a=(Song.Clock.Fraction(clip.Tick)-start)*bw+x0,b=(Song.Clock.Fraction(Song.ClipEnd(clip))-start)*bw+x0;
                    if(b<=x0||a>=right)continue;
                    a=Math.Max(a,x0);b=Math.Min(b,right);
                    d.Rect("#D9E2E8",a,mid-9,b-a,19);
                    d.Txt(clip.Name,a+4,mid,10.5,Print,false,null,Math.Max(1,b-a-6));
                }
                continue;
            }
            double edge=x0+count*bw,boundary=upper+(gap-4)*.5*sp;
            double extentY=sp*(4+gap),systemTop=upper-sp*4;
            if(GrandStaff)Brace(d,left,systemTop,extentY,sp);
            d.Rect(StaffInk,left,systemTop,.98,extentY);
            for(int side=0;side<(GrandStaff?2:1);side++)
            {
                double bottomY=upper+side*gap*sp;
                double top=bottomY-sp*4;
                bool low=bass||side==1;
                for(int i=0;i<=4;i++)d.Rect(StaffInk,left,bottomY-i*sp-.4,edge-left,Math.Max(.7,sp*.085));
                Draw(d,T.Drums?0xE069:low?0xE062:0xE050,left+sp*1.95,bottomY-sp*(T.Drums?2:low?3:1),sp);
                if(octave!=0)d.Txt((Math.Abs(octave)*7+1).ToString(),left+sp*1.55,octave>0?top-sp*1.95:bottomY+sp*2.15,sp,Print,true);
                Meter(d,Song.Clock.Bar(start).Numerator,left+head-sp*1.68,top+sp,sp);
                Meter(d,Song.Clock.Bar(start).Denominator,left+head-sp*1.68,top+sp*3,sp);
                double hitTop=side==1?boundary:y0,hitBottom=GrandStaff&&side==0?boundary:y0+rowHeight;
                for(int col=0;col<count;col++)
                {
                    int bar=start+col;
                    double x=x0+col*bw;
                    var local=Song.Clock.Bar(bar);
                    double inset=0;
                    if(col>0&&Song.Clock.MixedMeter&&Song.MeasureAt(local.Start-1).Signature!=local.Signature){
                        inset=sp*(local.Numerator>=10||local.Denominator>=10?3.7:2.7);
                        Meter(d,local.Numerator,x+inset*.55,top+sp,sp);
                        Meter(d,local.Denominator,x+inset*.55,top+3*sp,sp);
                    }
                    var m=new StaffBar(bar,new Rect(x,hitTop,bw,hitBottom-hitTop),sp,side==0?bottom:25,bottomY,local.Length,T.Drums,GrandStaff?side+1:0,local.Start,inset);
                    measures.Add(m);
                    if(side==0)
                    {
                        d.Txt((bar+1).ToString(),x+1,Math.Max(y0+8,top-2.35*sp),Math.Clamp(sp*1.06,8,13),Quiet,true,Mono);
                        d.Rect(Print,x+bw-.55,top,1.1,extentY);
                        if(bar==Song.Bars-1){d.Rect(Print,x+bw-.38*sp,top,.38*sp,extentY);d.Rect(Print,x+bw-.82*sp,top,1,extentY);}
                    }
                    PaintMeasure(d,m);
                }
            }
        }
        string name=$"{first+1} – {first+VisibleBars} 小節";
        if(page.Text!=name)page.Text=name;
        prev.IsEnabled=first>0;next.IsEnabled=first+capacity<Song.Bars;
    }
    protected override void OnRender(DrawingContext d)
    {
        using var colors=AppTheme.Artwork();
        double w=ActualWidth,height=ActualHeight,h=height-Footer;
        d.Rect(Paper,0,0,w,height);
        if(w<225||height<76)
        {
            heads.Clear();measures.Clear();stampDirty=true;
            d.Txt("表示を広げてください",6,height/2,11,Quiet,false,null,Math.Max(2,w-12));return;
        }
        if(engraving==null||stampDirty||engravedFirst!=first||engravedSize!=RenderSize)
        {
            engraving=new DrawingGroup();
            using(var notation=engraving.Open())Engrave(notation,w,h);
            engraving.Freeze();stampDirty=false;engravedFirst=first;engravedSize=RenderSize;
        }
        d.DrawDrawing(engraving);
        int tick=s.PositionTick;
        foreach(var staff in measures)if(Song.Clock.BarIndex(tick)==staff.Index)
        {
            double cur=staff.X(tick),sp=staff.Space,top=staff.BottomY-sp*4;
            d.Rect("#192673EB",cur-sp*.87,top-1.3*sp,1.74*sp,6.6*sp);
            d.Rect("#90407ED3",cur-.7,top-1.3*sp,1.4,6.6*sp);
        }
        d.Rect("#E5E6E6",0,h,w,Footer);d.Rect("#C4C7C9",0,h,w,1);
        d.Txt($"全 {Song.Tracks.Count} トラック　{StaffCount} パート　｜　ホイールで上下移動　・　Shift でページ送り　・　Ctrl で拡大縮小",12,h+12,11.5,"#3F4652",false,null,Math.Max(10,w-20));
    }
}
