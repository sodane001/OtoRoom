using System.Buffers.Binary;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using OtoRoom;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    const string LiveRoot="checks/Studio022/";
    internal static async Task Studio22(Studio s,Action<string> layout)
    {
        Directory.CreateDirectory(LiveRoot);
        await HummingChecks(s,layout);
        DraftConversion(s);
        await AutoTuningChecks(s,layout);
    }
    internal static void ApplyConversion(Studio s,string picture,bool replace=false)
    {
        bool seen=false;
        InteractionChecks.InDialog(s,UI.Btn("変換",s.ConvertVoice),dialog=>{
            dialog.UpdateLayout();
            var view=Find<VoiceConversionDialog>(dialog).Single();
            if(replace){
                var check=Find<CheckBox>(dialog).Single(c=>c.Content?.ToString()=="変換先の音符を置換");
                check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent,check));
            }
            Check(view.Valid&&view.Replace==replace,"conversion preview is ready "+picture);
            VoiceDialogPicture(dialog,picture);seen=true;
            dialog.DialogResult=true;
        });
        Check(seen,"voice conversion dialog opened");
    }
    static void DraftConversion(Studio s)
    {
        var song=new Song();
        Note[] phrase=[
            new(){Tick=40,Pitch=64,Length=80,Lyric="きょ",Detune=20,Vibrato=33,Delivery=new(Power:127)},
            new(){Tick=120,Pitch=60,Length=60,Lyric="R"},
            new(){Tick=180,Pitch=66,Length=88,Lyric="a か",Slide=-52},
            new(){Tick=320,Pitch=60,Length=60,Lyric="br"}];
        var item=MelodyTools.ItemFor(phrase,VoiceLibrary.Unassigned,"テスト");
        song.Tracks[0].Items=[item];Reset(s,song);
        ApplyConversion(s,"NewDraft");
        Check(s.Song.Tracks.Count==2&&s.EditingVocaloid&&s.Item.Notes.Count==2&&s.Item.Notes[1].Tick==180&&
            s.Item.Notes[1].Vocaloid.Phoneme=="k a"&&s.Item.Notes[1].Tune.Pitch.Points[0].Cents==-52&&s.Item.Notes[0].Vocaloid.Power==77,
            "offline V7 draft preserves VCV, gaps, tuning and leaves breaths out");
        var path=LiveRoot+"Draft.otoroom";s.Song.Save(path);
        var saved=Song.Load(path);
        Check(Vocaloid7.Locate(saved,null)==(1,0)&&saved.Tracks[1].Item.Notes[0].Vocaloid.Fine==70&&saved.Tracks[0].Notes.Count==4,
            "draft is discoverable for reconnect, no host or bank required");
        s.Undo();Check(s.Song.Tracks.Count==1&&s.Item.Vocal,"undo draft only");
        Reset(s);
    }
    internal static void VoiceDialogPicture(Window window,string name)
    {
        window.UpdateLayout();
        var f=(FrameworkElement)VisualTreeHelper.GetChild(window,0);
        Smoke.Png(f,(int)f.ActualWidth,(int)f.ActualHeight,LiveRoot+name+".png");
    }
    // A synthetic input connected at the same boundary as the microphone.
    // Includes harmonics, a 5 Hz vibrato and quiet gaps between syllables.
    static byte[] Hum(params int[] keys)
    {
        const int rate=44100;
        byte[] array=new byte[rate*keys.Length];
        for(int k=0;k<keys.Length;k++){
            if(keys[k]==0)continue;
            double phase=0;
            for(int i=0;i<rate*.43;i++){
                double t=i/(double)rate;
                double cents=16*Sin(2*PI*5*t)-31*Exp(-30*t);
                phase+=2*PI*440*Pow(2,(keys[k]-69+cents*.01)/12)/rate;
                double env=Min(1,Min(t*60,(.43-t)*60));
                short value=(short)((Sin(phase)+.33*Sin(2*phase)+.12*Cos(3*phase))*env*(10400+1700*k));
                BinaryPrimitives.WriteInt16LittleEndian(array.AsSpan(k*rate+i*2),value);
            }
        }
        return array;
    }
    static async Task HummingChecks(Studio s,Action<string> layout)
    {
        Reset(s,new Song{Bpm=120,Bars=3});s.Workspace.Activate("record");
        var cap=s.Recorder;
        int[] pitches=[60,62,64,65,64,62,60];
        var raw=Hum(pitches);
        var mic=new TestInput();var input=new Microphone(27,"鼻歌のテスト",1);
        var options=new RecordingSetup(96,44100,1,0,false,false,0);
        cap.StartInput(mic,input,options);
        Check(cap.Active&&!cap.Transcribe.IsEnabled,"transcription unavailable during recording");
        mic.send(raw,raw.Length);cap.Stop();await cap.Finished.WaitAsync(TimeSpan.FromSeconds(8));
        layout("Studio022/HumTake");
        Check(cap.Transcribe.IsEnabled&&cap.Take!=null&&mic.closed,"recorder exposes take for transcription once input is closed");
        var clip=AudioClip.Create(cap.Take,"鼻歌のテスト",cap.At);
        var trace=SingerAnalysis.Detect(clip);
        var result=Humming.Transcribe(s.Song,clip,trace,24,80,true).Notes;
        Check(result.Select(n=>n.Pitch).SequenceEqual(pitches),"hum to seven notes via WORLD / "+string.Join(',',result.Select(n=>n.Pitch)));
        Check(result.Select(n=>n.Tick).SequenceEqual(Enumerable.Range(1,7).Select(i=>i*96))&&result.All(n=>n.Tune.Pitch!=null)&&result[4].Velocity>result[1].Velocity,
            "recording offset, grid, velocity and optional pitch bends");
        var rev=clip.Copy();rev.Reverse=true;rev.In=22050;rev.Frames=4*22050;
        var backwards=Humming.Transcribe(s.Song,rev,trace,0,80,false).Notes;
        Check(backwards.Select(n=>n.Pitch).SequenceEqual(new[]{64,65,64,62})&&backwards[0].Tick>96&&backwards.All(n=>n.Tuning==null),"trim and reverse in playback order");
        var map=new Song{Bpm=120,TempoMap=[new(384,60)]};
        var mapped=Humming.Transcribe(map,clip,trace,24,80,false).Notes;
        Check(mapped.Select(n=>n.Tick).SequenceEqual(new[]{96,192,288,384,432,480,528}),"tempo change inside the take");
        var shifted=trace with{Regions=trace.Regions.SetItem(0,trace.Regions[0] with{Shift=200})};
        Check(Humming.Transcribe(s.Song,clip,shifted,24,80,false).Notes[0].Pitch==62&&
            Humming.Transcribe(s.Song,clip,shifted with{Bypass=true},24,80,false).Notes[0].Pitch==60,"honour clip correction and bypass");
        var tiny=clip.Copy();tiny.Tick=s.Song.Limit-10;
        Check(Humming.Transcribe(s.Song,tiny,trace,24,80,false).Outside==7,"report out of range without truncating");
        using(var buffer=new TakeBuffer(s.Song,options)){
            buffer.Append(Hum(0,0));Check(SingerAnalysis.Detect(AudioClip.Create(buffer.Finish(AudioAsset.MemoryLimit,default),"無音"))==null,"silence is not a note");
        }
        var done=new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(20)};
        observer.Tick+=(_,_)=>{
            var dialog=s.OwnedWindows.OfType<Window>().FirstOrDefault(d=>d.Title=="鼻歌から自動採譜"&&d.IsVisible);
            if(dialog==null)return;
            observer.Stop();
            try{
                dialog.UpdateLayout();
                var view=Find<HummingDialog>(dialog).Single();
                view.Words.Text="そらのひかりよね";Check(!view.Valid,"warn on excess lyrics");
                view.Words.Text="そらのひかりよ";
                var check=Find<CheckBox>(view).Single();check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent,check));
                Check(view.Valid&&view.Result().Notes[0].Tune.Pitch!=null,"keep bends and apply lyrics");
                Press(Named(view,"▷  ピアノ試聴"));Check(s.Audio.PreviewSound==-3,"audition before committing");
                VoiceDialogPicture(dialog,"HumDialog");
                Press(Named(dialog,"トラックを追加"));done.TrySetResult(null);
            }catch(Exception e){done.TrySetResult(e);if(dialog.IsVisible)dialog.DialogResult=false;}
        };
        observer.Start();Press(cap.Transcribe);
        var exception=await done.Task.WaitAsync(TimeSpan.FromSeconds(12));observer.Stop();if(exception!=null)throw exception;
        Check(s.Audio.PreviewSound==-1&&s.Song.Tracks.Count==2&&s.Item.Notes.Count==7&&s.Item.Notes[2].Lyric=="の"&&cap.Take==clip.Source,
            "new piano track, original recorded take preserved");
        string file=LiveRoot+"Humming.otoroom";s.Song.Save(file);
        Check(Song.Load(file).Tracks[1].Notes[4].Tune.Pitch!=null,"transcribed notes survive save and reopen");
        s.Undo();Check(s.Song.Tracks.Count==1&&cap.Take==clip.Source,"transcription is one undo without losing the take");
        cap.WriteWave(LiveRoot+"Humming.wav");await cap.Insert(0);
        var ctrl=new HummingDialog(s,clip,trace,VoiceLibrary.Unassigned){Utau=true,Keep=true};
        ctrl.Refresh();var item=ctrl.Result();
        Check(item.Vocal&&item.Valid(s.Song.Limit)&&s.AddMelody(item,"鼻歌","鼻歌を採譜")&&s.Song.Tracks[0].Clips.Single().Source==clip.Source&&s.Song.Sources.Single()==clip.Source,"piano and UTAU destinations, original clip unchanged");
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        try{await s.Transcribe(clip,request:cancel.Token);throw new Exception("expected cancellation");}
        catch(OperationCanceledException){Check(!s.RecordingBusy&&s.Song.Tracks.Count==2,"cancel analysis without side effects");}
        Reset(s);
    }
}
