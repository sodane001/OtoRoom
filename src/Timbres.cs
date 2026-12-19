using static System.Math;
namespace OtoRoom;

public sealed partial class Synth
{
    // A scheduled note. Rendering state lives in a NoteVoice created when the note first sounds.
    readonly record struct Voice(int Start,int Hold,int Sound,int Pitch,double Hz,double Velocity,int End,int Ticks,SoundPatch Patch,TempoClock? Timing,int Tick)
    {
        internal Voice WithPatch(SoundPatch patch)=>this with{Patch=patch,End=Start+Hold+patch.Tail(Hz)};
    }
    sealed class Sounding(Voice v)
    {
        public Voice V=v;
        public NoteVoice? Dsp;
    }
    static Voice Make(int sound,Note n,int at,int length,SoundPatch patch,TempoClock? timing=null)
    {
        double hz=440*Pow(2,(n.Pitch-69)/12.0);
        int hold=Max(1,length);
        var kit=patch as DrumPatch??(patch as MotionPatch)?.Drums;
        int end=kit!=null?at+kit.Length(n.Pitch):at+hold+patch.Tail(hz);
        return new(at,hold,sound,n.Pitch,hz,Clamp(n.Velocity,1,127)/127.0,end,n.Length,patch,timing,n.Tick);
    }
    static NoteVoice Start(in Voice v)
    {
        var patch=v.Patch;
        var voice=patch.Begin(v.Hz,v.Pitch,v.Velocity,v.Hold,Dsp.Seed(v.Start,v.Pitch,v.Sound),.34*v.Velocity*patch.Gain,v.Ticks);
        voice.Schedule(v.Start);
        if(v.Timing is {HasTempo:true} map)voice.Sync(map,v.Tick);
        return voice;
    }
}
