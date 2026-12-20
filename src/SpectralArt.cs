using static System.Math;
using C=System.Windows.Media.Color;
namespace OtoRoom;

// Shared renderer for the dock, the export preview, and each encoded frame.
// Geometry is based on the output aspect ratio, including vertical films.
internal sealed partial class SpectralArt:FrameworkElement
{
    internal readonly SpectrumFrame Sound=new();
    VisualStyle style=new();
    double progress,elapsed;
    string caption="",section="";
    internal LyricCue Subtitle {get;private set;}
    double w,h,u,cx,cy;
    Brush background=null!,gradient=null!,spark=null!,reverse=null!;
    readonly SolidColorBrush[] inks=new SolidColorBrush[161];
    readonly Dictionary<(int,double,byte),Pen> pens=[];
    readonly Dictionary<(Brush,byte),Brush> faded=[];
    readonly record struct Dot(double A,double B,double Depth,double Phase,double Speed);
    readonly Dot[] dots;
    internal SpectralArt()
    {
        ClipToBounds=true;SnapsToDevicePixels=false;
        var rng=new Random(198901);
        dots=Enumerable.Range(0,1080).Select(_=>new Dot(rng.NextDouble(),rng.NextDouble(),rng.NextDouble(),
            rng.NextDouble()*Tau,rng.NextDouble())).ToArray();
        Palette();
    }
    static T Freeze<T>(T resource)where T:Freezable{resource.Freeze();return resource;}
    static C Lerp(C a,C b,double t)=>C.FromRgb((byte)Round(a.R+(b.R-a.R)*t),(byte)Round(a.G+(b.G-a.G)*t),(byte)Round(a.B+(b.B-a.B)*t));
    internal void SetPalette(VisualStyle options)
    {
        bool change=options.Palette!=style.Palette||options.Color!=style.Color;
        style=options;if(change)Palette();
        InvalidateVisual();
    }
    void Palette()
    {
        using var colors=AppTheme.Artwork();
        var theme=VisualStyle.Palettes[style.Palette];
        var a=B(theme.A).Color;var b=B(theme.B).Color;var c=B(theme.C).Color;
        if(style.Color!=null){
            b=B(style.Color).Color;a=Lerp(b,System.Windows.Media.Colors.White,.64);c=Lerp(b,c,.63);
        }
        for(int i=0;i<=160;i++)
            inks[i]=Freeze(new SolidColorBrush(i<=80?Lerp(a,b,i/80.0):Lerp(b,c,(i-80)/80.0)));
        gradient=Freeze(new LinearGradientBrush(new GradientStopCollection{new(a,0),new(b,.5),new(c,1)},0));
        reverse=Freeze(new LinearGradientBrush(new GradientStopCollection{new(c,0),new(a,.65),new(b,1)},0));
        background=Freeze(new RadialGradientBrush(B(theme.Center).Color,B(theme.Base).Color){RadiusX=.73,RadiusY=.73});
        spark=Freeze(new RadialGradientBrush(new GradientStopCollection{
            new(C.FromArgb(200,255,255,255),0),new(C.FromArgb(96,b.R,b.G,b.B),.16),new(C.FromArgb(0,b.R,b.G,b.B),1)}));
        pens.Clear();faded.Clear();
    }
    // RenderTargetBitmap allocates an off-screen surface for every opacity group.
    // Giving the brush its alpha avoids a full-frame layer per bar, ray or particle.
    static byte Alpha(double a)=>(byte)Clamp(Round(a*255),0,255);
    Brush Tint(Brush baseInk,double opacity)
    {
        byte a=Alpha(opacity);
        if(a==255)return baseInk;
        var key=(baseInk,a);
        if(faded.TryGetValue(key,out var value))return value;
        if(faded.Count>=4096)faded.Clear();
        if(baseInk is SolidColorBrush solid){
            var c=solid.Color;
            value=new SolidColorBrush(C.FromArgb((byte)((c.A*a+127)/255),c.R,c.G,c.B));
        }else{
            value=baseInk.Clone();value.Opacity*=a/255d;
        }
        value.Freeze();
        return faded[key]=value;
    }
    Brush ColorAt(double f)=>inks[Clamp((int)Round(f*160),0,160)];
    Pen Stroke(int slot,double width,double opacity=1)
    {
        var key=(slot,width,Alpha(opacity));
        if(!pens.TryGetValue(key,out var pen)){
            if(pens.Count>=1024)pens.Clear();
            var ink=slot switch{-1=>gradient,-2=>reverse,-3=>Brushes.White,_=>inks[Clamp(slot,0,160)]};
            pen=Freeze(new Pen(Tint(ink,opacity),width)
                {LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round});
            pens.Add(key,pen);
        }
        return pen;
    }
    internal void Picture(string title,string mark,double ratio,double seconds,LyricCue cue=default)
    {
        caption=style.Title.Length>0?style.Title:title;section=mark;Subtitle=cue;
        progress=Clamp(ratio,0,1);elapsed=seconds;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        using var colors=AppTheme.Artwork();
        w=ActualWidth;h=ActualHeight;
        if(w<2||h<2)return;
        u=Min(w,h);cx=w*.5;cy=h*.5;
        d.DrawRectangle(background,null,new Rect(0,0,w,h));
        if(style.Particles)Stars(d);
        bool center=style.Mode is 1 or 7 or 10 or 11 or 16;
        // Leave a steady subtitle lane below the central graphic, even
        // during instrumental bars. Do not resize every time a line starts.
        double normal=u;
        if(center&&style.Lyrics!=null){
            double landscape=Clamp((w/h-.66)/.34,0,1);
            u*=1-.175*landscape;
            cy=h*(.5-.077*landscape);
        }
        switch(style.Mode){
            case 0:Bars(d,false);break;
            case 1:Ring(d,false);break;
            case 2:Wave(d);break;
            case 3:Ribbon(d);break;
            case 4:Mountains(d);break;
            case 5:Stereo(d);break;
            case 6:Bars(d,true);break;
            case 7:Ring(d,true);break;
            case 8:City(d);break;
            case 9:Sunset(d);break;
            case 10:Kaleidoscope(d);break;
            case 11:Tunnel(d);break;
            case 12:Meteors(d);break;
            case 13:Butterfly(d);break;
            case 14:MatrixMeter(d);break;
            case 15:Galaxy(d);break;
            case 16:Vinyl(d);break;
            case 17:Aurora(d);break;
        }
        if(w>95&&h>50)Labels(d,center);
        u=normal;
        LyricInk.Draw(d,style.Lyrics,Subtitle,w,h,h*(style.Progress?.822:.865),inks[80]);
    }
    void Stars(DrawingContext d)
    {
        double time=Sound.Time;
        int n=(int)(style.Density*2.4);
        double opacity=Round(16*(.38+.42*Sound.Pulse))/16;
        for(int i=0;i<n;i++){
            var p=dots[i];
            double x=w*(p.A+.013*Sin(p.Phase+time*.55)),y=h*(1-((p.B+time*(.008+p.Speed*.022))%1));
            double r=Max(.42,u*(.0006+.0013*p.Depth))*(.84+.3*Sin(time*1.5+p.Phase)+Sound.Pulse*.65);
            d.DrawEllipse(Tint(ColorAt(p.B),opacity),null,new Point(x,y),r,r);
        }
    }
    static StreamGeometry Path(int count,Func<int,Point> point,bool close=false)
    {
        var shape=new StreamGeometry();
        using(var c=shape.Open()){
            c.BeginFigure(point(0),close,close);
            for(int i=1;i<count;i++)c.LineTo(point(i),true,true);
        }
        shape.Freeze();return shape;
    }
    void Trace(DrawingContext d,Geometry path,int color,double width,double opacity=1)
    {
        if(style.Glow){
            d.DrawGeometry(null,Stroke(color,width*8,.085*opacity),path);
            d.DrawGeometry(null,Stroke(color,width*3,.22*opacity),path);
        }
        d.DrawGeometry(null,Stroke(color,width,opacity),path);
    }
    void Bars(DrawingContext d,bool mirror)
    {
        int n=style.Density;
        double x=w*.074,length=w-2*x,baseline=h*(mirror?.52:.72),step=length/n,width=Max(.7,step*.68);
        double span=h*(mirror?.31:.44);
        if(style.Glow){
            d.DrawEllipse(Tint(spark,.23+Sound.Level*.26),null,new Point(cx,baseline),length*.69,u*.21);
        }
        for(int i=0;i<n;i++){
            double f=i/(double)(n-1),a=Sound.Band(f);
            double height=Max(u*.0035,span*a);
            double px=x+step*(i+.5);
            var ink=ColorAt(f);
            d.DrawRectangle(ink,null,new Rect(px-width/2,baseline-height,width,height));
            if(mirror){
                d.DrawRectangle(Tint(ColorAt(1-f),.72),null,new Rect(px-width/2,baseline+2,width,Max(u*.003,span*Sound.Band(1-f))));
            }else{
                double cap=Sound.Caps[(int)Round(f*(SpectrumFrame.Bands-1))]*span;
                d.DrawRectangle(ink,null,new Rect(px-width/2,baseline-cap-u*.012,width,Max(.8,u*.0025)));
                d.DrawRectangle(Tint(ink,.16),null,new Rect(px-width/2,baseline+3,width,Max(.1,height*.23)));
            }
        }
    }
    Point Polar(double angle,double r)=>new(cx+r*Cos(angle),cy+r*Sin(angle));
    void Ring(DrawingContext d,bool orbit)
    {
        int n=style.Density*2;
        double r=u*(.228+.021*Sound.Bass+.009*Sound.Pulse),rot=Sound.Time*.11;
        if(style.Glow){
            d.DrawEllipse(Tint(spark,.13+.2*Sound.Bass),null,new Point(cx,cy),r*2.38,r*2.38);
        }
        double S(double a)=>Pow(Abs(Sin((a+PI/2)*.5)),.72);
        if(orbit){
            for(int j=0;j<4;j++){
                int row=j;double shift=j*1.5+rot;
                var orbitPath=Path(361,i=>{
                    double a=Tau*i/360,b=Sound.Band(S(a));
                    double v=.04*Sin(3*a+shift)+.025*Cos(6*a-shift*2)+.017*Sin(11*a+Sound.Time*1.45);
                    return Polar(a,r*(1.085+.053*row+v*(1+2.54*Sound.Bass)+b*(.12+.04*row)));
                });
                Trace(d,orbitPath,j%2==0?-2:-1,Max(.7,u*.0026),1-j*.18);
                var dot=Polar(shift*1.87,r*(1.13+row*.06));
                double radius=u*(.004+.007*Sound.Bass);
                if(style.Glow)d.DrawEllipse(spark,null,dot,radius*7,radius*7);
                d.DrawEllipse(ColorAt(j/3d),null,dot,radius,radius);
            }
        }else{
            double step=Tau/n,width=Max(.8,Round(r*step*.58*16)/16);
            for(int i=0;i<n;i++){
                double a=step*i-PI/2,f=S(a),b=Sound.Band(f);
                int color=(int)(80+80*Sin(a+rot));
                double height=u*(.004+.141*b)*(1+Sound.Pulse*.21);
                double start=r+u*.017;
                if(style.Glow&&b>.06){
                    d.DrawLine(Stroke(color,width*1.87,.16),Polar(a,start),Polar(a,start+height));
                }
                d.DrawLine(Stroke(color,width),Polar(a,start),Polar(a,start+height));
            }
        }
        d.DrawEllipse(Tint(B("#040D1B"),.5),Stroke(-1,Max(.7,u*.0022),.5),new(cx,cy),r,r);
        d.DrawEllipse(null,Stroke(-2,Max(.6,u*.0013),.52),new(cx,cy),r*.953,r*.953);
        double dotRadius=Max(1,u*.0042);
        d.DrawEllipse(Brushes.White,null,Polar(Tau*progress-PI/2,r),dotRadius,dotRadius);
        if(!style.ShowTitle||caption.Length+style.Artist.Length==0){
            var line=Path(169,i=>{
                double f=i/168d;
                return new(cx+(f-.5)*r*1.5,cy-Sound.Audio[Sound.Audio.Length-338+i*2]*r*.68);
            });
            Trace(d,line,-1,Max(.8,u*.0027));
        }
    }
    void Wave(DrawingContext d)
    {
        int n=Min(1800,Max(300,style.Density*13)),step=Max(1,1800/n);
        double scale=style.Sensitivity*.01;
        for(int j=0;j<2;j++){
            double center=h*(.385+j*.27);
            var line=Path(n,i=>{
                double f=i/(n-1d),v=Sound.Audio[Sound.Audio.Length-(n-i)*2*step+j];
                return new(w*(.058+.884*f),center-h*.124*Tanh(v*scale*3.25)*Pow(Sin(f*PI),.3));
            });
            Trace(d,line,j==0?-1:-2,Max(.8,u*.0024),.95);
        }
    }
    void Ribbon(DrawingContext d)
    {
        int count=160;
        for(int j=0;j<7;j++){
            int row=j;
            double t=Sound.Time*.88+j*.6;
            double Y(double f)=>h*.52+u*(Sin(Tau*f+t)*.087+Sin(f*Tau*1.59-t)*.045+.031*(row-3)+(.5-Sound.Band(f))*(row-3)*.058);
            var body=Path(count,i=>new Point(w*i/(count-1),Y(i/(count-1d))));
            d.DrawGeometry(null,Stroke(-1,Max(.8,u*.0016),.15),body);
            int n=Min((int)(style.Density*1.3),150);
            for(int i=0;i<n;i++){
                var dot=dots[j*n+i];
                double f=(dot.A+Sound.Time*(.021+.031*dot.Speed))%1,v=Sound.Band(f);
                double y=Y(f)+u*(dot.B-.5)*(.064+.36*v);
                double r=Max(.65,u*(.001+.004*dot.Depth))*(1+v);
                Point p=new(f*w,y);
                if(style.Glow&&dot.Depth>.82)d.DrawEllipse(spark,null,p,r*4,r*4);
                d.DrawEllipse(ColorAt(f),null,p,r,r);
            }
        }
    }
    void Mountains(DrawingContext d)
    {
        const int layers=8;
        for(int j=0;j<layers;j++){
            int count=style.Density*2,layer=j;
            double shift=Sound.Time*.35+j*.68;
            Point P(int i){
                if(i==count)return new(w,h+2);
                if(i==count+1)return new(0,h+2);
                double f=i/(count-1d),k=Abs(Cos(f*PI+shift*.28));
                double y=.445+layer*.066-Sound.Band(k)*.21+.045*Sin(f*9+shift)+.027*Cos(f*15-shift);
                return new(w*f,h*y);
            }
            var field=Path(count+2,P,true);
            d.DrawGeometry(Tint(background,.62),null,field);
            d.DrawGeometry(Tint(ColorAt(j/7d),.1),null,field);
            Trace(d,Path(count,P),j*22,Max(.7,u*.00145),.72);
        }
    }
    void Stereo(DrawingContext d)
    {
        var center=new Point(cx,cy);double radius=u*.319;
        for(int i=1;i<=4;i++)d.DrawEllipse(null,Stroke(30,Max(.5,u*.0008),.26),center,i*radius*.25,i*radius*.25);
        for(int i=0;i<4;i++)d.DrawLine(Stroke(40,.8,.26),Polar(i*PI/4,radius),Polar(i*PI/4+PI,radius));
        double gain=style.Sensitivity*.0185;
        for(int i=0;i<5;i++){
            int start=Sound.Audio.Length-2400+i*480;
            var scope=Path(240,j=>{
                double l=Sound.Audio[start+j*2],r=Sound.Audio[start+j*2+1];
                return new(cx+radius*Tanh((l-r)*gain),cy-radius*Tanh((l+r)*gain));
            });
            Trace(d,scope,40*i,Max(.65,u*.0015),.12+.17*i);
        }
        if(w>u*1.31)for(int i=0;i<2;i++){
            double x=cx+(2*i-1)*w*.32;
            int n=Clamp(style.Density/2,12,60);
            int active=(int)Ceiling((i==0?Sound.Left:Sound.Right)*n);
            for(int j=0;j<n;j++){
                double y=cy+radius-j*2*radius/n;
                d.DrawRectangle(j<active?ColorAt(j/(double)n):B("#20436177"),null,new Rect(x-u*.014,y,u*.028,1.4*radius/n));
            }
        }
    }
    void Labels(DrawingContext d,bool center)
    {
        double margin=w*.063;
        void Text(string value,double x,double y,double width,double size,Brush ink,bool bold=false,bool centered=false,bool mono=false)
        {
            if(string.IsNullOrWhiteSpace(value))return;
            var typeface=new Typeface(mono?Mono:Face,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);
            var ft=new FormattedText(value,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,typeface,size,ink,1);
            if(ft.Width>width)ft.SetFontSize(Max(size*.54,size*width/ft.Width));
            ft.MaxTextWidth=Max(1,width);ft.MaxLineCount=1;ft.Trimming=TextTrimming.CharacterEllipsis;
            if(centered)ft.TextAlignment=TextAlignment.Center;
            d.DrawText(ft,new(x,Max(0,y-ft.Height*.5)));
        }
        double font=Max(6,u*.022);
        if(style.ShowTitle){
            if(center){
                double width=u*.38;
                Text(caption,cx-width/2,cy-(style.Artist.Length>0?u*.02:0),width,Max(10,u*.044),Brushes.White,true,true);
                Text(style.Artist,cx-width/2,cy+u*.033,width,font,inks[0],false,true);
            }else{
                Text(caption,margin,h*.108,w*.72,Max(10,u*.055),Brushes.White,true);
                Text(style.Artist,margin,h*.167,w*.72,font*1.15,inks[0]);
            }
        }
        if(style.Sections&&section.Length>0)Text(section,w*.72,h*.111,w*.22,font*1.28,inks[0],true,true);
        if(style.Progress){
            double length=w-2*margin,y=h*.923;
            d.DrawRectangle(B("#44EBF3FF"),null,new Rect(margin,y,length,Max(.8,u*.002)));
            if(progress>0)d.DrawRectangle(gradient,null,new Rect(margin,y,length*progress,Max(.8,u*.002)));
            double r=Max(1,u*.0045);
            d.DrawEllipse(Brushes.White,null,new Point(margin+length*progress,y),r,r);
            Text($"{(int)(elapsed/60):00}:{(int)elapsed%60:00}",margin,y-font*.97,w*.33,font,Brushes.White,true,false,true);
        }
    }
}
