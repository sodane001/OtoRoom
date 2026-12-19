namespace OtoRoom;

internal sealed partial class VocalLine
{
    // A mixer edit, a new insert or a change of selection doesn't alter the
    // singing. Reuse the prepared syllables within this synthesizer only.
    // Keep the original references as well as the note values: editor data
    // (notably pitch overlays) is addressed by note identity.
    sealed class Preparation
    {
        readonly TempoClock timing;
        readonly VoiceBank? bank;
        readonly string singer;
        readonly int start,end;
        readonly int? expression;
        readonly VoiceStyle voice;
        readonly VocalHumanize? human;
        readonly MotionPoint[]? pitch;
        readonly (Note Owner,Note Value)[] notes;
        readonly (string File,long Modified)[] files;
        internal Preparation(MusicItem part,TempoClock clock,VoiceBank? source,IEnumerable<TakeKey> takes)
        {
            timing=clock;bank=source;singer=part.Singer;
            start=part.From;end=part.End;
            expression=part.Expression;voice=part.VoiceStyle;human=part.Humanize;
            pitch=part.Automation.Active("Pitch")?.Points.ToArray();
            notes=part.Notes.Select(n=>(n,n.Copy())).ToArray();
            files=takes.Where(t=>t.Alias!=null).Select(t=>(t.Alias!.File,t.Stamp)).Distinct().ToArray();
        }
        static bool Same(Note x,Note y)=>x.Pitch==y.Pitch&&x.Tick==y.Tick&&x.Length==y.Length&&x.Velocity==y.Velocity&&
            x.Lyric==y.Lyric&&x.Detune==y.Detune&&x.Vibrato==y.Vibrato&&x.Slide==y.Slide&&x.LongVowel==y.LongVowel&&
            x.PhraseBreak==y.PhraseBreak&&x.AutoBreath==y.AutoBreath&&x.BreathCut==y.BreathCut&&x.Tuning==y.Tuning&&
            x.Humanize==y.Humanize&&x.Delivery==y.Delivery&&Equals(x.Emotion,y.Emotion);
        internal bool Matches(MusicItem part,TempoClock clock,CancellationToken token)
        {
            if(timing!=clock||singer!=part.Singer||part.VoiceStyle!=voice||part.Expression!=expression||
                part.Humanize!=human||notes.Length!=part.Notes.Count||start!=part.From||end!=part.End||
                !ReferenceEquals(part.ResolveVoice(),bank))return false;
            var line=part.Automation.Active("Pitch");
            if(pitch==null?line!=null:line==null||!pitch.SequenceEqual(line.Points))return false;
            for(int i=0;i<notes.Length;i++)
                if(notes[i].Owner!=part.Notes[i]||!Same(notes[i].Value,part.Notes[i]))return false;
            try{
                foreach(var (path,stamp) in files){
                    token.ThrowIfCancellationRequested();
                    if(File.GetLastWriteTimeUtc(path).Ticks!=stamp)return false;
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
            return true;
        }
    }
    readonly Preparation? prepared;
    internal static VocalLine ForPlayback(MusicItem part,Song song,VocalLine? previous,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Channel.Seek runs under the transport lock on every refresh. The
        // active event list remains private to that channel until then.
        if(previous?.prepared?.Matches(part,song.Clock,token)==true)return previous;
        return new(part,song.Frame,token,song.Clock);
    }
}
