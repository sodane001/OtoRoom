using OtoRoom;
using System.IO;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    internal static Song MelodyExample()
    {
        var song=new Song{Bars=6,Bpm=116,TempoMap=[new(768,123,3,4),new(1344,103,6,8),new(1632,110,4,4)]};
        var t=song.Tracks[0];t.Name="季節のうた";t.Sound=0;t.Item.Span=song.Duration;
        int[][] pitches=[[64,67,69,67,64,60,64,67],[62,67,71,69,67,65,62,59],
            [60,64,69,71,72,69],[65,69,72,69,65,64],[62,67,71,69,67,65],[64,67,72,76,74,72,67,60]];
        for(int i=0;i<pitches.Length;i++){
            var bar=song.Clock.Bar(i);var row=pitches[i];int len=bar.Length/row.Length;
            for(int k=0;k<row.Length;k++)t.Add(bar.Start+k*len,row[k],len-4,80+(k%2==0?15:1));
        }
        return song;
    }
    static void CompositionChecks(Studio s,Action<string> view)
    {
        foreach(int root in Enumerable.Range(0,12))for(int mode=0;mode<ScaleGuide.Scales.Length;mode++){
            var key=new ScaleGuide(root,mode);
            for(int i=0;i<128;i++)if(!key.Has(key.Nearest(i))||key.Harmony(i,-2) is <0 or >127)throw new Exception("scale "+key.Title);
            for(int k=0;k<key.Steps.Length;k++)if(key.Chord(k,true).Keys().Length<2)throw new Exception("chord "+key.Title);
        }
        Check(true,"216 key and scale combinations, chord construction and safe 0..127 snap");
        var song=MelodyExample();
        var keyC=ScaleGuide.Estimate(song,song.Tracks[0].Notes);
        Check(keyC.Root==0&&keyC.Mode==0,"infer C major from melody");
        var steps=Progressions.Template(0,keyC);
        Check(string.Join(" ",steps.Select(c=>c.Symbol))=="F G Em Am","Japanese pop IV V iii vi");
        var blocks=Progressions.Layout(song,steps,0,true);
        Check(blocks.Select(b=>b.End).SequenceEqual(new[]{384,768,1056,1344}),"progression respects time signatures");
        var passing=steps.Select(c=>c with{Beats=-1}).ToArray();
        Check(Progressions.Layout(song,passing,768,false).Last().End==1344,"half measure progression in 3/4");
        foreach(var i in Enumerable.Range(0,Progressions.Styles.Length)){
            var score=Progressions.Play(song,blocks,i);
            Check(score.Count>0&&score.All(n=>n.ValidFields()&&blocks.Any(b=>b.Start<=n.Tick&&n.End<=b.End&&b.Notes.Contains(n.Pitch))),"voiced accompaniment pattern "+i);
        }
        foreach(var index in Enumerable.Range(0,Progressions.Templates.Length)){
            var template=Progressions.Template(index,new(11,1),true);
            if(template.Any(c=>!c.Valid()))throw new Exception("template "+index);
        }
        var items=Progressions.Layout(song,Progressions.Template(1,keyC),0,true);
        Check(items.Zip(items.Skip(1),(a,b)=>Abs(a.Notes.Average()-b.Notes.Average())).Max()<6,"voice leading minimizes octave jumps");
        Reset(s,song);s.Workspace.Activate("roll");s.Workspace.Activate("scale");
        s.ScaleTool.Estimate();s.SetScale(new(0,0,true,true));view("");
        var r=s.Roll;r.Top=74;r.Start=0;r.Tool=RollTool.Draw;
        r.Press(r.Cell(145,61));r.Release();
        Check(s.Selected.Single().Pitch==60,"draw snaps to nearest scale tone");
        s.Undo();s.SetScale(new(0,0,true,false));
        var first=s.Item.Notes[0];first.Pitch=66;s.Selected.Clear();s.Selected.Add(first);
        s.AlignNotes();Check(first.Pitch==65,"align selected note only");
        view("Scale");
        s.Workspace.Activate("progression");var tool=s.ProgressionTool;
        tool.LoadTemplate(1);tool.Select(1);tool.Set(new(7,2,3,1));tool.Replace();
        Check(s.Song.Progression[1].Symbol=="G7/B","replace one card with slash dominant");
        tool.Move(1);tool.Transpose(2);Check(s.Song.Progression[2].Root==9,"reorder and transpose progression");
        s.Undo();tool.Select(2);tool.Preview();
        var b=new float[50000];s.Audio.Read(b,0,b.Length);
        Check(b.Max()>.01&&s.Audio.PreviewSound==Synth.BandPreview,"tempo-aware progression preview");
        tool.Preview();view("Progression");
        int count=s.Song.Tracks.Count;s.Seek(0);
        Check(s.PlaceProgression(0,true,2,true,88,72)&&s.Song.Tracks.Count==count+1&&s.Item.Notes.Count>8,"one-click editable notes on a new track");
        s.Undo();Check(s.Song.Tracks.Count==count,"undo progression placement");
        s.Song.Save(Root+"Progression.otoroom");
        var loaded=Song.Load(Root+"Progression.otoroom");
        Check(loaded.Guidance==s.Song.Guidance&&loaded.Progression.SequenceEqual(s.Song.Progression),"project persists scale guide and progression");
        Reset(s);
    }
}
