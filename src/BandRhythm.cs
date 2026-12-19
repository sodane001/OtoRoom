using static System.Math;
namespace OtoRoom;

// Pulse groups are in song time, so crossing a bar, a meter change or
// splitting a chord never moves an accent to the wrong side of the bar.
internal readonly record struct BandBeat(int Start,int End,int Index,int Steps)
{
    internal int Width=>End-Start;
    internal int At(int step)=>Start+(int)Round(Width*step/(double)Steps);
}

internal static class BandRhythm
{
    internal static IEnumerable<BandBeat> Beats(Song song,int start,int end)
    {
        while(start<end){
            var m=song.MeasureAt(start);
            int i=0;
            for(int at=m.Start;at<Min(m.End,end);i++){
                int units=1;
                if(m.Denominator>=8&&m.Numerator>=4){
                    int left=m.Numerator-(at-m.Start)/m.Pulse;
                    units=m.Numerator%3==0||m.Numerator==5&&i==0||left==3?3:Min(2,left);
                }
                int next=Min(m.End,at+m.Pulse*units),steps=units==3?3:2;
                if(next>start){
                    int a=Max(at,start),b=Min(next,end);
                    int count=Clamp((int)Round((b-a)*steps/(double)(m.Pulse*units)),1,steps);
                    yield return new(a,b,i,count);
                }
                at=next;
            }
            start=m.End;
        }
    }
    static Note Sound(int tick,int end,int pitch,int level,double gate)=>new(){
        Tick=tick,Pitch=pitch,Velocity=Clamp(level,1,127),Length=Clamp((int)Round((end-tick)*gate),1,end-tick)
    };

    internal static List<Note> Keys(Song song,List<ChordBlock> blocks,BackingOptions o)
    {
        int style=o.Genre;
        var v=BackingOptions.Styles[style].Velocity;
        if(style is 0 or 9)return Progressions.Play(song,blocks,0,v,98);
        var notes=new List<Note>();
        foreach(var block in blocks){
            var chord=block.Notes;
            int index=0;
            int[] guitar=style==3?Power(block):chord;
            foreach(var beat in Beats(song,block.Start,block.End)){
                bool start=block.Start==beat.Start,even=(beat.Index&1)==0;
                int phase=(song.MeasureAt(beat.Start).Index-o.First+o.Variation)%2;
                void Hit(int at,int until,int strength,double gate,int[] keys,bool strum=false,bool up=false)
                {
                    int spread=strum?Min(up?2:4,(until-at-1)/Max(1,keys.Length*3)):0;
                    for(int j=0;j<keys.Length;j++){
                        int k=up?keys.Length-1-j:j;
                        notes.Add(Sound(at+j*spread,until,keys[k],strength-Min(8,j*3),gate));
                    }
                }
                int last=beat.At(beat.Steps-1);
                switch(style){
                    case 1: // Acoustic strums. A light upstroke answers the downbeat.
                        bool reply=beat.Steps>1&&(!even||phase==1&&!start);
                        Hit(beat.Start,reply?last:beat.End,v+(start?7:even?0:-4),even?.96:.82,chord,true);
                        if(reply)Hit(last,beat.End,v-13,.76,chord[^Min(3,chord.Length)..],true,true);
                        break;
                    case 2: // Piano: keep the broken chord continuous through compound pulses.
                        for(int j=0;j<beat.Steps;j++){
                            int slot=(index+++(o.Variation%2==1?1:0))%(2*chord.Length-2);
                            int key=slot<chord.Length?slot:2*chord.Length-2-slot;
                            notes.Add(Sound(beat.At(j),beat.At(j+1),chord[key],v+(j==0?even?7:1:-6),.95));
                        }
                        break;
                    case 3: // Power chords, with short strokes between accents.
                        for(int j=0;j<beat.Steps;j++){
                            if(phase==1&&!even&&j==1&&beat.Index==1)continue;
                            bool strong=j==0||beat.Index==3&&j==beat.Steps-1;
                            Hit(beat.At(j),beat.At(j+1),strong?v:v-17,strong?.89:.52,
                                strong?guitar:guitar[..Min(2,guitar.Length)]);
                        }
                        break;
                    case 4: // Short syncopated electric piano stabs.
                        if(start||!even&&beat.Index%4==3)
                            Hit(beat.Start,beat.End,start?v+4:v-4,.48,chord);
                        if(beat.Steps>1&&(!even||!start||phase==1))
                            Hit(last,beat.End,even?v:v-7,.79,chord);
                        break;
                    case 5: // Half-time keys.
                        if(start)Hit(beat.Start,block.End,v,.65,chord);
                        else if(beat.End==block.End&&last>=block.Start+.65*block.Length)
                            Hit(last,beat.End,v-15,.74,chord);
                        break;
                    case 6:
                        Hit(last,beat.End,v-(!even?4:0),.89,chord);
                        break;
                    case 7:
                        if(start||beat.Index==0)notes.Add(Sound(beat.Start,beat.End,chord[0],v,.88));
                        else Hit(beat.Start,beat.End,v-(even?11:6),.73,chord[1..]);
                        break;
                    case 8: // Bossa nova: alternate the attack against the bass.
                        bool ahead=phase==0?beat.Index%4 is 1 or 2:beat.Index%4 is 1 or 3;
                        int tick=start||!ahead?beat.Start:last;
                        Hit(tick,beat.End,v+(start?3:even?-3:-6),.74,chord,true,!even);
                        break;
                }
            }
        }
        return notes;
    }
    static int[] Power(ChordBlock b)
    {
        int root=48+b.Step.Root;
        if(root>55)root-=12;
        var tones=ChordSpec.Kinds[b.Step.Type].Tones;
        // Avoid introducing a perfect fifth on a diminished or augmented chord.
        return [root,root+tones.First(t=>t>=6),root+12];
    }

