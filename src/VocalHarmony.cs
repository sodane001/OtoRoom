using static System.Math;
namespace OtoRoom;

internal sealed record ChorusOptions(int Pattern=0,int Volume=60,int Spread=36,bool Smooth=true,
    bool FollowChords=false,int Seed=17,string? Singer=null)
{
    internal static readonly (string Name,int[] Intervals)[] Patterns=[
        ("上 3 度",[2]),("下 3 度",[-2]),("上下 3 度",[2,-2]),
        ("上 5 度",[4]),("下 5 度",[-4]),("上 6 度",[5]),("下 6 度",[-5]),
        ("上 3 度 ＋ 上 5 度",[2,4]),("オクターブ上",[7]),("オクターブ下",[-7]),
        ("ダブル（同じ旋律）",[0]),("ダブル（左右）",[0,0])
    ];
    internal bool Valid()=>Pattern>=0&&Pattern<Patterns.Length&&Volume is >=1 and <=100&&
        Spread is >=0 and <=100&&Seed is >=0 and <=99999;
}

internal sealed record VocalHarmony(ScaleGuide Scale,Track[] Tracks)
{
    internal static bool Melody(Note n)=>!VoiceCurve.Rest(n)&&!VocalBreath.Is(n)&&!VocalPhrasing.Stop(n);
    static int ScalePitch(ScaleGuide key,int pitch,int degree)
    {
        if(degree==0)return pitch;
        if(Abs(degree)==7)return Clamp(pitch+Sign(degree)*12,0,127);
        int v=key.Harmony(pitch,degree);
        if(Sign(v-pitch)!=Sign(degree)||Abs(v-pitch)>12)
            return Clamp(pitch+Sign(degree)*(Abs(degree) switch{2=>4,4=>7,_=>9}),0,127);
        return v;
    }

    // Use diatonic intervals as a starting point. Choose a path for the
    // whole phrase so a temporary passing tone doesn't force a large leap.
    internal static int[] Arrange(Song song,ScaleGuide key,Note[] notes,int interval,
        bool smooth,List<ChordBlock>? chords=null,int[]? other=null)
    {
        if(notes.Length==0)return [];
        var target=notes.Select(n=>ScalePitch(key,n.Pitch,interval)).ToArray();
        if(interval==0||Abs(interval)==7||!smooth&&chords==null)return target;
        int direction=Sign(interval);
        var result=new int[notes.Length];
        int start=0,chord=0;
        while(start<notes.Length){
            int end=start;
            while(end+1<notes.Length&&end-start<1023&&song.FrameSpan(notes[end].End,notes[end+1].Tick)<Synth.Rate*.38)end++;
            var candidates=new int[end-start+1][];
            var back=new int[candidates.Length][];
            double[] cost=[];
            for(int i=start;i<=end;i++){
                int j=i-start;
                var n=notes[i];int pitch=n.Pitch;
                while(chords!=null&&chord<chords.Count&&n.Tick>=chords[chord].End)chord++;
                int[]? triad=chords!=null&&chord<chords.Count&&chords[chord].Start<=n.Tick?chords[chord].Notes:null;
                var tones=Enumerable.Range(3,7).Select(k=>pitch+k*direction)
                    .Where(k=>k is >=0 and <=127&&(key.Has(k)||triad?.Any(a=>a%12==k%12)==true))
                    .Append(target[i]).Distinct().ToArray();
                candidates[j]=tones;back[j]=new int[tones.Length];
                var stage=new double[tones.Length];
                var measure=song.MeasureAt(n.Tick);
                bool accent=n.Tick==measure.Start||i==end||n.Length>=measure.Pulse;
                for(int k=0;k<tones.Length;k++){
                    int v=tones[k],span=Abs(v-pitch);
                    double price=Abs(v-target[i])*(smooth?1.02:1.62);
                    if(!key.Has(v))price+=.85;
                    price+=span switch{3 or 4=>0,7 or 8 or 9=>.22,5=>1.18,_=>7.5};
                    if(other!=null&&Abs(other[i]-v)<3)price+=12;
                    if(triad!=null&&triad.All(q=>q%12!=v%12))price+=accent?5.7:1.8;
                    price+=Max(0,44-v)*.81+Max(0,v-81)*.81;
                    double best=j==0?0:double.MaxValue;
                    if(j>0)for(int h=0;h<cost.Length;h++){
                        int move=v-candidates[j-1][h],lead=pitch-notes[i-1].Pitch;
                        double jump=smooth?.17*Abs(move)+.64*Max(0,Abs(move)-4)+.26*Abs(move-lead):0;
                        if(move!=0&&lead==0)jump+=1.27;
                        if(move==lead&&span==7)jump+=.87;
                        double value=cost[h]+jump;
                        if(value<best){best=value;back[j][k]=h;}
                    }
                    stage[k]=price+best;
                }
                cost=stage;
            }
            int which=Array.IndexOf(cost,cost.Min());
            for(int i=end;i>=start;i--){result[i]=candidates[i-start][which];which=back[i-start][which];}
            start=end+1;
        }
        return result;
    }

