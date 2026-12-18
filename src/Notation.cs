namespace OtoRoom;

public sealed partial class ScoreSurface
{
    const string Paper="#FCFBF7",Print="#21242B",StaffInk="#555963",Blue="#1463CF",Quiet="#727986";
    const double Footer=24;
    static readonly int[] diatonic=[0,2,4,5,7,9,11];
    static readonly int[] degree=[0,0,1,1,2,3,3,4,4,5,5,6];
    // From bottom to top: bass drum, toms, snare, hi-hat and cymbals.
    static readonly int[] drumPitches=[35,36,41,43,38,40,45,47,50,42,46,51,49,39];
    static int FromDrumStep(int step)=>drumPitches[Math.Clamp(step,0,drumPitches.Length-1)];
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
    readonly record struct StaffBar(int Index,Rect Bounds,double Space,int BottomStep,double BottomY,int Bar,bool Drums,int Staff)
    {
        public bool Accept(int pitch)=>Staff==0||Staff==1&&pitch>=60||Staff==2&&pitch<60;
        public double StartX=>Bounds.Left+1.95*Space;
        public double Px=>Math.Max(.02,(Bounds.Width-3*Space)/Bar);
        public double X(int tick)=>StartX+(tick-Index*Bar)*Px;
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
        if(Grand)return 37;
        double avg=T.Notes.Count==0?66:T.Notes.Average(n=>n.Pitch);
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
        int bottom=ComputeClef(out bool bass,out int octave);
        double desired=10.4*scales[zoomIndex]*.01;
        int density=0;
        bool tight=false;
        foreach(var bar in T.Notes.GroupBy(n=>n.Tick/Song.Bar))
        {
            var times=bar.Select(n=>n.Tick).Distinct().Order().ToArray();
            density=Math.Max(density,times.Length);
            for(int i=1;i<times.Length;i++)
                if(times[i]-times[i-1]<=Song.Bar/16)tight=true;
        }
        double extent=Math.Max(tight?30:18,Math.Max(Math.Min(density,24)*2.15,Math.Min(10,Song.Numerator)*4.8));
        double left=Grand?Math.Max(24,desired*1.78):16,right=w-17,lead=Song.Numerator>=10||Song.Denominator>=10?7.7:6.5;
        perRow=Math.Clamp((int)((right-left-lead*desired)/(extent*desired)),1,Math.Min(6,Song.Bars));
        int maxStep=bottom+8,minStep=Grand?25:bottom;
        foreach(var n in T.Notes)
        {
            int st=Step(n,T.Drums);maxStep=Math.Max(maxStep,st);minStep=Math.Min(minStep,st);
        }
        double above=Math.Max(7.25,(maxStep-bottom)*.5+2.2);
        double below=Math.Max(3.05,((Grand?25:bottom)-minStep)*.5+2.1);
        double gap=Grand?10.4:0;
        double lines=above+below+gap+1.5;
        int rows=Math.Clamp((int)(h/(lines*desired)),1,Math.Max(1,(Song.Bars+perRow-1)/perRow));
        capacity=perRow*rows;
        first=Math.Clamp(first,0,Song.Bars-1)/perRow*perRow;
        anchorBar=Math.Clamp(anchorBar,0,Song.Bars-1);
        if(anchorBar<first||anchorBar>=first+capacity)first=anchorBar/perRow*perRow;
        double rowHeight=h/rows,sp=Math.Min(Math.Min(desired,rowHeight/lines),(right-left)/12.0);
        double head=sp*lead,x0=left+head,bw=(right-x0)/perRow;
        for(int r=0;r<rows;r++)
        {
            int start=first+r*perRow;
            if(start>=Song.Bars)break;
            int count=Math.Min(perRow,Song.Bars-start);
            double y0=r*rowHeight,upper=y0+(rowHeight+(above-below-gap)*sp)*.5;
            double edge=x0+count*bw,boundary=upper+(gap-4)*.5*sp;
            double extentY=sp*(4+gap),systemTop=upper-sp*4;
            if(Grand)Brace(d,left,systemTop,extentY,sp);
            d.Rect(StaffInk,left,systemTop,.98,extentY);
            for(int side=0;side<(Grand?2:1);side++)
            {
                double bottomY=upper+side*gap*sp;
                double top=bottomY-sp*4;
                bool low=bass||side==1;
                for(int i=0;i<=4;i++)d.Rect(StaffInk,left,bottomY-i*sp-.4,edge-left,Math.Max(.7,sp*.085));
                Draw(d,T.Drums?0xE069:low?0xE062:0xE050,left+sp*1.95,bottomY-sp*(T.Drums?2:low?3:1),sp);
                if(octave!=0)d.Txt((Math.Abs(octave)*7+1).ToString(),left+sp*1.55,octave>0?top-sp*1.95:bottomY+sp*2.15,sp,Print,true);
                Meter(d,Song.Numerator,left+head-sp*1.68,top+sp,sp);
                Meter(d,Song.Denominator,left+head-sp*1.68,top+sp*3,sp);
                double hitTop=side==1?boundary:y0,hitBottom=Grand&&side==0?boundary:y0+rowHeight;
                for(int col=0;col<count;col++)
                {
                    int bar=start+col;
                    double x=x0+col*bw;
                    var m=new StaffBar(bar,new Rect(x,hitTop,bw,hitBottom-hitTop),sp,side==0?bottom:25,bottomY,Song.Bar,T.Drums,Grand?side+1:0);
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
        double w=ActualWidth,height=ActualHeight,h=height-Footer;
        candidate=null;
        d.Rect(Paper,0,0,w,height);
        if(w<145||height<76)
        {
            heads.Clear();measures.Clear();stampDirty=true;
            d.Txt("表示を広げてください",6,height/2,11,Quiet,false,null,Math.Max(2,w-12));return;
        }
        // Draw static notation once per edit or page. Playback only moves the cursor.
        if(engraving==null||stampDirty||engravedFirst!=first||engravedSize!=RenderSize)
        {
            engraving=new DrawingGroup();
            using(var notation=engraving.Open())Engrave(notation,w,h);
            engraving.Freeze();stampDirty=false;engravedFirst=first;engravedSize=RenderSize;
        }
        int tick=s.PositionTick;
        foreach(var staff in measures)if(tick/Song.Bar==staff.Index)
        {
            double cur=staff.X(tick),sp=staff.Space,top=staff.BottomY-sp*4;
            d.Rect("#192673EB",cur-sp*.87,top-1.3*sp,1.74*sp,6.6*sp);
            d.Rect("#90407ED3",cur-.7,top-1.3*sp,1.4,6.6*sp);
        }
        d.DrawDrawing(engraving);
        if(hover is Point cursor&&drag==null&&input&&NoteAt(cursor)==null&&Locate(cursor,Grid) is {} p)
        {
            var m=measures.First(z=>z.Index==p.tick/Song.Bar&&z.Accept(p.pitch));
            int step=Step(p.pitch,p.flat,m.Drums);
            double x=m.X(p.tick),y=m.Y(step);
            candidate=p;
            d.Rect("#663577C5",x-.5,m.BottomY-m.Space*5.5,1,7*m.Space);
            d.PushOpacity(.64);
            Ledger(d,m,step,x);
            Draw(d,s.LengthTicks>=Whole?0xE0A2:s.LengthTicks>=Whole/2?0xE0A3:0xE0A4,x,y,m.Space,Blue);
            if(accidental!=0&&!m.Drums)Draw(d,accidental==1?0xE262:0xE260,x-m.Space*1.13,y,m.Space,Blue);
            d.Pop();
        }
        d.Rect("#E5E6E6",0,h,w,Footer);d.Rect("#C4C7C9",0,h,w,1);
        string info=candidate is {} pos?$"{KeyName(pos.pitch,T.Drums)}   {Song.Position(pos.tick)}":s.Selected.Count>0?s.Selected.Count+" 音選択中":"";
        string note=info!=""?info+"　｜　":"";
        note+=input?"空白で入力　・　ドラッグで移動　・　右クリックで削除":"空白で再生位置を移動　・　Ctrl + クリックで複数選択";
        d.Txt(note,12,h+12,11.7,"#3F4652",false,null,Math.Max(10,w-162));
        d.Txt(Grand?"大譜表   C4 で分割":(T.Drums?"打楽器":clefMode==0?"音部記号   自動":clefs[clefMode]),w-135,h+12,11.5,"#465160",true);
    }
}
