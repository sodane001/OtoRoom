using System.Text.Json.Serialization;
namespace OtoRoom;

public sealed partial class Note
{
    // Spelling in the project, piano roll, MIDI and UST is never rewritten.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool LongVowel {get;set;}
}

internal static class VocalReading
{
    // When a VCV-only library has no phrase-initial or matching take,
    // the fallback's first vowel is not part of the lyrics. Keep consonant
    // time relative to the oto anchor. An explicitly requested alias and a
    // correctly connected VCV retain the entire original recording.
    internal static int InitialLead(VoiceAlias alias,string lyric)
    {
        string kana=Kana.Hiragana(lyric.Trim());
        if(kana.Length==0||alias.Pre<=0)return 0;
        double keep=kana[0] switch{
            'あ' or 'い' or 'う' or 'え' or 'お' or 'ん' or 'を' or 'ー' or '-' or 'ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ'=>7,
            'さ' or 'し' or 'す' or 'せ' or 'そ' or 'ひ'=>102,
            'は' or 'ふ' or 'へ' or 'ほ' or 'ざ' or 'じ' or 'ず' or 'ぜ' or 'ぞ' or 'ち' or 'つ'=>78,
            'ら' or 'り' or 'る' or 'れ' or 'ろ'=>38,
            'や' or 'ゆ' or 'よ' or 'わ'=>39,
            'た' or 'て' or 'と' or 'ぱ' or 'ぴ' or 'ぷ' or 'ぺ' or 'ぽ'=>48,
            _=>64
        };
        double usable=Math.Max(0,alias.Pre-Math.Max(0,alias.Overlap));
        double lead=Math.Min(keep,Math.Max(alias.Pre*.24,usable*.78));
        return VocalTake.Ms(lead);
    }
    // Japanese spellings such as そう, えい and とお can either be
    // articulated separately or sung on one vowel. It is a singer's choice.
    // Recheck the context after moving, trimming or changing a lyric.
    internal static Note[] Resolve(Note[] score,Func<int,int> clock,HashSet<Note>? tryThese=null)
    {
        if(tryThese==null&&!score.Any(n=>n.LongVowel))return score;
        Note[] result=score;
        string vowel="-";
        for(int i=0;i<score.Length;i++){
            var n=score[i];
            if(i==0||!VoiceCurve.Linked(score[i-1],n,clock))vowel="-";
            if(VocalPhrasing.Tie(n))continue;
            if(VocalPhrasing.Stop(n)||VoiceCurve.Rest(n)||VocalBreath.Is(n)){vowel="-";continue;}
            string lyric=Kana.Hiragana(n.Lyric?.Trim()??"");
            // Leave explicit aliases, mixed scripts, varied vowels and
            // consonants alone, even if the flag survives a later lyric edit.
            bool kana=lyric.Length is >0 and <=3&&lyric.All(c=>c is >= 'ぁ' and <= 'ゖ');
            string current=kana?Kana.Vowel(lyric):"-";
            if((n.LongVowel||tryThese?.Contains(n)==true)&&lyric is "あ" or "い" or "う" or "え" or "お"&&
                (vowel==current||vowel=="o"&&current=="u"||vowel=="e"&&current=="i")){
                if(result==score)result=(Note[])score.Clone();
                result[i]=n.Copy();
                result[i].Lyric="ー";
            }else vowel=current;
        }
        return result;
    }
}

public partial class Studio
{
    internal HashSet<Note> VowelCandidates()=>VowelCandidates(out _);
    internal HashSet<Note> VowelCandidates(out string example)
    {
        example="";
        var found=new HashSet<Note>();
        foreach(var (part,selected) in VoiceGroups()){
            var notes=part.Notes.OrderBy(n=>n.Tick).ToArray();
            var requested=selected.ToHashSet();
            var effective=VocalReading.Resolve(notes,Song.Frame,requested);
            for(int i=1;i<notes.Length;i++)
                if(effective[i]!=notes[i]&&requested.Contains(notes[i])){
                    found.Add(notes[i]);
                    if(example.Length==0&&!VocalPhrasing.Tie(effective[i-1])){
                        string before=notes[i-1].Lyric!.Trim();
                        example=before+notes[i].Lyric!.Trim()+" → "+before+"ー";
                    }
                }
        }
        if(example.Length==0)example="そう → そー";
        return found;
    }
    internal Task<int> HoldVowels(bool hold)
    {
        var targets=hold?VowelCandidates():[];
        return ApplyDelivery(n=>n.Delivery,n=>hold?n.LongVowel||targets.Contains(n):false);
    }
    void ReadingMenu(ContextMenu menu,Note[] selection)
    {
        var candidates=VowelCandidates(out string example);
        int count=candidates.Count(n=>!n.LongVowel);
        int reset=selection.Count(n=>n.LongVowel);
        if(count+reset==0)return;
        var reading=new MenuItem{Header="長音の発音",InputGestureText="歌詞を保持"};
        void Add(string label,int total,bool hold){
            if(total==0)return;
            var choice=new MenuItem{Header=label,InputGestureText=total+" 音"};
            choice.Click+=(_,_)=>_=HoldVowels(hold);
            reading.Items.Add(choice);
        }
        Add("母音をつなぐ　"+example,count,true);
        Add("元の発音に戻す",reset,false);
        menu.Items.Add(reading);
    }
}
