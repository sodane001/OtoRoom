using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NAudio.Midi;
using OtoRoom;
using static ExtendedChecks;

static class SynthChecks
{
    const string Folder="checks/Synth012/";
    const int Start=200,Count=56;
    static IEnumerable<int> Ids=>Enumerable.Range(Start,Count);

    public static void Run(Studio studio,Action<string> layout)
    {
        Directory.CreateDirectory(Folder);
        var bank=Instruments.All;
        Check(bank.Length==400&&Music.Sounds.Length==400&&Patches.All.Length==400&&
            bank[199].Name==Music.Sounds[199]&&bank[200].Name=="モーフリード"&&bank[255].Name=="ポンピングパッド",
            "new synth bank follows the original 200 slots");
        Check(bank.Count(i=>i.Category=="シンセ")==77&&bank.Where(i=>i.Category=="シンセ").All(i=>SynthBank.Roles.Contains(i.Role))
            &&SynthBank.Roles.Length==7&&SynthBank.Roles.All(r=>Ids.Count(i=>bank[i].Role==r)==8),"77 synth sounds, 8 additions per role");
        Check(Ids.All(i=>bank.Count(b=>b.Name==bank[i].Name)==1&&bank[i].Program is >=0 and <128&&
            bank[i].Detail.Length>12&&bank[i].Search.Contains("追加シンセ")&&Patches.All[i]==SynthBank.Entries[i-Start].Patch),
            "each new sound has a unique name, description, MIDI program and matching patch");
        SoundEngine();
        Playback();
        RoundTrip();
        Interface(studio,layout);
    }

    static void SoundEngine()
    {
        foreach(var shape in Enum.GetValues<Shape>())
        foreach(double frequency in new double[]{32,110,440,2000,11000}){
            var x=WaveTables.Wave(shape,WaveTables.Band(frequency));
            if(Math.Abs(x.Take(x.Length-2).Average())>1e-6||x.Any(v=>!float.IsFinite(v))||
                Math.Abs(x.Take(x.Length-2).Average(v=>v*v)-.25)>1e-5||x[^2]!=x[0])
                throw new Exception($"Invalid wavetable {shape} @ {frequency}");
        }
        Check(true,"all wavetable shapes centred, periodic and normalized across registers");
        var block=new float[24000];
        foreach(int i in Ids){
            var p=Patches.All[i];
            foreach(int key in new[]{0,24,60,104,127}){
                double hz=440*Math.Pow(2,(key-69)/12.0);
                var voice=p.Begin(hz,key,.97,13230,Dsp.Seed(0,key,i),.33*p.Gain,48);
                Array.Clear(block);voice.Render(block,0,0,block.Length/2);
                if(block.Any(v=>!float.IsFinite(v)||Math.Abs(v)>6)||!block.Any(v=>Math.Abs(v)>1e-7))
                    throw new Exception($"Invalid synth {i} at key {key}");
            }
            if(p is not (WavePatch or GrainPatch))continue;
            NoteVoice Create()=>p.Begin(293.665,62,.74,60000,4321,.29*p.Gain,240);
            var voice2=Create();
            Array.Clear(block);voice2.Render(block,0,0,block.Length/2);
            float[] partial=new float[1184];
            Create().Render(partial,0,9223,partial.Length/2);
            if(!block.AsSpan(9223*2,partial.Length).SequenceEqual(partial))throw new Exception($"Seek mismatch {i}");
        }
        Check(true,"56 programs produce finite audio across 5 registers; wave and granular voices reproduce exact offsets");
        var rising=Patches.All[246].Begin(4186,108,1,100*Synth.Rate,37,.6,19200);
        Array.Clear(block);rising.Render(block,0,80*Synth.Rate,block.Length/2);
        Check(block.All(x=>float.IsFinite(x)&&Math.Abs(x)<2),"riser remains bounded after 80 seconds");
        using var preview=new Synth();
        float[] clip=new float[Synth.Rate*5];
        foreach(int i in Ids){
            preview.Audition(i,false);preview.Read(clip,0,clip.Length);
            double peak=clip.Max(Math.Abs);
            if(peak is <.12 or >.8||clip[^1]!=0||clip[^2]!=0||preview.Audible)
                throw new Exception($"Preview {i} level or fade {peak}");
        }
        Check(true,"all added auditions have peak headroom and end at zero");
    }

