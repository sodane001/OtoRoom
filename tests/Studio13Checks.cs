using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OtoRoom;
using static ExtendedChecks;

static class Studio13Checks
{
    const string Folder="checks/Studio013/";
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static string Caption(Button b)=>b.Content is TextBlock t?t.Text:b.Content as string??"";
    static Button Named(DependencyObject pane,string text)=>Find<Button>(pane).First(b=>Caption(b)==text&&b.IsVisible);
    public static async Task Run(Studio s,Action<string> layout)
    {
        Directory.CreateDirectory(Folder);
        void View(string name)=>layout(name==""?"":"Studio013/"+name);
        var ids=new[]{"synth","chord","arp","lyrics","stamps"};
        Check(ids.All(id=>s.Workspace.All.Any(t=>t.Id==id)),"all five composition tools registered");
        foreach(var id in ids){
            s.Workspace.Activate(id);View("");Check(s.Workspace.Visible(id),"open "+id);
        }
        DesignAudio();Tuning();EffectsAudio();
        Composition(s,View);
        Windows(s,View);Keep(s,"制作");
        await Lyrics(s,View);Keep(s,"歌詞");
        FxPanels(s,View);
    }

    static void Keep(Studio s,string title)
    {
        string folder=Path.GetFullPath(Environment.GetEnvironmentVariable("OTOROOM_PROFILE"));
        var project=ProjectFolder.Create(ProjectFolder.Location(folder,title,true),s.Song);
        s.AdoptCopy(project);Check(s.SaveProject()&&!s.Modified,"work folder saved "+title);
        var read=Song.Load(project.FilePath);
        Check(read.LyricMemo==s.Song.LyricMemo&&read.Markers.SequenceEqual(s.Song.Markers)&&
            read.Tracks.SelectMany(t=>t.Items).Select(i=>i.Tone).SequenceEqual(s.Song.Tracks.SelectMany(t=>t.Items).Select(i=>i.Tone)),"work folder roundtrip "+title);
    }
    static void Require(bool ok,string key){if(!ok)throw new Exception(key);}
    static readonly SynthTone tone=new(){Blend=58,Wave=7,Spread=15,Fine=-8,Octave=-1,Filter=1,Cutoff=1870,
        Resonance=23,Rate=42,Depth=36,Drive=21,Volume=-3,Attack=27,Decay=540,Sustain=66,Release=320};
    static void DesignAudio()
    {
        var ids=Enumerable.Range(0,Instruments.All.Length).Where(SynthTone.Supports).ToArray();
        Check(ids.Length>=77&&tone.Valid()&&!(tone with{Attack=0}).Valid()&&!(tone with{Wave=20}).Valid(),"77 or more editable timbres and bounds");
        float[] Render(MusicItem part,int at=0,int frames=13824){
            float[] array=new float[frames*2];
            var voice=DesignedPatch.For(part).Begin(261.6256,60,.8,32140,92,.71,192);
            voice.Render(array,0,at,frames);return array;
        }
        foreach(int id in ids){
            var part=new MusicItem{Sound=id};
            var before=Render(part);
            part.Tone=tone;var edited=Render(part);
            Require(edited.All(float.IsFinite)&&edited.Any(v=>Math.Abs(v)>.0001)&&!before.SequenceEqual(edited),"unchanged patch "+id);
            // Tempo-gated synths can be intentionally silent for several steps.
            var late=Render(part,8192,21800);
            Require(late.All(float.IsFinite)&&late.Any(v=>Math.Abs(v)>.00001),"tone resume "+id);
            part.Tone=null;Require(before.SequenceEqual(Render(part)),"factory tone mutated "+id);
        }
        Check(true,"all editable synths sound different, seek and leave factory patches intact");
        foreach(int filter in Enumerable.Range(0,5))
        foreach(int wave in Enumerable.Range(0,20)){
            var t=tone with{Blend=100,Wave=wave,Filter=filter,Cutoff=wave%2==0?30:19000,Resonance=100,Depth=100,Volume=12,Drive=100};
            Require(Render(new(){Sound=219,Tone=t}).All(float.IsFinite),"unstable extreme "+wave+" filter "+filter);
        }
        Check(true,"20 oscillator shapes across 5 filter modes stay finite at extremes");
        var song=new Song{Bpm=120,Bars=2};var track=song.Tracks[0];track.Sound=221;track.Add(0,60,480);
        using var a=new Synth();using var b=new Synth();a.SetSong(song);b.SetSong(song.Copy());a.Playing=b.Playing=true;
        float[] modified=new float[2048],reference=new float[2048];
        a.Read(modified,0,2048);b.Read(reference,0,2048);
        Check(modified.SequenceEqual(reference),"two dry engines match before live retuning");
        track.Item.Tone=tone;a.UpdateTone(track.Item);a.Read(modified,0,2048);b.Read(reference,0,2048);
        Check(modified.All(float.IsFinite)&&!modified.SequenceEqual(reference)&&Math.Abs(modified[0]-reference[0])<.01,"live retune crossfades held notes");
    }

