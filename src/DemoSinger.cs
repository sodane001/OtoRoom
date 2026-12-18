using static System.Math;
namespace OtoRoom;

internal sealed partial class VocalTake
{
    // "そよかぜ" is generated from scratch. A harmonic source excites a
    // simple vowel tract. Stops, nasals, fricatives and glides have separate
    // envelopes and spectra. Real UTAU libraries use the recorded samples.
    static float[] Cycle(string vowel,int period)
    {
        var (f1,f2,f3)=vowel switch{
            "i"=>(305,2420,3190),"u"=>(360,1380,2520),"e"=>(538,2050,2870),
            "o"=>(492,958,2570),"n"=>(255,990,2050),"r"=>(443,1550,1970),
            _=>(830,1320,2810)
        };
        double Peak(double hz,int center,double width)=>1/Sqrt(1+Pow((hz-center)/width,2));
        var y=new float[period];
        for(int h=1;h<=Min(44,period/3);h++){
            double hz=Rate*h/(double)period;
            double amp=(.19/h+1.04*Peak(hz,f1,100)+.72*Peak(hz,f2,113)+.26*Peak(hz,f3,176)+.055*Peak(hz,3900,220))/Pow(h,.68);
            if(vowel=="n")amp/=1+hz*hz/690000;
            double phase=.22*h-Atan((hz-f1)/100)-Atan((hz-f2)/113)-Atan((hz-f3)/176);
            for(int j=0;j<period;j++)y[j]+=(float)(amp*Sin(h*Tau*j/period+phase));
        }
        float scale=(float)Min(.71/y.Max(t=>Abs(t)),.285/Sqrt(y.Average(t=>t*t)));
        for(int j=0;j<period;j++)y[j]*=scale;
        return y;
    }
    static string Consonant(char c)=>c switch{
        'し'=>"sh",'ち'=>"ch",'つ'=>"ts",'じ' or 'ぢ'=>"j",'ふ'=>"f",'ひ'=>"hy",'っ'=>"q",
        _=>"かきくけこk".Contains(c)?"k":"がぎぐげごg".Contains(c)?"g":
           "たてとt".Contains(c)?"t":"だづでどd".Contains(c)?"d":"ぱぴぷぺぽp".Contains(c)?"p":
           "ばびぶべぼb".Contains(c)?"b":"さすせそs".Contains(c)?"s":"ざずぜぞz".Contains(c)?"z":
           "はへほh".Contains(c)?"h":"なにぬねのn".Contains(c)?"n":"まみむめもm".Contains(c)?"m":
           "らりるれろr".Contains(c)?"r":"やゆよy".Contains(c)?"y":"わw".Contains(c)?"w":""
    };
    public static VocalTake Example(string text,int pitch,string last)
    {
        string kana=Kana.Hiragana(text).ToLowerInvariant();
        string con=Consonant(kana.FirstOrDefault());
        string vowel=kana is "-" or "ー"&&last!="-"?last:Kana.Vowel(kana);
        bool glide=kana.Length>1&&"ゃゅょ".Contains(kana[^1]);
        int period=(int)Round(Rate/(440*Pow(2,(Clamp(pitch,44,77)-69)/12.0)));
        string key=$"{con}:{vowel}:{glide}:{period}";
        lock(demo){
            if(demo.TryGetValue(key,out var ready))return ready;
            if(demo.Count>=256)demo.Clear();
            bool nasal=con is "n" or "m",plosive=con is "k" or "t" or "p" or "g" or "d" or "b" or "ch" or "ts";
            bool voiced=con is "g" or "d" or "b" or "j" or "z";
            int pre=Ms(con switch{
                "sh" or "s" or "ch" or "ts"=>84,"hy" or "f" or "h"=>69,"j" or "z"=>61,
                "m" or "n"=>63,"w" or "y"=>53,"r"=>34,"q"=>80,""=>7,_=>44
            });
            var body=Cycle(vowel,period);
            var lead=Cycle(glide||con=="y"?"i":con=="w"?"u":con=="r"?"r":nasal||voiced?"n":vowel,period);
            var wave=new float[Rate/3];var rand=new Random(1391+period);
            double low=0,high=0;
            var (lo,hi)=con switch{
                "s" or "ts" or "z"=>(5100,11200),"sh" or "ch" or "j"=>(2560,7600),
                "hy" or "t" or "d"=>(2050,5900),"k" or "g"=>(1090,3900),"h" or "f"=>(430,2300),
                _=>(120,1450)
            };
            double g1=1-Exp(-Tau*lo/Rate),g2=1-Exp(-Tau*hi/Rate);
            double weight=con switch{
                "s" or "ts" or "sh" or "ch"=>.56,"f" or "hy"=>.39,"h"=>.31,"z" or "j"=>.33,
                "k" or "g" or "p" or "t" or "b" or "d"=>.7,_=>0
            };
            double blend=Ms(glide?51:con=="r"?18:nasal?31:24);
            for(int n=0;n<wave.Length;n++){
                double noise=rand.NextDouble()*2-1;low+=g1*(noise-low);high+=g2*(noise-high);
                double delay=plosive?.35*pre:0,part=Clamp((n-delay)/(pre-delay),0,1);
                double air=plosive&&con is not ("ts" or "ch")?n<delay?0:Exp(-part*6):Sin(PI*part);
                double bend=Clamp((n-pre+blend*.48)/blend,0,1);
                double k=.5-.5*Cos(bend*PI);
                double start=nasal?(con=="n"?.59:.47):voiced?.24:con is "w" or "y"?.77:con=="r"?(part<.51?.58:.07):glide?.46:0;
                double core=lead[n%period]*start*(1-k)+body[n%period]*k;
                double envelope=1-.09*Min(1,n/(double)wave.Length);
                wave[n]=(float)(con=="q"?0:core*envelope+(high-low)*(weight*air+.012*k));
            }
            return demo[key]=new(wave,pre+(int)blend,pre,Ms(nasal?29:14),period);
        }
    }
}
