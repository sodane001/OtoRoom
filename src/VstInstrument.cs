using System.Runtime.InteropServices;
namespace OtoRoom;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct MidiMessage(int Offset,int Id,int Pitch,int Velocity);

// An instrument sees a local transport starting at its item's first tick. This
// also lets editors with their own internal score follow item moves and seeks.
internal sealed class VstInstrument
{
    readonly VstSession host;
    readonly int begin,stop;
    double gain;
    public VstSession Session=>host;
    readonly record struct Key(int Start,int End,int Id,int Pitch,int Velocity);
    readonly Key[] keys;
    readonly MidiMessage[] schedule;
    readonly MidiMessage[] block=new MidiMessage[VstSession.MaxEvents];
    readonly float[] audio=new float[1024];
    int next,previous=-1;
    public VstInstrument(VstSession session,MusicItem part,Func<int,int> clock)
    {
        host=session;gain=part.Generator!.Mix*.01;
        begin=clock(part.From);stop=clock(part.End)+(part.Notes.Count>0?Synth.Rate*2:0);
        keys=part.Notes.Select((n,i)=>new Key(clock(n.Tick),clock(n.End),i+1,n.Pitch,n.Velocity)).ToArray();
        schedule=keys.SelectMany(k=>new[]{new MidiMessage(k.Start,k.Id,k.Pitch,k.Velocity),new MidiMessage(k.End,k.Id,k.Pitch,0)})
            .OrderBy(e=>e.Offset).ThenBy(e=>e.Velocity!=0).ToArray();
    }
    // Keep the synth's envelope and sequencer cursor during unrelated edits.
    public bool Reuse(MusicItem part,Func<int,int> clock)
    {
        if(begin!=clock(part.From)||stop!=clock(part.End)+(part.Notes.Count>0?Synth.Rate*2:0)||keys.Length!=part.Notes.Count)return false;
        for(int i=0;i<keys.Length;i++){
            var n=part.Notes[i];
            if(keys[i]!=new Key(clock(n.Tick),clock(n.End),i+1,n.Pitch,n.Velocity))return false;
        }
        gain=part.Generator!.Mix*.01;return true;
    }
    public void Reset(){previous=-1;}
    public void Mix(float[] work,int from,int until)
    {
        int start=Math.Max(from,begin),end=Math.Min(until,stop);
        if(start>=end||gain<=0)return;
        int used=0;
        if(previous!=start){
            host.Reset();next=0;
            while(next<schedule.Length&&schedule[next].Offset<start)next++;
            foreach(var note in keys){
                if(note.Start<start&&note.End>start&&used<block.Length)
                    block[used++]=new(0,note.Id,note.Pitch,note.Velocity);
            }
        }
        while(next<schedule.Length&&schedule[next].Offset<end){
            var e=schedule[next++];
            if(used<block.Length)block[used++]=e with{Offset=e.Offset-start};
        }
        int count=(end-start)*2;
        Array.Clear(audio,0,count);
        host.ProcessMidi(audio,count,start-begin,gain,block,used);
        previous=end;
        Array.Copy(audio,0,work,(start-from)*2,count);
    }
}
