using static System.Math;
namespace OtoRoom;

internal static class MotionChoices
{
    internal static string Hint(MotionKind kind)=>kind switch{
        MotionKind.Linear=>"一定の速さで変化",
        MotionKind.Hold=>"次の点まで値を固定",
        MotionKind.Ease=>"ゆっくり始め、ゆっくり止める",
        MotionKind.Accelerate=>"だんだん速く",
        MotionKind.Decelerate=>"だんだん遅く",
        MotionKind.Curve=>"曲率で速さの偏りを調整",
        MotionKind.Smooth=>"前後の点を滑らかにつなぐ",
        MotionKind.Repeat=>"同じ向きに繰り返す",
        MotionKind.Return=>"直線で行き来する",
        MotionKind.Wave=>"波を描きながら往復",
        MotionKind.Steps=>"均等な段差で変化",
        MotionKind.Bounce=>"終点で小さく跳ね返る",
        MotionKind.Random=>"不規則に値を切り替える",
        MotionKind.RandomSmooth=>"不規則な値を曲線でつなぐ",
        _=>""
    };
    internal static ContextMenu Menu(MotionKind current,Action<MotionKind> choose)
    {
        var menu=ToolsUI.List(Enum.GetValues<MotionKind>(),k=>Motion.Methods[(int)k],current,choose,Hint);
        foreach(var k in Enum.GetValues<MotionKind>()){
            var option=(MenuItem)menu.Items[(int)k];
            var lane=new MotionLane("",[new(0,0,k,40,k is MotionKind.Random or MotionKind.RandomSmooth?8:3),new(96,100)]);
            var curve=new StreamGeometry();
            using(var c=curve.Open()){
                c.BeginFigure(new Point(1,19),false,false);
                for(int i=1;i<=96;i++)c.LineTo(new Point(1+i*.5,19-17*Clamp(lane.Value(i)*.01,0,1)),true,true);
            }
            curve.Freeze();
            var row=Row();
            row.Put(new System.Windows.Shapes.Path{Data=curve,Stroke=B(current==k?Accent:"#91C9CE"),
                StrokeThickness=1.45,StrokeLineJoin=PenLineJoin.Round,Width=53,Height=21});
            row.Put(Label(Motion.Methods[(int)k],12.5,current==k?Accent:Ink,current==k),margin:7);
            option.Header=row;
            System.Windows.Automation.AutomationProperties.SetName(option,Motion.Methods[(int)k]);
        }
        return menu;
    }
}
