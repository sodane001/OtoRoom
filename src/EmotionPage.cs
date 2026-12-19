using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed partial class VoiceLab
{
    bool across;
    CheckBox entirePhrase=null!;
    Button lower=null!,upper=null!,method=null!,revert=null!,deletePoint=null!;
    TextBlock amountName=null!,pointLabel=null!;
    readonly ValueBox tick=new(0,1000,0,64,"音符または選択範囲内の位置　0 が先頭、1000 が末尾"),
        weight=new(0,100,0,55,"上の歌い方が占める割合"),amount=new(-100,100,0,55);
    static readonly (string Label,EmotionCurve Curve)[] Presets=[
        ("ささやきから力強く",EmotionCurve.Rise()),
        ("語尾をそっと抜く",new(VoiceStyle.Whisper,VoiceStyle.Natural,[new(0,100),new(455,100,MotionKind.Ease),new(1000,6)])),
        ("静かに歌い、張って戻す",new(VoiceStyle.Soft,VoiceStyle.Strong,[new(0,8,MotionKind.Ease),new(550,100,MotionKind.Ease),new(1000,20)])),
        ("切ない余韻",new(VoiceStyle.Natural,VoiceStyle.Wistful,[new(0,0,MotionKind.Accelerate),new(630,97,MotionKind.Ease),new(1000,82)])),
        ("楽しさをはずませる",new(VoiceStyle.Natural,VoiceStyle.Happy,[new(0,10,MotionKind.Wave,Count:2),new(825,100,MotionKind.Ease),new(1000,52)])),
        ("悲しみから怒りへ",new(VoiceStyle.Sad,VoiceStyle.Angry,[new(0,0,MotionKind.Ease),new(390,14,MotionKind.Accelerate),new(820,100),new(1000,85)])),
        ("息を含んで感情を込める",EmotionCurve.Rise(VoiceStyle.Whisper,VoiceStyle.Emotional))
    ];
    static WrapPanel Flow(StackPanel root)=>root.Put(new WrapPanel{Margin=new(5,1,5,1)});
    static TextBlock Caption(Panel row,string text)=>row.Put(Label(text,12,Muted),margin:4);
    FrameworkElement EmotionPage()
    {
        var stack=new StackPanel{Margin=new(3,3,3,3)};
        var top=Flow(stack);
        top.Put(Btn(Pair("\uE8D4","カーブ例 ▾",Ink,12),()=>{},null,110,25,Edge),margin:2)
            .Click+=(o,_)=>ShowMenu((Button)o,List(Presets,x=>x.Label,Presets.FirstOrDefault(p=>p.Curve.Equals(Graph.Shape)),p=>Graph.Load(p.Curve)));
        Caption(top,"下");
        lower=top.Put(Picker(128,()=>StyleMenu(false)),margin:2);
        top.Put(Icon("\uE8AB",SwapStyles,"上下の歌い方を交換",29,13,Accent),margin:2);
        Caption(top,"上");upper=top.Put(Picker(128,()=>StyleMenu(true)),margin:2);
        entirePhrase=top.Put(Check("選択範囲を 1 つのカーブに",false,b=>{across=b;EditDraft();Position(studio.PositionTick);},
            "オフでは音符ごとに変化を繰り返します。オンでは選択範囲全体で 1 回の変化を付けます。"),margin:10);
        top.Put(Check("スナップ",true,b=>Graph.Snap=b,"1% 刻みで横位置を合わせます"),margin:4);
        stack.Put(Graph);Graph.Height=162;Graph.Margin=new(5,3,5,2);
        var row=Flow(stack);
        pointLabel=Caption(row,"◆ 1/2");pointLabel.Width=55;
        Caption(row,"位置");row.Put(tick,margin:2);Caption(row,"/ 1000　割合");row.Put(weight,margin:2);Caption(row,"%");
        Caption(row,"移動方法");method=row.Put(Picker(112,()=>MotionChoices.Menu(Graph.Current.Method,m=>
            Graph.Modify(Graph.Current with{Method=m,Count=m is MotionKind.Random or MotionKind.RandomSmooth&&Graph.Current.Count<=2?8:Graph.Current.Count}))),margin:2);
        amountName=Caption(row,"回数");row.Put(amount,margin:1);
        deletePoint=row.Put(Icon("\uE74D",()=>Graph.Delete(Graph.Index),"選択した点を削除",28,13),margin:1);
        revert=row.Put(Btn("点を戻す",Graph.UndoDraft,"編集中のカーブを 1 手戻す",73,24,Edge),margin:2);
        row.Put(Btn("元の設定",()=>{dirty=false;Sync(true);},"編集中のカーブを破棄して現在の歌声から読み直します",76,24,Edge),margin:2);
        tick.Edited+=t=>Graph.Modify(Graph.Current with{Tick=t});weight.Edited+=v=>Graph.Modify(Graph.Current with{Value=v});
        amount.Edited+=n=>Graph.Modify(Graph.Current.Method==MotionKind.Curve?Graph.Current with{Bend=n}:Graph.Current with{Count=n});
        Graph.Edited+=edited=>{
            if(edited)EditDraft();
            var p=Graph.Current;tick.Value=p.Tick;weight.Value=p.Value;
            ToolsUI.Name(lower,VocalDelivery.Of(Graph.Shape.Low).Label,"#8ADAE5");
            ToolsUI.Name(upper,VocalDelivery.Of(Graph.Shape.High).Label,"#FFC489");
            ToolsUI.Name(method,Motion.Methods[(int)p.Method]);method.ToolTip=MotionChoices.Hint(p.Method);
            pointLabel.Text=$"◆ {Graph.Index+1}/{Graph.Shape.Handles.Count}";
            pointLabel.ToolTip=$"時間 {p.Tick*.1:0.#}%　・　上の歌い方 {p.Value}%";
            bool bend=p.Method==MotionKind.Curve;
            amountName.Visibility=amount.Visibility=bend||p.Method>=MotionKind.Repeat?Visibility.Visible:Visibility.Collapsed;
            amount.MinValue=bend?-100:1;amount.MaxValue=bend?100:128;amount.Value=bend?p.Bend:p.Count;
            amountName.Text=bend?"曲がり":p.Method==MotionKind.Steps?"段数":"回数";
            amount.ToolTip=bend?"−100 ～ 100":"1 ～ 128";
            method.IsEnabled=amount.IsEnabled=Graph.Index<Graph.Shape.Handles.Count-1;
            if(!method.IsEnabled)ToolsUI.Name(method,"終点");
            deletePoint.IsEnabled=Graph.Shape.Handles.Count>1;revert.IsEnabled=Graph.CanUndo;
        };
        Graph.Load(Graph.Shape,0,true);
        return Scroll(stack);
    }
    ContextMenu StyleMenu(bool high)
    {
        var shape=Graph.Shape;
        return List(VocalDelivery.Expressive,d=>d.Label,VocalDelivery.Of(high?shape.High:shape.Low),d=>{
            var style=d.Style!.Value;
            if(style==(high?shape.Low:shape.High)){SwapStyles();return;}
            Graph.Load(new(high?shape.Low:style,high?style:shape.High,shape.Points,shape.Range),Graph.Index);
        },d=>"声量 "+d.Power+"%");
    }
    void SwapStyles()
    {
        var shape=Graph.Shape;Graph.Load(new(shape.High,shape.Low,shape.Points,shape.Range),Graph.Index);
    }
}
