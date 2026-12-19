using OtoRoom;
using static ExtendedChecks;
using static System.Math;
using System.IO;
using System.Buffers.Binary;

static partial class Studio16Checks
{
    sealed class TestInput:IRecorderInput
    {
        internal bool opened,closed;
        internal Action<byte[],int> send;
        internal Action<Exception> finish;
        public void Begin(Microphone device,RecordingSetup setup,Action<byte[],int> data,Action<Exception> stopped){
            opened=true;send=data;finish=stopped;
        }
        public void End()=>finish(null);
        public void Dispose()=>closed=true;
    }
    static byte[] InputWave(int frames,int rate,int channels,bool clip=false)
    {
        var data=new byte[frames*channels*2];
        for(int i=0;i<frames;i++){
            double env=.7+.21*Cos(PI*i/(rate*.175));
            for(int k=0;k<channels;k++){
                short v=(short)(env*Sin(i*2*PI*(360+100*k)/rate)*(k==0?21000:9500));
                if(clip&&i==0)v=-32768;
                BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(2*(i*channels+k)),v);
            }
        }
        return data;
    }
    static async Task RecordingChecks(Studio s,Action<string> view)
    {
        var song=MelodyExample();
        var options=new RecordingSetup(816,44100,2,1,true,false,21);
        int count=options.OutputFrames(song);
        Check(count==(int)Round(44100*3*60d/123)&&options.Skip(song)>count,"count-in follows local 3/4 and BPM, latency in input frames");
        using(var synth=new Synth()){
            synth.SetSong(song);synth.PrepareInput(false);synth.BeginTake(song,options);
            var data=new float[(count+5000)*2];
            synth.Read(data,0,(count-1)*2);
            Check(!synth.Playing&&synth.Counting==1&&synth.Tick==816,"hold cursor during count-in");
            synth.Read(data,(count-1)*2,10002);
            Check(synth.Playing&&synth.Counting==0&&synth.Tick>816&&Rms(data,0,1300)>.01&&Rms(data,4000,6000)==0&&Rms(data,count,count+5000)>.01,
                "start playback exactly on final count, even across a buffer");
            synth.BeginTake(song,options);synth.Pause();
            Check(!synth.Playing&&synth.Counting==0,"cancel count-in on pause");
            var dry=options with{CountBars=0,Click=true,Tick=768,Backing=false};
            synth.BeginTake(song,dry);synth.Read(data,0,28000);
            Check(synth.Playing&&Rms(data,0,1600)>.01&&Rms(data,2000,14000)==0,"click-only monitoring without song bleed");
            dry=dry with{Tick=song.Duration};
            synth.BeginTake(song,dry);synth.Read(data,0,28000);
            Check(synth.Playing&&Rms(data,0,1600)>.01&&synth.Tick>song.Duration,"continue click past the last existing bar");
            int beyond=synth.Tick;
            synth.SetSong(song);
            Check(synth.Tick==beyond&&synth.Capturing,"refresh cannot rewind the metronome during recording past the last bar");
            synth.Pause();
        }
        var wave=InputWave(44100,44100,2);
        using(var buffer=new TakeBuffer(song,options)){
            var header=InputWave(options.Skip(song),44100,2,true);
            buffer.Append(header.AsSpan(0,header.Length-12));
            Check(buffer.Read().Remaining==3,"input pre-roll in frames");
            buffer.Append(header.AsSpan(header.Length-12).ToArray().Concat(wave.Take(32)).ToArray());
            buffer.Append(wave.AsSpan(32));
            var state=buffer.Read();
            Check(!state.Over&&state.Frames==44100&&state.Left>state.Right,"stereo meter and count-in clipping excluded");
            var asset=buffer.Finish(AudioAsset.MemoryLimit,default);
            using var stream=asset.OriginalStream();stream.Position=44;byte[] bytes=new byte[wave.Length];stream.ReadExactly(bytes);
            Check(bytes.SequenceEqual(wave)&&asset.Frames==44100&&asset.Channels==2,"unaltered PCM after count-in / correction");
        }
        var mono=options with{Rate=48000,Channels=1,CountBars=0,Backing=false,LatencyMs=0};
        using(var buffer=new TakeBuffer(song,mono)){
            var fake=InputWave(48000,48000,1,true);buffer.Append(fake);
            Check(buffer.Read().Over,"detect negative full scale clip without overflow");
            var asset=buffer.Finish(AudioAsset.MemoryLimit,default);
            Check(asset.OriginalRate==48000&&asset.Channels==1&&Abs(asset.Frames-44100)<5,"import 48 kHz mono take for stereo project");
        }
        bool reject=false;
        try{(mono with{Tick=song.Limit}).Room(song);}catch(InvalidDataException){reject=true;}
        Check(reject,"prevent starting beyond maximum duration");
        using(var b=new TakeBuffer(song,mono with{Tick=song.Limit-24})){
            Check(b.Append(InputWave(48000,48000,1))&&b.Read().Frames==b.Limit,"stop automatically at remaining song capacity");
        }
        Reset(s,song);
        var capture=s.Recorder;var devices=Microphone.Available();
        Check(devices.Select(d=>d.Id).Distinct().Count()==devices.Count&&!capture.Pending,"enumerate inputs only without opening a device");
        s.Workspace.Activate("record");view("RecordReady");
        var dev=new Microphone(11,"テスト信号",2);
        s.Audio.Loop=true;s.Audio.Click=true;
        var source=new TestInput();capture.StartInput(source,dev,options);
        s.Seek(0);
        Check(s.PositionTick==options.Tick&&s.Audio.Counting==count&&!s.ChangeTime(0,170,null,null)&&s.Song.Bpm==116,
            "recording position and count-in stay fixed during seek or tempo edits");
        Check(s.RecordingLabel.StartsWith("−"),"show pre-roll on transport");
        s.Audio.Audition(3,false);
        s.Audio.AuditionScore(song.Tracks[0].Items,100,false);
        s.Audio.ListenBeat(BeatSequence.Preset(0,4,4),11,120,false);
        s.Audio.ListenBand(song,song.Tracks,0,song.Duration,false);
        Check(s.Audio.PreviewSound==-1&&s.Audio.Capturing&&s.Audio.Counting==count,"no stray previews or transport resets during a take");
        var skip=new byte[4*options.Skip(song)];source.send(skip,skip.Length);
        await Task.Run(()=>source.send(wave,wave.Length));
        capture.Meter();view("RecordLive");
        Check(s.RecordingLabel=="00:01.00","top level recording indicator follows captured frames");
        Check(source.opened&&capture.Active&&!s.Audio.Loop&&!s.Audio.Click,"recording loop disabled temporarily");
        capture.Stop();await capture.Finished.WaitAsync(TimeSpan.FromSeconds(8));
        Check(!capture.Active&&source.closed&&s.Audio.Click&&s.Audio.Loop&&capture.Take?.Frames==44100&&capture.At==816,"release input, restore playback settings and retain take");
        Check(!capture.ConfirmSwitch()&&s.RecordingLabel=="テイク確認","unplaced take blocks project switch");
        capture.Preview();var read=new float[64000];s.Audio.Read(read,0,read.Length);
        Check(s.Audio.PreviewSound==Synth.TakePreview&&read.Max()>.05,"listen before insert");capture.Preview();
        view("Record");
        string file=Root+"Input.wav";capture.WriteWave(file);Check(AudioAsset.Read(file).Key==capture.Take.Key,"standalone WAV export is lossless");
        await capture.Insert(0);
        Check(!capture.Pending&&s.Song.Tracks[0].Clips.Single().Tick==816&&s.Song.Materials.Count==1&&s.Song.Tracks.Count==1,"record to existing track and materials");
        file=Root+"Recorded.otoroom";s.Song.Save(file);var loaded=Song.Load(file);
        Check(loaded.Sources.Single().Key==s.Song.Sources.Single().Key,"reopen project with recording");
        s.Undo();Check(!s.Song.Sources.Any(),"undo removes recorded material and clip together");
        source=new TestInput();capture.StartInput(source,dev,mono);
        var samples=InputWave(48000,48000,1);source.send(samples,samples.Length);source.finish(new IOException("test unplug"));
        await capture.Finished.WaitAsync(TimeSpan.FromSeconds(8));
        Check(capture.Take?.Channels==1&&source.closed,"preserve audio captured before disconnection");
        await capture.Insert(-1);Check(s.Song.Tracks.Count==2&&s.Current.Clips.Count==1,"new track placement");
        source=new TestInput();capture.StartInput(source,dev,mono);source.send(samples,samples.Length);capture.Stop();await capture.Finished;
        await capture.Insert(-2);Check(s.Song.Tracks.Count==2&&s.Song.Materials.Count==1,"material only / duplicate audio reused");
        source=new TestInput();capture.StartInput(source,dev,mono);capture.Stop();await capture.Finished;
        Check(!capture.Pending&&source.closed,"release microphone on empty recording");
        s.Audio.Click=false;s.Audio.Loop=false;Reset(s);
    }
}