    internal static VocalHarmony Make(Song song,(MusicItem Item,Note[] Notes)[] groups,ChorusOptions o,
        VoiceRef? singer=null,VoiceBank? local=null)
    {
        if(!o.Valid())throw new InvalidDataException("ハモリの音程・音量を確認してください。");
        var sung=groups.SelectMany(g=>g.Notes).Where(Melody).OrderBy(n=>n.Tick).ToArray();
        if(sung.Length==0)throw new InvalidOperationException("ハモリを付ける歌声を選択してください。");
        var guide=song.Guidance??ScaleGuide.Estimate(song,sung);
        if(guide.Steps.Length!=7)guide=new(guide.Root,guide.Minor?1:0);
        var intervals=ChorusOptions.Patterns[o.Pattern].Intervals;
        if(intervals.Length+song.Tracks.Count>64)throw new InvalidOperationException("追加できるトラック数を超えます。");
        List<ChordBlock>? chords=null;
        if(o.FollowChords&&song.Progression is {Length:>0} sequence){
            int first=song.MeasureAt(sung[0].Tick).Start,end=sung.Max(n=>n.End);
            chords=[];
            while(first<end&&chords.Count<8192){
                var batch=Progressions.Layout(song,sequence,first,false,end);
                if(batch.Count==0)break;
                chords.AddRange(batch);first=batch[^1].End;
            }
        }
        var tracks=new Track[intervals.Length];
        for(int i=0;i<tracks.Length;i++){
            int degree=intervals[i];
            string side=degree==0?tracks.Length==1?"":i==0?" 左":" 右":degree>0?" 上":" 下";
            string title=degree==0?"ダブル"+side:"ハモリ"+side+(Abs(degree)+1)+"度";
            tracks[i]=new(){Name=title,Tags="UTAU コーラス "+guide.Title,Volume=o.Volume,
                Pan=o.Spread*(tracks.Length>1?i==0?-1:1:degree<0?-1:1),Items=[]};
        }
        foreach(var (source,picks) in groups){
            if(!source.Vocal)continue;
            var chosen=picks.Where(n=>!VocalBreath.Is(n)).OrderBy(n=>n.Tick).ToArray();
            var melody=chosen.Where(Melody).ToArray();
            if(melody.Length==0)continue;
            int[]? previous=null;
            for(int i=0;i<tracks.Length;i++){
                var track=tracks[i];int degree=intervals[i];
                var keys=Arrange(song,guide,melody,degree,o.Smooth,chords,previous);
                previous=keys;
                int n=0,seed=(o.Seed+917*i)%100000;
                var part=new MusicItem{
                    Name=track.Name+"　"+source.Title,Tags="UTAU ハモリ",Tick=chosen[0].Tick,Span=chosen.Max(a=>a.End)-chosen[0].Tick,
                    Singer=singer?.Id??source.Singer,SingerName=singer?.Name??source.SingerName,ProjectVoice=singer==null?source.ProjectVoice:local,
                    VoiceStyle=source.VoiceStyle,Expression=source.Expression,
                    Humanize=degree==0?new(24,13,seed):new(16,7,seed)
                };
                if(part.Name.Length>128)part.Name=track.Name;
                foreach(var note in chosen){
                    var copy=note.Copy();copy.Crop=null;copy.BreathCut=null;copy.AutoBreath=false;
                    if(Melody(note)){
                        copy.Pitch=keys[n++];
                        // A selection starting on ー needs the actual vowel.
                        if(n==1&&VocalPhrasing.Tie(note)){
                            var prev=source.Notes.Where(t=>t.Tick<note.Tick&&!VocalPhrasing.Tie(t)).MaxBy(t=>t.Tick);
                            string vowel=Kana.Vowel(prev?.Lyric??"あ");
                            int k="aiueon".IndexOf(vowel[0]);copy.Lyric="あいうえおん"[Max(k,0)].ToString();
                        }
                    }
                    // Separate performances, even for two unison takes.
                    if(copy.Humanize is {} h)copy.Humanize=h with{Seed=(h.Seed+seed+1)%100000};
                    part.Notes.Add(copy);
                }
                track.Items.Add(part);
            }
        }
        if(tracks.Any(t=>t.Items.Count==0))throw new InvalidOperationException("歌声アイテムを選択してください。");
        return new(guide,tracks);
    }
}

// A dry, stereo preview of the original vocal and the new lines. No effects,
// edits, device access or playhead changes during the planning step.
public sealed partial class Synth
{
    internal const int ChorusPreview=-17;
    sealed partial class Channel
    {
        internal Channel[]? Choir;
    }
    internal void AuditionChorus(Song song,List<(VocalLine Line,int Volume,int Pan)> lines,int start,int end,bool live)
    {
        if(Capturing||lines.Count==0||start>=end)return;
        var mix=new Channel(64,new(),song.Frame,_=>[]){
            Choir=lines.Select(entry=>new Channel(64,new Track{Volume=entry.Volume,Pan=entry.Pan},song.Frame,_=>[],vocal:entry.Line)).ToArray()
        };
        if(live)Device();
        lock(gate){
            designTarget=null;preview=mix;previewTime=start;previewFrames=end;previewSound=ChorusPreview;
        }
    }
}
