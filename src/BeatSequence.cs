using System.Text.Json.Serialization;
namespace OtoRoom;

// The saved music is ordinary GM percussion notes. The small grid hint lets
// the step editor reopen a swung pattern without quantizing it a second time.
public sealed record BeatLayout(int Step,int Swing)
{
    internal bool Valid=>BeatSequence.Steps.Contains(Step)&&Swing is >=50 and <=75;
}
public sealed partial class MusicItem
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public BeatLayout? BeatGrid {get;set;}
}
internal sealed class BeatSequence
{
    internal static readonly int[] Steps=[96,48,32,24,16,12];
    internal static readonly int[] Rows=new[]{36,38,42,46,39,45,50,49,51,37,44,41,43,47,48,56,54,70,35,40}
        .Concat(Enumerable.Range(35,47)).Distinct().ToArray();
    internal static readonly string[] Presets=[
        "8ビート","16ビート","ロック","四つ打ち","シティポップ","ファンク","ヒップホップ","トラップ",
        "ドラムンベース","レゲエ","ボサノヴァ","シャッフル","ジャズワルツ","6/8 バラード","タムフィル","ブレイク"
    ];
    readonly Dictionary<(int Key,int Column),int> hits=[];
    internal int Numerator {get;}
    internal int Denominator {get;}
    internal int Pulse=>Whole/Denominator;
    internal int Bar=>Numerator*Pulse;
    internal int Step {get;}
    internal int Swing {get;}
    internal int Columns=>(Bar+Step-1)/Step;
    internal int Count=>hits.Count;
    internal int At(int column){
        int tick=column*Step;
        // Delay only the back of each pair. Never let it drift into the
        // next bar, including a final fractional step in an odd meter.
        int room=Math.Min(Step,Bar-tick);
        return (column&1)==0||room<=1?tick:tick+(int)Math.Round(room*(Swing-50)*.02);
    }
    internal int Nearest(int tick)
    {
        int col=Math.Clamp(tick/Step,0,Columns-1);
        int result=col;
        for(int j=Math.Max(0,col-1);j<=Math.Min(Columns-1,col+1);j++)
            if(Math.Abs(At(j)-tick)<Math.Abs(At(result)-tick))result=j;
        return result;
    }
    internal BeatSequence(int numerator,int denominator,int step=24,int swing=50)
    {
        if(!Music.ValidMeter(numerator,denominator)||!new BeatLayout(step,swing).Valid)throw new ArgumentException("無効なビート設定です。");
        Numerator=numerator;Denominator=denominator;Step=step;Swing=swing;
    }
    internal int Velocity(int key,int col)=>hits.GetValueOrDefault((key,col));
    internal void Set(int key,int col,int velocity)
    {
        if(key is <35 or >81||col<0||col>=Columns||velocity is <0 or >127)throw new ArgumentOutOfRangeException(nameof(col));
        if(velocity==0)hits.Remove((key,col));else hits[(key,col)]=velocity;
    }
    void Accent(int key,int col,int value)=>Set(key,col,Math.Max(Velocity(key,col),value));
    internal void Clear(int? key=null)
    {
        if(key==null)hits.Clear();
        else foreach(var entry in hits.Keys.Where(k=>k.Key==key).ToArray())hits.Remove(entry);
    }
    internal BeatSequence Regrid(int step,int swing,int? numerator=null,int? denominator=null)
    {
        var grid=new BeatSequence(numerator??Numerator,denominator??Denominator,step,swing);
        foreach(var ((key,col),value) in hits){
            int tick=col*Step;
            if(tick<grid.Bar)grid.Accent(key,Math.Min(grid.Columns-1,(int)Math.Round(tick/(double)step,MidpointRounding.AwayFromZero)),value);
        }
        return grid;
    }
    internal BeatSequence Copy()=>Regrid(Step,Swing);
    internal void Shift(int columns)
    {
        var previous=hits.ToArray();hits.Clear();
        foreach(var ((key,col),value) in previous)Set(key,((col+columns)%Columns+Columns)%Columns,value);
    }
    internal List<Note> Notes(int repeats,int offset=0)
    {
        if(repeats is <1 or >32||offset<0||offset>Note.MaxSpan-repeats*Bar)throw new ArgumentOutOfRangeException(nameof(repeats));
        var result=new List<Note>(hits.Count*repeats);
        var sorted=hits.OrderBy(h=>h.Key.Column).ThenBy(h=>h.Key.Key).ToArray();
        for(int i=0;i<repeats;i++){
            foreach(var ((key,col),value) in sorted){
                int t=At(col),duration=Math.Min(Bar-t,Math.Min(48,Step));
                result.Add(new(){Pitch=key,Velocity=value,Tick=offset+i*Bar+t,Length=duration});
            }
        }
        return result;
    }
    internal static BeatSequence Read(Song song,MusicItem part)
    {
        var grid=part.BeatGrid is {Valid:true} hint?hint:new BeatLayout(24,50);
        var meter=song.MeasureAt(part.From);
        var result=new BeatSequence(meter.Numerator,meter.Denominator,grid.Step,grid.Swing);
        int first=part.From;
        foreach(var n in part.Notes.Where(n=>n.Pitch is >=35 and <=81&&n.Tick>=first&&n.Tick<first+result.Bar))
            result.Accent(n.Pitch,result.Nearest(n.Tick-first),n.Velocity);
        return result;
    }
    internal static BeatSequence Preset(int id,int numerator,int denominator)
    {
        if(id<0||id>=Presets.Length)throw new ArgumentOutOfRangeException(nameof(id));
        var g=new BeatSequence(numerator,denominator,id switch{7=>12,11 or 12=>48,_=>denominator==16?12:24},
            id switch{4=>54,5=>56,6=>59,11 or 12=>67,_=>50});
        // Patterns repeat in project ticks. Trim the last group to the bar
        // line. A compound pulse (6/8, 9/8, 12/8) has its own accent grid.
        void Pattern(int key,string text,int scale=24){
            for(int at=0,i=0;at<g.Bar;at+=scale,i++){
                char c=text[i%text.Length];
                int value=c switch{'X'=>116,'x'=>96,'o'=>76,'g'=>47,_=>0};
                if(value==0)continue;
                int col=Math.Min(g.Columns-1,(int)Math.Round(at/(double)g.Step));
                g.Accent(key,col,value);
            }
        }
        switch(id){
            case 0:
                Pattern(36,"X.......x.x.....");Pattern(38,"....X.......X...");Pattern(42,"x.o.");break;
            case 1:
                Pattern(36,"X.....x.x..x....");Pattern(38,"....X..g....X...");Pattern(42,"xgog");break;
            case 2:
                Pattern(36,"X.x....xX.x.....");Pattern(38,"....X.......X..g");Pattern(42,"x.x.x.x.x.x.x...");Pattern(46,"..............x.");Pattern(49,"X...............");break;
            case 3:
                Pattern(36,"X...");Pattern(39,"....x...");Pattern(46,"..o.");Pattern(42,"o..g");break;
            case 4:
                Pattern(36,"X.....x..x.x....");Pattern(38,"....x....g..X...");Pattern(42,"x.ogx..gx.ogo...");Pattern(46,"......o.......x.");break;
            case 5:
                Pattern(36,"X..x..o...x..o..");Pattern(38,"..g.X..g.g..X..g");Pattern(42,"xgoo");Pattern(46,"..............o.");break;
            case 6:
                Pattern(36,"X..o......x....o");Pattern(38,"....X.......X...");Pattern(42,"x.o.x.ogx.o.og..");Pattern(37,".......g........");break;
            case 7:
                Pattern(36,"X......x..x.....");Pattern(39,"........X.......");Pattern(42,"x.o.x.o.x.o.xogox.o.x.ogx.x.xgog",12);Pattern(46,"......o.........");break;
            case 8:
                Pattern(36,"X.........X.....");Pattern(38,"....X..g....X..g");Pattern(42,"x.og");Pattern(51,"o...");break;
            case 9:
                Pattern(36,"........X.......");Pattern(37,"........X.....o.");Pattern(42,"o.x.");Pattern(46,"......o.........");break;
            case 10:
                Pattern(36,"x.....o.");Pattern(37,"x.....x.....x...");Pattern(42,"o.o.");Pattern(70,"...g..og");break;
            case 11:
                Pattern(36,"X...x.x.",48);Pattern(38,"..X...X.",48);Pattern(51,"x.xo",48);Pattern(44,"..o.",48);break;
            case 12:
                Pattern(36,"X.....",48);Pattern(38,"..o.x.",48);Pattern(51,"x.xox.",48);Pattern(44,"..o...",48);break;
            case 13:
                Pattern(36,"X...o.......");Pattern(38,"......X.....");Pattern(42,"x.o.o.");break;
            case 14:
                Pattern(38,"Xgog............");Pattern(50,"....X.o.........");Pattern(45,"........Xgo.....");Pattern(41,"............Xoxo");Pattern(36,"X.......x.......");break;
            case 15:
                Pattern(36,"X...x...........");Pattern(38,"..o...X.........");Pattern(49,"X...............");break;
        }
        if(id==0&&numerator!=4){
            g.Clear();
            int group=denominator>=8&&numerator%3==0?3:denominator>=8?2:1;
            for(int beat=0;beat<numerator;beat++){
                int t=beat*g.Pulse,c=g.Nearest(t);
                bool accent=beat%group==0;
                if(accent)g.Accent(beat/group%2==0?36:38,c,beat==0?117:102);
                g.Accent(42,c,accent?86:68);
                if(g.Pulse>=2*g.Step)g.Accent(42,g.Nearest(t+g.Pulse/2),55);
            }
        }
        return g;
    }
}
