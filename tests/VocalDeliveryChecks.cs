using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using static ExtendedChecks;
static partial class Studio14Checks
{
    static async Task Delivery(Studio s,Action<string> view)
    {
        s.New();var bank=TestVoice();s.AddSinger(bank.Ref.Id,0);
        s.Edit(()=>{
            s.Item.Name="歌い方の指定";s.Item.Span=960;s.Item.VoiceStyle=VoiceStyle.Manual;
            int[] keys=[60,62,64,67,65,64,62,62,60,62];
            string[] syllables=["あ","い","み","く","う","あ","い","う","R","っ"];
            for(int i=0;i<10;i++){
                s.Current.Add(i*96,keys[i],96,94);
                var n=s.Item.Notes[^1];n.Lyric=syllables[i];n.Detune=5;n.Slide=-33;n.Vibrato=21;
                n.Tuning=new(){Pitch=new PitchEnvelope([new(340,11),new(660,-10)])};
            }
            var b=s.Item.Copy();b.Name="続き";b.Tick=960;
            foreach(var n in b.Notes)n.Tick+=960;
            s.Current.Items.Add(b);
        });
        s.Workspace.Activate("utau");view("");
        var button=Named(s,"選択調声 ▾");
        void Pick(params Note[] notes){
            s.Selected.Clear();foreach(var n in notes)s.Selected.Add(n);s.UpdateSelection();
        }
        VoiceCurve Curve(Note n)=>s.NoteCurve(s.Item,n);
        List<Note> A()=>s.Item.Notes;
        List<Note> B()=>s.Current.Items.Last().Notes;
        void Direction(string label){
            var option=s.DeliveryMenu().Items.OfType<MenuItem>().Single(v=>v.Header.ToString()==label);
            Require(option.IsEnabled,label);option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,option));
        }
        Pick();
        Check(!button.IsEnabled&&await s.ApplyDelivery(_=>VocalDelivery.Strong)==0,"no selection never silently changes the entire item");
        Pick(A()[8],A()[9]);Check(!button.IsEnabled,"rests and glottal closures are skipped");
        Pick(A()[1],A()[3],A()[8],B()[0]);
        Check(button.IsEnabled&&s.NoteMenu().Items[0] is MenuItem {Header:"選択調声　3 音"}&&
            s.VoiceStyleMenu().Items[0] is MenuItem {Header:"選択調声　3 音"},"the roll context menu and automatic tuning both expose the selected voices");
        var hand=A()[1].Tune;
        foreach(var style in new[]{VocalDelivery.Whisper,VocalDelivery.Emotional}){
            Direction(style.Label);
            Check(A()[1].Delivery==style&&A()[3].Delivery==style&&B()[0].Delivery==style&&
                A().Concat(B()).Count(n=>n.Delivery!=null)==3&&A()[1].Tune==hand&&A()[1].Vibrato==21,
                "selection and manual edits preserved for "+style.Style);
            Check(s.DeliveryMenu().Items.OfType<MenuItem>().Single(v=>v.IsChecked).Header.ToString()==style.Label,
                "menu reflects "+style.Style);
            s.Undo();
            Check(A().Concat(B()).All(n=>n.Delivery==null)&&s.DeliverySelection().Length==3,"undo "+style.Style);
        }
        Direction("力強く");
        Check(A()[1].Delivery==VocalDelivery.Strong&&A()[3].Delivery==B()[0].Delivery&&
             A().Concat(B()).Count(n=>n.Delivery!=null)==3,"a selection across two items changes exactly three sung notes");
        Check(s.Item.VoiceStyle==VoiceStyle.Manual&&Curve(A()[1]).Auto>1&&Curve(A()[1]).Phrase.Active&&Curve(A()[2]).Auto==0,
            "local expression overrides item-level Manual while neighbours retain it");
        Check(A()[1].Tune==hand&&A()[1].Velocity==94&&A()[1].Vibrato==21&&A()[1].Slide==-33&&A()[1].Detune==5,"manual pitch, velocity and vibrato survive local direction");
        s.Undo();
        Check(s.Selected.Count==4&&A().Concat(B()).All(n=>n.Delivery==null),"one undo restores directions and cross-item selection");
        s.Undo(true);Pick(A()[0],A()[1],A()[4]);Direction("弱く");
        Check(Curve(A()[0]).Style==VoiceStyle.Soft&&Curve(A()[0]).Level(.2)<.82,"soft delivery changes the rendered envelope");
        Direction("だんだん強く");
        Check(A()[0].Delivery.Power==75&&A()[1].Delivery.Power==85&&A()[4].Delivery.Power==125&&A()[4].Delivery.Style==VoiceStyle.Soft,"crescendo uses note time and retains the articulation");
        Direction("だんだん弱く");
        Check(A()[0].Delivery.Power==125&&A()[1].Delivery.Power==110&&A()[4].Delivery.Power==75,"diminuendo in time order");
        Direction("選択の指定を解除");Check(A()[1].Delivery==null&&Curve(A()[1]).Auto==0&&A()[3].Delivery==VocalDelivery.Strong,"clear restores item inheritance only for selected notes");
        Pick(A()[5],A()[6]);Direction("弱く");Pick(A()[2]);Direction("自然に");
        Check(A()[2].Delivery==VocalDelivery.Natural&&A()[5].Delivery==VocalDelivery.Soft,"natural and soft directions coexist");
        s.VocalRoll.Center();view("Delivery");
        s.Song.Save(Folder+"delivery.otoroom");var copy=Song.Load(Folder+"delivery.otoroom").Tracks[s.Index].Item;
        Check(copy.Notes.Select(n=>n.Delivery).SequenceEqual(A().Select(n=>n.Delivery))&&copy.Notes[2].Tune==hand,"project restores both automatic and manual controls");
        Ust.Save(Folder+"delivery.ust",s.Item,s.Song.Bpm);var ust=Ust.Load(Folder+"delivery.ust",bank.Ref,out _);
        Check(ust.Notes.Take(8).Select(n=>n.Delivery).SequenceEqual(A().Take(8).Select(n=>n.Delivery)),"UST local expression round trip");
        copy.Notes[0].Delivery=new(Strength:151);Check(!copy.Valid(s.Song.Duration),"untrusted projects reject invalid note directions");
        s.SelectAllVocals(true);
        Check(await s.ApplyDelivery(_=>VocalDelivery.Straight)==16&&A().Concat(B()).Count(n=>n.Delivery==VocalDelivery.Straight)==16,"large selection pre-renders and commits in one edit");
        s.Undo();Check(A()[3].Delivery==VocalDelivery.Strong&&s.Selected.Count==20,"bulk direction undo preserves the entire selection");
        Pick(A()[0],A()[1],A()[2],A()[3],A()[4],A()[5],A()[6]);
        await CompareDelivery(s);
        Check(A()[0].Delivery.Power==125&&A()[6].Delivery.Power==75&&A()[2].Delivery.Style==VoiceStyle.Strong&&
            A()[7].Delivery==null&&B()[0].Delivery==VocalDelivery.Strong,"comparison dialog applies only its precise range");
        Check(A()[4].LongVowel&&A()[4].Lyric=="う"&&Curve(A()[4]).Held&&A().Count(n=>n.LongVowel)==1,
            "a comparison applies the chosen pronunciation and dynamics without replacing the lyric");
        Ust.Save(Folder+"reading.ust",s.Item,s.Song.Bpm);
        var held=Ust.Load(Folder+"reading.ust",bank.Ref,out _);
        Check(held.Notes[4].LongVowel&&held.Notes[4].Lyric=="う"&&held.Notes[4].Delivery==A()[4].Delivery,"restore held spelling and direction from UST");
        s.Undo();Check(s.Selected.Count==7&&A()[5].Delivery==VocalDelivery.Soft&&!A()[4].LongVowel,"comparison editor has one undo step");
        Pick(A()[3],A()[4],B()[4]);
        Check(s.VowelCandidates().SetEquals([A()[4],B()[4]])&&await s.HoldVowels(true)==2,"candidates across two items only link valid adjacent vowels");
        s.Song.Save(Folder+"reading.otoroom");var restored=Song.Load(Folder+"reading.otoroom").Tracks[s.Index];
        Check(restored.AllNotes.Count(n=>n.LongVowel)==2&&restored.Item.Notes[4].Lyric=="う","project keeps the chosen pronunciation separately from spelling");
        Pick(A()[4]);Check(await s.HoldVowels(false)==1&&!A()[4].LongVowel&&B()[4].LongVowel,"unlink only selected vowels");
        s.Undo();s.Undo();
        s.Edit(()=>{A()[0].Lyric="息1";A()[3].Lyric="ブレス";B()[3].Lyric="息２";});
        Pick();Check(button.IsEnabled,"breaths can be located without first selecting a note");
        Direction("ブレスだけを選択");
        Check(s.Selected.SetEquals(new[]{A()[0],A()[3]}),"select only breaths on the current item");
        Direction("同じトラックのブレスを選択");
        Check(s.Selected.SetEquals(new[]{A()[0],A()[3],B()[3]}),"find breaths across the vocal track");
        var prior=A().Concat(B()).Where(n=>!VocalBreath.Is(n)).Select(n=>n.Delivery).ToArray();
        Direction("弱く");
        Check(s.Selected.All(n=>n.Delivery==VocalDelivery.Soft)&&
            A().Concat(B()).Where(n=>!VocalBreath.Is(n)).Select(n=>n.Delivery).SequenceEqual(prior),"breath changes preserve every sung note");
        s.Undo();s.Undo();
    }
}
