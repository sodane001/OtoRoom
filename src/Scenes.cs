using static System.Math;
namespace OtoRoom;

// Time and seeded points are the only motion sources. Seeking to a frame
// in a film gives the same composition regardless of the preview rate.
internal sealed partial class SpectralArt
{
    void City(DrawingContext d)
    {
        int n=13+style.Density/3;
        double step=w/n,water=h*.684,t=Sound.Time;
        var night=Tint(Brushes.Black,.54);
        for(int layer=0;layer<2;layer++){
            double z=layer==0?.73:1;
            for(int i=0;i<=n;i++){
                var star=dots[i+layer*n];
                double f=i/(double)n,x=(i-layer*.48)*step,a=Sound.Band(f),width=step*.93;
                double height=h*(.046+.19*star.B+a*.254)*z,top=water-height;
                int c=(int)(160*f);
                if(layer==1&&style.Glow)d.DrawEllipse(Tint(spark,.25+a*.42),null,new(x+width/2,top),step*2,step*2);
                var block=new Rect(x,top,width,height);
                d.DrawRectangle(Tint(inks[c],layer==0?.16:.29),null,block);
                d.DrawRectangle(night,null,block);
                if(star.Depth>.71){
                    d.DrawLine(Stroke(c,Max(.6,u*.0015)),new(x+.5*width,top),new(x+.5*width,top-u*.034));
                    d.DrawEllipse(inks[155],null,new(x+.5*width,top-u*.034),u*.003,u*.003);
                }
                d.DrawRectangle(Tint(inks[c],z),null,new Rect(x,top,width,Max(1,u*.003)));
                if(layer==0)continue;
                double dy=Max(u*.012,height/18);
                for(int j=1;j*dy<height-dy*.5;j++){
                    var light=dots[(i*29+j)%dots.Length];
                    if(light.A>.47+.46*a)continue;
                    double len=width*(light.Depth>.57?.74:.31),dx=light.Speed>.52?.9*width-len:.11*width;
                    d.DrawRectangle(Tint(inks[c],.42+light.B*.56),null,new Rect(x+dx,top+j*dy,len,dy*.46));
                }
                for(int j=0;j<10;j++){
                    double r=j/10d;
                    d.DrawRectangle(Tint(inks[c],(.33+a*.45)*(1-r)),null,
                        new Rect(x+step*.4*Sin(j*4+t*2+i),water+u*.006+r*height*.45,width,u*.003));
                }
            }
        }
        d.DrawRectangle(gradient,null,new Rect(0,water,w,Max(1,u*.003)));
    }

    void Sunset(DrawingContext d)
    {
        double y=h*.577,t=Sound.Time,r=u*(.178+.038*Sound.Bass);
        if(style.Glow)d.DrawEllipse(Tint(spark,.68),null,new(cx,y-r*.67),r*2.5,r*2.5);
        d.PushClip(new EllipseGeometry(new(cx,y-r*.71),r,r));
        for(int i=0;i<26;i++){
            double dy=r*1.71/26,ratio=i/25d;
            d.DrawRectangle(ColorAt(ratio),null,new Rect(cx-r,y-r*1.71+i*dy,2*r,dy*(1-.69*ratio*ratio)+.25));
        }
        d.Pop();
        int n=style.Density;
        for(int side=-1;side<=1;side+=2){
            var peaks=Path(n+2,i=>{
                if(i>n)return new(cx*(1+side),y);
                double f=i/(double)n,b=Sound.Band(side<0?f:1-f);
                return new(cx*(1+side*f),y-u*f*(.11+.27*b+.061*Sin(12*f+t*side*.33)+.034*Sin(43*f)));
            },true);
            d.DrawGeometry(Tint(Brushes.Black,.76),Stroke(side==1?144:48,Max(.8,u*.0026)),peaks);
        }
        double offset=(t*.81)%1;
        for(int i=-14;i<=14;i++)
            d.DrawLine(Stroke(138,Max(.6,u*.0017),.53),new(cx+i*u*.017,y),new(cx+i*w*.107,h));
        for(int j=0;j<18;j++){
            double f=(j+offset)/18,py=y+(h-y)*f*f*f;
            d.DrawLine(Stroke((int)(158*f),Max(.8,u*.002),.35+.6*f),new(0,py),new(w,py));
        }
        d.DrawRectangle(reverse,null,new(0,y,w,Max(1,u*.004)));
    }

