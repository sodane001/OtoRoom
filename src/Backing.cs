using static System.Math;
namespace OtoRoom;

internal sealed record ArrangementStyle(string Name,int Chords,int Bass,int Pattern,int DrumKit,int KeyLevel,int BassLevel,int DrumLevel,int Velocity,string Detail);
internal sealed record BackingOptions(int Track,int First,int Last,int Genre=0,bool UseGuide=false,bool Existing=false,
    bool HalfBar=false,bool Sevenths=false,bool Chords=true,bool Bass=true,bool Arpeggio=false,bool Drums=true,
    int Variation=0,int Humanize=14,int ChordSound=-1,int BassSound=-1,int DrumSound=-1,int ArpSound=-1)
{
    internal static readonly ArrangementStyle[] Styles=[
        new("ポップス",1,3,0,11,35,53,43,77,"長く伸ばすコードと、拍を支えるベース。"),
        new("アコースティック",2,3,0,261,44,57,35,74,"ナイロン弦を順に鳴らす軽いストローク。"),
        new("ピアノバラード",0,23,13,11,50,66,45,70,"分散和音でメロディの間を埋めます。"),
        new("ロック",21,3,2,257,30,52,42,81,"ギターのパワーコードと刻むベースで押し出します。"),
        new("シティポップ",14,24,4,256,42,43,43,72,"裏拍のエレピとシンコペーション。"),
        new("ヒップホップ",1,25,6,265,43,45,53,66,"低いサブベースとハーフタイムのビート。"),
        new("ダンス",Array.IndexOf(Sounds,"ハウスオルガン"),25,3,262,48,57,42,83,"四つ打ちにオルガンと裏拍ベース。"),
        new("ジャズワルツ",1,23,12,259,37,66,45,73,"低音と和音が交互に鳴る3拍子向け。"),
        new("ボサノヴァ",2,23,10,259,45,66,42,73,"柔らかなギターと交互に動くベース。"),
        new("オーケストラ",4,28,13,267,35,42,37,67,"弦の長い響きにチェロを重ねます。")
    ];
    internal void Validate(Song song)
    {
        if(Track<0||Track>=song.Tracks.Count||First<0||Last<First||Last>=song.Bars||Genre<0||Genre>=Styles.Length||
            Variation is <0 or >31||Humanize is <0 or >100||!Chords&&!Bass&&!Arpeggio&&!Drums||
            !Sound(ChordSound,false)||!Sound(BassSound,false)||!Sound(DrumSound,true)||!Sound(ArpSound,false))
            throw new InvalidDataException("メロディ、対象小節、音源と、作るパートを確認してください。");
        if(Existing&&song.Progression is not {Length:>0})throw new InvalidDataException("先にコード進行ウィンドウで進行を作ってください。");
        static bool Sound(int id,bool kit)=>id==-1||id>=0&&id<Instruments.All.Length&&Instruments.All[id].Kit==kit;
    }
}
internal sealed record BandPlan(BackingOptions Options,ScaleGuide Scale,List<ChordBlock> Blocks,List<Track> Parts)
{
    internal int First=>Blocks[0].Start;
    internal int End=>Blocks[^1].End;
}

