using OtoRoom;
using System.Windows.Input;
using static ExtendedChecks;
using static System.Math;
static partial class Studio16Checks
{
    static void DrumChecks(Studio s,Action<string> view)
    {
        var song=new Song{Bpm=120,Bars=3,TempoMap=[new(384,148,3,4)]};
        var t=song.Tracks[0];t.Name="ビート";t.Sound=11;t.Item.Span=384;
        t.Add(0,36,8,112);t.Add(192,36,12,100);t.Add(96,38,12);t.Add(288,38,12);
        t.Add(287,46,11,106);
        t.Item.BeatGrid=new BeatLayout(24,60);
        t.Items.Add(new MusicItem{Tick=384,Span=288,Sound=11,Notes=BeatSequence.Preset(2,3,4).Notes(1,384)});
        Reset(s,song);s.Workspace.Activate("roll");s.GridTicks=24;
        var r=s.Roll;r.Start=0;r.Tool=RollTool.Draw;view("");r.Center();
        Check(r.DrumMode&&r.DrumCell(0,36).Y<r.DrumCell(0,38).Y&&r.DrumCell(0,38).Y<r.DrumCell(0,42).Y,
            "kit opens in beat row order");
        void Tap(int tick,int key,MouseButton b=MouseButton.Left){
            r.Press(r.DrumCell(tick,key),b);r.Release();
        }
        r.Press(r.DrumCell(0,42));r.MoveTo(r.DrumCell(360,42));r.Release();
        Check(s.Item.Notes.Count(n=>n.Pitch==42)==16&&s.Item.Notes.Any(n=>n.Tick==29&&n.Pitch==42)&&s.Item.Notes.Any(n=>n.Tick==287),
            "drag across 16 columns, preserve swing and off-grid imported hits");
        view("DrumRoll");
        s.Undo();Check(!s.Item.Notes.Any(n=>n.Pitch==42),"single undo reverses whole drum gesture");
        s.Undo(true);Tap(0,42);Check(!s.Item.Notes.Any(n=>n.Pitch==42&&n.Tick==0),"toggle hit off");
        Tap(0,42);Tap(24,42,MouseButton.Right);
        Check(s.Item.Notes.Count(n=>n.Pitch==42)==15&&s.Item.Notes.All(n=>n.Tick!=29),"right stroke removes swung hit in cell");
        r.Tool=RollTool.Box;r.Press(r.Cell(0,36));r.MoveTo(r.Cell(380,42));r.Release();
        Check(s.Selected.Count==19&&!s.Selected.Any(n=>n.Pitch==46),"box uses visible drum order");
        r.Tool=RollTool.Draw;
        var old=s.Current.Items[1].Notes.Count;
        Tap(408,42);
        Check(s.Current.ActiveItem==1&&Abs(old-s.Item.Notes.Count)==1,"step hit targets sibling under changed meter");
        r.UseDrumSteps(false);Check(!r.DrumMode,"toggle conventional kit roll");
        r.UseDrumSteps(true);s.SelectPart(0,0);r.Tool=RollTool.Draw;
        view("");Check(s.DrumVelocity.IsVisible,"step mode shows velocity instead of note length");
        var cell=r.DrumCell(0,42);int count=s.Item.Notes.Count;
        r.Press(cell,MouseButton.Left,ModifierKeys.Shift);r.Release();
        Check(s.Item.Notes.Count==count&&s.Item.Notes.Single(n=>n.Pitch==42&&n.Tick==0).Velocity==122,"accent existing step without deleting it");
        r.Press(cell,MouseButton.Left,ModifierKeys.Control);r.Release();
        Check(s.Item.Notes.Single(n=>n.Pitch==42&&n.Tick==0).Velocity==46,"ghost note reuses beat tool strength");
        r.Wheel(2,ModifierKeys.Control,cell);
        Check(s.Item.Notes.Single(n=>n.Pitch==42&&n.Tick==0).Velocity==56,"step Ctrl+wheel adjusts velocity");
        s.Undo();
        Check(s.Item.Notes.Single(n=>n.Pitch==42&&n.Tick==0).Velocity==46,"undo single strength adjustment");
        r.UseDrumSteps(false);view("");Check(!s.DrumVelocity.IsVisible,"regular drum view restores note length");
        r.UseDrumSteps(true);Reset(s);
    }
}
