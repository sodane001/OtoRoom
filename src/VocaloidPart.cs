using System.Text.Json.Nodes;

namespace OtoRoom;

internal sealed partial class VocaloidSequence
{
    internal sealed partial class Part(VocaloidSequence owner,int track,int index,JsonObject channel,JsonObject part,
        JsonArray notes,int start,int length,int next)
    {
        public int Track=>track;
        public int Index=>index;
        public int Count=>notes.Count;
        JsonObject NoteAt(int i)=>notes[i]!.AsObject();
        public int From=>Ticks(start);
        internal int FirstTick=>(start+4)/5;
        internal bool ContainsTick(int tick)=>tick>=From&&tick<Math.Max(From+1,Ticks(start+length));
        int Start=>start;
        int Duration=>length;
        JsonArray Rows=>notes;
        internal string Name=>Text(channel,"name");
        public bool Ai=>Number(channel,"type")==2;
        public bool Muted=>Flag(channel,"isMuted")||channel["isTrackOn"]?.GetValue<bool>()==false||Flag(part,"isMuted");
        VocaloidTarget? target;
        internal VocaloidTarget Target=>target??=new(track,index,Stamp(new JsonObject{
            ["track"]=Text(channel,"name"),["voice"]=channel["voice"]?.DeepClone(),["part"]=Text(part,"name"),
            ["pos"]=start,["duration"]=length,["notes"]=notes.DeepClone()
        }),Ai);

        // Preserve the original 480-PPQ times, phonemes, expressive data and
        // all unrecognised fields when only part of a note has been edited.
        (int Pos,int Length,int Pitch,int Velocity,string Lyric) Fields(JsonObject row)
        {
            int pos=Number(row,"pos"),len=Number(row,"duration"),pitch=Number(row,"number"),velocity=Number(row,"velocity",64);
            string lyric=Text(row,"lyric");
            if(pos<0||pos>length||len<1||len>length-pos||pitch is <0 or >127||velocity is <1 or >127||
                lyric.Length>128||lyric.Any(char.IsControl))throw Unsupported();
            return (pos,len,pitch,velocity,lyric);
        }
        internal List<Note> ToNotes(int origin,int limit)
        {
            var rows=new List<Note>(Count);
            string id=Target.Stamp[..16];
            for(int i=0;i<notes.Count;i++){
                if(notes[i] is not JsonObject row)throw Unsupported();
                var f=Fields(row);
                int tick=Ticks(start+f.Pos);
                int duration=Math.Max(1,Ticks(start+f.Pos+f.Length)-tick);
                if(origin+tick+duration>limit)throw new InvalidDataException("パートの末尾まで入るように、曲とアイテムを延ばしてください。");
                rows.Add(new(){Tick=origin+tick,Length=duration,Pitch=f.Pitch,Velocity=f.Velocity,Lyric=f.Lyric,Vocaloid=new(i+1,id,CurveKnown:true),
                    Tuning=PitchFor(i) is {} curve?new(){Pitch=curve}:null});
            }
            return rows;
        }
        internal void CheckLayout()
        {
            _=Name;_=Text(part,"name");_=Muted;
            int previous=-1;
            foreach(var node in notes){
                if(node is not JsonObject row)throw Unsupported();
                var f=Fields(row);
                if(f.Pos<previous||Text(row,"phoneme").Length>512||
                    row["aiExp"]!=null&&row["aiExp"] is not JsonObject)throw Unsupported();
                _=Flag(row,"isMuted");previous=f.Pos;
            }
        }
        // The original row identity is significant, including for duplicates.
        // Moving one note ahead of another must move its articulations too.
        internal bool Matches(IReadOnlyList<Note> sorted,int origin)
        {
            if(sorted.Count!=Count)return false;
            string source=Target.Stamp[..16];
            for(int i=0;i<Count;i++){
                var note=sorted[i];
                if(note.Vocaloid is not {Adjusted:false,Phoneme:null} info||info.Source!=source||info.Row!=i+1)return false;
                var f=Fields(NoteAt(i));
                int tick=Ticks(start+f.Pos);
                if(note.Tick!=origin+tick||note.Length!=Math.Max(1,Ticks(start+f.Pos+f.Length)-tick)||
                   note.Pitch!=f.Pitch||note.Velocity!=f.Velocity||note.Lyric!=f.Lyric||
                   (info.CurveKnown||note.Tune.Pitch!=null)&&!Equals(note.Tune.Pitch,PitchFor(i)))return false;
            }
            return true;
        }
        // Rebase only this part on the latest editor project. Never reapply a
        // historical project over a different singer, track or mixer change.
        internal byte[] WithNotesFrom(Part desired)
        {
            if(track!=desired.Track||index!=desired.Index||start!=desired.Start||Ai!=desired.Ai||start+desired.Duration>next)
                throw new InvalidDataException("パートの位置または種類が変わりました。VOCALOID7 の歌声を読み直してください。");
            return owner.Save(part,desired.Rows.DeepClone().AsArray(),desired.Duration);
        }
        JsonObject? Original(Note n)=>n.Vocaloid is {Row:>0} info&&info.Source==Target.Stamp[..16]&&info.Row<=Count?
            notes[info.Row-1] as JsonObject:null;
        internal string Phoneme(Note n)
        {
            var source=Original(n);
            return n.Vocaloid?.Phoneme??(source!=null&&Text(source,"lyric")==n.Lyric?
                Text(source,"phoneme"):VocaloidKana.Sound(n.Lyric??"あ")??"");
        }
        internal int Adjustment(Note note,string key)
        {
            var value=Original(note)?["aiExp"]?[key];
            return value is JsonValue v&&v.TryGetValue<double>(out double x)&&x is >=0 and <=1?(int)Math.Round(x*100):50;
        }
        static void Tune(JsonObject row,VocaloidNote info)
        {
            var exp=row["aiExp"] as JsonObject;
            if(exp==null)row["aiExp"]=exp=new();
            // V7 reads these as floating-point JSON tokens. Literal integers
            // 0 and 1 are silently replaced by the default value on reload.
            void Set(string key,int? value){if(value!=null)exp[key]=value.Value*.01m;}
            Set("pitchFine",info.Fine);Set("amplitudeWhole",info.Power);
            Set("amplitudeStart",info.Attack);Set("amplitudeEnd",info.Release);
            Set("vibratoLeadingDepth",info.StartDepth);Set("vibratoFollowingDepth",info.EndDepth);
        }
        internal byte[] Write(IEnumerable<Note> melody,int origin)
        {
            var ordered=melody.OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
            if(ordered.Length>100000)throw Unsupported();
            var edited=new JsonArray();int end=0;
            var pitchEdits=new PitchEdits();
            string vowel="";
            foreach(var note in ordered){
                if(!note.ValidFields()||note.Tick<origin||note.Tick>Note.MaxSpan)throw Unsupported();
                var source=Original(note);
                var row=source?.DeepClone().AsObject()??new JsonObject{
                    ["isMuted"]=false,["langID"]=0,["isProtected"]=false,
                    ["exp"]=new JsonObject{["opening"]=127},
                    ["singingSkill"]=new JsonObject{["duration"]=158,["weight"]=new JsonObject{["pre"]=64,["post"]=64}},
                    ["vibrato"]=new JsonObject{["type"]=0,["aiCurveModel"]=0}
                };
                int pos=(note.Tick-origin)*5-start,duration=note.Length*5;
                if(source!=null){
                    var f=Fields(source);
                    int original=Ticks(start+f.Pos);
                    if(original==note.Tick-origin)pos=f.Pos;
                    if(Math.Max(1,Ticks(start+f.Pos+f.Length)-original)==note.Length)duration=f.Length;
                }
                if(pos<0)throw new InvalidDataException("パートの開始位置より前に音符があります。先頭の位置を確認してください。");
                if(pos<end)throw new InvalidDataException("音符が重なっています。音を短くするか、歌詞付き MIDI で声部を分けてください。");
                end=pos+duration;
                if(start+end>next)throw new InvalidDataException("次のパートと重なります。末尾の音符を短くしてください。");
                row["pos"]=pos;row["duration"]=duration;row["number"]=note.Pitch;row["velocity"]=note.Velocity;
                string lyric=note.Lyric??"あ";
                if(source==null||Text(source,"lyric")!=lyric||note.Vocaloid?.Phoneme!=null){
                    if(lyric.Trim().Length==0||lyric.Any(char.IsControl))throw new InvalidDataException("空の歌詞や改行を含む歌詞を修正してください。");
                    string? sound=note.Vocaloid?.Phoneme??VocaloidKana.Sound(lyric,vowel);
                    if(string.IsNullOrWhiteSpace(sound))throw new InvalidDataException(
                        $"「{lyric}」の発音がわかりません。かなを 1 音ずつ割り当てるか、「調声」で発音記号を指定してください。");
                    row["lyric"]=lyric;row["phoneme"]=sound;
                    row["isProtected"]=note.Vocaloid?.Phoneme!=null;
                    if(note.Vocaloid?.Phoneme==null)row["langID"]=0;
                }
                vowel=Text(row,"phoneme").Split(' ',StringSplitOptions.RemoveEmptyEntries).LastOrDefault()??"";
                if(note.Vocaloid is {Adjusted:true} info){
                    if(!Ai)throw new InvalidDataException("VOCALOID:AI 以外のパートには AI 調声を反映できません。");
                    Tune(row,info);
                }
                pitchEdits.Update(row,note,source,source!=null?PitchFor(note.Vocaloid!.Row-1):null);
                edited.Add(row);
            }
            pitchEdits.Finish(edited,Rows);
            return owner.Save(part,edited,Math.Max(length,end));
        }
        static readonly string[] Controls=["pitchFine","amplitudeWhole","amplitudeStart","amplitudeEnd","vibratoLeadingDepth","vibratoFollowingDepth"];
        static double Value(JsonObject row,string key)=>row["aiExp"]?[key] is JsonValue v&&v.TryGetValue<double>(out var x)?x:.5;
        internal bool SameNotes(Part other)
        {
            if(Count!=other.Count||Track!=other.Track||Index!=other.Index||Ai!=other.Ai||start!=other.Start)return false;
            for(int i=0;i<Count;i++){
                var a=NoteAt(i);var b=other.NoteAt(i);
                if(Fields(a)!=other.Fields(b)||Flag(a,"isMuted")!=Flag(b,"isMuted")||Text(a,"phoneme")!=Text(b,"phoneme"))return false;
                if(Ai&&Controls.Any(k=>Math.Abs(Value(a,k)-Value(b,k))>.00001))return false;
                if(!PitchMatches(a,b))return false;
            }
            return true;
        }
    }
}
