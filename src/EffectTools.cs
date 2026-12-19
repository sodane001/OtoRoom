using System.Runtime.CompilerServices;
using static System.Math;
namespace OtoRoom;

public partial class Studio
{
    // The comparison slot is temporary UI state, scoped to one live effect instance.
    sealed class Variant
    {
        public FxSetting Other;
        public bool Second;
    }
    readonly ConditionalWeakTable<Effect,Variant> comparisons=new();
    internal void SetEffectControls(Effect fx,FxSetting settings)
    {
        if(!Chain.Contains(fx)||fx.External!=null||settings.Matches(fx))return;
        var test=fx.Copy();settings.Set(test);if(!test.Valid())throw new ArgumentOutOfRangeException(nameof(settings));
        Checkpoint();settings.Set(fx);Audio.UpdateEffect(Song,fx);UpdateTitle();EffectRack();
    }
    internal void CompareEffect(Effect fx)
    {
        var slots=comparisons.GetValue(fx,e=>new(){Other=new(e)});
        var previous=slots.Other;slots.Other=new(fx);slots.Second=!slots.Second;
        if(previous.Matches(fx))RefreshEffectPanel();
        else SetEffectControls(fx,previous);
    }
    Action RecipeBar(Effect fx,string tint)
    {
        var slots=comparisons.GetValue(fx,e=>new(){Other=new(e)});
        var bar=controlRack.Put(new DockPanel{Margin=new(0,0,0,4)});
        var ab=bar.Put(Btn(slots.Second?"B⇄A":"A⇄B",()=>CompareEffect(fx),
            "現在の設定を覚えて、もう一方の設定に切り替えます。比較用の設定は一時的に保持します。",43,25,slots.Second?"#5E4732":"#354853"),Dock.Right);
        ab.FontSize=11.5;ab.Foreground=B(slots.Second?"#FFCE89":tint);
        var row=bar.Put(new UniformGrid{Rows=1,Columns=2});
        var (first,second)=EffectPresets.Pair(fx.Kind);
        Button Make(FxRecipe p){
            var hint=p.Tip(fx.Info);
            var b=row.Put(Btn(Label(p.Name,11.5),()=>SetEffectControls(fx,p.Setting),hint,double.NaN,25,Field));
            b.Padding=new(3,0,3,0);b.Margin=new(0,0,3,0);
            return b;
        }
        var a=Make(first);var b=Make(second);
        void Paint(){
            ((TextBlock)a.Content).Foreground=B(first.Setting.Matches(fx)?tint:Ink);
            ((TextBlock)b.Content).Foreground=B(second.Setting.Matches(fx)?tint:Ink);
        }
        Paint();return Paint;
    }
    // Buttons are generated in display units. Tempo choices set the nearest
    // representable time or rate once, without changing the project's automation.
    internal static IEnumerable<(string Name,int Value)> QuickEffects(EffectInfo info,int bpm)
    {
        var spec=info.A;
        if(spec.Name is "間隔" or "断片" or "区間"||spec.Name=="速さ"&&spec.Unit==" Hz"){
            foreach(var (name,beats) in new[]{("1/32",.125),("1/16",.25),("1/8三",1d/3),("1/8",.5),("付点8",.75),("1/4",1d),("1/2",2d),("全音符",4d)}){
                double duration=beats*60/bpm;
                int n=(int)Round((spec.Unit==" Hz"?1/duration:duration*1000)/spec.Scale);
                if(n>=spec.Low&&n<=spec.High)yield return(name,n);
            }
            yield break;
        }
        (string,int)[] choices=info.Key switch {
            "formant"=>[("あ",0),("え",100),("い",200),("お",300),("う",400)],
            "humfilter"=>[("50 Hz",50),("60 Hz",60),("100 Hz",100),("120 Hz",120)],
            "comb" or "resonator" or "ring"=>[("C3",131),("G3",196),("A3",220),("C4",262),("A4",440),("C5",523)],
            "haas"=>[("−25",-250),("−10",-100),("中央",0),("+10",100),("+25",250)],
            "crush"=>[("4 bit",4),("6 bit",6),("8 bit",8),("12 bit",12),("16 bit",16)],
            "sampler"=>[("4k",4000),("8k",8000),("11k",11025),("16k",16000),("22k",22050)],
            "width" or "center"=>[("0%",0),("50%",50),("100%",100),("150%",150),("200%",200)],
            "gain" or "tilt" or "smile"=>[("−6",-6),("−3",-3),("0 dB",0),("+3",3),("+6",6)],
            "microshift" or "doubler"=>[("3 ct",3),("7 ct",7),("12 ct",12),("25 ct",25),("50 ct",50)],
            _ when spec.Unit==" 半音"=>[("−12",-12),("−5",-5),("+3",3),("+4",4),("+5",5),("+7",7),("+12",12)],
            _ when spec.Unit==" dB"&&spec.Low<=-18=>[("−48",-48),("−36",-36),("−24",-24),("−18",-18),("−12",-12),("−6",-6),("−1",-1)],
            _ when spec.Unit==" Hz"=>[("60",60),("120",120),("250",250),("500",500),("1k",1000),("2k",2000),("4k",4000),("8k",8000),("12k",12000)],
            _=>[]
        };
        foreach(var c in choices)if(c.Item2>=spec.Low&&c.Item2<=spec.High)yield return c;
    }
    Action EffectShortcuts(Effect fx,EffectGraph graph,string tint)
    {
        var info=fx.Info;var choices=QuickEffects(info,Song.TempoAt(PositionTick)).ToArray();
        if(choices.Length<2)return ()=>{};
        bool synced=info.A.Name is "間隔" or "断片" or "区間" or "速さ";
        var grid=controlRack.Put(new UniformGrid{Rows=1,Columns=choices.Length,Margin=new(0,3,0,0)});
        var buttons=new List<(Button Btn,int Value)>();
        foreach(var c in choices){
            string hint=(synced?$"現在の {Song.TempoAt(PositionTick)} BPM から換算　{c.Name.Replace("三","三連符")}　":"")+info.A.Name+"  "+info.A.Display(c.Value);
            var btn=grid.Put(Btn(c.Name,()=>{graph.Frequency?.Apply(c.Value);graph.Frequency?.Finish();},hint,double.NaN,22,Field));
            btn.FontSize=11;btn.Padding=new(0);btn.Margin=new(.5,0,.5,0);buttons.Add((btn,c.Value));
        }
        void Paint(){
            foreach(var (button,value) in buttons){button.Foreground=B(value==fx.A?tint:Ink);button.Background=B(value==fx.A?"#38454C":Field);}
        }
        Paint();return Paint;
    }
}
