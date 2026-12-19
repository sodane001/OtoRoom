using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

public sealed record ScaleGuide(int Root=0,int Mode=0,bool Visible=true,bool Snap=false)
{
    internal static readonly (string Name,string Detail,int[] Steps)[] Scales=[
        ("メジャー","明るく安定した響きです。主音・3度・5度が基本の和音です。",[0,2,4,5,7,9,11]),
        ("ナチュラルマイナー","落ち着いた短調です。メジャーより暗めに聞こえます。",[0,2,3,5,7,8,10]),
        ("ハーモニックマイナー","短調の第7音を上げ、主音へ強く解決させます。",[0,2,3,5,7,8,11]),
        ("メロディックマイナー","短調の第6音と第7音を上げた上行形です。",[0,2,3,5,7,9,11]),
        ("ドリアン","短調の中に明るい第6音が入ります。",[0,2,3,5,7,9,10]),
        ("フリジアン","主音から半音上の第2音が印象的な短調系です。",[0,1,3,5,7,8,10]),
        ("リディアン","第4音を半音上げた、浮遊感のある長調系です。",[0,2,4,6,7,9,11]),
        ("ミクソリディアン","第7音を半音下げた、ロックやブルースになじむ響きです。",[0,2,4,5,7,9,10]),
        ("ロクリアン","減5度を含む、緊張感の強い音階です。",[0,1,3,5,6,8,10]),
        ("メジャーペンタトニック","第4音と第7音を抜いた、歌いやすい五音音階です。",[0,2,4,7,9]),
        ("マイナーペンタトニック","ロックのリフやギターソロに使いやすい五音音階です。",[0,3,5,7,10]),
        ("ブルース","短調の五音に変化音を加えた六音音階です。",[0,3,5,6,7,10]),
        ("都節音階","半音を生かす日本の五音音階です。",[0,1,5,7,8]),
        ("律音階","二つの完全4度を軸にした五音音階です。",[0,2,5,7,9]),
        ("琉球音階","長3度と半音の動きに特徴がある五音音階です。",[0,4,5,7,11]),
        ("ホールトーン","全音だけでつながる六音音階です。",[0,2,4,6,8,10]),
        ("コンビネーション・ディミニッシュ","半音と全音を交互に重ねます。",[0,1,3,4,6,7,9,10]),
        ("クロマチック","すべての半音を使います。",[0,1,2,3,4,5,6,7,8,9,10,11])
    ];
    internal int[] Steps=>Scales[Mode].Steps;
    internal bool Minor=>Steps.Contains(3)&&!Steps.Contains(4);
    internal string Title=>Names[Root]+" "+Scales[Mode].Name;
    internal bool Valid()=>Root is >=0 and <12&&Mode>=0&&Mode<Scales.Length;
    internal int Degree(int pitch)=>Array.IndexOf(Steps,((pitch-Root)%12+12)%12);
    internal bool Has(int pitch)=>Degree(pitch)>=0;
    internal int Nearest(int pitch,int direction=0)
    {
        pitch=Clamp(pitch,0,127);
        for(int i=0;i<=11;i++){
            int first=pitch+(direction>0?i:-i),second=pitch-(first-pitch);
            if(first>=0&&first<=127&&Has(first))return first;
            if(second>=0&&second<=127&&Has(second))return second;
        }
        return pitch;
    }
    internal int Key(int degree,int octave=4)
    {
        int index=(degree%Steps.Length+Steps.Length)%Steps.Length;
        return (octave+1+(degree-index)/Steps.Length)*12+Root+Steps[index];
    }
    internal int Harmony(int pitch,int degrees)
    {
        int nearest=Nearest(pitch);
        int after=nearest+Key(Degree(nearest)+degrees)-Key(Degree(nearest));
        while(after>127)after-=12;while(after<0)after+=12;
        return after;
    }
    internal ChordSpec Chord(int degree,bool seventh=false)
    {
        int note=Key(degree),third=Key(degree+2)-note,fifth=Key(degree+4)-note,last=Key(degree+6)-note;
        int type=(third,fifth) switch{
            (3,6)=>seventh?11:8,(4,8)=>10,(3,7)=>seventh?(last==11?19:4):1,
            (4,7)=>seventh?(last==11?3:2):0,_=>BestFit(note)
        };
        return new(note%12,type,3);
    }
    int BestFit(int root)
    {
        int[] pool=[0,1,5,6,8,10,20];
        return pool.MinBy(id=>ChordSpec.Kinds[id].Tones.Count(t=>!Has(root+t))*8+(id==20?2:0));
    }
    // Estimate the tonic from sustained tones, phrase ends and metric weight.
    // Sharps and flats are pitch classes here, spelling has no acoustic weight.
    internal static ScaleGuide Estimate(Song song,IReadOnlyList<Note> notes)
    {
        if(notes.Count==0)return song.Guidance??new();
        var weights=new double[12];int end=notes.Max(n=>n.End);
        foreach(var n in notes){
            var m=song.MeasureAt(n.Tick);
            double strength=m.Start==n.Tick?1.34:(n.Tick-m.Start)%m.Pulse==0?1.12:1;
            weights[n.Pitch%12]+=Sqrt(Min(384,n.Length)/96d)*(.5+n.Velocity/175d)*strength*(n.End==end?1.6:1);
        }
        ScaleGuide result=new();double best=double.MinValue;
        for(int root=0;root<12;root++)for(int minor=0;minor<2;minor++){
            var scale=new ScaleGuide(root,minor);
            double score=0;
            for(int i=0;i<12;i++){
                int d=scale.Degree(i);
                double w=d switch{0=>1.95,4=>1.5,2=>1.35,3=>1.05,1 or 5=>.87,6=>.72,_=>minor==1&&i==(root+11)%12?-.65:-2.65};
                score+=weights[i]*w;
            }
            if(notes.Any(n=>n.End==end&&n.Pitch%12==root))score+=weights.Sum()*.09;
            if(score>best){best=score;result=scale;}
        }
        return result;
    }
}

