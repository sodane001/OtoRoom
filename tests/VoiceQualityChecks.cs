using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OtoRoom;
using NAudio.Wave;
using static ExtendedChecks;

static class VoiceQualityChecks
{
    static readonly string root="checks/VoiceChecks/";
    static byte[] Pack(string json)
    {
        using var file=new MemoryStream();
        using(var archive=new ZipArchive(file,ZipArchiveMode.Create,true)){
            var part=archive.CreateEntry("Project/sequence.json");
            using var data=part.Open();
            data.Write(Encoding.UTF8.GetBytes(json));
        }
        return file.ToArray();
    }
    static byte[] State(byte[] chunk,byte[] controller=null)
    {
        using var file=new MemoryStream();using var w=new BinaryWriter(file);
        w.Write(3);w.Write(chunk.Length);w.Write(chunk);
        w.Write(controller?.Length??0);if(controller!=null)w.Write(controller);w.Write(0);
        return file.ToArray();
    }
    static byte[] Compress(byte[] data)
    {
        using var memory=new MemoryStream();
        using(var file=new ZLibStream(memory,CompressionMode.Compress,true))file.Write(data);
        return memory.ToArray();
    }
    static void Score(Studio s,Action<string> layout)
    {
        var file=Pack("""
        {"tracks":[
         {"parts":[{"pos":240,"notes":[
            {"pos":0,"duration":480,"number":64,"lyric":"あ","velocity":116},
            {"pos":480,"duration":480,"number":67,"lyric":"お"},
            {"pos":960,"duration":480,"number":69,"lyric":"い"},
            {"pos":1440,"duration":480,"number":67,"lyric":"そ"},
            {"pos":1920,"duration":480,"number":60,"lyric":"ら"},
            {"pos":2400,"duration":480,"number":62,"lyric":"へ"},
            {"pos":2880,"duration":480,"number":64,"lyric":"い"},
            {"pos":3360,"duration":480,"number":60,"lyric":"く"}]}]},
         {"parts":[{"pos":240,"notes":[
            {"pos":0,"duration":960,"number":60,"lyric":"ひ"},
            {"pos":960,"duration":960,"number":64,"lyric":"か"},
            {"pos":1920,"duration":960,"number":55,"lyric":"り"},
            {"pos":2880,"duration":960,"number":57,"lyric":"へ"}]}]},
         {"parts":[{"notes":[{"number":170,"duration":480},{"number":65,"duration":0}]}]}]}
        """);
        var valid=State([21,0,5,..file,7,8]);
        var score=VocaloidScore.ReadState(valid);
        Check(score?.Entries.Count==12&&score.Tracks.Length==2&&score.Entries[1].Velocity==116,"two VPRX vocal tracks, offset and velocity");
        Check(VocaloidScore.ReadState(State(Pack("""{"tracks":[]}"""),file)).Entries.Count==12,"controller notes win over empty component");
        Check(VocaloidScore.ReadState(State(Compress(file))).Entries.Count==12,"zlib wrapped VPRX");
        Check(VocaloidScore.ReadState(State(Encoding.UTF8.GetBytes("""{"tracks":[]}"""))).Entries.Count==0,"empty JSON sequence");
        Check(VocaloidScore.ReadState([])==null&&VocaloidScore.ReadState(valid[..23])==null&&VocaloidScore.ReadState(State([1,2,3]))==null&&
            VocaloidScore.ReadState(State(Pack("""{"tracks":[1]}""")))==null,"malformed data is ignored");
        var shortItem=new MusicItem{Tick=384,Span=78};
        var clipped=score.Project(shortItem,9000);
        Check(clipped.Length==2&&clipped.All(n=>n.Tick==432&&n.Length==30)&&score.Outside==10,"part offset, clipping and out-of-range notes");
        if(File.Exists("checks/VoiceQA/Reference.vprx")){
            var thirdParty=VocaloidScore.LoadFile("checks/VoiceQA/Reference.vprx");
            Check(thirdParty.Notes.Length==12&&thirdParty.Notes[0].Tick==384&&thirdParty.Notes[1].Pitch==64&&thirdParty.Notes[1].Lyric=="あ","LibreSVIP VPRX with intro");
            var bytes=File.ReadAllBytes("checks/VoiceQA/Reference.vprx");
            Check(VocaloidScore.ReadState(State(bytes)).Entries.SequenceEqual(thirdParty.Notes),"archive and wrapped state agree");
        }
        var patch=new VstRegistration(Vocaloid7.ClassId,Vocaloid7.ClassId,"VOCALOID7 VSTi","Yamaha Corporation","",new string('0',64)).Make();
        patch.External.State=valid;
        s.CreateVocaloid7(patch);
        var draft=new Note{Tick=48,Length=48,Pitch=63,Lyric="下書き"};
        s.Edit(()=>s.Item.Notes.Add(draft));
        s.Workspace.Activate("roll");layout("VoiceScorePreview");
        Check(s.SequencerNotes.All(s.Roll.InView),"both voice tracks fit the default pitch range");
        Check(s.SequencerNotes?.Count==12&&s.Item.Notes.Single()==draft&&s.SequencerNotes[0].Tick==48,"editor projection and draft remain independent");
        s.Roll.MoveTo(s.Roll.Cell(76,64));
        Check(s.SequencerNotes.Any(n=>n.Tick==48&&n.Pitch==64&&n.Lyric=="あ")&&s.Roll.ToolTip is string tip&&tip.Contains("あ")&&tip.Contains("E3")&&tip.Contains("トラック 01")&&s.Roll.Cursor==Cursors.Hand,"hover matches the VOCALOID editor octave for MIDI 64, lyric and track");
        s.Roll.MoveTo(s.Roll.Cell(76,65));Check(s.Roll.ToolTip==null,"no lyric tooltip in empty space");
        s.Roll.Press(s.Roll.Cell(76,64));s.Roll.Release();Check(s.PositionTick==48,"click seeks to editor note");
        s.Roll.Press(s.Roll.Cell(64,64),MouseButton.Right);s.Roll.Release();
        s.Roll.Press(s.Roll.Cell(255,66));s.Roll.Release();
        Check(s.Item.Notes.Single()==draft&&draft.Pitch==63&&s.SequencerNotes.Count==12,"view does not create, retune or erase notes");
        s.SetScoreTrack(1);layout("");
        Check(string.Concat(s.SequencerNotes.Select(n=>n.Lyric))=="あおいそらへいく","track filter shows exact lyrics");
        s.SetScoreTrack(0);s.ToggleDraft();layout("");
        Check(s.SequencerNotes==null&&s.Item.Notes.Single()==draft,"switch to MIDI draft");
        s.ToggleDraft();layout("");
        Check(s.SequencerNotes.Count==12,"switch back to editor");
        File.WriteAllBytes(root+"reference.vprx",file);
        s.SetScoreReference(VocaloidScore.LoadFile(root+"reference.vprx"));
        Check(s.SequencerNotes.Count==12&&patch.External.State==valid,"file reference never writes plugin state");
        s.Song.Save(root+"display.otoroom");
        var saved=Song.Load(root+"display.otoroom").Tracks[s.Index].Item;
        Check(saved.Generator.External.ScoreReference.Notes.Length==12&&saved.Notes.Single().Lyric=="下書き"&&saved.Generator.External.State.SequenceEqual(valid),"save/reopen reference, draft and vendor data");
        VocaloidMidi.Save(root+"reference.mid",s.Song,[draft]);
        s.SetScoreReference(VocaloidScore.LoadFile(root+"reference.mid"));
        Check(s.SequencerNotes.Single().Lyric=="下書き","lyric MIDI reference");
        s.SetScoreReference(null);s.SetScoreTrack(2);
        Check(s.SequencerNotes.Count==4&&s.Item.Notes.Count==1,"removing file restores original projection");
        patch.External.State=State(Pack("""{"tracks":[{"parts":[{"pos":9600,"notes":[{"pos":0,"duration":480,"number":76,"lyric":"星"}]}]}]}"""));
        s.VocaloidStateChanged(patch);layout("");
        Check(s.SequencerNotes.Single().Lyric=="星","new state replaces previous screen contents");
        s.SelectPart(0,0);layout("");Check(s.SequencerNotes==null,"switching item clears projection");
        s.SelectPart(s.Song.Tracks.Count-1,0);layout("");
        Check(s.SequencerNotes?.Single().Pitch==76&&s.Roll.Start>0,"reselecting editor reveals its first phrase after a long intro");
        patch.External.State=State([1,2,3]);s.VocaloidStateChanged(patch);
        Check(s.SequencerNotes==null&&s.Item.Notes.Single()==draft,"unreadable state preserves editable draft");
    }
    static VoiceBank Recorded()
    {
        string dir=root+"CV-VCV/";
        Directory.CreateDirectory(dir);
        File.WriteAllText(dir+"character.txt","name=録音テスト\r\n",Kana.Japanese);
        File.WriteAllText(dir+"oto.ini","test.wav=あ,0,55,-840,7,5\r\ntest.wav=a い,0,366,-820,275,110\r\ntest.wav=よ,0,55,-840,7,5",Kana.Japanese);
        using(var wave=new WaveFileWriter(dir+"test.wav",new WaveFormat(44100,16,1))){
            for(int i=0;i<44100;i++){
                double angle=Math.Tau*220*i/44100;wave.WriteSample((float)(.54*Math.Sin(angle)+.21*Math.Sin(2*angle)));
            }
        }
        var bank=VoiceBank.Open(dir);VoiceLibrary.Register(bank,false);
        return bank;
    }
    static float[] Render(MusicItem part,Song song,int samples=44100)
    {
        var line=new VocalLine(part,song.Frame);
        if(line.Warning!=null)throw new Exception(line.Warning);
        float[] left=new float[samples];
        float[] temp=new float[1024];
        for(int i=0;i<samples;i+=512){
            Array.Clear(temp);int end=Math.Min(i+512,samples);
            line.Mix(temp,i,end);for(int j=i;j<end;j++)left[j]=temp[(j-i)*2];
        }
        return left;
    }
    static double Energy(float[] samples,int first,double freq)
    {
        double re=0,im=0;
        for(int i=0;i<4410;i++){
            double x=Math.Tau*freq*i/44100,amp=samples[first+i]*(.5-.5*Math.Cos(Math.Tau*i/4410));
            re+=amp*Math.Cos(x);im+=amp*Math.Sin(x);
        }
        return Math.Sqrt(re*re+im*im);
    }
    static VoiceBank Audio()
    {
        var bank=Recorded();
        var song=new Song{Bpm=120};
        using(var preview=new Synth()){
            preview.SetSong(Song.Demo());preview.Seek(144);preview.Playing=true;
            preview.AuditionVoice(bank.Ref,false);
            var firstBar=new float[44100*2];preview.Read(firstBar,0,firstBar.Length);
            Check(!preview.Playing&&preview.Tick==144&&firstBar.Max()>.01,"bank audition pauses backing without moving the transport");
        }
        var item=song.Tracks[0].Item;item.Singer=bank.Ref.Id;item.SingerName=bank.Ref.Name;item.VoiceStyle=VoiceStyle.Manual;
        item.Notes=[new(){Tick=0,Length=96,Pitch=69,Lyric="あ"},new(){Tick=96,Length=96,Pitch=72,Lyric="い"}];
        float[] dry=Render(item,song);
        foreach(var data in new[]{(440.0,5110),(440.0,14112),(523.251,25200),(523.251,36000)}){
            double desired=Energy(dry,data.Item2,data.Item1),original=Energy(dry,data.Item2,220);
            Check(desired>5&&desired>original*16,$"no original pitch under {data.Item1:F0} Hz at {data.Item2/44.1:F0} ms ({20*Math.Log10(desired/Math.Max(original,1e-8)):F1} dB)");
        }
        Check(dry.All(float.IsFinite)&&dry.Max()<=1&&dry.SequenceEqual(Render(item,song)),"deterministic and finite vocal waveform");
        var line=new VocalLine(item,song.Frame);var chunk=new float[1024];line.Seek(16222);line.Mix(chunk,16222,16222+512);
        Check(Enumerable.Range(0,512).All(i=>chunk[2*i]==dry[16222+i]),"sample-exact seek in connected note");
        var first=item.Notes[0];var second=item.Notes[1];
        item.VoiceStyle=VoiceStyle.Natural;
        var curve=VoiceCurve.Create(item,second,first,null,22050);
        Check(curve.Auto==1&&curve.Hertz(-.08,true)==440&&curve.Hertz(.08,true)>510,"VCV starts on preceding pitch and moves to target");
        var a=Render(item,song);item.VoiceStyle=VoiceStyle.Strong;var b=Render(item,song);
        item.VoiceStyle=VoiceStyle.Soft;item.Expression=65;var c=Render(item,song);
        Check(!a.SequenceEqual(b)&&!c.SequenceEqual(a)&&!dry.SequenceEqual(a),"three styles plus manual produce distinct audio");
        item.Notes[1].Detune=22;item.Notes[1].Slide=-56;item.Notes[1].Vibrato=33;
        song.Save(root+"voice.otoroom");var copy=Song.Load(root+"voice.otoroom").Tracks[0].Item;
        Check(copy.VoiceStyle==VoiceStyle.Soft&&copy.Expression==65&&Render(copy,song).SequenceEqual(Render(item,song)),"style and manual values render identically after reload");
        Ust.Save(root+"voice.ust",copy,song.Bpm);var round=Ust.Load(root+"voice.ust",bank.Ref,out int bpm);
        Check(bpm==120&&round.VoiceStyle==VoiceStyle.Soft&&round.Expression==65&&round.Notes[1].Slide==-56,"UST round trip for style and manual tuning");
        Check(Kana.SingingWords("あしたは はれる きょう R [a い]",bank,64).SequenceEqual(new[]{"あ","し","た","は","は","れ","る","きょ","う","R","a い"}),"spaced phrase, small kana, rest and explicit alias");
        Check(Kana.SingingWords("きゃ[a い]ひかり！",bank,64).SequenceEqual(new[]{"きゃ","a い","ひ","か","り"}),"bracketed aliases next to words and punctuation");
        Check(Kana.SingingWords("a い",bank,64).Single()=="a い"&&bank.Resolve("ょ",64)!=null,"raw alias and isolated small kana");
        item.Notes[1].Lyric="っ";var stop=Render(item,song);
        Check(stop.Skip(22050).All(a=>a==0),"a bank with no small tsu uses a quiet closure");
        item.Notes[1].Lyric="R";item.Notes[0].Length=96*30;
        var sustained=Render(item,song,44100*15);
        Check(sustained.All(float.IsFinite)&&sustained.Skip(44100*14).Max()>.01&&sustained[^1]==0,"long note loops without truncation and releases");
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        try{_ = new VocalLine(item,song.Frame,cancelled.Token);throw new Exception("cancelled preparation returned");}
        catch(OperationCanceledException){Check(true,"voice preparation cancellation");}
        return bank;
    }

