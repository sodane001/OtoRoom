namespace OtoRoom;

internal sealed record ChordSpec(int Root=0,int Type=0,int Octave=4,int Inversion=0)
{
    internal static readonly (string Name,string Label,int[] Tones)[] Kinds=[
        ("","メジャー",[0,4,7]),("m","マイナー",[0,3,7]),("7","セブンス",[0,4,7,10]),("maj7","メジャーセブンス",[0,4,7,11]),
        ("m7","マイナーセブンス",[0,3,7,10]),("sus2","サスツー",[0,2,7]),("sus4","サスフォー",[0,5,7]),("7sus4","セブンスサスフォー",[0,5,7,10]),
        ("dim","ディミニッシュ",[0,3,6]),("dim7","ディミニッシュセブンス",[0,3,6,9]),("aug","オーギュメント",[0,4,8]),("m7♭5","ハーフディミニッシュ",[0,3,6,10]),
        ("6","シックス",[0,4,7,9]),("m6","マイナーシックス",[0,3,7,9]),("add9","アドナインス",[0,4,7,14]),("madd9","マイナーアドナインス",[0,3,7,14]),
        ("9","ナインス",[0,4,7,10,14]),("maj9","メジャーナインス",[0,4,7,11,14]),("m9","マイナーナインス",[0,3,7,10,14]),("mMaj7","マイナーメジャーセブンス",[0,3,7,11]),
        ("5","パワーコード",[0,7]),("6/9","シックスナインス",[0,4,7,9,14]),("m11","マイナーイレブンス",[0,3,7,10,14,17]),("13","サーティーンス",[0,4,7,10,14,21])];
    internal int[] Keys()
    {
        if(Root is <0 or >11||Octave is <0 or >7||Type<0||Type>=Kinds.Length)return [];
        int root=(Octave+1)*12+Root;
        var keys=Kinds[Type].Tones.Select(n=>root+n).ToArray();
        if(Inversion<0||Inversion>=keys.Length)return [];
        // Raise every displaced pitch until the chosen chord member is
        // the actual bass, even in a ninth, eleventh or thirteenth chord.
        for(int j=0;j<Inversion;j++)while(keys[j]<keys[Inversion])keys[j]+=12;
        Array.Sort(keys);
        return keys[^1]<=127?keys:[];
    }
    internal string Symbol=>Names[Root]+Kinds[Type].Name+(Inversion==0?"":"/"+Names[Keys()[0]%12]);
}

internal sealed record ArpSettings(int Step=48,int Order=2,int Octaves=1,int Gate=82,int Swing=0,int AccentStep=0)
{
    internal static readonly string[] Directions=["上昇","下降","上昇 → 下降","下降 → 上昇","外側 → 内側","低音を交互に","ランダム"];
    internal static readonly int[] Steps=[192,144,96,72,64,48,36,32,24,18,16,12,8,6];
    internal static string Label(int ticks)=>ticks switch{
        144=>"付点 1/4",72=>"付点 1/8",36=>"付点 1/16",18=>"付点 1/32",
        64=>"1/4 三連",32=>"1/8 三連",16=>"1/16 三連",8=>"1/32 三連",_=>"1/"+Whole/ticks
    };
    internal bool Valid=>Steps.Contains(Step)&&Order>=0&&Order<Directions.Length&&Octaves is >=1 and <=4&&
        Gate is >=5 and <=100&&Swing is >=0 and <=75&&AccentStep is >=0 and <=40;
    internal int[] Expand(int[] keys)
    {
        return Enumerable.Range(0,Octaves).SelectMany(i=>keys.Select(k=>k+i*12)).Distinct().Order().ToArray();
    }
    internal List<Note> Generate(int[] input,int length,int velocity)
    {
        if(!Valid||input.Length==0||input.Any(k=>k is <0 or >127)||length<1||length>Whole*32||velocity is <1 or >127)return [];
        var keys=Expand(input);int n=keys.Length;
        if(keys[^1]>127)return [];
        // The seed belongs to the shape, so audition, visible steps and insertion agree.
        var rng=new Random(7123+length+Step+keys.Sum());
        int slow=(int)Math.Round(Step*Swing/150d);
        int Time(int i)=>Step*i+((i&1)==1?slow:0);
        var notes=new List<Note>();
        int prior=-1;
        for(int i=0;Time(i)<length;i++){
            int a=i%n,b=i%Math.Max(1,2*n-2);
            int both=b<n?b:2*n-2-b;
            int pos=Order switch{
                0=>a,1=>n-1-a,2=>both,3=>n-1-both,4=>a%2==0?a/2:n-1-a/2,
                5=>i%2==0||n==1?0:1+(i/2)%(n-1),_=>rng.Next(n)
            };
            if(Order==6&&n>1&&pos==prior)pos=(pos+1+rng.Next(n-1))%n;
            prior=pos;
            int tick=Time(i),span=Math.Min(length,Time(i+1))-tick;
            int gate=Math.Clamp((int)Math.Round(span*Gate/100.0),1,span);
            notes.Add(new(){Tick=tick,Pitch=keys[pos],Length=gate,Velocity=Math.Min(127,velocity+(i%4==0?AccentStep:0))});
        }
        return notes;
    }
}

