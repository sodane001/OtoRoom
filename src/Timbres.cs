using static System.Math;
namespace OtoRoom;

public sealed partial class Synth
{
    // A scheduled note. Rendering state lives in a NoteVoice created when the note first sounds.
    readonly record struct Voice(int Start,int Hold,int Sound,int Pitch,double Hz,double Velocity,int End,int Ticks);
    sealed class Sounding(Voice v)
    {
        public readonly Voice V=v;
        public NoteVoice? Dsp;
    }
    static Voice Make(int sound,Note n,int at,int length)
    {
        var patch=Patches.All[sound];
        double hz=440*Pow(2,(n.Pitch-69)/12.0);
        int hold=Max(1,length);
        int end=patch is DrumPatch kit?at+kit.Length(n.Pitch):at+hold+patch.Tail(hz);
        return new(at,hold,sound,n.Pitch,hz,Clamp(n.Velocity,1,127)/127.0,end,n.Length);
    }
    static NoteVoice Start(in Voice v)
    {
        var patch=Patches.All[v.Sound];
        return patch.Begin(v.Hz,v.Pitch,v.Velocity,v.Hold,Dsp.Seed(v.Start,v.Pitch,v.Sound),.34*v.Velocity*patch.Gain,v.Ticks);
    }
}
