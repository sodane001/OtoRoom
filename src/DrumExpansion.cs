using static System.Math;
namespace OtoRoom;

internal static class DrumExpansion
{
    internal const int Start=256;
    internal sealed record Kit(KitStyle Style,Instrument Info);
    static Kit Entry(KitStyle style,int program,string name,string tags,string detail)=>
        new(style,new(name,program,"ドラム","追加ドラム ビート キット "+tags,36){Detail=detail});
    // IDs and program changes are stable. A drum MIDI round trip uses channel 10.
    internal static readonly Kit[] All=[
        Entry(KitStyle.Funk,2,"ファンクキット","タイト ゴーストノート funk dry","締まったキックと高めのスネア。細かい裏拍に。"),
        Entry(KitStyle.PowerRock,3,"パワーロックキット","生ドラム バンド rock live","厚い胴鳴りのスネアと輪郭のはっきりしたタム。"),
        Entry(KitStyle.Metal,4,"メタルキット","ツーバス 高速 metal double kick","短く切れるツーバスと硬いビーターの打音。"),
        Entry(KitStyle.Jazz,5,"ジャズクラブキット","ジャズ スウィング ライド jazz ride","小口径のキックと、柔らかく響くライド。"),
        Entry(KitStyle.Soul,6,"ネオソウルキット","ソウル R&B 温かい neo soul","低く丸いキックと、布で抑えたスネアの響き。"),
        Entry(KitStyle.Cajon,7,"カホンセット","木箱 アコースティック 手打ち cajon","低音の板鳴りと、縁を叩いたときの響き線。"),
        Entry(KitStyle.DeepHouse,10,"ディープハウスキット","ハウス 四つ打ち deep house","深い低音のアタックと抜けのよい開ハイハット。"),
        Entry(KitStyle.Hard,11,"ハードスタイルキット","歪み キック EDM hardstyle","音程が急降下する歪んだキックと短いクラップ。"),
        Entry(KitStyle.Liquid,12,"ドラムンベースキット","ブレイクビーツ 高速 DnB liquid","短い打音と軽いハイハットで高速フレーズを刻みます。"),
        Entry(KitStyle.Dub,13,"ダブキット","レゲエ 深い 残響 reggae dub","長い低音の余韻に、乾いたリムと跳ねるタム。"),
        Entry(KitStyle.Glitch,14,"グリッチキット","電子 ノイズ IDM glitch digital","刻んだノイズと金属の共鳴を重ねた電子ドラム。"),
        Entry(KitStyle.Cinema,15,"シネマティックキット","劇伴 大太鼓 重厚 cinematic trailer","低い大太鼓と複数の打撃が重なる広い響き。")
    ];
}