public sealed partial class Synth
{
    internal const int HarmonyPreview=-6,DesignPreview=-7;
    internal void TryNotes(Track t,int ticks,int bpm,int id,bool live)
    {
        int duration=PreviewFrames(ticks,bpm);
        StartPreview(t,Math.Min(duration+Rate/2,Rate*16),id,live,bpm);
    }
}

public partial class Studio
{
    internal ChordSpec ChosenChord=new();
    void BuildHarmonyTools()
    {
        chords=new(this,false);arpeggios=new(this,true);
        Workspace.AddPanel("chord","コード","\uE8F1",chords,Row());
        Workspace.AddPanel("arp","アルペジオ","\uE9D2",arpeggios,Row());
    }
    internal void RefreshHarmonyTools(){chords?.Refresh();arpeggios?.Refresh();}
    internal void SetChord(ChordSpec choice){
        if(choice.Keys().Length==0){Status("音域を超えます。オクターブか転回形を下げてください。");return;}
        ChosenChord=choice;RefreshHarmonyTools();
    }
    internal bool MelodyItem=>ClipSelection==null&&!Item.Drums&&!Item.Vocal&&!Vocaloid7.IsEditor(Item.Generator);
    internal bool InsertHarmony(IReadOnlyList<Note> phrase,int at,int duration,string name,bool advance,bool separate)
    {
        if(phrase.Count==0||at<0||duration<1||at>Limit-duration||phrase.Any(n=>n.Pitch is <0 or >127||n.Tick<0||n.Length<1||n.Tick>duration-n.Length||n.Velocity is <1 or >127)){
            Status("ノートの範囲、音域、曲の長さを確認してください。");return false;
        }
        if(!separate&&!MelodyItem){Status("楽器アイテムを選ぶか「新規アイテム」に切り替えてください。");return false;}
        Checkpoint();past[^1]=past[^1] with{Selection=SelectionIndices()};
        if(separate){
            var part=MelodyItem?Item.Copy():new MusicItem();
            part.Crop=null;part.Notes.Clear();part.Name=name;part.Tick=at;part.Span=duration;part.FollowSong=false;part.Mute=false;
            PutPart(Current,part);
        }
        ClipSelection=null;ItemFocus=false;Selected.Clear();
        foreach(var step in phrase){
            var n=step.Copy();n.Tick+=at;Item.Notes.Add(n);Selected.Add(n);
        }
        Commit();
        if(advance)Seek(at+duration);
        Roll.Reveal(Selected.MinBy(n=>n.Tick)!);Timeline.Follow(at);
        Status($"{name}　｜　{Song.Position(at)} に {phrase.Count} 音を配置しました。");return true;
    }
    internal void HearHarmony(List<Note> phrase,int duration)
    {
        if(Audio.PreviewSound==Synth.HarmonyPreview){Audio.StopPreview();return;}
        if(phrase.Count==0)return;
        bool builtin=MelodyItem&&Item.Generator==null;
        var track=new Track{Volume=76,Sound=builtin?Item.Sound:0,Notes=phrase.Select(n=>n.Copy()).ToList()};
        if(builtin)track.Item.Tone=Item.Tone;
        try{Audio.TryNotes(track,duration,Song.TempoAt(PositionTick),Synth.HarmonyPreview,!testing);Status("試聴中　"+track.Item.Instrument+"　｜　もう一度押すと停止");}
        catch(Exception ex){Status("試聴できません　"+ex.Message);}
    }
}
