using OtoRoom;
using System.Windows;
using System.Windows.Input;

static class RollChecks
{
    static void Test(bool pass,string name){if(!pass)throw new Exception(name);Console.WriteLine("OK   "+name);}
    public static void Run(Studio s,Action<string> layout,Action<UIElement,Key> press)
    {
        var r=s.Roll;
        var dock=s.Workspace;
        dock.Activate("roll");dock.Activate("actions");layout("");s.Seek(0);r.Start=0;r.Top=80;
        int total=s.Current.Notes.Count;
        void Mode(RollTool t){
            press(r,Key.D1+(int)t);
            Test(r.Tool==t&&s.Prefs.NoteTool==(int)t,"mode "+t);
        }
        void Click(int tick,int pitch,ModifierKeys key=0){r.Press(r.Cell(tick,pitch),MouseButton.Left,key);r.Release();}
        void Drag(int from,int a,int to,int b,ModifierKeys key=0){
            if(!r.Press(r.Cell(from,a),MouseButton.Left,key))throw new Exception("No roll gesture");
            r.MoveTo(r.Cell(to,b));r.Release();
        }
        Mode(RollTool.Select);Click(18,69);
        Test(s.Selected.Count==1&&s.Selected.Single().Tick==0,"select an existing note");
        Click(103,72,ModifierKeys.Control);Test(s.Selected.Count==2,"Ctrl+click adds note");
        Click(18,69,ModifierKeys.Control);Test(s.Selected.Count==1&&s.Selected.Single().Tick==96,"Ctrl+click removes note");
        Click(46,74);Test(s.Selected.Count==0&&s.Current.Notes.Count==total,"clicking empty space in Select mode adds nothing");
        Drag(13,74,126,69);Test(s.Selected.Count==2,"selection box from blank space");
        Mode(RollTool.Box);
        Drag(154,76,7,69);Test(s.Selected.Count==3&&s.Current.Notes[2].Tick==144,"reverse rectangle starts on an existing note");
        Drag(205,74,330,72,ModifierKeys.Control);Test(s.Selected.Count==5,"Ctrl adds a rectangle");
        Drag(215,74,268,74,ModifierKeys.Alt);Test(s.Selected.Count==4&&!s.Selected.Any(n=>n.Pitch==74),"Alt removes a rectangle");
        r.Press(r.Cell(10,78));r.MoveTo(r.Cell(421,68));layout("Selection");r.Release();layout("Operations");
        Mode(RollTool.Time);Drag(158,79,19,79);
        Test(s.Selected.Count==3&&s.Selected.Select(n=>n.Pitch).Distinct().Count()==3,"time range all pitches");
        var before=s.Selected.ToHashSet();r.Zoom(2);
        r.Press(r.Cell(5,75));r.MoveTo(new Point(r.ActualWidth+10,r.Cell(5,75).Y));
        for(int i=0;i<13;i++)r.ScrollSelection();
        Test(r.Start>0&&s.Selected.Any(n=>n.Tick>=3*s.Song.Bar)&&s.Selected.Any(n=>n.Tick==0),"range auto-scrolls beyond the viewport with fixed anchor");
        var scroll=r.Start;r.Wheel(-1,0,r.Cell(scroll+30,75));
        Test(r.Start>scroll&&s.Selected.Any(n=>n.Tick==0),"wheel pans during selection");
        press(r,Key.Escape);
        Test(s.Selected.SetEquals(before),"Escape restores selection before drag");
        r.Start=0;r.Zoom(0);
        Mode(RollTool.Select);Drag(18,69,42,70);
        Test(s.Selected.Count==3&&s.Current.Notes[0].Tick==24&&s.Current.Notes[1].Pitch==73,"drag selected group snapped to grid");
        s.Undo();r.Top=80;
        Drag(91,69,115,69);Test(s.Current.Notes[0].Length==116,"resize selected note by its right edge");
        s.Undo();r.Top=80;
        Mode(RollTool.Erase);Drag(5,69,349,69);
        Test(s.Current.Notes.Count==total-2,"erase drag interpolates skipped pointer events");
        s.Undo();r.Top=80;
        Test(s.Current.Notes.Count==total,"erase gesture undone in one step");
        s.Prefs.Save("checks/RollMode.json");
        Test(Preferences.Load("checks/RollMode.json").NoteTool==(int)RollTool.Erase,"remember roll editing mode");
        Mode(RollTool.Draw);Drag(24,73,120,73);
        Test(s.Current.Notes.Count==total+1&&s.Selected.Single().Length==96,"draw remains available");
        s.Undo();s.Selected.Clear();s.UpdateSelection();r.Center();dock.Restore();layout("");
    }
}
