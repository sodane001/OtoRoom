using OtoRoom;
using static ExtendedChecks;
using static System.Math;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

static partial class Studio16Checks
{
    static void EffectChecks16(Studio s,Action<string> view)
    {
        var all=Effects.All;
        Check(all.Length==224&&SessionEffects.Start==192&&SessionEffects.All.Length==32&&StudioEffects.All.Length==72&&StudioEffects.Start==120&&all.Select(e=>e.Name).Distinct().Count()==224,"224 named effects with 32 added after 192");
        int rate=Synth.Rate;var original=new float[rate*3];
        for(int i=0;i<original.Length/2;i++){
            double t=i/(double)rate;
            double p=Exp(-7*(t%.227));
            original[i*2]=(float)(p*(.39*Sin(Tau*78*t)+.13*Sin(Tau*1379*t)+.11*Cos(Tau*6520*t)+.067*Sin(Tau*242*t)));
            original[i*2+1]=(float)(p*(.29*Sin(Tau*406*t)+.12*Cos(Tau*39*t)+.062*Sin(Tau*5860*t)));
        }
        var hashes=new HashSet<string>();
        List<string> notes=[];
        foreach(var entry in StudioEffects.All.Concat(SessionEffects.All)){
            var spec=entry.Info;var fx=Effect.Create(spec.Key);
            var unit=new EffectUnit(fx);
            float[] RenderEffect(int size){
                var result=new float[original.Length];var scratch=new float[size];
                for(int i=0;i<result.Length;i+=size){
                    int n=Min(size,result.Length-i);Array.Copy(original,i,scratch,0,n);
                    unit.Process(scratch,n,i/2);Array.Copy(scratch,0,result,i,n);
                }
                if(result.Any(v=>!float.IsFinite(v)||Abs(v)>8))throw new Exception("unstable "+spec.Key);
                return result;
            }
            var baseline=RenderEffect(1024);
            unit.Clear();
            if(!baseline.SequenceEqual(RenderEffect(186)))throw new Exception("reset or buffer dependence "+spec.Key);
            if(baseline.SequenceEqual(original)||!hashes.Add(Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(baseline.AsSpan())))))
                throw new Exception("inaudible or duplicate "+spec.Key);
            var one=EffectPresets.Pair(spec.Key);
            if(one.Item1.Setting==one.Item2.Setting||one.Item1.Name==one.Item2.Name)throw new Exception("preset "+spec.Key);
            string report=spec.Key;
            foreach(int variation in new[]{0,1}){
                fx=Effect.Create(spec.Key);
                if(variation==0)fx.A=spec.A.High;else fx.B=spec.B.High;
                unit.Configure(fx);unit.Clear();
                var second=RenderEffect(738);double delta=0;
                for(int i=0;i<second.Length;i++)delta+=Pow(second[i]-baseline[i],2);
                report+="\t"+Sqrt(delta/second.Length).ToString("0.0000000");
                if(delta<1e-10)throw new Exception(spec.Key+" control "+variation+" has no effect");
            }
            foreach(var p in new[]{entry.One,entry.Two}){
                p.Setting.Set(fx);if(!fx.Valid())throw new Exception(p.Name+" outside range");
                unit.Configure(fx);unit.Clear();RenderEffect(942);
            }
            if(spec.Category=="フィルター"){
                unit=new EffectUnit(Effect.Create(spec.Key));
                if(!double.IsFinite(unit.FilterDb(spec.A.Initial))||Enumerable.Range(0,120).Select(i=>Abs(unit.FilterDb(25*Pow(700,i/120d)))).Max()<.05)
                    throw new Exception("frequency graph "+spec.Key);
            }
            notes.Add(report);
        }
        File.WriteAllLines(Root+"Effects.tsv",notes);
        Check(hashes.Count==104,"distinct, audible stereo output is identical across callback sizes after reset");
        Check(notes.Count==104,"two controls, both presets, finite samples and EQ responses verified for all additions");
        Reset(s,MelodyExample());
        s.Workspace.Activate("fxpanel");view("");
        foreach(var name in new[]{"lowfocus","gallery","sideharmony","tapestop","vocalbody","swellroom","breathdouble","sonarpulse"}){
            var fx=Effect.Create(name);
            s.Item.Effects.Add(fx);s.ChooseEffect(fx,false);view("FX-"+name);
        }
        s.FxBrowser.FilterAdditions();
        Check(s.FxBrowser.Matching("").Count()==32,"new filter in effect library");
        s.FxBrowser.FilterAdditions();
        var path=Root+"NewFX.otoroom";s.Song.Save(path);
        Check(Song.Load(path).Tracks[0].Item.Effects.Last().Kind=="sonarpulse","save and recall additional processors");
        Reset(s);
    }
}