public sealed record ChordStep(int Root,int Type,int Octave=3,int Inversion=0,int Beats=0)
{
    internal ChordSpec Chord=>new(Root,Type,Octave,Inversion);
    internal bool Valid()=>Beats is >=-1 and <=32&&Chord.Keys().Length>0;
    internal string Symbol=>Chord.Symbol;
    internal string Length=>Beats switch{0=>"1 小節",-1=>"1/2 小節",_=>Beats+" 拍"};
    internal static ChordStep From(ChordSpec c,int beats=0)=>new(c.Root,c.Type,c.Octave,c.Inversion,beats);
    internal int End(TempoClock clock,int start)
    {
        double end=Beats>0?clock.ShiftPulses(start,Beats):clock.FromFraction(clock.Fraction(start)+(Beats==-1?.5:1));
        return Max(start+1,(int)Round(end));
    }
    internal ChordStep Transpose(int delta)=>this with{Root=((Root+delta)%12+12)%12};
}

public sealed partial class Song
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public ScaleGuide? Guidance {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public ChordStep[]? Progression {get;set;}
    internal bool ValidComposition()=>(Guidance?.Valid()??true)&&(Progression==null||
        Progression.Length<=1024&&Progression.All(c=>c!=null&&c.Valid()));
    internal ScaleGuide Guide=>Guidance??new(Visible:false);
}

public partial class Studio
{
    internal static Note[] MelodyOf(Track t)
    {
        return t.Items.Where(m=>!m.Drums&&!m.Mute).SelectMany(m=>{
            if(m.Generator?.External is {} v&&Vocaloid7.IsEditor(m.Generator)){
                var projected=v.ScoreReference?.Restore()??VocaloidScore.ReadState(v.State);
                if(projected!=null)return (IEnumerable<Note>)projected.Project(m,Note.MaxSpan);
            }
            return m.Vocal?m.Notes.Where(VocalHarmony.Melody):m.Notes;
        }).OrderBy(n=>n.Tick).ThenByDescending(n=>n.Pitch).ToArray();
    }
    internal void SetScale(ScaleGuide guide)
    {
        if(!guide.Valid()||guide==Song.Guidance)return;
        Checkpoint();Song.Guidance=guide;UpdateTitle();UpdateSelection();ModelChanged?.Invoke();
        Status(guide.Title+(guide.Snap?"　｜　入力した音をスケールに合わせます。":""));
    }
    internal void AlignNotes()
    {
        var guide=Song.Guide;
        var selected=Current.Items.Where(m=>!m.Drums&&!Vocaloid7.IsEditor(m.Generator)).SelectMany(m=>m.Notes)
            .Where(n=>Selected.Contains(n)&&!VoiceCurve.Rest(n)&&!VocalBreath.Is(n)&&!guide.Has(n.Pitch)).ToArray();
        if(selected.Length==0){Status("音階の外にあるノートを選択してください。");return;}
        Edit(()=>{foreach(var n in selected)n.Pitch=guide.Nearest(n.Pitch);});
        Status($"{selected.Length} 音を {guide.Title} に合わせました。");
    }
    internal void SetProgression(IEnumerable<ChordStep> value)
    {
        var steps=value.Take(1025).ToArray();
        if(steps.Length>1024||steps.Any(c=>!c.Valid())){Status("コードの音域と個数を確認してください。最大 1,024 個です。");return;}
        if(steps.SequenceEqual(Song.Progression??[]))return;
        Checkpoint();Song.Progression=steps.Length==0?null:steps;UpdateTitle();ModelChanged?.Invoke();
    }
}
