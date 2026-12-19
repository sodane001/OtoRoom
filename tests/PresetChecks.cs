using OtoRoom;
using System.IO;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static void PresetChecks(Studio s,Action<string> view)
    {
        Reset(s,ToneExample());
        s.Item.SetLane("Drive",new("Drive",[new(0,10),new(96,37),new(384,66)]));
        s.Item.SetLane("Pan",new("Pan",[new(0,22)]));
        s.Item.Effects=[Effect.Create("low"),Effect.Create("room"),Effect.Create("ping",11)];
        s.Chain[0].SetLane("B",new("B",[new(0,18),new(240,32)]));s.Chain[1].Enabled=false;
        var synth=PresetFiles.Save(s.CapturePreset(PresetKind.Synth,"夜風のリード",true));
        var rack=PresetFiles.Save(s.CapturePreset(PresetKind.Chain,"浮かぶ残響",true));
        var dry=PresetFiles.Save(s.CapturePreset(PresetKind.Chain,"薄いディレイ",false));
        s.Song.Mastering=new MasterTone(Width:125);
        var master=PresetFiles.Save(s.CapturePreset(PresetKind.Master,"厚みと広がり",false));
        var path=Root+"持ち出し用.otopreset";PresetFiles.Write(path,PresetFiles.Load(synth));
        Check(PresetFiles.Read(path).Lanes.Length==1&&PresetFiles.Read(path).Lanes[0].Key=="Drive"&&
            !File.ReadAllText(path).Contains("Notes"),"portable preset keeps only the synthesizer and selected motion type");
        Check(PresetFiles.Load(dry).Chain.All(f=>f.Automation==null)&&PresetFiles.Load(rack).Chain[0].Automation!=null,"chain curves optional");
        var other=ToneExample();other.Tracks[0].Item.Resize(0,192);
        other.Tracks[0].Sound=0;other.Tracks[0].Item.Tone=null;
        Reset(s,other);
        Check(s.RecallPreset(PresetFiles.Load(synth))&&s.Item.Sound==SynthBank.Start&&s.Item.Tone.Blend==100&&
            s.Item.Automation[0].Points[1].Tick==48&&s.Item.Notes[0].Length==192,"recall after switching projects scales automation and keeps notes");
        var patch=PresetFiles.Load(rack);
        Check(s.RecallPreset(patch)&&s.Chain.Count==3&&s.Chain[1].Enabled==false&&
            s.Chain[0].Automation[0].Points[1].Tick==120,"recall insert chain with order, bypass and automation");
        s.Chain[0].A=469;Check(s.RecallPreset(patch,true,false)&&s.Chain.Count==6&&s.Chain[3].A!=469&&
            s.Chain[3].Automation[0].Points[1].Tick==240,"append independent chain with original timing");
        s.Undo();Check(s.Chain.Count==3,"undo append");
        Check(s.RecallPreset(PresetFiles.Load(master))&&s.Song.Mastering.Width==125,"cross-project mastering preset");
        var broken=patch with{Chain=[new Effect{Kind="unknown"}]};
        bool rejected=false;try{PresetFiles.Save(broken,rack);}catch(InvalidDataException){rejected=true;}
        Check(rejected&&PresetFiles.Load(rack).Valid(),"invalid preset overwrite leaves original in place");
        File.WriteAllText(PresetFiles.Location(Guid.NewGuid()),"{");
        Check(PresetFiles.List().Count()==4,"one malformed preset cannot hide other files");
        s.OpenShelf(PresetKind.Chain);view("Presets");
        s.OpenShelf(PresetKind.Synth);view("SynthPresets");
        PresetFiles.Remove(dry);Check(!File.Exists(PresetFiles.Location(dry))&&s.Chain.Count==3,"deleting saved settings retains applied chain");
        Reset(s);
    }
}