static partial class Kits
{
    // The bass resonance and the wire/metal transient each have their own
    // clock. They remain independent of the swept drum head oscillators.
    static Hit Expanded(KitStyle style,int key,Hit h)
    {
        bool kick=Kick(key),snare=Snare(key),hat=Hat(key),tom=Tom(key),cymbal=Cymbal(key);
        bool shortHat=key!=46;
        void Bass(double start,double end,double time,double decay,double beater,double body,double tail){
            h.F0=start;h.F1=end;h.Sweep=time;h.ToneDecay=decay;
            h.Click=beater;h.Tone=1.12;h.Tone2=.19;h.Tone3=.075;h.Ratio3=2.35;h.Decay3=.05;
            h.Shell=body;h.ShellHz=end*.78;h.ShellDecay=decay*1.16;h.Length=tail;
        }
        void Rattle(double frequency,double decay,double timbre,double wire,double release){
            h.F1=frequency;h.F0=frequency*1.31;h.Sweep=.016;h.ToneDecay=decay;
            h.Ratio2=1.69;h.Decay2=decay*.81;h.NoiseMode=1;h.NoiseHz=timbre;
            h.Noise=wire;h.NoiseAttack=.0017;h.NoiseDecay=release;
            h.Length=Max(.25,Max(decay,release)*4.4);
        }
        void HatColor(double tone,double speed,double metal,double air){
            h.MetalHz=tone;h.MetalScale=speed;h.MetalDecay=metal;h.NoiseDecay=air;
            h.NoiseHz=tone*.91;h.Length=Max(.16,Max(air,metal)*4);
        }
        switch(style){
            case KitStyle.Funk:
                if(kick){Bass(188,63,.016,.106,.85,.19,.48);h.ClickHz=2700;}
                if(snare){Rattle(232,.065,5750,1.1,.083);h.Click=.72;h.NoiseQ=.83;h.Shell=.21;h.ShellHz=398;}
                if(tom){h.F1*=1.15;h.ToneDecay*=.56;h.Click=.55;}
                if(hat)HatColor(11200,1.18,shortHat?.026:.21,shortHat?.018:.135);
                if(cymbal){h.NoiseDecay*=.65;h.MetalDecay*=.77;}
                if(key==39){h.Bursts=2;h.BurstGap=.014;h.NoiseDecay=.068;h.NoiseHz=1650;}
                break;
            case KitStyle.PowerRock:
                if(kick){Bass(182,49,.026,.26,.83,.45,1.2);h.ClickHz=4050;h.Tone2=.35;}
                if(snare){Rattle(167,.156,3630,1.28,.225);h.Tone=1;h.Tone2=.59;h.Shell=.32;h.ShellHz=148;h.Drive=.5;}
                if(hat)HatColor(8880,.91,shortHat?.043:.43,shortHat?.047:.27);
                if(tom){h.Tone2=.55;h.Tone3=.23;h.Click=.61;h.NoiseDecay=.13;h.F1*=.91;}
                if(cymbal){h.MetalScale=.88;h.Noise*=1.15;h.MetalDecay*=1.28;}
                break;
            case KitStyle.Metal:
                if(kick){Bass(245,60,.011,.096,1.38,.28,.43);h.ClickHz=4900;h.Drive=.64;h.NoiseMode=1;h.NoiseHz=3800;h.Noise=.33;h.NoiseDecay=.013;}
                if(snare){Rattle(214,.082,6200,1.42,.124);h.Drive=.55;h.Click=.83;h.Tone2=.52;}
                if(tom){h.Click=1.05;h.Sweep=.028;h.ToneDecay*=.7;h.Drive=.35;}
                if(hat)HatColor(12200,1.41,shortHat?.021:.225,shortHat?.017:.19);
                if(cymbal){h.MetalScale=1.36;h.Click=.58;h.MetalDecay*=.69;h.NoiseDecay*=.74;}
                break;
            case KitStyle.Jazz:
                if(kick){Bass(121,82,.062,.29,.08,.11,1.24);h.Tone2=.42;h.Decay2=.18;h.Gain=.9;}
                if(snare){Rattle(202,.125,3920,.88,.172);h.NoiseAttack=.006;h.Click=.23;h.Tone=.47;}
                if(hat)HatColor(7890,1.04,shortHat?.068:.36,shortHat?.045:.32);
                if(cymbal){h.MetalScale=.76;h.MetalHz=6650;h.MetalDecay*=1.46;h.Noise*=.6;h.Shell=.11;h.ShellHz=704;h.ShellDecay=.42;h.Click=.24;}
                if(tom){h.Click=.14;h.F1*=1.21;h.ToneDecay*=1.17;}
                break;
            case KitStyle.Soul:
                if(kick){Bass(114,49,.036,.17,.18,.39,.82);h.ClickHz=1150;}
                if(snare){Rattle(151,.073,2770,.98,.101);h.NoiseAttack=.004;h.NoiseQ=.76;h.Click=.14;}
                if(hat){HatColor(7050,.74,shortHat?.028:.19,shortHat?.031:.17);h.Metal*=.55;}
                if(tom||cymbal){h.ToneDecay*=.7;h.MetalDecay*=.7;h.NoiseDecay*=.59;h.Click*=.4;}
                if(key==39){h.NoiseHz=930;h.NoiseQ=1.45;h.Bursts=3;h.BurstGap=.016;h.NoiseDecay=.07;}
                break;
            case KitStyle.Cajon:
                if(kick||tom){
                    double hz=kick?88:h.F1*1.46;
                    h=new(){F0=hz*1.18,F1=hz,Sweep=.014,ToneDecay=.121,Ratio2=1.42,Tone2=.43,Decay2=.068,Ratio3=2.49,Tone3=.3,
                        Decay3=.047,Noise=.45,NoiseMode=1,NoiseHz=970,NoiseDecay=.038,Click=.33,ClickHz=1430,Length=.54,Pan=h.Pan*.35};
                }
                if(snare||key==37){
                    Rattle(key==37?455:288,.043,3250,1.12,.088);
                    h.Tone=.42;h.Tone2=.29;h.Click=.68;h.ClickHz=2750;h.Bursts=2;h.BurstGap=.006;
                    if(key==37)h.Gain*=.55;
                }
                if(hat||cymbal){h.Metal=.1;h.NoiseMode=1;h.NoiseHz=7350;h.Noise=.69;h.NoiseAttack=.011;h.NoiseDecay=hat&&shortHat?.034:.14;}
                break;
            case KitStyle.DeepHouse:
                if(kick){Bass(160,46,.044,.245,.42,.27,1.05);h.Noise=0;h.Drive=.36;h.Tone2=.07;h.ClickHz=2040;}
                if(snare){Rattle(187,.07,2250,1.3,.127);h.NoiseQ=1.05;h.Bursts=3;h.BurstGap=.0075;}
                if(key==39){h.NoiseHz=1510;h.Bursts=5;h.NoiseDecay=.17;h.BurstGap=.008;h.Width=.36;}
                if(hat){HatColor(9100,1.32,shortHat?.038:.29,shortHat?.045:.245);h.NoiseAttack=shortHat?0:.008;}
                if(tom){h.F0=h.F1*1.95;h.Tone2=.05;h.Tone3=.03;h.Noise=0;h.Sweep=.078;h.Click=.12;}
                break;
            case KitStyle.Hard:
                if(kick){Bass(362,51,.043,.39,.71,.17,1.1);h.Tone2=.35;h.Ratio2=2.02;h.Decay2=.31;h.Drive=3.5;h.Crush=43;h.Gain*=.87;}
                if(snare){Rattle(246,.05,4300,1.36,.096);h.Drive=1.65;h.Metal=.23;h.MetalDecay=.05;}
                if(hat)HatColor(12400,1.53,shortHat?.023:.29,shortHat?.019:.156);
                if(tom){h.Sweep=.068;h.F0=h.F1*2.8;h.Drive=1.7;}
                if(key==39){h.Bursts=3;h.BurstGap=.006;h.NoiseDecay=.044;h.Drive=.68;}
                break;
            case KitStyle.Liquid:
                if(kick){Bass(193,57,.019,.117,.64,.31,.52);h.Tone2=.18;h.ClickHz=4700;h.Drive=.21;}
                if(snare){Rattle(202,.071,3250,1.28,.107);h.NoiseQ=.76;h.Tone2=.65;h.Click=.59;h.Crush=60;}
                if(hat){HatColor(10800,1.17,shortHat?.017:.162,shortHat?.022:.115);h.Metal*=.42;}
                if(cymbal||tom){h.Click+=.24;h.NoiseDecay*=.49;h.ToneDecay*=.65;h.MetalDecay*=.63;}
                break;
            case KitStyle.Dub:
                if(kick){Bass(117,39,.05,.53,.19,.48,2.22);h.Tone2=.28;h.ClickHz=980;h.Noise=.05;}
                if(snare||key==37){Rattle(key==37?468:231,.118,2900,.59,.079);h.Ratio2=2.58;h.Tone2=.59;h.Click=.72;h.ClickHz=2300;if(key==37)h.Gain*=.63;}
                if(tom){h.F0=h.F1*2.1;h.Sweep=.146;h.ToneDecay*=1.84;h.Length=2.8;h.Vibrato=.019;h.VibratoRate=6.5;}
                if(hat)HatColor(7300,.73,shortHat?.051:.24,shortHat?.034:.177);
                break;
            case KitStyle.Glitch:
                if(kick){Bass(282,67,.016,.118,.76,.09,.38);h.Square=.28;h.Vibrato=.12;h.VibratoRate=42;}
                if(snare||key==39){h.Tone=.34;h.Bursts=6;h.BurstGap=.017;h.NoiseHz=3720;h.NoiseDecay=.033;h.BurstDecay=.0022;}
                if(hat){h.Noise=.83;h.Metal=.58;h.Bursts=shortHat?2:5;h.BurstGap=.018;HatColor(7900,2.3,shortHat?.029:.121,shortHat?.02:.042);}
                if(tom||cymbal){h.MetalScale=1.74;h.Vibrato=.26;h.VibratoRate=28;h.MetalDecay*=.58;}
                h.Crush=9;break;
            case KitStyle.Cinema:
                if(kick){Bass(106,41,.105,.92,.23,.54,3.9);h.Tone2=.53;h.Decay2=.62;h.Tone3=.33;h.Decay3=.41;h.NoiseHz=465;h.Noise=.68;h.NoiseDecay=.36;h.Width=.19;h.Gain*=.88;}
                if(snare){Rattle(138,.21,2460,.88,.31);h.Bursts=4;h.BurstGap=.027;h.BurstDecay=.016;h.Tone2=.62;h.Width=.47;h.Length=1.84;}
                if(hat)HatColor(7230,.79,shortHat?.102:.49,shortHat?.068:.44);
                if(tom){h.F1*=.68;h.ToneDecay*=2.75;h.Noise=.42;h.NoiseDecay=.21;h.Length=3.7;h.Width=.28;}
                if(cymbal){h.MetalScale=.67;h.NoiseDecay*=1.9;h.MetalDecay*=1.99;h.Length=5.5;}
                break;
        }
        return h;
    }
}