    static void Editor(Studio s,Action<string> layout,Action<UIElement,Key> key,VoiceBank bank)
    {
        s.Song=Song.VoiceDemo();s.Index=0;s.Selected.Clear();s.Commit();
        s.Workspace.Restore();s.Workspace.Activate("utau");layout("VoiceEditor008");
        Check(s.Item.Notes.Where(n=>n.Tick<s.Song.Bar*4).All(s.VocalRoll.InView),"full vocal range visible on tab switch");
        var panel=s.Workspace.All.Single(t=>t.Id=="utau").Body;
        var field=Find<TextBox>(panel).Single(x=>x.IsVisible);
        Check(Find<Button>(panel).Any(v=>v.IsVisible&&v.Content is string label&&label.Contains("自然")),"automatic natural mode visible by default");
        Check(s.VoiceStyleMenu().Items.OfType<MenuItem>().Count(o=>o.IsChecked)==2,"style and amount are marked");
        var order=s.VocalOrder();var before=order.Select(n=>(n.Detune,n.Slide,n.Vibrato,n.Lyric)).ToArray();
        s.SetVoiceStyle(VoiceStyle.Strong,145);layout("");
        Check(s.Item.VoiceStyle==VoiceStyle.Strong&&s.Item.Expression==145&&order.Select(n=>(n.Detune,n.Slide,n.Vibrato,n.Lyric)).SequenceEqual(before),"style preserves original notes");
        s.Undo();layout("");Check(s.Item.VoiceStyle==VoiceStyle.Natural&&s.Item.Expression==null,"undo auto style");
        order=s.VocalOrder();s.Selected.Add(order[0]);s.UpdateSelection();layout("");
        Check(field.Text==order[0].Lyric,"first lyric in toolbar");
        field.Text="ほ";key(field,Key.Enter);layout("");
        Check(order[0].Lyric=="ほ"&&s.Selected.Single()==order[1]&&field.Text==order[1].Lyric,"Enter writes and advances");
        s.NavigateLyric(-1,field);Check(s.Selected.Single()==order[0]&&field.Text=="ほ","previous lyric");
        field.Text="あしたは はれる";s.ApplyVocalText(field,true).GetAwaiter().GetResult();layout("");
        Check(string.Concat(order.Take(7).Select(n=>n.Lyric))=="あしたははれる"&&s.Selected.Single()==order[7],"paste phrase across space and advance");
        s.Selected.Clear();s.Selected.Add(order[^1]);s.UpdateSelection();field.Text="かぜに";s.ApplyVocalText(field,true).GetAwaiter().GetResult();layout("");
        Check(order[^1].Lyric=="か"&&field.Text=="ぜ に","unassigned words retained");
        s.Selected.Clear();s.Selected.Add(order[40]);s.UpdateSelection();
        s.VocalRoll.Zoom(2);s.VocalRoll.Start=5*s.Song.Bar;s.VocalRoll.Center();layout("");
        s.Workspace.Activate("roll");layout("VoiceRoll008");
        var roll=s.Workspace.All.Single(t=>t.Id=="roll").Body;
        Check(s.Roll.IsVisible&&s.Roll.Start>0&&s.Roll.Cell(order[40].Tick,order[40].Pitch).X>=64&&
            Find<TextBox>(roll).Any(t=>t.Text==order[40].Lyric),"switch to roll keeps selected vocal note and lyric in view");
        s.Workspace.Activate("utau");layout("");
        s.Selected.Clear();s.Selected.UnionWith(order.Take(7));s.UpdateSelection();s.Seek(316);
        int current=s.PositionTick;s.Audio.Playing=true;
        Check(s.ShortcutText("stop")=="Shift+Space"&&s.ShortcutText("voiceSolo")=="Ctrl+Space","separate audition and transport stop shortcuts");
        s.Focus();Check(s.RunGesture(Key.Space,ModifierKeys.Control),"solo shortcut");
        Check(!s.Audio.Playing&&s.Audio.PreviewSound==Synth.PhrasePreview,"solo audition pauses the transport");
        var samples=new float[Synth.Rate*5];s.Audio.Read(samples,0,samples.Length);
        Check(samples.Max()>.01&&s.PositionTick==current&&s.Audio.PreviewSound==-1,"preview audible, selection ends, playhead unchanged");
        s.PlayVoiceSelection();s.PlayVoiceSelection();
        Check(s.Audio.PreviewSound==-1,"second click stops audition");
        s.Selected.Clear();s.AddSinger(bank.Ref.Id,0);
        s.Edit(()=>{s.Current.Add(0,65,96);s.Item.Notes[0].Lyric="未登録";s.Current.Add(96,67,96);s.Item.Notes[1].Lyric="あ";});
        layout("VoiceMissing008");
        var jump=Find<Button>(panel).Single(v=>v.IsVisible&&v.ToolTip is string txt&&txt.StartsWith("原音が見つからない"));
        jump.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));layout("");
        Check(s.Selected.Single().Lyric=="未登録","jump to missing alias");
        s.VocalRoll.MoveTo(s.VocalRoll.Cell(30,65));
        Check(s.VocalRoll.ToolTip is string message&&message.Contains("原音なし")&&message.Contains("未登録"),"missing voice tooltip and complete long lyric");
        s.AssignLyrics("あ");layout("");
        Check(!jump.IsVisible&&s.Audio.VoiceWarning==null,"fix missing alias from selection");
        s.Width=960;s.Height=620;layout("VoiceCompact008");
        Check(s.VocalRoll.ActualHeight>85&&field.ActualWidth>52,"compact roll and usable text field");
        s.Width=1440;s.Height=900;layout("");
    }
    public static void Run(Studio s,Action<string> layout,Action<UIElement,Key> key)
    {
        Directory.CreateDirectory(root);
        var bank=Audio();
        Editor(s,layout,key,bank);
        s.Selected.Clear();s.Index=0;s.Song=new Song{Bars=12};s.Commit();
        Score(s,layout);
    }
}
