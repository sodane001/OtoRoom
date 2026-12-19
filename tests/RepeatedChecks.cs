using OtoRoom;
using static ExtendedChecks;
using static System.Math;

static partial class Studio16Checks
{
    static void RepeatedVowels()
    {
        var song=VoiceExample16(8);
        var m=song.Tracks[0].Item;
        var notes=m.Notes.ToArray();
        for(int j=0;j<notes.Length;j++){
            var p=notes[j];p.Tick=j*48;p.Length=48;p.Pitch=62;p.Velocity=92;p.Lyric=j%2==0?"あ":"ア";
        }
        VocalPhrasing[] Plan()=>VocalPhrasing.Plan(m,notes,song.Frame);
        var four=Plan();
        Check(four.All(p=>p.Active)&&four[0].Impulse>four[1].Impulse&&four[2].Impulse>four[3].Impulse&&
            four[3].Soften>four[2].Soften&&four[4].Impulse>four[5].Impulse,"repeated kana shape downbeats and lighten weak vowel attacks");
        song.Numerator=6;song.Denominator=8;
        var three=Plan();
        Check(three[3].Impulse>three[2].Impulse&&three[6].Impulse>three[5].Impulse&&three.SequenceEqual(Plan()),
            "repeat accents follow compound time and are deterministic");
        notes[2].PhraseBreak=true;notes[5].Lyric="ー";
        var separated=Plan();
        Check(separated[0].Impulse!=0&&separated.Skip(3).All(p=>p.Impulse==0&&p.Soften==0),
            "never treat ties, pairs or a marked phrase boundary as repeated syllables");
        notes[2].PhraseBreak=false;notes[5].Lyric="あ";
        notes[2].Velocity=122;
        var custom=Plan();
        Check(Abs(custom[2].Impulse)<Abs(three[2].Impulse),"respect authored velocity emphasis");
        notes[1].Slide=-83;
        var current=new VocalLine(m,song.Frame).Curves[notes[1]].Curve;
        Check(current.Scoop==-83&&current.Phrase.Impulse!=0,"manual attack overrides automatic articulation");
        m.VoiceStyle=VoiceStyle.Manual;
        Check(Plan().All(p=>!p.Active),"manual style bypasses repeated-syllable shaping");
        m.VoiceStyle=VoiceStyle.Natural;notes[1].Slide=0;
        foreach(var note in notes)note.Pitch=note.Tick%96==0?65:73;
        Check(Plan().All(p=>p.Impulse==0),"leave large interval leaps to the pitch contour");
    }
}
