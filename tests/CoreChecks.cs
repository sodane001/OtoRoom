using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OtoRoom;
using static OtoRoom.Music;

static class CoreChecks
{
    static void Require(bool flag,string message){if(!flag)throw new Exception(message);}
    static float[] Render(Song s,int samples=44100)
    {
        using var engine=new Synth();engine.SetSong(s);engine.Playing=true;
        float[] data=new float[samples*2];engine.Read(data,0,data.Length);
        return data;
    }
    static void Ok(string msg)=>Console.WriteLine("OK   "+msg);
    public static void Run(string[] args)
    {
        var old=Song.Load("tests/fixtures/Legacy-0.01.otoloom");
        Require(old.Tracks[0].Effects[0].Kind=="room"&&old.Tracks[0].Effects[1].Mix==8&&old.Tracks.Count==5,"legacy");
        Ok("0.01 project migration");
        foreach(var (n,d) in Meters.Append((16,16)).Append((1,2)))
        {
            var meter=new Song{Numerator=n,Denominator=d,Bpm=121,Bars=1};
            Song.AddBeat(meter.Tracks[0],0,n,d);
            Require(meter.Duration==Whole*n/d&&meter.LastTick<=meter.Bar,"beat crosses bar");
            Require(meter.GridAt(meter.Bar+3,96,true)==meter.Bar,"bar-aligned grid");
            MidiIO.Save(meter,"checks/Meter.mid");
            var m=MidiIO.Read("checks/Meter.mid");
            Require(m.Numerator==n&&m.Denominator==d,$"{n}/{d} MIDI became {m.Numerator}/{m.Denominator}");
            using var a=new Synth();a.SetSong(new Song{Numerator=n,Denominator=d,Bpm=121,Bars=3});a.Click=true;a.Playing=true;
            int frames=meter.Frame(meter.Bar)+500;
            var buffer=new float[frames*2];a.Read(buffer,0,buffer.Length);
            for(int i=0;i<=n;i++)Require(Math.Abs(buffer[(meter.Frame(meter.Pulse*i)+4)*2])>.01,"metronome");
            Require(meter.Position(meter.Bar).StartsWith("002"),"position");
        }
        Ok("meter, MIDI roundtrip, pattern and sample-accurate clicks");
        string mp3="tests/fixtures/試験 440Hz.mp3",wav="tests/fixtures/Stereo24.wav";
        var source=AudioAsset.Read(mp3);var stereo=AudioAsset.Read(wav);
        Require(source.Channels==1&&Math.Abs(source.Frames-Synth.Rate)<2000&&source.Peak(0,30000)>.08,"MP3");
        Require(stereo.Channels==2&&Math.Abs(stereo.Frames-17640)<500&&stereo.Peak(0,15000)>.05,"WAV");
        var mix=new Song{Bpm=120,Numerator=3,Denominator=4,Bars=4};
        var track=mix.Tracks[0];
        var c=AudioClip.Create(source,"試験",48);c.FadeIn=20;c.FadeOut=40;
        track.Clips.Add(c);
        var before=Render(mix);track.Clips.Add(c.Copy());
        var after=Render(mix);
        Require(after.Take(22050).All(v=>v==0)&&after.Max()>before.Max()*1.8,"clip sum / offset");
        track.Clips.Add(AudioClip.Create(stereo,"24bit",96));
        track.Effects.Add(Effect.Create("hall"));
        mix.Save("checks/Audio.otoloom");
        using(var zip=ZipFile.OpenRead("checks/Audio.otoloom"))Require(zip.Entries.Count==3,"duplicates saved");
        var restored=Song.Load("checks/Audio.otoloom");
        Require(restored.Sources.Count()==2&&Render(restored).SequenceEqual(Render(mix)),"archived mix mismatch");
        var clipOnly=mix.Copy();var limited=clipOnly.Tracks[0].Clips[0];
        limited.Effects.Add(new Effect{Kind="gain",A=-10,Mix=100});
        float[] localMix=Render(clipOnly);
        Require(!localMix.SequenceEqual(Render(mix)),"clip effect is audible");
        clipOnly.Save("checks/LocalFx.otoloom");
        Require(localMix.SequenceEqual(Render(Song.Load("checks/LocalFx.otoloom"))),"clip effect roundtrip");
        clipOnly.Tracks[0].Effects.Add(new Effect{Kind="gain",A=-10,Mix=100});
        Require(Render(clipOnly).SequenceEqual(localMix),"note item FX do not color audio clips on same layer");
        var copy=restored.Copy();copy.Tracks[0].Effects[0].Mix=0;copy.Tracks[0].Clips[0].Tick++;
        Require(restored.Tracks[0].Clips[0].Tick==48&&restored.Tracks[0].Effects[0].Mix!=0,"undo copy");
        Synth.Export(restored,"checks/Mixed.wav");
        Ok("real MP3 mono 48 kHz + 24-bit WAV stereo 32 kHz, layering, fades, embed/restore, export");
        Ok("clip-only processing, item separation, project roundtrip");
        var hashes=new HashSet<string>();
        string bank="checks/Samples";Directory.CreateDirectory(bank);
        using var player=new Synth();
        for(int id=0;id<Instruments.All.Length;id++)
        {
            player.Audition(id,false);
            float[] phrase=new float[Synth.Rate*5];player.Read(phrase,0,phrase.Length);
            Require(!player.Audible&&phrase.All(float.IsFinite)&&phrase.Max()>.04,"sample "+id);
            byte[] raw=new byte[phrase.Length*4];Buffer.BlockCopy(phrase,0,raw,0,raw.Length);
            Require(hashes.Add(Convert.ToHexString(SHA256.HashData(raw))),"duplicate patch "+id);
            if(args.Contains("samples"))Synth.SampleFile(id,Path.Combine(bank,$"{id+1:00} {Sounds[id]}.wav"));
        }
        if(args.Contains("samples"))
        {
            var tracks=Instruments.All.Select((inst,id)=>(Name:$"{id+1:00} {inst.Name}.wav",Info:inst)).ToList();
            var index=tracks.Select(row=>$"{row.Name}　｜　{row.Info.Category} {row.Info.Role}　｜　{row.Info.Keywords}　{row.Info.Detail}".TrimEnd());
            File.WriteAllLines(Path.Combine(bank,"音色一覧.txt"),["OtoRoom "+UI.Version+"　内蔵音源の試聴サンプル","各 2.5 秒、44.1 kHz、16 bit ステレオ。再生リストで連続して試聴できます。","",..index],new System.Text.UTF8Encoding(true));
            File.WriteAllLines(Path.Combine(bank,"全音色を再生.m3u8"),["#EXTM3U",..tracks.Select(row=>row.Name)]);
            File.WriteAllLines(Path.Combine(bank,"追加シンセを再生.m3u8"),["#EXTM3U",..tracks.Skip(SynthBank.Start).Take(SynthBank.Entries.Length).Select(row=>row.Name)]);
            File.WriteAllLines(Path.Combine(bank,"0.0.16 新楽器を再生.m3u8"),["#EXTM3U",..tracks.Skip(Patches.EnsembleBank.Start).Take(Patches.EnsembleBank.All.Length).Select(row=>row.Name)]);
            File.WriteAllLines(Path.Combine(bank,"0.0.17 新楽器を再生.m3u8"),["#EXTM3U",..tracks.Skip(Patches.SessionBank.Start).Select(row=>row.Name)]);
            File.WriteAllLines(Path.Combine(bank,"ドラムを再生.m3u8"),["#EXTM3U",..tracks.Where(row=>row.Info.Kit).Select(row=>row.Name)]);
        }
        Ok(hashes.Count+" distinct audition phrases");
        var song=new Song{Bars=1,Bpm=120};
        var t=song.Tracks[0];t.Add(0,46,176,120);t.Add(0,60,114,124);t.Add(40,73,17,95);t.Pan=-46;
        var dry=Render(song);
        var list=new List<string>();
        foreach(var spec in Effects.All)
        {
            var fx=Effect.Create(spec.Key);
            t.Effects=[fx];
            if(spec.Key=="limit")fx.A=-30;
            if(spec.Key=="gate")fx.A=-4;
            var wet=Render(song);
            Require(wet.All(float.IsFinite)&&!dry.SequenceEqual(wet),"inaudible effect "+spec.Key);
            fx.Enabled=false;
            Require(dry.SequenceEqual(Render(song)),"bypass "+spec.Key);
            fx.Enabled=true;fx.Mix=100;
            foreach(bool high in new[]{false,true})
            {
                fx.A=high?spec.A.High:spec.A.Low;
                if(spec.B!=null)fx.B=high?spec.B.High:spec.B.Low;
                Require(Render(song).All(float.IsFinite),"invalid extreme "+spec.Key);
            }
            list.Add(spec.Key);
        }
        t.Effects=[Effect.Create("drive"),Effect.Create("delay")];var ab=Render(song);t.Effects.Reverse();
        Require(!Render(song).SequenceEqual(ab),"order");
        Ok(list.Count+" effects, extreme values, bypass and order");
    }
}
