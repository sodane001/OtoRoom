using System.Runtime.InteropServices;
using static System.Math;
namespace OtoRoom;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ParameterRamp(uint Id,float First,float Last);

public sealed partial class VstSession
{
    sealed class VstMotion
    {
        internal readonly MotionLane? Mix;
        readonly (uint Id,int Steps,MotionLane Curve)[] changes;
        internal readonly ParameterRamp[] Ramps;
        readonly TempoClock map;
        readonly int first,frameOffset;
        internal VstMotion(Effect e,TempoClock clock,int start,VstControl[] controls)
        {
            map=clock;first=start;frameOffset=e.External?.Instrument==true?clock.Frame(first):0;
            Mix=e.Automation.Active("Mix");
            List<(uint,int,MotionLane)> fields=[];
            foreach(var l in e.Automation??[]){
                if(!l.Enabled||!Motion.ParameterId(l.Key,out uint id))continue;
                var param=Array.Find(controls,c=>c.Id==id);
                if(param!=null)fields.Add((id,param.Steps,l));
            }
            changes=fields.ToArray();Ramps=new ParameterRamp[changes.Length];
        }
        internal double Level(int frame)=>Mix!.Value(Motion.LocalTick(map,frame+frameOffset,first))*.01;
        static float Normal(double value,int steps)
        {
            value=Clamp(value*.0001,0,1);
            return (float)(steps>0?Round(value*steps)/steps:value);
        }
        internal void Evaluate(int frame,int length)
        {
            double a=Motion.LocalTick(map,frame+frameOffset,first),b=Motion.LocalTick(map,frame+frameOffset+length-1,first);
            for(int i=0;i<changes.Length;i++){
                var (id,steps,lane)=changes[i];
                Ramps[i]=new(id,Normal(lane.Value(a),steps),Normal(lane.Value(b),steps));
            }
        }
    }
    volatile VstMotion? automation;
    internal void Automate(Effect effect,TempoClock clock,int tick)=>
        automation=effect.Automation?.Any(l=>l.Enabled)==true?new(effect,clock,tick,Controls):null;
    internal bool HasMix=>automation?.Mix!=null;
}
