using OtoRoom;
using System.IO;
using System.Windows.Controls;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static double ToneHz(float[] data,int from,int end)
    {
        int count=0,a=0,b=0;
        for(int i=from;i<end;i++)if(data[2*i]<0&&data[2*i+2]>=0){if(count++==0)a=i;b=i;}
        return count<2?0:(count-1)*44100d/(b-a);
    }
    internal static Song ToneExample()
    {
        var song=new Song{Bars=2,Bpm=120,TempoMap=[new(192,80)]};
        var t=song.Tracks[0];var m=t.Item;
        t.Name="中間点";m.Name="夕暮れのリード";m.Span=384;t.Sound=SynthBank.Start;t.Volume=50;
        t.Add(0,69,384,95);
        m.Tone=new SynthTone{Wave=0,Blend=100,Spread=0,Attack=1,Decay=15,Sustain=100};
        return song;
    }
    static void MotionUI(Studio s,Action<string> view)
    {
        Reset(s,ToneExample());
        s.Item.Effects.Add(Effect.Create("low"));
        s.OpenMotion("Gain");view("");
        var tool=s.AutomationEditor;
        s.Seek(96);tool.Insert();
        Check(s.Item.Automation?.Single().Points.Length==3&&tool.Selected.Tick==96,"button seeds both item edges and playhead");
        tool.PutPoint(tool.Selected with{Value=140});
        tool.PutPoint(new(384,0));tool.PutPoint(new(0,20,MotionKind.Ease));
        tool.PutPoint(new(192,85,MotionKind.Wave,0,3));tool.PutPoint(new(312,129,MotionKind.Decelerate));
        tool.Navigate(-1);
        Check(s.PositionTick==192&&tool.Selected.Method==MotionKind.Wave,"previous point selects, seeks, and displays outgoing curve");
        view("Motion");
        var r=s.Timeline.ItemRect(s.Item,0);
        var handle=new System.Windows.Point(r.X+r.Width*.5,r.Bottom-4);
        var free=System.Windows.Input.ModifierKeys.Alt;
        Check(s.Timeline.BeginMotionDrag(handle,false),"grab the selected timeline diamond");
        s.Timeline.DragMotion(handle+new System.Windows.Vector(r.Width*.125,0),free);
        Check(tool.Selected.Tick==192,"timeline drag leaves original values until commit");
        s.Timeline.EndMotionDrag(false);Check(tool.Selected.Tick==192,"Escape cancels motion gesture");
        s.Timeline.BeginMotionDrag(handle,false);
        s.Timeline.DragMotion(handle+new System.Windows.Vector(r.Width*.125,0),free);
        s.Timeline.EndMotionDrag(true);
        Check(Abs(tool.Selected.Tick-240)<=1&&tool.Selected.Value==85&&tool.Selected.Method==MotionKind.Wave&&s.Item.Span==384,
            "move a single point without moving the item, value or interpolation");
        s.Undo();Check(tool.Lane.Points.Any(p=>p.Tick==192)&&tool.Lane.Points.Length==5,"one undo reverses timeline gesture");
        var context=s.Timeline.AtMotion(s.ItemMenu(),new System.Windows.Point(r.X+r.Width*.375,r.Top+6));
        var add=(MenuItem)context.Items[0];add.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent,add));
        Check(Abs(tool.Selected.Tick-144)<2&&tool.Lane.Points.Length==6,"timeline context adds on active curve");
        s.Undo();tool.PickPoint(tool.Lane.Points.Single(p=>p.Tick==192));s.Seek(96);
        tool.SetMethod(MotionKind.Curve);tool.Shape.Value=65;
        s.OpenMotion("Cutoff");s.Seek(97);tool.Insert();
        Check(s.Item.Automation.Length==2&&tool.Current.Key=="Cutoff","synth lane independent from item gain");
        s.OpenMotion("A",s.Chain[0]);
        tool.Insert();tool.SetMethod(MotionKind.Accelerate);
        Check(s.Chain[0].Automation[0].Points[1].Method==MotionKind.Accelerate,"effect and synth owners stay separate");
        tool.Delete();Check(s.Chain[0].Automation[0].Points.Length==2,"remove selected point");
        s.Undo();Check(s.Chain[0].Automation[0].Points.Length==3&&tool.Lane.Points.Length==3,"undo reattaches to insert");
        s.Workspace.Activate("synth");view("MotionSynth");
        var blend=Find<Button>(s.Designer).Single(b=>b.Tag as string=="motion.Blend");
        Press(blend);view("");
        Check(tool.Current.Key=="Blend","synth header opens the matching lane");
        tool.Insert();view("");
        var linked=Find<Button>(s.Designer).Single(b=>b.Tag as string=="motion.Blend");
        Check(Find<TextBlock>(linked).Any(t=>t.Text=="◆"),"motion mark refreshes without changing the underlying dial value");
        s.ChooseEffect(s.Chain[0]);s.Workspace.Activate("fxpanel");view("");
        Press(Find<Button>(s).First(b=>b.IsVisible&&b.Tag as string=="motion.A"));view("");
        Check(tool.Current.Key=="A"&&tool.Lane==s.Chain[0].Automation[0],"effect label opens the selected effect's parameter lane");
        var methods=tool.MethodMenu().Items.OfType<MenuItem>().ToArray();
        Check(methods.Length==Motion.Methods.Length&&methods.All(o=>o.Header is StackPanel&&o.InputGestureText.Length>3),"each movement includes a diagram and usage hint");
        s.OpenMotion("B",s.Chain[0]);tool.Insert();view("");
        var amount=Find<TextBox>(tool.Amount).Single();
        amount.Text="１．２";Check(tool.Amount.Accept()&&tool.Selected.Value==12&&amount.Text=="1.2","enter displayed decimal resonance, including full-width input");
        amount.Text="1.23";Check(!tool.Amount.Accept()&&tool.Selected.Value==12,"guard against losing unrepresentable precision");
        s.OpenMotion("A",s.Chain[0]);
        view("");
        var trace=tool.Graph;var before=tool.Lane.Points.ToArray();
        trace.StartStroke(15,81);trace.StrokeTo(50,260);trace.EndStroke(false);
        Check(tool.Lane.Points.SequenceEqual(before),"cancel a pen gesture without changing the envelope");
        var toggle=Find<CheckBox>(tool).Single(b=>b.Content as string=="ペン入力");toggle.IsChecked=true;
        trace.StartStroke(20,148);
        for(int i=1;i<=70;i++){
            int value=(int)Round(155+7000*Pow(.5+.5*Cos(i*.14),2)*Sin(PI*i/71));
            trace.StrokeTo(20+5*i,value);
        }
        trace.EndStroke(true);view("MotionPen");
        Check(tool.Lane.Points.Length>60&&tool.Lane.Points[0]==before[0]&&tool.Lane.Points[^1]==before[^1]&&tool.Selected.Tick==370,
            "draw over just the requested range and keep boundary handles");
        toggle.IsChecked=false;s.Undo();
        Check(tool.Lane.Points.SequenceEqual(before),"undo an entire pen trace in one edit");
        s.ChooseEffect(s.Chain[0]);
        tool.PickPoint(tool.Lane.Points.Single(p=>p.Tick==97));
        int flat=s.Chain[0].A;
        tool.PutPoint(tool.Selected with{Value=4210});s.Seek(97);view("");
        var automationDial=Find<Dial>(s).Single(d=>d.IsVisible&&d.Tag as string=="point.A");
        Check(automationDial.Value==4210&&s.Chain[0].A==flat,"active effect knob shows the red-line value, not the stored constant");
        s.Seek(230);
        int moved=(int)Round(tool.Lane.Value(230));
        Check(automationDial.Value==moved&&moved!=4210,"moving the cursor updates the knob");
        automationDial.Apply(1600);s.Seek(310);automationDial.Apply(1300);automationDial.Finish();view("");
        Check(tool.Lane.Points.Length==4&&tool.Lane.Value(230)==1300&&s.Chain[0].A==flat,"a dial writes one point at the gesture start even as transport advances");
        s.Undo();view("");
        Check(tool.Lane.Points.Length==3&&tool.Lane.Value(97)==4210,"single undo for effect follow gesture");
        s.Workspace.Activate("synth");s.OpenMotion("Blend");s.Seek(97);view("");
        var blendDial=Find<Dial>(s.Designer).Single(d=>d.IsVisible&&d.Tag as string=="point.Blend");
        int blendBase=s.Item.Tone.Blend;
        blendDial.Apply(28);blendDial.Finish();view("");
        Check(tool.Lane.Value(97)==28&&s.Item.Tone.Blend==blendBase,"synth blending knob edits the active curve without baking it into the patch");
        var frozen=s.Item.ToneAt(97);
        Check(frozen.Blend==28&&frozen.Filter==1&&frozen.Valid()&&s.Item.Tone.Blend==blendBase,"synth keyboard takes a snapshot of the audible patch");
        s.Workspace.Activate("track");s.OpenMotion();s.Seek(192);view("");
        var fader=Find<Fader>(s).Single(f=>f.IsVisible&&f.Tag as string=="point.Gain");
        Check(fader.Value==85,"properties fader follows volume");
        var gainBefore=tool.Lane.Points.Single(p=>p.Tick==192);
        fader.Begin();fader.Changed(43);fader.Changed(37);fader.Done();view("");
        Check(s.Item.Gain==100&&tool.Lane.Value(192)==37&&tool.Lane.Points.Single(p=>p.Tick==192)==(gainBefore with{Value=37}),
            "properties edits retain the movement to the next point");
        s.Undo();view("");
        Check(tool.Lane.Value(192)==85,"properties gesture undoes as a unit");
        s.Workspace.Activate("motion");s.Workspace.Float("motion");view("");
        Check(s.Workspace.Floating("motion"),"automation editor floats");
        Reset(s);
    }
    static void MotionChecks(Studio s,Action<string> view)
    {
        var filter=Motion.Synth["Cutoff"];
        var axis=new MotionAxis(filter,true);
        Check(axis.Fraction(1000)>.5&&axis.Fraction(1000)<.6&&axis.Value(axis.Fraction(146))==146&&
            axis.Marks(4).Contains(1000),"filter axis uses decades and invertible frequency mapping");
        var zoom=axis.Zoom(.31,.5);
        Check(zoom.Value(.31)==axis.Value(.31)&&zoom.Zoom(.31,2)==axis,"vertical zoom is fixed under the mouse and reversible");
        var initialGain=new MotionLane("Gain",[new(0,100),new(5,78),new(20,170,MotionKind.Ease),new(96,85)]);
        var pen=new MotionPen(initialGain);
        foreach(int tick in new[]{4,5,6,7,8,9,13,20,10,20})pen.Trace(tick,tick*2);
        var result=pen.Result();
        Check(result.Points.Select(p=>p.Tick).SequenceEqual(new[]{0,4,20,96})&&result.Points[2].Method==MotionKind.Ease&&
            result.Value(14)==28&&initialGain.Points[1].Value==78,"pen simplifies collinear samples, preserves the outgoing method and the source");
        pen.Trace(17,20);pen.Trace(16,100);pen.Trace(14,110);pen.Trace(18,55);
        Check(!pen.Result().Points.Any(p=>p.Tick==16||p.Tick==17)&&pen.Result().Value(18)==55,"backtracking replaces the covered segment");
        var song=ToneExample();var t=song.Tracks[0];var m=t.Item;
        foreach(var method in Enum.GetValues<MotionKind>()){
            var curve=new MotionLane("Pan",[new(0,-96,method,68,3),new(96,60),new(192,100)]);
            Check(curve.Value(-10)==-96&&curve.Value(96)==60&&curve.Value(200)==100&&
                Enumerable.Range(0,10000).All(i=>curve.Value(i*.0096) is >=-96 and <=60),"bounded movement "+method);
        }
        var varying=new MotionLane("Pitch",[new(0,0,MotionKind.RandomSmooth,0,12),new(384,1200)]);
        var path=Enumerable.Range(0,384).Select(i=>varying.Value(i)).ToArray();
        Check(path.SequenceEqual(Enumerable.Range(0,384).Reverse().Select(i=>varying.Value(i)).Reverse())&&
            path.Zip(path.Skip(1)).Any(n=>n.First>n.Second),"reproducible random motion in either scrub direction");
        m.Automation=[new("Gain",[new(144,100),new(140,20)])];Check(!m.Valid(384),"reject unsorted points");
        m.Automation=[new("Pan",[new(32,101)])];Check(!m.Valid(384),"reject unsafe pan");
        m.Automation=[new("Pitch",[new(0,0),new(96,0),new(144,1200),new(288,1200)])];
        var pitch=Render(song,131,until:384);
        double first=ToneHz(pitch,4000,18100),second=ToneHz(pitch,37100,69600);
        Console.WriteLine($"Pitch {first:0.00} -> {second:0.00}");
        Check(Abs(first-440)<.2&&Abs(second-880)<.3,"held synth bends one octave and stays in tune");
        Check(pitch.SequenceEqual(Render(song,512,until:384)),"phase and pitch independent of sound driver buffer");
        m.Gain=0;
        m.SetLane("Gain",new("Gain",[new(0,0),new(96,100),new(192,100),new(288,0),new(384,0)]));
        m.SetLane("Pan",new("Pan",[new(0,-100,MotionKind.Hold),new(144,100),new(192,100)]));
        var data=Render(song,until:384);
        Check(Rms(data,600,1400)*9<Rms(data,16000,20000)&&Rms(data,18000,28000,1)<1e-8&&
            Rms(data,35300,44800)<1e-8&&Rms(data,35300,44800,1)>.04&&Rms(data,80000,90000,1)<1e-8,"gain from silence, hard pan, tempo-aware fade to silence");
        m.Gain=100;m.Automation=null;
        var trim=Effect.Create("gain",0);
        trim.Automation=[new("Mix",[new(0,100),new(235,100),new(288,0)]),new("A",[new(0,-18),new(96,-18),new(160,6),new(250,6)])];
        m.Effects.Add(trim);
        data=Render(song,until:384);
        double before=Rms(data,1100,11200),after=Rms(data,40000,50000),dry=Rms(data,82300,89300);
        Check(after>before*14&&dry>before*7&&after>dry*1.75,"effect starts from dry base, sweeps gain and returns dry");
        Check(data.SequenceEqual(Render(song,79,until:384)),"insert automation independent of buffer size");
        m.SetLane("Cutoff",new("Cutoff",[new(0,18000),new(144,18000),new(210,54),new(384,54)]));
        trim.Enabled=false;data=Render(song,until:384);
        Check(Rms(data,1100,11200)>Rms(data,84000,94000)*20,"synth filter opens and closes without retriggering a note");
        m.SetLane("Pitch",new("Pitch",[new(0,-300),new(250,320)]));
        var copy=m.Copy();copy.Move(104);
        Check(copy.Automation[0].Value(100)==m.Automation[0].Value(100)&&copy.Automation!=m.Automation&&copy.Effects[0].Automation[0].Points!=trim.Automation[0].Points,"copy moves with independent automation");
        copy.Resize(184,480);
        Check(copy.Automation[1].Value(0)==m.Automation[1].Value(80)&&copy.Effects[0].Automation[1].Value(70)==trim.Automation[1].Value(150),"left trim moves all local curves");
        copy.Resize(104,488);
        Check(copy.Automation[0].Points.SequenceEqual(m.Automation[0].Points),"restore trim restores original points");
        trim.Enabled=true;
        song.Save(Root+"Motion.otoroom");var loaded=Song.Load(Root+"Motion.otoroom");
        Check(Render(song).SequenceEqual(Render(loaded)),"automation project roundtrip including insert and synth curves");
        Synth.Export(song,Root+"Motion.wav");
        var source=AudioAsset.Read(Root+"Motion.wav");var clip=AudioClip.Create(source,"自動化");
        clip.Frames=song.Frame(384);clip.Automation=[new("Gain",[new(0,0),new(48,100)]),new("Pan",[new(0,100),new(192,100)])];
        clip.Gain=0;var part=t.Item;t.Clips.Add(clip);m.Mute=true;
        data=Render(song,until:256);
        Check(Rms(data,5000,20000,0)==0&&Rms(data,5000,20000,1)>.001,"audio file gain and pan lanes from silence");
        clip.SetLane("Pitch",new("Pitch",[new(0,-500),new(120,856)]));
        Check(Render(song,191,until:384).SequenceEqual(Render(song,512,until:384)),"streaming audio pitch deterministic");
        t.Clips.Clear();m.Mute=false;
        var fxclock=new TempoClock(120,4,4);
        foreach(var info in Effects.All){
            var e=Effect.Create(info.Key);
            e.SetLane("Mix",new("Mix",[new(0,100),new(128,1)]));
            e.SetLane("A",new("A",[new(0,info.A.Low),new(64,info.A.High),new(128,info.A.Low)]));
            if(info.B is {} b)e.SetLane("B",new("B",[new(0,b.High),new(96,b.Low),new(128,b.High)]));
            var unit=new EffectUnit(e);unit.Automate(e,fxclock,0);
            for(int at=0;at<32000;at+=512){
                var x=Enumerable.Range(0,1024).Select(i=>(float)Sin((at+i*.5)*.026)*.15f).ToArray();
                unit.Process(x,x.Length,at);
                if(x.Any(v=>!float.IsFinite(v)||Abs(v)>8))throw new Exception(info.Name+" invalid sweep at "+at);
            }
        }
        Check(true,$"swept every control through its full range on {Effects.All.Length} inserts");
        foreach(int id in Enumerable.Range(0,Patches.All.Length).GroupBy(k=>Patches.All[k].GetType()).Select(g=>g.First())){
            var probe=ToneExample();probe.Tracks[0].Sound=id;
            var item=probe.Tracks[0].Item;item.Tone=null;
            item.Automation=[new("Pitch",[new(0,-500),new(120,800)])];
            if(item.Drums)item.Notes[0].Pitch=38;
            var swept=Render(probe,until:168);item.Automation=null;var plain=Render(probe,until:168);
            Check(!plain.SequenceEqual(swept)&&swept.Max()>.0001,Patches.All[id].GetType().Name+" pitch lane");
        }
        foreach(var key in Motion.Synth.Keys){
            var a=ToneExample();var item=a.Tracks[0].Item;
            item.Tone=new SynthTone{Filter=1,Depth=44,Blend=62,Spread=13,Sustain=64,Decay=181};
            var spec=Motion.Synth[key];
            var initial=Render(a,until:460);
            item.Automation=[new(key,[new(0,spec.High),new(144,spec.Low),new(384,spec.High)])];
            var b=Render(a,113,until:460);
            double error=0;
            for(int i=0;i<b.Length;i++)error+=Abs(b[i]-initial[i]);
            var other=Render(a,until:460);
            if(!b.SequenceEqual(other))Console.WriteLine("first diff "+Array.FindIndex(Enumerable.Range(0,b.Length).ToArray(),i=>b[i]!=other[i])+" max diff "+b.Zip(other,(x,y)=>Abs(x-y)).Max());
            Check(error>1&&b.SequenceEqual(other),"synth "+key+" lane sounds and is buffer independent");
        }
        foreach(string plugin in new[]{"RoomTrim.vst3","RoomDrive.dll"}){
            var reg=VstSession.Scan("build/native/"+plugin).First(r=>r.Name!="Room Air");
            var e=reg.Make();
            using var host=VstSession.Start(reg,e.External);
            var c=host.Controls[0];string key="Vst."+c.Id;
            float Level(int frame){
                var samples=Enumerable.Repeat(.3f,1024).ToArray();
                host.ProcessBlock(samples,samples.Length,frame,1);
                return samples[192];
            }
            float original=Level(0);
            e.SetLane(key,new(key,[new(0,1000),new(96,1000),new(128,9000),new(256,9000)]));
            host.Automate(e,fxclock,0);
            float quiet=Level(0),loud=Level(36900);
            e.Automation=null;host.Automate(e,fxclock,0);
            float restored=Level(37500);
            Console.WriteLine($"{reg.Name} {original} -> {quiet} -> {loud} -> {restored}");
            Check(Abs(loud-quiet)>.005&&Abs(original-restored)<.0001,$"{reg.Format} follows automated control and restores base after deletion");
        }
        Reset(s);
    }
}
