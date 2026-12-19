using OtoRoom;
using System.Windows.Controls;
using static ExtendedChecks;

static partial class Studio16Checks
{
    static void MotionGroups(Studio s,Action<string> view)
    {
        var baseSong=ToneExample();
        MotionPoint[] initial=[new(0,20),new(48,90),new(96,45,MotionKind.Ease),new(144,125,MotionKind.Curve,43),
            new(192,45),new(336,135),new(384,20)];
        baseSong.Tracks[0].Item.Automation=[new("Gain",initial)];
        Reset(s,baseSong);
        int saved=s.GridTicks;s.GridTicks=24;
        s.OpenMotion("Gain");view("");
        var t=s.AutomationEditor;
        var toggle=Find<CheckBox>(t).Single(box=>box.Content as string=="範囲選択");
        var pen=Find<CheckBox>(t).Single(box=>box.Content as string=="ペン入力");
        pen.IsChecked=true;toggle.IsChecked=true;
        Check(t.RangeMode&&!t.Pencil,"mutually exclusive motion pencil and range tools");
        t.ChooseRange(192,96);view("MotionRange");
        Check(t.Selected.Tick==96&&t.Region==new MotionSpan(96,192),"reverse drag selects three points including the two ends");
        t.MoveRange(-150,-300);
        Check(t.Region==new MotionSpan(49,145)&&t.Lane.Points[2].Value==0&&t.Lane.Points[3].Value==80&&t.Lane.Points[1]==initial[1],"move selected group up to previous point, clamp as a unit");
        s.Undo();
        Check(t.Lane.Points.SequenceEqual(initial),"undo a whole group movement");
        t.ChooseRange(96,192);t.MoveRange(300,180);
        Check(t.Region==new MotionSpan(239,335)&&t.Lane.Points[3].Value==200&&t.Lane.Points[2].Value==120&&t.Lane.Points[5]==initial[5],"clamp at next point and value ceiling");
        s.Undo();
        t.ChooseRange(96,192);t.MotionKey("right");t.MotionKey("down");
        Check(t.Region==new MotionSpan(120,216)&&t.Selected.Value==44&&t.Lane.Points[3].Tick==168,"move by one step and one unit");
        t.SetMethod(MotionKind.Decelerate);
        Check(t.Lane.Points.Count(p=>p.Method==MotionKind.Decelerate)==3&&t.Lane.Points[1]==initial[1],"apply easing to selected points alone");
        t.MotionKey("cut");
        Check(t.Region==null&&t.Lane.Points.Length==4&&t.Lane.Points[2]==initial[5],"cut only the selected group");
        s.Seek(120);t.MotionKey("paste");
        Check(t.Region==new MotionSpan(120,216)&&t.Lane.Points[3].Method==MotionKind.Decelerate&&t.Lane.Points.Length==7,"restore range at transport");
        t.MotionKey("duplicate");
        Check(t.Region==new MotionSpan(216,312)&&t.Lane.Points.Length==9&&t.Lane.Points[5].Value==124&&t.Lane.Points[6].Tick==312,"duplicate at the end using a shared boundary");
        var repeated=t.Lane;
        t.MotionKey("duplicate");
        Check(t.Lane==repeated&&t.Region==new MotionSpan(216,312),"overlength duplication is atomic");
        t.MotionKey("copy");s.OpenMotion("Pan");s.Seek(48);t.MotionKey("paste");
        Check(t.Region==new MotionSpan(48,144)&&t.Lane.Key=="Pan"&&t.Lane.Points.Length==3&&t.Selected.Tick==48&&t.Selected.Value==-56,"rescale pasted points to other units and keep offsets");
        t.MotionKey("all");t.MotionKey("delete");
        Check(t.Lane==null&&s.Item.Automation.Single().Key=="Gain"&&s.Item.Notes.Count==1,"erase selected lane without deleting notes or volume");
        s.OpenMotion("Gain");t.ChooseRange(216,312);pen.IsChecked=true;
        Check(t.Region==null&&!t.RangeMode&&t.Pencil,"switching tools clears the selection");
        pen.IsChecked=false;
        t.PickPoint(t.Lane.Points[1]);t.MotionKey("cut");s.Seek(35);t.MotionKey("paste");
        Check(t.Region==new MotionSpan(35,35)&&t.Lane.Points.Length==9&&t.Lane.Points[1]==new MotionPoint(35,90),"single-point cut does not copy the entire curve");
        t.ClearRegion();t.MotionKey("copy");s.OpenMotion("Pan");t.MotionKey("paste");
        Check(t.Region==null&&t.Lane.Points.Length==9&&t.Lane.Points[1].Value==-10,"whole-curve clipboard remains length and unit aware");
        s.GridTicks=saved;Reset(s);
    }
}