    static void Playback()
    {
        using var engine=new Synth();
        foreach(int bpm in new[]{57,127,211}){
            var song=new Song{Bars=2,Bpm=bpm,Numerator=7,Denominator=8};
            var t=song.Tracks[0];t.Sound=254;t.Add(24,60,384);
            engine.SetSong(song);engine.Seek(0);engine.Playing=true;
            float[] data=new float[song.Frame(408)*2];
            engine.Read(data,0,data.Length);
            for(int i=0;i<16;i++){
                var window=data.AsSpan(2*song.Frame(24+24*i+4),song.Frame(8)*2);
                bool active=window.ToArray().Any(v=>Math.Abs(v)>.003);
                if(active!=(i%8 is 0 or 3 or 6))throw new Exception($"Gate missed step {i} at {bpm}");
            }
            engine.Seek(174);
            var resume=new float[1964];engine.Read(resume,0,resume.Length);
            Check(data.AsSpan(song.Frame(174)*2,resume.Length).SequenceEqual(resume)&&resume.Any(v=>Math.Abs(v)>.01),
                $"3+3+2 gate follows {bpm} BPM in 7/8, including seek");
        }
        var backing=new Song{Bars=2,Bpm=120};
        backing.Tracks[0].Sound=233;backing.Tracks[0].Add(0,65,720);
        using var mix=new Synth();mix.SetSong(backing);mix.Playing=true;
        engine.SetSong(backing);engine.Seek(0);engine.Playing=true;engine.Audition(232,false);
        float[] dry=new float[Synth.Rate*5],wet=new float[dry.Length];
        engine.Read(wet,0,wet.Length);mix.Read(dry,0,dry.Length);
        Check(wet[^1]==dry[^1]&&wet[^2]==dry[^2]&&dry[^2]!=0&&!wet.SequenceEqual(dry),"audition fade never attenuates the playing song");
        using var preview=new Synth();
        preview.Audition(254,false,60);
        float[] slow=new float[Synth.Rate*9];
        preview.Read(slow,0,slow.Length-2);
        Check(preview.Audible&&slow.AsSpan(Synth.Rate,2048).ToArray().All(x=>x==0)&&
            slow.AsSpan((int)(Synth.Rate*1.6),2048).ToArray().Any(x=>Math.Abs(x)>.01),"preview matches the project tempo, including rests");
        preview.Read(slow,slow.Length-2,2);
        Check(!preview.Audible,"60 BPM preview completes after four beats and its release");
    }

    static void RoundTrip()
    {
        var s=new Song{Bars=16,Bpm=132};
        var track=s.Tracks[0];track.Items.Clear();
        foreach(int i in Ids){
            var item=new MusicItem{Tick=(i-Start)*96,Span=96,Sound=i};
            item.Notes.Add(new Note{Tick=item.Tick,Pitch=Instruments.All[i].BaseNote,Length=90,Velocity=101});
            track.Items.Add(item);
        }
        track.Items[^1].Effects.Add(Effect.Create("delay"));
        s.Save(Folder+"SynthBank.otoroom");
        var loaded=Song.Load(Folder+"SynthBank.otoroom");
        Check(loaded.Tracks.Single().Items.Select(i=>i.Sound).SequenceEqual(Ids)&&
            loaded.Tracks[0].Items[^1].Effects.Single().Kind=="delay","save and reopen all 56 sound indices on one track with item FX");
        MidiIO.Save(loaded,Folder+"SynthBank.mid");
        var file=new MidiFile(Folder+"SynthBank.mid",false);
        var programs=Enumerable.Range(0,file.Tracks).SelectMany(i=>file.Events[i]).OfType<PatchChangeEvent>().Select(p=>p.Patch);
        Check(programs.SequenceEqual(Ids.Select(i=>Instruments.All[i].Program)),"all new MIDI program changes written");
        Synth.Export(loaded,Folder+"SynthBank.wav");
        var wave=AudioAsset.Read(Folder+"SynthBank.wav");
        Check(track.Items.All(m=>wave.Peak(s.Frame(m.Tick),s.Frame(m.Tick+90))>.001),"project renders all new items to WAV");
    }

