namespace OtoRoom;

internal sealed partial class EffectUnit
{
    readonly PluginChain? program;

    // The nested units can only be built-in effects. They keep their own
    // delay/filter histories across changes to either macro control.
    sealed class PluginChain
    {
        readonly PluginKnob[] knobs;
        readonly EffectUnit[] units;
        readonly (double A,double B,double Mix)[] values;
        internal readonly float[] Buffer=new float[1024];
        internal PluginChain(PluginEffect definition)
        {
            knobs=definition.Knobs;
            units=definition.Stages.Select(s=>new EffectUnit(s.Create())).ToArray();
            values=units.Select(u=>(u.a,u.b,u.wet*100)).ToArray();
        }
        internal void Clear(){foreach(var unit in units)unit.Clear();}
        internal void Configure(double first,double second)
        {
            for(int i=0;i<knobs.Length;i++){
                double k=Math.Clamp(i==0?first:second,0,100)*.01;
                foreach(var link in knobs[i].Links){
                    ref var p=ref values[link.Stage];
                    double n=link.From+(link.To-link.From)*k;
                    if(link.Param=="a")p.A=n;
                    else if(link.Param=="b")p.B=n;
                    else p.Mix=n;
                }
            }
            for(int i=0;i<units.Length;i++){
                var unit=units[i];var p=values[i];
                unit.wet=p.Mix*.01;
                if(p.A!=unit.a||p.B!=unit.b)unit.SetValues(p.A,p.B);
            }
        }
        internal void Run(int count,int frame)
        {
            foreach(var u in units)u.Process(Buffer,count,frame);
        }
    }

    void ProcessProgram(PluginChain chain,float[] data,int count,int frame)
    {
        int offset=0;
        while(offset<count){
            int start=frame+offset/2;
            int size=Math.Min(count-offset,chain.Buffer.Length);
            if(automationClock!=null){
                // Parameter update boundaries are absolute, even when the
                // device or renderer uses blocks of different sizes.
                if(automatedA!=null||automatedB!=null)size=Math.Min(size,2*(16-(start&15)));
                Movement(automationClock,start);
            }
            Array.Copy(data,offset,chain.Buffer,0,size);
            chain.Run(size,start);
            for(int i=0;i<size;i+=2){
                if(i>0&&automatedMix!=null&&automationClock!=null)Movement(automationClock,start+i/2);
                int j=offset+i;
                data[j]=(float)(data[j]+(chain.Buffer[i]-data[j])*wet);
                data[j+1]=(float)(data[j+1]+(chain.Buffer[i+1]-data[j+1])*wet);
            }
            if(automationClock!=null)updateAt=start+size/2;
            offset+=size;
        }
    }
}