// Use a path through the entire phrase, not just the nearest chord for the
// first note of each measure. Sustained tones also count in later segments.
internal static class Backing
{
    internal static BandPlan Build(Song song,BackingOptions options)
    {
        options.Validate(song);
        int start=song.Clock.BarStart(options.First),end=song.Clock.BarStart(options.Last+1);
        var melody=Studio.MelodyOf(song.Tracks[options.Track]).Where(n=>n.End>start&&n.Tick<end).ToArray();
        if(melody.Length==0)throw new InvalidDataException("指定範囲にメロディがありません。音符のあるトラックと小節を選んでください。");
        var guide=options.UseGuide?song.Guide:ScaleGuide.Estimate(song,melody);
        int ceiling=Clamp((int)Round(melody.Average(n=>n.Pitch))-2,55,74);
        List<ChordBlock> blocks;
        if(options.Existing){
            var steps=song.Progression!;
            int position=start,index=0;blocks=[];int[] previous=[];
            while(position<end){
                var step=steps[index++%steps.Length];
                int next=Min(end,step.End(song.Clock,position));
                var pitches=Progressions.Voicing(step,previous,true,ceiling);
                blocks.Add(new(position,next,step,pitches));previous=pitches;position=next;
            }
        }else{
            var steps=Infer(song,melody,guide,options);
            blocks=[];int[] previous=[];
            int pos=start;
            foreach(var step in steps){
                var m=song.MeasureAt(pos);
                int next=options.HalfBar&&pos==m.Start&&m.Length>1?pos+(int)Round(m.Length*.5):m.End;
                var pitches=Progressions.Voicing(step,previous,true,ceiling);
                blocks.Add(new(pos,next,step,pitches));previous=pitches;pos=next;
            }
        }
        if(blocks.Count==0||blocks[^1].End!=end)throw new InvalidDataException("進行が収まる範囲を確認してください。");
        var style=BackingOptions.Styles[options.Genre];
        var parts=new List<Track>();
        void AddPart(int partIndex,string name,int sound,int volume,int pan,List<Note> notes)
        {
            if(notes.Count==0)return;
            // Derive timing for each player separately. Muting the bass in
            // the options must not change the drum performance.
            var rng=new Random(42161+options.Variation*709+options.Genre*13+partIndex*151);
            int block=0;
            if(options.Humanize>0)foreach(var n in notes.OrderBy(n=>n.Tick)){
                int strength=(int)Round(options.Humanize*.14);
                n.Velocity=Clamp(n.Velocity+rng.Next(-strength,strength+1),1,127);
                var m=song.MeasureAt(n.Tick);
                while(block+1<blocks.Count&&n.Tick>=blocks[block].End)block++;
                var c=blocks[block];
                int distance=(int)Round(options.Humanize*.052);
                int change=Clamp(rng.Next(-distance,distance+1),Max(m.Start,c.Start)-n.Tick,
                    Min(Min(n.End,m.End),c.End)-1-n.Tick);
                if(n.Tick==m.Start||n.Tick==c.Start)change=0;
                n.Tick+=change;n.Length-=change;
            }
            string title="伴奏 ・ "+name;
            var part=new MusicItem{Tick=start,Span=end-start,Sound=sound,Name=title,Tags="伴奏 "+style.Name+" "+name,Notes=notes.OrderBy(n=>n.Tick).ToList()};
            parts.Add(new Track{Name=title,Items=[part],Volume=volume,Pan=pan,Tags="伴奏 "+style.Name});
        }
        if(options.Chords)AddPart(0,"コード",options.ChordSound<0?style.Chords:options.ChordSound,
            options.ChordSound<0?style.KeyLevel:45,-13,BandRhythm.Keys(song,blocks,options));
        if(options.Bass)AddPart(1,"ベース",options.BassSound<0?style.Bass:options.BassSound,
            options.BassSound<0?style.BassLevel:57,0,BandRhythm.Bass(song,blocks,options));
        if(options.Arpeggio){
            var arp=new List<Note>();
            foreach(var c in blocks){
                int span=c.Length,offset=0;
                while(offset<span){
                    var m=song.MeasureAt(c.Start+offset);
                    int step=m.Denominator>=8&&m.Numerator>=4?m.Pulse:Min(96,m.Pulse/2);
                    int take=Min(m.End-c.Start-offset,span-offset);
                    var phrase=new ArpSettings(step,options.Variation%4,1,76,options.Genre==4?9:0,10).Generate(c.Notes,take,66);
                    foreach(var n in phrase){n.Tick+=c.Start+offset;arp.Add(n);}
                    offset+=take;
                }
            }
            AddPart(2,"アルペジオ",options.ArpSound>=0?options.ArpSound:options.Genre==9?30:options.Genre is 3 or 6?7:2,35,23,arp);
        }
        if(options.Drums)AddPart(3,"ドラム",options.DrumSound<0?style.DrumKit:options.DrumSound,
            options.DrumSound<0?style.DrumLevel:45,0,BandRhythm.Drums(song,options));
        return new(options,guide,blocks,parts);
    }
    internal static ChordStep[] Infer(Song song,Note[] melody,ScaleGuide guide,BackingOptions options)
    {
        var scale=guide.Steps.Length==7?guide:new ScaleGuide(guide.Root,guide.Minor?1:0);
        bool jazz=options.Sevenths;
        var candidates=Enumerable.Range(0,7).Select(i=>ChordStep.From(scale.Chord(i,jazz),options.HalfBar?-1:0)).ToList();
        if(scale.Minor&&candidates[4].Type is 1 or 4)candidates.Add(candidates[4] with{Type=jazz?2:0});
        int size=candidates.Count;
        int Degree(int i)=>i==7?4:i;
        var segments=new List<(int Start,int End)>();
        for(int i=options.First;i<=options.Last;i++){
            var m=song.Clock.Bar(i);
            if(options.HalfBar&&m.Length>1){
                int half=m.Start+(int)Round(m.Length*.5);
                segments.Add((m.Start,half));segments.Add((half,m.End));
            }else segments.Add((m.Start,m.End));
        }
        double[] previous=new double[size],current=new double[size];
        int[,] trace=new int[segments.Count,size];
        int read=0;
        List<Note> active=[];
        var rng=new Random(options.Variation*1727+33);
        for(int i=0;i<segments.Count;i++){
            var (start,end)=segments[i];
            var meter=song.MeasureAt(start);
            active.RemoveAll(n=>n.End<=start);
            while(read<melody.Length&&melody[read].Tick<end)active.Add(melody[read++]);
            var weights=new double[12];
            foreach(var n in active){
                int first=Max(n.Tick,start),length=Min(n.End,end)-first;
                if(length<1)continue;
                double time=length/(double)(end-start),strong=first==start?1.4:meter.AccentAt(first) switch{2=>1.26,1=>1.11,_=>.9};
                weights[n.Pitch%12]+=time*strong*(.55+n.Velocity*.005);
            }
            bool rest=weights.Sum()==0;
            for(int c=0;c<size;c++){
                int degree=Degree(c);
                var chord=candidates[c];var tones=ChordSpec.Kinds[chord.Type].Tones;
                double score=degree switch{0=>.21,3=>.08,4=>.08,6=>-.75,_=>0};
                for(int k=0;k<12;k++)if(weights[k]>0){
                    int rel=(k+12-chord.Root)%12;
                    double fit=rel==0?2.85:tones.Contains(rel)?rel==3||rel==4?2.7:2.36:
                        rel==2||rel==9?.48:rel is 1 or 6 or 8?-2.4:-.72;
                    score+=fit*weights[k];
                }
                if(i==0&&degree is 0 or 5)score+=degree==0?.73:.29;
                if(i==segments.Count-1&&degree==0)score+=1.22;
                if(i+2==segments.Count&&degree==4)score+=.48;
                if(options.Variation>0)score+=rng.NextDouble()*.63;
                double best=double.NegativeInfinity;int which=0;
                for(int last=0;last<size;last++){
                    int p=Degree(last);
                    double link=((degree-p+7)%7) switch{0=>-.57,1=>.13,2=>.02,3=>.49,4=>.22,5=>.27,_=>.02};
                    if(p==4&&degree==0)link=.77;
                    if(p==3&&degree==4||p==4&&degree==5||p==1&&degree==4)link=.54;
                    if(last==7)link+=degree==0?.31:-.48;
                    if(rest&&p==degree)link=.63;
                    double total=score+(i==0?0:previous[last]+link);
                    if(total>best){best=total;which=last;}
                }
                current[c]=best;trace[i,c]=which;
            }
            (current,previous)=(previous,current);
        }
        int pick=Array.IndexOf(previous,previous.Max());
        var steps=new ChordStep[segments.Count];
        for(int i=steps.Length-1;i>=0;i--){steps[i]=candidates[pick];pick=trace[i,pick];}
        return steps;
    }
}