    [DllImport("OtoRoom.Voice.dll",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    static extern int AnalyzeVoice([In]float[] pcm,int count,[Out]float[] packed,int capacity,int fft);
    static void Tuning()
    {
        const int stride=1027;
        float[] signal=new float[13300],rows=new float[stride*70];
        for(int i=0;i<signal.Length;i++){
            double a=i*2*Math.PI*270/44100;
            signal[i]=(float)(.17*Math.Sin(a)+.48*Math.Sin(16*a)+.19*Math.Sin(17*a));
        }
        int count=AnalyzeVoice(signal,signal.Length,rows,rows.Length,1024);
        int voiced=Enumerable.Range(0,count).Count(i=>Math.Abs(rows[stride*i]-270)<5&&rows[stride*i+514]<.90);
        Check(voiced>50,"bright periodic vowel retains voicing even with stronger energy above 4 kHz");
        var rng=new Random(36);
        for(int i=0;i<signal.Length;i++)signal[i]=(float)rng.NextDouble()-.5f;
        count=AnalyzeVoice(signal,signal.Length,rows,rows.Length,1024);
        Check(count>50&&Enumerable.Range(0,count).Count(i=>rows[stride*i+514]<.90)<4,"voicing repair does not turn unpitched noise into a pitched vowel");
        var part=new MusicItem();
        Note n=new(){Tick=24,Pitch=65,Lyric="ー",Length=192};
        Note prev=new(){Pitch=60,Lyric="い",Length=24};
        Note next=new(){Pitch=63,Lyric="っ",Tick=216,Length=24};
        var held=VoiceCurve.Create(part,n,prev,next,44100);
        n.Lyric="き";var struck=VoiceCurve.Create(part,n,prev,next,44100);
        Check(held.Held&&held.Stops&&held.Release==-4&&Math.Abs(held.Scoop)<Math.Abs(struck.Scoop),"long vowel keeps pitch and small tsu closes the word");
        prev.Length=192;prev.Tick=0;n.Tick=192;next.Tick=384;
        var longLead=VoiceCurve.Create(part,n,prev,next,44100);
        Check(struck.GlideSeconds<=.125*.31&&struck.GlideSeconds<longLead.GlideSeconds&&Math.Abs(struck.Scoop)<Math.Abs(longLead.Scoop),"a short previous syllable limits portamento and depth");
        var fast=VoiceCurve.Create(part,n,prev,null,5400);
        Check(Math.Abs(fast.Cents(.051))<.3&&fast.Depth==0,"quick note settles before its midpoint");
        var c=VoiceCurve.Create(part,n,null,null,22050) with{LeadFrames=3528};
        Check(c.Cents(.08)<-15&&Math.Abs(c.Cents(.2))<2,"late first consonant does not swallow the automatic pitch attack");
        n.Tuning=new(){Fall=72,AttackMs=100,StartPercent=76,RateTenths=59};n.Vibrato=34;n.Slide=-100;
        var custom=VoiceCurve.Create(part,n,null,null,44100) with{LeadFrames=3528};
        Check(custom.Scoop==-100&&custom.Release==72&&custom.Depth==34&&Math.Abs(custom.Cents(.05)+50)<1&&custom.Speed==5.9,
            "manual tuning keeps absolute attack time, vibrato, pitch and release");
    }

    static void EffectsAudio()
    {
        Check(Effects.All.Length>=120&&ExpandedEffects.All.Length==30,$"{Effects.All.Length} effect types available");
        var fingerprints=new HashSet<int>();
        float[] probe=new float[2*Synth.Rate];
        for(int i=0;i<probe.Length/2;i++){
            double f=2*Math.PI*i/Synth.Rate;
            probe[2*i]=(float)((.18*Math.Sin(120*f)+.09*Math.Sin(2173*f)+.07*Math.Cos(7125*f))*(1-i/(double)Synth.Rate));
            probe[2*i+1]=(float)(.4*Math.Cos(440*f)*Math.Exp(-1.6*f));
        }
        foreach(var effect in Effects.All){
            var fx=Effect.Create(effect.Key);
            var pair=EffectPresets.Pair(fx.Kind);
            Require(pair.Item1.Setting!=pair.Item2.Setting&&pair.Item1.Name!=pair.Item2.Name,"duplicate presets "+fx.Kind);
            foreach(var p in new[]{pair.Item1,pair.Item2}){
                p.Setting.Set(fx);Require(fx.Valid(),"bad preset "+fx.Kind+" "+p.Name);
            }
            foreach(int bpm in new[]{30,85,120,217,300})
                foreach(var c in Studio.QuickEffects(effect,bpm))
                    Require(c.Value>=effect.A.Low&&c.Value<=effect.A.High,"invalid shortcut "+fx.Kind);
        }
        Check(true,$"{Effects.All.Length*2} distinct preset slots and direct parameter choices fit every declared range");
        Check(Studio.QuickEffects(Effects.ByKey["delay"],120).Single(c=>c.Name=="付点8").Value==375&&
            Studio.QuickEffects(Effects.ByKey["pan"],120).Single(c=>c.Name=="1/4").Value==20,"time and rate from BPM use the correct units");
        foreach(var effect in ExpandedEffects.All){
            var fx=Effect.Create(effect.Key);
            var dsp=new EffectUnit(fx);
            float[] Read(int size){
                float[] a=new float[probe.Length],tmp=new float[size];
                for(int i=0;i<a.Length;i+=size){
                    int count=Math.Min(size,a.Length-i);Array.Copy(probe,i,tmp,0,count);
                    dsp.Process(tmp,count,i/2);Array.Copy(tmp,0,a,i,count);
                }
                return a;
            }
            var result=Read(512);dsp.Clear();
            Require(result.SequenceEqual(Read(122))&&result.All(float.IsFinite)&&!result.SequenceEqual(probe),"non-repeatable or unchanged "+fx.Kind);
            var hash=new HashCode();for(int i=0;i<result.Length;i+=32)hash.Add(result[i]);
            Require(fingerprints.Add(hash.ToHashCode()),"duplicate sound "+fx.Kind);
            foreach(var p in new[]{EffectPresets.Pair(fx.Kind).Item1,EffectPresets.Pair(fx.Kind).Item2}){
                p.Setting.Set(fx);dsp.Configure(fx);
                Require(Read(726).All(float.IsFinite),"bad output "+p.Name);
            }
        }
        Check(true,"30 new processors are distinct, deterministic across block sizes and reset, finite on preset changes");
    }

    static void Composition(Studio s,Action<string> view)
    {
        s.New();s.SelectDesign(219,false);view("Synth");
        Check(s.CanDesign&&s.Designer.IsVisible,"select factory synth from dedicated window");
        s.SetDesign(tone,true);s.HearDesign(60);
        Check(s.Audio.PreviewSound==Synth.DesignPreview&&s.Item.Tone==tone,"keyboard auditions designed tone");
        s.Audio.StopPreview();
        view("SynthTone");
        foreach(string tab in new[]{"音程・出力","音量","フィルター","波形"}){
            Press(Named(s.Designer,tab));view("Synth-"+tab);
            Check(Find<Dial>(s.Designer).Count(d=>d.IsVisible)==(tab is "音量" or "フィルター"?4:3),"visible synthesis controls "+tab);
        }
        var knob=Find<Dial>(s.Designer).First(x=>x.IsVisible);
        int value=knob.Value;
        knob.Apply(value+2);knob.Apply(value+5);knob.Finish();
        Check(s.Item.Tone!=tone,"designer changes the target item");
        s.Undo();Check(s.Item.Tone==tone,"one undo for a dial drag");
        s.SelectDesign(s.Item.Sound,true);view("");
        Check(s.Item.Tone==tone&&s.Current.Items.Count>=2,"new synth item inherits the working timbre");
        s.SetDesign(tone with{Cutoff=5700},true);Check(s.Current.Items.Any(i=>i!=s.Item&&i.Tone==tone),"independent synth items on one layer");
        s.Undo();s.Undo();
        Check(new ChordSpec(0,0,4,1).Keys().SequenceEqual(new[]{64,67,72}),"C/E first inversion");
        for(int type=0;type<ChordSpec.Kinds.Length;type++){
            var notes=ChordSpec.Kinds[type].Tones;
            for(int k=0;k<notes.Length;k++)
                Require(new ChordSpec(0,type,4,k).Keys()[0]==60+notes[k],"wrong bass "+type+" inversion "+k);
        }
        Check(true,"all 24 chords invert around the requested bass, including upper extensions");
        var c=new ChordSpec(5,3,4,1);
        s.SetChord(c);s.Workspace.Activate("chord");s.Seek(0);view("Chords");
        var pane=Find<HarmonyView>(s).Single(p=>p.IsVisible);
        var count=s.Item.Notes.Count;
        Press(Named(pane,"▷ 試聴"));
        Check(s.Audio.PreviewSound==Synth.HarmonyPreview&&s.Item.Notes.Count==count,"audition chord without inserting");
        Press(Named(pane,"＋ 配置"));view("");
        Check(s.Selected.OrderBy(n=>n.Pitch).Select(n=>n.Pitch).SequenceEqual(c.Keys())&&s.Item.Notes.Count==count+4&&!s.Audio.Audible,"button inserts selected chord and stops audition");
        s.Workspace.Activate("arp");s.Seek(384);view("Arp");
        pane=Find<HarmonyView>(s).Single(p=>p.IsVisible);
        Press(Named(pane,"＋ 配置"));
        Check(s.Selected.OrderBy(n=>n.Tick).Take(4).Select(n=>n.Pitch).SequenceEqual(c.Keys())&&s.Selected.Min(n=>n.Tick)==384,"separate arpeggio panel uses the same chord");
        s.Undo();
        var arp=new ArpSettings(24,1,2,65,50,27);
        var phrase=arp.Generate([60,64,67],384,110);
        Check(phrase.Count==16&&phrase[0].Pitch==79&&phrase[0].Velocity==127&&phrase[1].Tick==32&&phrase[2].Tick==48&&phrase[^1].End<=384,"sixteenths, descent, two octaves, bounded velocity, gate and swing");
        foreach(int order in Enumerable.Range(0,7))
        foreach(int step in ArpSettings.Steps){
            var pattern=arp with{Step=step,Order=order};
            var a=pattern.Generate([60,64,67],1152,86);var b=pattern.Generate([60,64,67],1152,86);
            Require(a.Count>0&&a.All(n=>n.Tick>=0&&n.Length>0&&n.End<=1152)&&a.Select(n=>n.Pitch).SequenceEqual(b.Select(n=>n.Pitch)),"invalid pattern "+step+" "+order);
        }
        Check(true,"14 note rates and 7 patterns generate the same audition and insertion");
        Check(s.InsertHarmony(phrase,384,384,"試験アルペジオ",true,true)&&s.Item.Tick==384&&s.PositionTick==768&&s.Selected.Count==16&&s.Item.Tone==tone,"arpeggio to new item, inherited timbre and auto advance");
        s.Undo();Check(s.Item.Notes.Count==count+4,"one undo removes all inserted notes and item");
        Check(!s.InsertHarmony(phrase,s.Song.Limit-10,384,"範囲外",true,true)&&arp.Generate([125],96,80).Count==0,"out of range never inserts partial arpeggio");
    }

    static void Windows(Studio s,Action<string> view)
    {
        Check(Studio.MemoStats("あ\r\nき\nし\rに🎵").Replace("　"," ")=="4 行 5 文字","logical lyric lines independent of text layout and Unicode width");
        s.Workspace.Activate("stamps");view("");
        s.SetLyricMemo("空の青\r\nまだ遠く");
        s.Workspace.Activate("lyrics");view("");
        Check(Find<TextBlock>(s).Any(t=>t.IsVisible&&t.Text=="2 行　7 文字"),"opening a previously hidden lyrics tab displays the true line count");
        s.Undo();view("");
        s.LyricPad.Text="【Aメロ】\r\n青い朝";
        s.LyricPad.AppendText("の風に\r\n光を集める");
        string line=s.Song.LyricMemo;
        Check(line.Contains("朝の風")&&line.Contains("光を集める")&&s.Item.Notes.All(n=>n.Lyric!="光"),"multiline lyric memo stays independent from notes");
        view("Lyrics");
        s.Undo();Check(s.Song.LyricMemo==""&&s.LyricPad.Text=="","one undo restores memo typing burst");s.Undo(true);
        s.Workspace.Activate("stamps");
        Check(s.PlaceMarker("サビ",1152,"#FC8D86",true)&&s.PlaceMarker("Aメロ",0,"#80CAFF",true)&&s.PlaceMarker("サビ",1536,"#FC8D86",true),"named arrangement sections");
        Check(!s.PlaceMarker("サビ",1152,"#FC8D86")&&!s.PlaceMarker("長い",s.Song.Duration+1,"#FFFFFF")&&!s.PlaceMarker("色",10,"red"),"invalid and duplicate section markers rejected");
        Check(s.Song.Markers.Select(m=>m.Name).SequenceEqual(new[]{"Aメロ","サビ","サビ 2"}),"markers sort and repeats get unique names");
        s.Seek(30);view("");
        Press(Find<Button>(s).Single(b=>b.ToolTip as string=="サビ に移動"));
        Check(s.PositionTick==1152,"clicking chorus jumps to saved position");
        s.PlaceMarker("Bメロ",768,"#81CC74",false,2);view("Stamps");
        Check(s.Song.Markers[1].Name=="Bメロ"&&s.RemoveMarker(1),"rename, move, recolor and delete timestamp");
        s.Undo();Check(s.Song.Markers[1].Name=="Bメロ","one undo restores removed timestamp");
        s.Item.Effects.Add(Effect.Create("cloud"));s.Commit();
        var original=s.Song.Copy();s.Song.Save(Folder+"Studio.otoroom");
        var read=Song.Load(Folder+"Studio.otoroom");
        Check(read.LyricMemo==line&&read.Markers.SequenceEqual(original.Markers)&&read.Tracks.SelectMany(t=>t.Items).Any(i=>i.Tone==tone&&i.Effects.Any(fx=>fx.Kind=="cloud")),"project preserves lyrics, positions, custom timbre and effects");
        s.Width=1100;s.Height=684;
        foreach(var id in new[]{"stamps","lyrics","chord","arp","synth"}){
            s.Workspace.Activate(id);view("Small-"+id);
            Check(s.Timeline.ActualWidth>400&&s.Workspace.Visible(id),"compact dock layout "+id);
        }
        s.Width=1440;s.Height=900;
        s.Workspace.Float("lyrics");view("");
        Check(s.OwnedWindows.Count==1,"float memo onto another monitor");
        s.Workspace.Place("lyrics","stamps","中央");view("");
        Check(s.OwnedWindows.Count==0,"redock lyric memo beside timestamps");
    }

    static async Task Lyrics(Studio s,Action<string> view)
    {
        s.New();var bank=TestVoice();s.AddSinger(bank.Ref.Id,0);
        s.Edit(()=>{
            s.Item.Name="Aメロ";s.Item.Span=960;
            for(int i=0;i<10;i++){
                s.Current.Add(96*i,59+i,80,87);
                var n=s.Item.Notes[^1];n.Lyric=i==3?"R":"あ";n.Detune=15;n.Slide=-40;
            }
            var other=s.Item.Copy();other.Tick=960;other.Name="Bメロ";foreach(var n in other.Notes)n.Tick+=960;
            s.Current.Items.Add(other);
        });
        s.Workspace.Activate("utau");s.SetLyricMemo("別のメモ");view("Utau");
        Press(Named(s,"全選択"));
        Check(s.Selected.Count==10,"UTAU select all is confined to the active vocal item");
        var plan=s.PlanLyrics(LyricScope.Selection,LyricMode.Sequence,"きょうは [a か] い き し ち に ひ み り");
        Check(plan.Assigned==9&&plan.Left==3&&plan.Changes[0].Value=="きょ"&&plan.Changes[3].Value=="a か","split Japanese mora and preserve bracketed aliases across spaces");
        Check(await s.ChangeLyrics(plan)==9&&s.Item.Notes[3].Lyric=="R"&&s.Item.Notes[4].Lyric=="a か"&&s.Item.Notes.All(n=>n.Detune==15&&n.Slide==-40)&&s.Song.LyricMemo=="別のメモ","asynchronous assignment preserves rests, manual singing and memo");
        s.Undo();
        Check(s.Item.Notes.Count(n=>n.Lyric=="あ")==9&&s.Selected.Count==10,"batch edit undoes as one operation with selection");
        s.SelectAllVocals(true);
        Check(s.Selected.Count==20&&s.PlanLyrics(LyricScope.Selection,LyricMode.Same,"い").Changes.Count==18,"track-wide selection covers both vocal items and skips rests");
        Check(await s.ChangeLyrics(s.PlanLyrics(LyricScope.Track,LyricMode.Replace,"う","あ"))==18&&s.VocalTargets(LyricScope.Track).Count(n=>n.Lyric=="う")==18,"replace only matching lyrics on this track");
        Check(s.PlanLyrics(LyricScope.Track,LyricMode.Replace,"い","の").Error!=""&&s.PlanLyrics(LyricScope.Item,LyricMode.Same,"い",keepRests:false).Assigned==10,"no-match feedback and optional rest replacement");
        s.SelectAllVocals(false);view("");
        InteractionChecks.InDialog(s,Named(s,"歌詞一括"),dialog=>{
            var box=Find<BatchLyricsView>(dialog).Single();
            var button=Find<Button>(dialog).Single(b=>b.IsDefault);
            Check(!button.IsEnabled,"empty lyric preview blocks apply");
            Find<TextBox>(box).Single(t=>t.AcceptsReturn).Text="あい";
            dialog.UpdateLayout();
            Check(button.IsEnabled&&box.Plan.Assigned==2,"dialog shows live assignment count");
            var root=(FrameworkElement)dialog.Content;
            Smoke.Png(root,(int)root.ActualWidth+36,(int)root.ActualHeight+36,Folder+"Batch.png");Press(button);
        });
        Check(s.Item.Notes[1].Lyric=="い"&&s.Item.Notes[2].Lyric=="う","short input leaves remaining notes untouched");
    }

    static void FxPanels(Studio s,Action<string> view)
    {
        s.New();s.Workspace.Activate("fxpanel");view("");
        foreach(var info in Effects.All){
            var fx=Effect.Create(info.Key);s.Chain.Clear();s.Chain.Add(fx);
            s.ChooseEffect(fx,false);s.UpdateLayout();
            var graph=Find<EffectGraph>(s).Single(g=>g.IsVisible);
            var target=new RenderTargetBitmap(282,100,96,96,PixelFormats.Pbgra32);target.Render(graph);
            Require(graph.ActualWidth>180&&graph.Frequency!=null&&(graph.Second==null)==(info.B==null),"graph construction "+info.Key);
            if(info.Key is "twovoice" or "windoweq" or "dualtime" or "diode" or "formant")view("FX-"+info.Key);
        }
        Check(true,$"all {Effects.All.Length} panels render with their dedicated controls");
        var test=Effect.Create("dualtime");s.Chain.Clear();s.Chain.Add(test);s.ChooseEffect(test,false);view("");
        var pair=EffectPresets.Pair(test.Kind);
        Press(Named(s,pair.Item1.Name));view("");
        Check(pair.Item1.Setting.Matches(test),"preset applies mix and both knobs");
        s.CompareEffect(test);view("");
        Check(new FxSetting(test)==new FxSetting(Effect.Create("dualtime")),"A/B compares to original");
        s.CompareEffect(test);view("");
        Check(pair.Item1.Setting.Matches(test),"A/B restores edited version");
        var graph2=Find<EffectGraph>(s).Single(g=>g.IsVisible);
        graph2.StartGesture(new Point(40,20));graph2.Adjust(new Point(178,55));graph2.EndGesture();
        Check(test.A!=pair.Item1.Setting.A&&test.B!=pair.Item1.Setting.B,"graph controls both axes");
        s.Undo();Check(pair.Item1.Setting.Matches(s.Chain.Single()),"one undo restores both knobs from a graph gesture");
    }
}
