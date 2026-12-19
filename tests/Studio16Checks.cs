using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    const string Root="checks/Studio016/";
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static Button Named(DependencyObject pane,string text)=>Find<Button>(pane).First(b=>
        (b.Content is TextBlock t?t.Text:b.Content as string)==text&&b.IsVisible);
    internal static float[] Render(Song song,int block=512,int from=0,int? until=null,int tail=0)
    {
        using var synth=new Synth();synth.SetSong(song);synth.Seek(from);synth.Playing=true;
        int frames=song.FrameSpan(from,until??song.Duration)+tail;
        var result=new float[frames*2];
        for(int at=0;at<frames;at+=block)synth.Read(result,at*2,2*Min(frames-at,block));
        if(!Array.TrueForAll(result,float.IsFinite))throw new InvalidDataException("Nonfinite output");
        return result;
    }
    static double Rms(float[] data,int first,int end,int channel=0)
    {
        double sum=0;
        for(int i=first;i<end;i++){double y=data[i*2+channel];sum+=y*y;}
        return Sqrt(sum/Max(1,end-first));
    }
    static void Reset(Studio s, Song song=null)
    {
        typeof(Studio).GetMethod("Reset",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
            .Invoke(s,[song??new Song(),"無題",null,null]);
        s.Workspace.Restore();
    }
    internal static async Task Run(Studio s,Action<string> layout,string[] args)
    {
        Directory.CreateDirectory(Root);
        bool RunPart(string id)=>args.Length==0||args.Contains(id);
        void View(string name="")=>layout(name==""?"":"Studio016/"+name);
        if(RunPart("tour"))TutorialChecks(s,View);
        if(RunPart("windows"))WindowChecks(s,View);
        if(RunPart("tempo")){TempoChecks(s,View);MaterialTempo(s,View);}
        if(RunPart("motion")){MotionChecks(s,View);ClipPitchChecks();}
        if(RunPart("motionui")){MotionUI(s,View);MotionGroups(s,View);}
        if(RunPart("presets"))PresetChecks(s,View);
        if(RunPart("master"))await MasterChecks(s,View);
        if(RunPart("drumroll"))DrumChecks(s,View);
        if(RunPart("composition"))CompositionChecks(s,View);
        if(RunPart("backing"))BackingChecks(s,View);
        if(RunPart("record"))await RecordingChecks(s,View);
        if(RunPart("visual"))await VisualChecks(s,View);
        if(RunPart("captions"))await CaptionChecks(s,View);
        if(RunPart("voiceui"))await VoiceLabChecks(s,View);
        if(RunPart("voice"))VocalScore();
        if(RunPart("fx"))EffectChecks16(s,View);
        if(RunPart("instruments")||args.Contains("calibrate"))EnsembleChecks(s,View,args.Contains("calibrate"));
        await Task.Yield();
        View();
    }
}