    static void Interface(Studio s,Action<string> layout)
    {
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
        static void Choose(MenuItem b)=>b.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,b));
        static ContextMenu Menu(object view,string method)=>(ContextMenu)view.GetType()
            .GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(view,null)!;
        s.OpenSounds();layout("");
        var b=s.SoundBrowser;
        Button Command(string tip)=>Find<Button>(b).Single(x=>x.ToolTip as string==tip);
        var input=Find<TextBox>(b).Single();
        var toggle=Command("追加したシンセだけを表示 / 解除");
        int initial=s.Item.Sound,notes=s.Item.Notes.Count,fx=s.Item.Effects.Count;
        Check(b.Matching("").Count()==400&&b.Matching("追加シンセ").Count()==56&&b.Matching("テンポ同期").Count()==8,"synth catalog and search");
        Press(toggle);layout("Synth012/Browser");
        Check(b.Matching("").Count()==56&&b.Matching("8bit").Count()>=2&&b.Matching("グラニュラー").Count()>=4&&b.Matching("fm").Count()>=6,"new-only filter combines with tags");
        var preview=Command("試聴 / 停止　モーフリード");
        Press(preview);layout("Synth012/Audition");
        Check(s.Audio.PreviewSound==Start&&s.Item.Sound==initial,"audition does not replace the current sound");
        Press(preview);
        Check(s.Audio.PreviewSound==-1,"second click stops synth audition");
        var menu=Menu(b,"SynthMenu");
        Choose(menu.Items.OfType<MenuItem>().Single(m=>m.Header as string=="パッド"));layout("Synth012/Pads");
        Check(b.Matching("").Count()==8&&b.Matching("").All(x=>Instruments.All[x.Index].Role==SynthBank.Pad),"8 new pads in the role picker");
        input.Text="粒子の雲";layout("");
        var choose=Find<Button>(b).Single(x=>x.ToolTip is string tip&&tip.StartsWith("粒子の雲　"));
        Press(choose);
        Check(s.Item.Sound==233&&s.Item.Notes.Count==notes&&s.Item.Effects.Count==fx,"granular pad applies to the selected item, preserving notes and effects");
        s.Undo();
        Check(s.Item.Sound==initial,"undo synth replacement");
        int before=s.Current.Items.Count;
        Press(Command("この音源でアイテムを追加　粒子の雲"));
        Check(s.Item.Sound==233&&s.Current.Items.Count==before+1,"plus creates a separate item for the synth");
        s.Undo();input.Clear();
        Choose(Menu(b,"SynthMenu").Items.OfType<MenuItem>().Single(m=>m.Header as string=="全音色に戻る"));
        Check(b.Matching("").Count()==400,"clearing both filters returns all sound categories");
        var quick=Menu(s,"QuickSounds").Items.OfType<MenuItem>().Single(m=>m.Header as string=="シンセ");
        var roles=quick.Items.OfType<MenuItem>().ToArray();
        Check(roles.Length==7&&roles.Sum(m=>m.Items.Count)==77,"all old and new synths in seven property submenus");
        var last=roles.Last().Items.OfType<MenuItem>().Single(m=>m.Header as string=="ポンピングパッド");
        Choose(last);
        Check(s.Item.Sound==255,"last synth selectable from properties");
        s.Audio.StopPreview();s.Undo();s.OpenSounds();Press(toggle);s.Width=1100;s.Height=684;layout("Synth012/Compact");
        Check(toggle.IsVisible&&toggle.ActualWidth>=90,"synth controls at compact studio size");
    }
}