    internal static List<Note> Bass(Song song,List<ChordBlock> blocks,BackingOptions o)
    {
        var result=new List<Note>();
        int style=o.Genre;
        for(int i=0;i<blocks.Count;i++){
            var c=blocks[i];
            var pitches=c.Step.Chord.Keys();
            int root=36+pitches[0]%12;
            if(root>43)root-=12;
            int fifth=root+pitches.Select(k=>k-pitches[0]).MinBy(d=>Abs(d-7));
            int next=i+1<blocks.Count?blocks[i+1].Step.Chord.Keys()[0]%12:root%12;
            if(style==9){result.Add(Sound(c.Start,c.End,root,83,.98));continue;}
            int j=0;
            foreach(var b in Beats(song,c.Start,c.End)){
                bool even=(j&1)==0,start=j==0;
                int v=start?94:even?87:78;
                switch(style){
                    case 1:case 2:case 5:case 8:
                        if(even){
                            int at=b.Start,end=b.End;
                            // Hold over the next group for a half-time feel.
                            if(style!=1)end=Min(c.End,Min(song.MeasureAt(at).End,b.End+b.Width));
                            result.Add(Sound(at,end,j%4==0?root:fifth,style==5?v-9:v,.91));
                        }
                        break;
                    case 3:case 4:case 6:
                        for(int k=0;k<b.Steps;k++){
                            bool last=k==b.Steps-1;
                            bool play=style==3||b.Steps==1||style==6&&last||
                                style==4&&(k==0&&(even||j%4==3)||last&&!even);
                            if(!play)continue;
                            bool lift=style==4&&last||style==3&&j%4==3&&last&&o.Variation%2==1;
                            result.Add(Sound(b.At(k),b.At(k+1),root+(lift?12:0),v-(k>0?7:0)-(style==4?8:0),style==6?.8:.87));
                        }
                        break;
                    case 7:
                        int tone=root+pitches[j%Min(3,pitches.Length)]-pitches[0];
                        if(b.End==c.End&&j>0&&next!=root%12){
                            int target=36+next;while(target-tone>6)target-=12;while(tone-target>6)target+=12;
                            tone=target+(target>tone?-1:1);
                        }
                        result.Add(Sound(b.Start,b.End,Clamp(tone,24,60),v,.91));
                        break;
                    default:
                        result.Add(Sound(b.Start,b.End,j%4==2?fifth:root,v,.91));
                        break;
                }
                j++;
            }
        }
        return result;
    }

