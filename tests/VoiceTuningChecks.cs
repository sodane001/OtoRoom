using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Automation;
using static ExtendedChecks;

static class VoiceTuningChecks
{
    static void Curves()
    {
        var m=new MusicItem();
        var before=new Note{Tick=0,Length=96,Pitch=55,Lyric="あ"};
        var n=new Note{Tick=96,Length=96,Pitch=67,Lyric="い"};
        var after=new Note{Tick=192,Length=96,Pitch=69,Lyric="う"};
        var fast=VoiceCurve.Create(m,n,before,after,4800);
        var slow=VoiceCurve.Create(m,n,before,null,44100);
        Check(fast.Scoop<0&&fast.Scoop>slow.Scoop&&slow.Scoop<0,"fast leaps get shorter and shallower attacks");
        Check(Math.Abs(fast.Cents(fast.Length*.37))<1&&fast.Depth==0,"short note settles close to pitch without vibrato");
        Check(slow.Depth>15&&slow.Release<0&&fast.Release>0,"sustained vowel, phrase ending and upward anticipation");
        Check(fast.Cents(-fast.GlideSeconds,true)==-1200&&fast.GlideSeconds<=fast.Length*.33,"glide length limited by next syllable");
        before.Length=90;
        Check(VoiceCurve.Linked(before,n,x=>x*180)&&!VoiceCurve.Linked(before,n,x=>x*460),"small tick gaps are judged at the actual tempo");
        before.Length=97;
        Check(VoiceCurve.Linked(before,n,x=>x*240),"one tick overlap accepted");
        before.Lyric="R";Check(!VoiceCurve.Linked(before,n),"rest breaks the pitch transition");
        before.Lyric="あ";before.Length=99;
        Check(!VoiceCurve.Linked(before,n),"real harmony is not legato");
        m.VoiceStyle=VoiceStyle.Manual;
        var manual=VoiceCurve.Create(m,n,null,null,44100);
        Check(Enumerable.Range(0,41).All(i=>manual.Cents(i/40d)==0),"manual style disables automatic pitch");
        n.Vibrato=44;n.Slide=-90;
        n.Tuning=new(){StartPercent=60,RateTenths=50,AttackMs=100,Fall=100};
        manual=manual.WithNote(n);
        Check(Math.Abs(manual.Cents(.05)+45)<.01&&manual.Cents(.2)==0,"manual attack length");
        Check(manual.Cents(.6)==0&&Math.Abs(manual.Cents(.75)+44)<.01&&Math.Abs(manual.Cents(1)-100)<.01,"manual onset rate depth and tail");
        var prior=manual with{Tune=new(){Pitch=new([new(750,0),new(890,120),new(950,5)])},Slide=0,Vibrato=0};
        var joined=manual with{Pitch=prior.Pitch+3,Previous=-300,JoinFrames=7200,Tail=new(prior,44100)};
        Check(Math.Abs(joined.Cents(-.11,true)+180)<.01&&Math.Abs(joined.Cents(-.08,true)-joined.Cents(-.11,true))>45,"VCV keeps changing pitch while it carries a hand-drawn preceding vowel");
        var untrusted=new PitchPoint[]{new(250,55),new(750,-55)};
        var pitch=new PitchEnvelope(untrusted);untrusted[0]=new(0,0);
        Check(pitch.Evaluate(0)==0&&pitch.Evaluate(1)==0&&pitch.Evaluate(.25)==55&&pitch.Evaluate(.5)==0,"immutable pitch envelope and zero endpoints");
        Check(pitch.Equals(new PitchEnvelope([new(250,55),new(750,-55)])),"pitch values survive cache and copy comparisons");
        void Invalid(params PitchPoint[] bad){
            try{_ = new PitchEnvelope(bad);throw new Exception("bad pitch points accepted");}catch(InvalidDataException){}
        }
        Invalid();Invalid(new PitchPoint(1001,0));Invalid(new PitchPoint(500,-1201));Invalid(new(100,1),new(100,2));
        Invalid(Enumerable.Range(0,129).Select(i=>new PitchPoint(i,0)).ToArray());
        Check(new NoteTuning{RateTenths=19}.Valid()==false,"malformed pitches and settings refused");
        var rate=VocalSetting.All.Single(x=>x.Id==VocalControl.Rate);
        Check(rate.Parse("５．８")==58&&rate.Parse("12.1")==null&&rate.Parse("NaN")==null,"Japanese number input and bounds");
    }
    internal static void Run(Studio s,Action<string> layout,Action<UIElement,Key> key)
    {
        Curves();
        s.New();var bank=TestVoice();s.AddSinger(bank.Ref.Id,0);
        s.Edit(()=>{
            s.Song.Bars=8;s.Current.Name="ボーカル";s.Item.Name="メロディ A";s.Item.Span=768;
            int tick=0;
            foreach(var (p,l,w) in new[]{(60,96,"あ"),(64,192,"い"),(62,96,"う"),(67,144,"み"),(65,48,"く"),(64,192,"あ")}){
                s.Current.Add(tick,p,l);s.Item.Notes[^1].Lyric=w;tick+=l;
            }
            var b=s.Item.Copy();b.Name="メロディ B";b.Tick=768;
            foreach(var n in b.Notes){n.Tick+=768;n.Pitch+=2;}
            s.Current.Items.Add(b);
        });
        s.Workspace.Activate("utau");s.Selected.Clear();s.Selected.Add(s.Item.Notes[1]);s.UpdateSelection();layout("");
        Keyboard.ClearFocus();Check(s.RunGesture(Key.F10,ModifierKeys.Control),"open manual pitch panel via shortcut");layout("");
        var panel=s.Tuner;var chart=panel.Chart;
        Note Current()=>s.Selected.Single();
        VoiceCurve Actual()=>s.Audio.VoiceOf(s.Item).Curves[Current()].Curve;
        Check(panel.CurrentNote==Current()&&chart.IsVisible&&chart.ActualHeight>80,"dockable chart follows roll selection");
        Check(chart.Begin(chart.Cell(435,43)),"new control point");
        chart.Drag(chart.Cell(502,58),true);
        // Adding a curve puts pitch in manual mode, suppressing the learned deviation.
        var manualBase=Actual() with{Tune=Actual().Tune with{Pitch=new([new(0,0)])}};
        var intended=new PitchPoint(500,(int)Math.Round(60-manualBase.TotalCents(Actual().Length*.5)));
        Check(Math.Abs(panel.DisplayCurve.TotalCents(Actual().Length*.5)-60)<.51,"preview follows pointer under manual pitch precedence");
        Check(chart.Dragging&&Current().Tuning==null&&panel.DisplayCurve.Tune.Pitch.Points.Single()==intended,"live preview and grid snap without a commit");
        chart.End();layout("");
        Check(!chart.Dragging&&Current().Tune.Pitch.Points.Single().At==500&&Math.Abs(Actual().Cents(Actual().Length*.5)-60)<1,"chart agrees with rendered curve");
        s.Undo();layout("");
        Check(Current().Tuning==null&&Current()==panel.CurrentNote,"one undo restores note and selection");
        s.Undo(true);layout("");
        Check(Current().Tune.Pitch.Points.Single()==intended&&Current()==panel.CurrentNote,"redo restores selection and curve");
        chart.Begin(chart.Cell(500,60));chart.Drag(chart.Cell(670,15));Keyboard.ClearFocus();s.RunGesture(Key.Escape,0);
        Check(!chart.Dragging&&Current().Tune.Pitch.Points.Single().At==500&&panel.DisplayCurve==Actual(),"Escape cancels the draft only");
        chart.Begin(chart.Cell(500,60),true);
        Check(Current().Tuning==null&&Actual().Tune.Pitch==null,"right click deletes only the hit control point");
        panel.ApplyPitch(new([new(185,19),new(375,-31),new(605,31),new(843,-14)]));
        void Type(string name,string value,Key press=Key.Enter){
            layout("");var input=Find<TextBox>(panel).Single(t=>AutomationProperties.GetName(t)==name);
            input.Focus();input.Text=value;key(input,press);layout("");
        }
        Type("音程","２４");Check(Current().Detune==24,"keyboard cent entry");
        Type("音程","1250");Check(Current().Detune==24,"invalid pitch input leaves the note alone");
        Type("音程","17",Key.Up);Check(Current().Detune==18,"stepper");
        var slide=Find<Fader>(panel).ElementAt(1);
        slide.Value=-64;slide.Changed(-64);
        Check(panel.DisplayCurve.Scoop==-64&&Current().Slide==0,"fader previews its draft");
        slide.Done();Check(Current().Slide==-64&&Actual().Scoop==-64,"fader commit updates voice curve");
        Type("しゃくり","0");Check(Actual().Scoop==0&&Current().Tune.NoScoop,"manual zero mutes automatic attack");
        panel.Change(VocalSetting.All.Single(x=>x.Id==VocalControl.Scoop),null);
        Check(Actual().Scoop<0&&!Current().Tune.NoScoop,"reset only one control to automatic");
        panel.ApplyPreset("scoop");panel.ApplyPreset("light");
        panel.SelectTab(1);Type("速さ","５．８");Type("開始","49");
        Check(Current().Tune.RateTenths==58&&Current().Tune.StartPercent==49&&Current().Vibrato==22,"preset plus custom vibrato");
        Type("深さ","0");Check(Current().Tune.Straight&&Actual().Depth==0,"disable automatic vibrato");
        panel.SelectTab(2);Type("しゃくり時間","85");Type("強さ","109");
        Check(Current().Velocity==109&&Current().Tune.AttackMs==85,"strength and attack time");
        panel.SelectTab(1);Type("深さ","29");
        s.Width=1440;s.Height=900;s.VocalRoll.Center();layout("Tuning011");
        s.PlayVoiceSelection();var buffer=new float[22050];s.Audio.Read(buffer,0,buffer.Length);
        Check(s.Audio.PreviewSound==Synth.PhrasePreview&&buffer.Any(v=>Math.Abs(v)>.001f),"hear the tuned note alone");
        var kept=Current().Copy();int tickBefore=s.PositionTick;
        Keyboard.ClearFocus();Check(s.RunGesture(Key.Space,ModifierKeys.Control|ModifierKeys.Shift),"shortcut for comparison audition");
        float[] compare=new float[buffer.Length];s.Audio.Read(compare,0,compare.Length);
        Check(compare.Any(v=>Math.Abs(v)>.001f)&&!compare.SequenceEqual(buffer)&&Current().Tuning==kept.Tuning&&s.PositionTick==tickBefore,"compare with automatic pitch without moving transport or changing tuning");
        s.PlayVoiceSelection();Array.Clear(compare);s.Audio.Read(compare,0,compare.Length);
        Check(compare.SequenceEqual(buffer),"A/B audition restores the exact original signal");
        panel.ApplyPreset("lift");
        Check(s.Audio.PreviewSound!=Synth.PhrasePreview&&Current().Tune.Fall==72,"new edit stops stale preview");
        var root="checks/Tuning011/";Directory.CreateDirectory(root);
        s.Song.Save(root+"tuned.otoroom");var copy=Song.Load(root+"tuned.otoroom").Tracks[s.Index].Item;
        Check(copy.Notes[1].Tuning==Current().Tuning&&copy.Notes[1].Vibrato==29&&copy.Notes[1].Slide==-110,"project tuning round trip");
        Ust.Save(root+"tuned.ust",s.Item,s.Song.Bpm);var ust=Ust.Load(root+"tuned.ust",bank.Ref,out int bpm);
        Check(bpm==s.Song.Bpm&&ust.Notes[1].Tuning==Current().Tuning&&ust.Notes[1].Vibrato==29,"UST tuning round trip");
        File.WriteAllLines(root+"external.ust",new[]{"[#0000]","Length=480","NoteNum=65","VBR=48,200,44,15,15,0,0,0","[#TRACKEND]"});
        var ext=Ust.Load(root+"external.ust",bank.Ref,out _).Notes.Single();
        Check(ext.Tune.StartPercent==52&&ext.Tune.RateTenths==50&&ext.Vibrato==44,"read standard UST vibrato");
        panel.SelectTab(0);s.Width=960;s.Height=620;layout("TuningSmall011");
        Check(chart.ActualWidth>=230&&chart.ActualHeight>=90&&Find<Fader>(panel).All(f=>f.ActualWidth>=45),"compact panel controls remain operable");
        var view=Find<ScrollViewer>(panel).First();
        Check(view.ScrollableHeight<1&&view.ScrollableWidth<1,"no clipping in compact default layout");
        s.Width=1440;s.Height=900;
        var other=s.Current.Items.Last().Notes[2];
        panel.CopyTuning();
        s.Selected.Clear();s.Selected.Add(other);s.FocusRollItem(s.Current.Items.Last());layout("");
        panel.PasteTuning();
        Check(other.Tuning==s.Current.Items.First(m=>m.Vocal).Notes[1].Tuning&&other.Lyric=="う"&&other.Velocity!=109&&other.Length==96&&other.Slide==-110,"copy manual tuning only, even across parts and lengths");
        s.Undo();layout("");
        other=s.Current.Items.Last().Notes[2];
        s.FocusRollItem(s.Current.Items.First(m=>m.Vocal),true);
        s.Selected.Add(s.Item.Notes[1]);s.Selected.Add(other);s.UpdateSelection();layout("");
        panel.ApplyPreset("deep");
        Check(s.Selected.Count==2&&s.Selected.All(n=>n.Vibrato==50&&n.Tune.StartPercent==38)&&other.Tune.Pitch==null,"apply preset across singers preserving individual curves");
        panel.ApplyPitch(new([new(350,40)]));layout("TuningGroup011");
        Check(s.Selected.All(n=>n.Tune.Pitch.Points.Single().Cents==40),"multi edit at normalized position");
        s.PlayVoiceSelection();Check(s.Audio.PreviewSound==Synth.PhrasePreview,"multi-part voice audition");s.PlayVoiceSelection();
        s.Undo();layout("");
        Check(s.Selected.Count==2&&s.Selected.Count(n=>n.Tune.Pitch!=null)==1,"undo multi-part tuning retains both notes");
        panel.ApplyPreset("flat");Check(s.Selected.All(n=>n.Tune.Straight&&n.Tune.NoScoop&&n.Tuning.Pitch==null),"straight preset");
        var steady=panel.DisplayCurve;
        Check(Enumerable.Range(0,101).All(i=>steady.Cents(i*steady.Length*.01)==steady.Detune),"straight preset removes residual automatic drift");
        s.TuneSelected(n=>n.ClearTuning());
        Check(s.Selected.All(n=>n.Tuning==null&&n.Detune==0&&n.Vibrato==0&&n.Slide==0),"reset restores full automatic tuning");
        var instrumental=new MusicItem{Sound=0,Notes=[new(){Pitch=55,Tick=12,Length=72}]};
        s.Current.Items.Add(instrumental);
        s.Selected.Add(instrumental.Notes[0]);s.FocusRollItem(instrumental);
        s.OpenTuner();layout("");panel.ApplyPreset("deep");
        Check(s.Item.Vocal&&s.Selected.Count==3&&s.Selected.Count(n=>n.Vibrato==50)==2&&instrumental.Notes[0].Vibrato==0&&instrumental.Notes[0].Tuning==null,"mixed selection changes voices only");
        s.Workspace.Float("tune");layout("");
        Check(chart.IsVisible&&s.Workspace.Floating("tune"),"separate tuning window");
        s.Workspace.Float("tune");s.Workspace.Toggle("tune");layout("");
        Check(!chart.IsVisible,"hide tuning panel");
        s.Selected.Clear();s.UpdateSelection();s.Workspace.Activate("roll");s.OpenTuner();layout("");
        Check(s.Selected.Count==1&&s.Selected.Single()==panel.CurrentNote,"open tuner next to piano roll without selection");
        var parts=s.Current.Items.Where(m=>m.Vocal).ToArray();
        foreach(var source in parts){var extra=source.Copy();extra.Move(source.From+1536);s.Current.Items.Add(extra);}
        s.Selected.Clear();s.Selected.UnionWith(s.Current.Items.Where(m=>m.Vocal).SelectMany(m=>m.Notes));
        s.Commit();layout("");
        void WaitForVoice(){
            var start=Environment.TickCount64;
            while(!s.Workspace.IsEnabled&&Environment.TickCount64-start<15000){
                Pump(Task.Delay(8));
            }
            Check(s.Workspace.IsEnabled,"voice preparation returns control");
        }
        var original=s.Selected.ToDictionary(n=>n,n=>n.Tuning);
        panel.ApplyPreset("fall");
        Check(!s.Workspace.IsEnabled&&s.Selected.Count==24,"large tuning edit starts in background");
        Find<Button>(s).First(b=>b.Content as string=="中止").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForVoice();
        Check(original.All(x=>x.Key.Tuning==x.Value),"cancel leaves original tunings intact");
        bool atomic=false;
        void Ready(object _,DependencyPropertyChangedEventArgs e){
            if(e.NewValue is true)atomic=s.Selected.Count==24&&s.Selected.All(n=>n.Tune.Fall==-135);
        }
        s.Workspace.IsEnabledChanged+=Ready;
        panel.ApplyPreset("fall");WaitForVoice();
        s.Workspace.IsEnabledChanged-=Ready;
        Check(atomic,"no edit can intervene between preparation and committing the vocal changes");
        Check(s.Selected.All(n=>n.Tune.Fall==-135),"large tuning edit committed across all parts");
        s.Undo();layout("");
        Check(s.Selected.Count==24&&s.Selected.All(n=>n.Tune.Fall!=-135),"one undo restores whole batch");
    }
}
