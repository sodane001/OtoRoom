using OtoRoom;
using static ExtendedChecks;
using static System.Math;
using System.IO;
using System.Globalization;

static partial class Studio16Checks
{
    static void EnsembleChecks(Studio s,Action<string> view,bool calibrate)
    {
        var catalog=Instruments.All;
        const int first=Patches.EnsembleBank.Start;
        Check(catalog.Length==400&&Patches.SessionBank.Start==352&&Patches.SessionBank.All.Length==48&&catalog[352].Name=="サロンピアノ"&&Patches.All.Length==catalog.Length&&Music.Sounds.Length==catalog.Length&&catalog[267].Kit&&catalog[268].Name=="コンサートグランド","84 orchestral and 48 session instruments follow original 268");
        Check(catalog.Skip(first).Select(i=>i.Name).All(name=>catalog.Count(b=>b.Name==name)==1)&&catalog.Skip(first).All(i=>
            i.Program is >=0 and <128&&i.Search.Contains("新楽器")&&i.Detail.Length>=12),"distinct new names, MIDI programs, tags and descriptions");
        var lines=new List<string>();
        var phrases=new HashSet<string>();
        using var player=new Synth();
        var buffer=new float[Synth.Rate*5];
        for(int id=first;id<catalog.Length;id++){
            player.Audition(id,false);player.Read(buffer,0,buffer.Length);
            var scan=new LoudnessScan();scan.Add(buffer,buffer.Length);var r=scan.Result();
            double peak=r.Peak,loud=r.Loudness;
            var item=catalog[id];
            lines.Add(string.Create(CultureInfo.InvariantCulture,$"{id}\t{item.Name}\t{item.Category}\t{peak:0.00}\t{loud:0.00}\t{r.Rms:0.00}\t{r.Correlation:0.000}"));
            if(!calibrate){
                if(!double.IsFinite(peak)||peak is >-.06 or < -25||loud is > -12 or < -32)throw new Exception("unstable audition "+lines[^1]);
                var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(buffer.AsSpan())));
                if(!phrases.Add(hash))throw new Exception("duplicate instrument "+id);
                var patch=Patches.All[id];
                foreach(int midi in new[]{0,24,60,105,127}){
                    var v=patch.Begin(440*Pow(2,(midi-69)/12d),midi,.9,8000,4380,.31*patch.Gain,96);
                    var raw=new float[22000];
                    v.Render(raw,0,0,11000);
                    if(raw.Any(x=>!float.IsFinite(x)||Abs(x)>5))throw new Exception("unstable voice "+id+":"+midi);
                }
            }
        }
        File.WriteAllLines(Root+(calibrate?"Uncalibrated":"Instruments")+".tsv",lines);
        if(calibrate)return;
        Check(phrases.Count==132,"new voices have distinct waveforms and bounded audition peaks");
        Reset(s);
        s.Workspace.Activate("sounds");view("");
        var browser=s.SoundBrowser;
        browser.FilterAdditions();view("NewInstruments");Check(browser.Matching("").Count()==48,"show only new instruments");browser.FilterAdditions();
        Check(browser.Matching("新楽器").Count()==132&&browser.Matching("0.0.16").Count()==84&&browser.Matching("0.0.17").Count()==48,"search by instrument version");
        Check(browser.Matching("新楽器 バイオリン").Count()>=2,"filter by playing technique");
        var session=new Song{Bars=18};
        foreach(int id in Enumerable.Range(first,132)){
            int at=(id-first)*48;
            session.Tracks[0].Items.Add(new MusicItem{Sound=id,Tick=at,Span=48,Notes=[new Note{Tick=at,Length=36,Pitch=catalog[id].BaseNote}]});
        }
        var path=Root+"Ensemble.otoroom";session.Save(path);
        Check(Song.Load(path).Tracks[0].Items.Skip(1).Select(i=>i.Sound).SequenceEqual(Enumerable.Range(first,132)),"new instrument IDs survive save / reopen");
        Reset(s);
    }
}