    void Kaleidoscope(DrawingContext d)
    {
        int petals=6+style.Density/14;
        for(int layer=0;layer<7;layer++){
            double spin=Sound.Time*(layer%2==0?.104:-.093)+layer*.19;
            var flower=Path(petals*36,i=>{
                double a=Tau*i/(petals*36),lobe=(1+Cos(a*petals+layer*.33))*.5;
                double b=Sound.Band(lobe);
                return Polar(a+spin,u*(.192+layer*.015+lobe*(.06+b*.099)+Sound.Pulse*.012));
            },true);
            Trace(d,flower,layer*26,Max(.7,u*(layer%3==0?.0026:.0012)),.75);
        }
        for(int i=0;i<petals;i++){
            double a=Tau*i/petals+Sound.Time*.104;
            double r=u*(.33+.105*Sound.Band(i/(double)petals));
            d.DrawEllipse(inks[i*160/petals],null,Polar(a,r),u*.005,u*.005);
        }
    }

    void Tunnel(DrawingContext d)
    {
        int sides=6+style.Density/34,rows=14+style.Density/8;
        for(int j=0;j<rows;j++){
            double f=(j+Sound.Time*.83%1)/rows,a=Sound.Time*.13+f*.72;
            double radius=u*(.206+f*f*.93+.036*Sound.Band(f));
            var polygon=Path(sides,k=>Polar(a+Tau*k/sides,radius),true);
            double fade=Min(1,Min(f,1-f)*8);
            Trace(d,polygon,(int)(160*f),Max(.68,u*(.0016+f*f*.004)),fade*(.47+Sound.Level*.5));
        }
    }

    void Meteors(DrawingContext d)
    {
        for(int i=0;i<style.Density*3;i++){
            var star=dots[i];
            double f=star.A,b=Sound.Band(f),y=((star.B+Sound.Time*(.074+star.Speed*.22))%1)*1.44-.12;
            double len=u*(.027+star.Depth*.078+.164*b),r=u*(.001+star.Depth*.0028);
            var p=new Point(((f+1.35-y*.36*u/w)%1)*w,y*h);
            int color=(int)(160*f);
            for(int j=0;j<6;j++){
                Point At(double a)=>new(p.X+len*.36*a,p.Y-len*a);
                d.DrawLine(Stroke(color,Max(.6,Round(r*2)*.5),(.23+.68*b)*(1-j/6d)),At(j/6d),At((j+1)/6d));
            }
            if(style.Glow&&star.Depth>.75)d.DrawEllipse(Tint(spark,.46+b*.5),null,p,r*15,r*15);
            d.DrawEllipse(inks[color],null,p,r,r);
        }
    }

    void Butterfly(DrawingContext d)
    {
        int rows=7+style.Density/12;
        double scale=Min(w*.124,h*.113),phase=Sound.Time*.56;
        for(int i=0;i<rows;i++){
            double ratio=i/(double)rows,depth=.67+.306*ratio;
            var wing=Path(465,j=>{
                double a=j*Tau/464;
                double wing=Exp(Cos(a))-2*Cos(4*a)+.21*Sin(7*a+phase);
                double b=Sound.Band(Abs(Sin(a*2)));
                double r=scale*depth*(1+.18*b+.067*Sin(phase+ratio*5))*wing;
                return new(cx+r*Sin(a)*(1+.084*Sin(phase*2)),h*.56-r*Cos(a)*.76);
            },true);
            Trace(d,wing,(int)(160*ratio),Max(.6,u*.0018),.42+.45*ratio);
        }
    }

    void MatrixMeter(DrawingContext d)
    {
        int columns=12+style.Density/2,rows=24;
        double sx=w*.868/columns,sy=h*.546/rows;
        for(int i=0;i<columns;i++){
            double f=i/(columns-1d),a=Sound.Band(f),x=w*.066+sx*i;
            int cap=(int)Round((rows-1)*Sound.Caps[(int)Round(f*(SpectrumFrame.Bands-1))]);
            if(style.Glow)d.DrawEllipse(Tint(spark,.17+.25*a),null,new(x+sx*.45,h*.777-sy*cap),sx*1.54,sy*3);
            for(int j=0;j<rows;j++){
                var color=ColorAt(j/(rows-1d));
                var rect=new Rect(x,h*.775-sy*j,sx*.81,sy*.74);
                d.DrawRectangle(j==cap?Brushes.White:j<=a*rows?color:Tint(color,.112),null,rect);
            }
        }
    }

