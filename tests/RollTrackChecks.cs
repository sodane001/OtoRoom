using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Input;
using static ExtendedChecks;
static class RollTrackChecks
{
    internal static void Run(Studio s,Action<string> layout)
    {
        s.New();s.Workspace.Activate("roll");s.Workspace.Activate("track");layout("");
        var r=s.Roll;
        void Press(int tick,int p,ModifierKeys mods=0,MouseButton button=MouseButton.Left){r.Press(r.Cell(tick,p),button,mods);r.Release();}
        void Drag(int start,int pitch,int end,int to,ModifierKeys mod=0){
            Check(r.Press(r.Cell(start,pitch),MouseButton.Left,mod),"drag captured");r.MoveTo(r.Cell(end,to));r.Release();
        }
        void Mode(RollTool tool){s.SetRollTool(tool,false);r.Top=73;r.Start=0;}
        void KeyPress(Key key,ModifierKeys mods=ModifierKeys.Control){
            Keyboard.ClearFocus();
            Check(s.RunGesture(key,mods),"gesture "+key);
        }
        MusicItem Part(string name,int at,int pitch,int sound){
            var m=new MusicItem{Name=name,Tick=at,Span=384,Sound=sound,Effects=[Effect.Create("room",35)]};
            for(int i=0;i<4;i++)m.Notes.Add(new Note{Tick=at+96*i,Length=78,Pitch=pitch+new[]{0,2,4,2}[i],Velocity=86+i*9});
            return m;
        }
        void Example(){
            var t=s.Current;
            t.Name="主旋律";t.Items=[Part("グランドピアノ",0,60,0),Part("エレピ",384,65,1),Part("弦楽器",768,64,2),Part("ピアノ・後半",1152,62,0)];
            t.ActiveItem=0;s.Selected.Clear();s.ItemFocus=false;s.Song.Bars=8;
            s.Song.Tracks.Add(new Track{Items=[Part("別トラック",0,66,7)]});
            s.Commit();Mode(RollTool.Draw);layout("");
        }
        Example();var t=s.Current;
        r.Ghost=true;r.MoveTo(r.Cell(412,65));
        Check(r.ToolTip is string tip&&tip.Contains("エレピ")&&tip.Contains("F4"),"item and pitch hover for another part");
        Check(r.NoteAt(r.Cell(17,66)).Note==null,"other track ghosts cannot be edited");
        r.Ghost=false;
        Check(r.NoteAt(r.Cell(412,65)).Part==t.Items[1],"same-track notes stay active with ghost off");
        var first=t.Items[0];var second=t.Items[1];var note=second.Notes[0];
        Press(416,65);
        Check(s.Item==second&&s.Selected.Single()==note&&t.AllNotes.Count()==16&&r.Top==73,"pencil targets an existing note, no duplicate or viewport jump");
        Press(59,60,ModifierKeys.Control);
        Check(s.Item==first&&s.Selected.Count==2&&s.Selected.Contains(note),"control-click across parts");
        Mode(RollTool.Select);Drag(410,65,434,66);
        Check(first.Notes[0].Tick==24&&first.Notes[0].Pitch==61&&note.Tick==408&&note.Pitch==66&&s.Item==second,"move selection preserving both owners");
        Check(first.Sound!=second.Sound&&first.Effects[0]!=second.Effects[0],"audio routing remains item-specific");
        s.Undo();t=s.Current;Mode(RollTool.Draw);Drag(458,65,482,65);
        Check(t.Items[1].Notes[0].Length==102&&t.Items[0].Notes[0].Length==78,"resize other part in pencil mode");s.Undo();
        Mode(RollTool.Draw);Press(526,60);
        Check(s.Current.Items[1].Notes.Single(n=>n.Pitch==60).Tick==504&&s.Current.Items[0].Notes.Count==4,"draw routes by part bounds");
        s.Undo();Mode(RollTool.Draw);
        r.Press(r.VelocityCell(384,42));r.Release();
        Check(s.Item==s.Current.Items[1]&&s.Item.Notes[0].Velocity is 41 or 42&&s.Current.Items[0].Notes[0].Velocity==86,"edit another item's velocity");
        s.Undo();Mode(RollTool.Box);Drag(300,59,534,69);
        Check(s.Selected.Count==3&&s.Current.Items[0].Notes.Any(s.Selected.Contains)&&s.Current.Items[1].Notes.Any(s.Selected.Contains),"rectangle crosses part boundary");layout("RollAcross011");
        s.DeleteNotes();Check(s.Current.Items[0].Notes.Count==3&&s.Current.Items[1].Notes.Count==2,"batch delete from correct parts");s.Undo();
        Mode(RollTool.Time);Drag(460,70,299,70);
        Check(s.Selected.Count==2&&s.Selected.Any(n=>n.Tick==288)&&s.Selected.Any(n=>n.Tick==384),"time selection crosses parts");
        KeyPress(Key.D);Check(s.Current.Items[0].Notes.Count==5&&s.Current.Items[1].Notes.Count==5,"duplicate retains note owners");
        s.Undo();Mode(RollTool.Time);Drag(300,70,460,70);
        KeyPress(Key.X);s.Seek(700);KeyPress(Key.V);
        Check(s.Current.Items.Take(2).All(m=>m.Notes.Count==4&&m.Notes.Any(n=>n.Tick>690))&&s.Selected.Count==2,"cross-item cut and paste");
        s.Undo();s.Undo();s.Seek(1248);KeyPress(Key.V);
        Check(s.Current.Items[0].Notes.Count==5&&s.Current.Items[1].Notes.Count==5,"pasting after undo keeps both original owners");s.Undo();
        Mode(RollTool.Erase);Drag(301,62,411,65);
        Check(s.Current.Items.Take(2).All(m=>m.Notes.Count==3)&&s.Song.Tracks[1].Notes.Count==4,"eraser crosses parts only on this track");
        s.Undo();Mode(RollTool.Draw);Press(405,65,0,MouseButton.Right);
        Check(s.Current.Items[1].Notes.Count==3&&s.Current.Items[0].Notes.Count==4,"right-click targets owner");s.Undo();
        Mode(RollTool.Draw);r.Press(r.PartCell(505));r.Release();
        Check(s.Current.ActiveItem==1&&s.Selected.Count==0,"strip switches active part");
        KeyPress(Key.A);Check(s.Selected.Count==16,"select all music notes in track");
        s.RollScope(true);Check(s.Selected.Count==4&&r.NoteAt(r.Cell(12,60)).Note==null,"solo editing mode");
        s.RollScope(false);t=s.Current;
        t.Items.Add(Part("同じ高さ",384,65,9));s.Commit();Mode(RollTool.Draw);
        Check(r.NoteAt(r.Cell(409,65)).Part==t.Item,"topmost active item wins collisions");
        Press(409,65,ModifierKeys.Alt);Check(s.Item==t.Items[^1],"Alt-click reaches an obscured note");
        t.Items.Add(Part("もう一つ",384,65,10));
        Press(409,65,ModifierKeys.Alt);Check(s.Item==t.Items[1],"Alt walks through three layers");
        Press(409,65,ModifierKeys.Alt);Check(s.Item==t.Items[^1],"Alt wraps to another hidden note");
        r.Press(r.PartCell(440),MouseButton.Left,ModifierKeys.Alt);r.Release();
        Check(s.Item==t.Items[^2],"Alt cycles overlapping item headers");
        Mode(RollTool.Erase);Drag(410,65,433,65);
        Check(t.Items[^2].Notes.Count==3&&t.Items[1].Notes.Count==4&&t.Items[^1].Notes.Count==4,"one eraser pass preserves the notes below");
        s.Undo();t=s.Current;Check(t.Items.All(m=>m.Notes.Count==4),"undo restores layered notes");
        t.Items.RemoveRange(t.Items.Count-2,2);t.ActiveItem=0;s.Selected.Clear();
        var drum=Part("ドラム",768,42,11);drum.Notes[0].Pitch=60;t.Items.Add(drum);s.Commit();Mode(RollTool.Draw);
        Press(790,60);Check(s.Item==drum&&s.Selected.Single()==drum.Notes[0],"kit sharing the same track is editable");
        t.Items.Remove(drum);t.ActiveItem=0;s.Selected.Clear();
        var bank=TestVoice();
        var voice=Part("歌声",768,63,0);voice.Singer=bank.Ref.Id;voice.SingerName=bank.Ref.Name;
        foreach(var n in voice.Notes)n.Lyric="あ";
        t.Items[2]=voice;var voice2=voice.Copy();voice2.Name="歌声 2";voice2.Move(1152);t.Items[3]=voice2;
        s.Commit();Mode(RollTool.Draw);layout("");
        Press(791,63);layout("");
        Check(s.Item==voice&&s.Selected.Single().Lyric=="あ"&&s.VocalRoll.NotesFor(voice).Count==4,"switches to a vocal item's lyric editing context");
        s.Workspace.Activate("utau");layout("");var vocal=s.VocalRoll;
        vocal.Start=0;vocal.Top=73;
        Check(vocal.EditableItems().SequenceEqual(new[]{voice,voice2}),"UTAU shows vocal parts of current track only");
        vocal.Press(vocal.Cell(1160,63));vocal.Release();
        Check(s.Item==voice2&&s.Selected.Single()==voice2.Notes[0],"UTAU can directly edit sibling vocals");
        s.Workspace.Activate("roll");layout("");Mode(RollTool.Select);
        Press(12,60);layout("");
        Check(!s.Item.Vocal&&s.Selected.Single()==t.Items[0].Notes[0],"return to another instrument from lyrics");
        s.SelectPart(0,2,false,false);layout("");r.Start=0;r.Top=72;r.InvalidateVisual();layout("TrackMix011");
        var saved=Path.Combine(Studio.SettingsFolder,"分けたまま.otoroom");
        Directory.CreateDirectory(Studio.SettingsFolder);s.Song.Save(saved);
        var loaded=Song.Load(saved);
        Check(loaded.Tracks[0].Items.Count==4&&loaded.Tracks[0].Items.All(m=>m.Notes.Count==4&&m.Effects.Count==1)&&loaded.Tracks[0].Items[2].Singer==bank.Ref.Id,"round trip preserves four owners, effects and singer");
    }
}
