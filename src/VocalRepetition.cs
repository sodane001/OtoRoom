using static System.Math;
namespace OtoRoom;

// Repeated syllables share a pulse. Keep 2-note words and explicit long
// vowels separate from runs such as ラ ラ ラ ラ. No random pitch or time
// offsets here: the user's humanization seed and manual timing stay intact.
internal static class VocalRepetition
{
    internal static void Shape(Note[] notes,VocalPhrasing[] phrasing,int first,int last,TempoClock? clock)
    {
        if(last-first<2)return;
        string Lyric(int k)=>Kana.Hiragana((notes[k].Lyric??"").Trim());
        for(int start=first;start<=last-2;){
            string text=Lyric(start);
            if(text.Length==0||VocalPhrasing.Tie(notes[start])){start++;continue;}
            int end=start;
            while(end<last&&Lyric(end+1)==text&&Abs(notes[end+1].Pitch-notes[end].Pitch)<=4)end++;
            // A final sustained syllable with an explicit tie is a different gesture.
            int finish=end<last&&VocalPhrasing.Tie(notes[end+1])?end-1:end;
            if(finish-start>=2){
                bool voiced="あいうえおん".Contains(text[0]);
                for(int k=start;k<=finish;k++){
                    var p=phrasing[k];var n=notes[k];
                    int step=k-start;
                    var m=clock?.At(n.Tick);
                    bool ternary=m is {Denominator:>=8,Numerator:>=6} bar&&bar.Numerator%3==0;
                    int pulse=m?.AccentAt(n.Tick)??0;
                    int group=ternary?3:4;
                    double strength=(step%group) switch{0=>.80,1=>-.60,2=>ternary?-.24:.31,_=>-.47};
                    if(ternary)strength+=.07;
                    if(pulse==3)strength=step==0?.94:.84;
                    else if(pulse==2)strength=.35*strength+.4;
                    else if(pulse==1)strength+=.08;
                    if(k==finish)strength-=.09;
                    strength+=.09*Sin(p.Index*1.372);
                    // Lower contrast on very fast notes, long held notes and
                    // passages where the user already wrote strong accents.
                    double preserve=1-.85*VoiceCurve.Ease((Abs(n.Velocity-92)-8)/23d);
                    if(n.Delivery?.Power!=null)preserve*=.36;
                    double len=VoiceCurve.Ease((p.Duration-.069)/.13)*(1-VoiceCurve.Ease((p.Duration-.45)/.41));
                    double swing=Clamp(strength*preserve*len,-1,1);
                    // Close the glottis less on the lighter repeated vowels.
                    // Keep the distinct reattack, particularly on strong beats.
                    double soften=voiced&&p.RepeatedVowel?Clamp(.14-.26*swing,.02,.37)*len*preserve:0;
                    phrasing[k]=p with{Impulse=(short)Round(100*swing),Soften=(short)Round(100*soften)};
                }
            }
            start=end+1;
        }
    }
}

internal readonly partial record struct VoiceCurve
{
    double RepeatedLevel(double progress)
    {
        double pulse=Phrase.Impulse*.01;
        if(pulse==0)return 0;
        double peak=Ease(progress/.27)*(1-Ease((progress-.36)/.64));
        double strength=Style switch{VoiceStyle.Soft or VoiceStyle.Whisper=>.68,VoiceStyle.Strong or VoiceStyle.Angry=>.83,_=>1};
        return strength*pulse*(.047+.086*peak);
    }
}