    void Galaxy(DrawingContext d)
    {
        double t=Sound.Time;
        for(int i=0;i<style.Density*6;i++){
            var p=dots[i];
            double f=p.A,b=Sound.Band(f),r=(.03+f*.57)*u;
            double a=f*6.3+t*(.17-.102*f)+Tau*(i%4)/4+.49*(p.B-.5);
            double x=r*Cos(a),y=r*Sin(a)*(.37+.09*Sound.Width)+u*(p.Depth-.5)*(.076+b*.19);
            var pt=new Point(cx+x*.943+y*.333,cy-x*.333+y*.943);
            double radius=u*(.0008+p.Speed*.0025+.0031*b);
            if(style.Glow&&i%5==0)d.DrawEllipse(Tint(spark,.39+b*.42),null,pt,radius*9,radius*9);
            d.DrawEllipse(ColorAt(f),null,pt,Max(.55,radius),Max(.55,radius));
        }
        d.DrawEllipse(spark,null,new(cx,cy),u*(.11+.117*Sound.Bass),u*(.09+.09*Sound.Bass));
    }

    void Vinyl(DrawingContext d)
    {
        var center=new Point(cx,cy);
        double spin=Sound.Time*Tau*33.333/60;
        d.DrawEllipse(Tint(Brushes.Black,.86),Stroke(-1,u*.004),center,u*.397,u*.397);
        for(int j=0;j<47;j++){
            double radius=u*(.22+j*.00357);
            d.DrawEllipse(null,Stroke(-3,Max(.45,u*.001),j%4==0?.146:.069),center,radius,radius);
        }
        for(int i=0;i<2;i++){
            double a=spin+i*PI;
            d.DrawGeometry(Tint(Brushes.White,.09),null,Path(28,j=>{
                bool outer=j<14;
                return Polar(a+.013*(outer?j:27-j),u*(outer?.39:.213));
            },true));
        }
        for(int j=0;j<style.Density;j++){
            double f=j/(double)style.Density,a=Tau*f+spin*.08;
            d.DrawLine(Stroke((int)(160*f),u*.0035,.91),Polar(a,u*.237),Polar(a,u*(.244+.141*Sound.Band(f))));
        }
        d.DrawEllipse(Tint(reverse,.32),Stroke(-1,u*.0027),center,u*.21,u*.21);
        d.DrawEllipse(inks[0],null,Polar(spin,u*.177),u*.008,u*.008);
        Point needle=Polar(-.41,u*(.374-progress*.112)),arm=Polar(-.73,u*.54);
        d.DrawLine(Stroke(-3,u*.012,.82),arm,needle);
        d.DrawEllipse(inks[48],Stroke(-3,u*.003),arm,u*.028,u*.028);
        d.DrawEllipse(inks[104],null,needle,u*.013,u*.013);
    }

    void Aurora(DrawingContext d)
    {
        int strips=style.Density*3;
        for(int layer=0;layer<3;layer++){
            double t=Sound.Time*(.23+.125*layer);
            double Y(double f)=>h*(.521+layer*.071+.089*Sin(f*Tau+t+layer)+.054*Cos(13*f-t)+.027*Sin(21*f+1.7*t));
            for(int i=0;i<strips;i++){
                double f=i/(double)strips,x=f*w,y=Y(f),a=Sound.Band(f);
                double length=h*(.083+.071*Sin(f*Tau*1.5+t)+.32*a);
                int color=(int)(160*(layer+f)/3);
                for(int k=0;k<5;k++)
                    d.DrawLine(Stroke(color,w/strips+.4,(.106+.1*a)*(1-k*.2)),new(x,y-length*k/5),new(x,y-length*(k+1)/5));
            }
            Trace(d,Path(260,i=>new(w*i/259,Y(i/259d))),layer*80,Max(.8,u*.0021),.88);
        }
    }
}