    internal static List<Note> Drums(Song song,BackingOptions o)
    {
        int style=o.Genre,pattern=BackingOptions.Styles[style].Pattern;
        var notes=new List<Note>();
        for(int i=o.First;i<=o.Last;i++){
            var m=song.Clock.Bar(i);
            int bar=i-o.First;
            bool fill=(bar+1)%4==0&&i<o.Last;
            var groups=Beats(song,m.Start,m.End).ToArray();
            int cut=fill&&groups.Length>=2?groups[^1].Start:m.End;
            int size=notes.Count;
            void Add(int at,int pitch,int velocity)
            {
                if(at>=m.End)return;
                notes.Add(Sound(at,Min(m.End,at+Max(6,Min(24,m.Pulse/2))),pitch,velocity,1));
            }
            bool regular=m.Denominator==4&&m.Numerator==4&&style is not (2 or 7 or 9)||
                style==7&&m.Denominator==4&&m.Numerator==3;
            if(regular){
                var preset=BeatSequence.Preset(pattern,m.Numerator,m.Denominator);
                foreach(var n in preset.Notes(1)){
                    int at=m.Start+n.Tick;
                    if(at>=cut||n.Pitch==49&&bar%4!=0)continue;
                    int velocity=n.Velocity;
                    if(n.Pitch is 38 or 39)velocity-=style==3?10:style==1?24:16;
                    if(n.Pitch is 37 or 42 or 46)velocity-=style==8?24:8;
                    if(n.Pitch==49)velocity-=28;
                    if(style==5&&n.Pitch==38){
                        if(n.Tick!=m.Pulse)continue;
                        at=m.Start+2*m.Pulse;
                        if(at>=cut)continue;
                    }
                    if(style==5&&n.Pitch==36&&n.Tick==2*m.Pulse)continue;
                    if(n.Pitch==36&&bar%2==1&&n.Tick==5*m.Pulse/2&&style==0)
                        at-=m.Pulse;
                    Add(at,n.Pitch,velocity);
                }
                if((bar+o.Variation)%2==1&&!fill&&style is 0 or 1 or 3 or 5)
                    Add(m.End-m.Pulse/4,38,style==3?47:31);
            }else foreach(var b in groups){
                if(b.Start>=cut)break;
                bool down=b.Index==0,even=(b.Index&1)==0;
                if(style==9){
                    if(down||even&&b.Index>=2)Add(b.Start,down?36:45,down?95:68);
                    if(down&&bar%4==0)Add(b.Start,49,64);
                    continue;
                }
                if(style==2||style==5){
                    int back=Max(1,groups.Length/2);
                    if(down)Add(b.Start,36,style==2?92:112);
                    else if(b.Index==back)Add(b.Start,38,style==2?64:89);
                }else if(style==6){
                    Add(b.Start,36,106);
                    if(!even)Add(b.Start,39,82);
                }else{
                    bool back=style==7?!down:!even;
                    Add(b.Start,back?style==8?37:38:36,down?109:style==3?99:back?73:94);
                }
                int cymbal=style==7?51:42;
                for(int j=0;j<b.Steps;j++){
                    int pitch=style==6&&j==b.Steps-1?46:cymbal;
                    Add(b.At(j),pitch,(j==0?77:52)+(style==3?12:style is 1 or 2?-12:0));
                }
            }
            if(cut<m.End){
                var b=groups[^1];
                int taps=style is 1 or 2 or 8 or 9?2:b.Steps==3?3:4;
                taps=Min(taps,Max(1,b.Width/6));
                for(int j=0;j<taps;j++){
                    int pitch=style==1?38:style==8?37:style==9?j==0?45:41:
                        j==0?38:j==taps-1?41:j==1?50:45;
                    Add(cut+j*b.Width/taps,pitch,(style is 1 or 2 or 8?58:81)+j*4);
                }
            }
            if(size==notes.Count)Add(m.Start,36,95);
        }
        return notes;
    }
}
