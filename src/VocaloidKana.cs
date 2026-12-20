namespace OtoRoom;

// Japanese CV syllables in the notation of the VOCALOID7 phonetic symbol
// table. Only generate a pronunciation when the lyric actually changes.
// https://rsc-net.vocaloid.com/assets/pdf_files/cc/VOCALOID_Reference_Manual_JPN.pdf#page=90
internal static class VocaloidKana
{
    static readonly Dictionary<string,string> sounds=Build();
    static Dictionary<string,string> Build()
    {
        var map=new Dictionary<string,string>(StringComparer.Ordinal);
        void Row(string letters,string head,string? soft=null){
            for(int i=0;i<5;i++){
                if(letters[i]==' ')continue;
                string consonant=i==1?soft??head:head;
                map[letters[i].ToString()]=(consonant.Length==0?"":consonant+" ")+"aiMeo"[i];
            }
        }
        Row("あいうえお","");Row("ぁぃぅぇぉ","");
        Row("かきくけこ","k","k'");Row("がぎぐげご","g","g'");
        Row("さしすせそ","s","S");Row("ざじずぜぞ","dz","dZ");
        Row("たちつてと","t","tS");Row("だぢづでど","d","dZ");
        Row("なにぬねの","n","J");Row("はひふへほ","h","C");
        Row("ばびぶべぼ","b","b'");Row("ぱぴぷぺぽ","p","p'");
        Row("まみむめも","m","m'");Row("や ゆ よ","j");Row("ゃ ゅ ょ","j");
        Row("らりるれろ","4","4'");Row("わゐ ゑを","w");
        map["つ"]="ts M";map["づ"]="dz M";map["ふ"]="p\\ M";map["を"]="o";
        map["ゔ"]="b M";map["ん"]="N\\";map["ゎ"]="w a";map["っ"]="Sil";
        foreach(char c in "きぎしじちぢにひびぴみり"){
            string first=map[c.ToString()].Split(' ')[0];
            foreach(var (suffix,vowel) in new[]{('ゃ','a'),('ゅ','M'),('ょ','o'),('ぇ','e')})
                map[$"{c}{suffix}"]=first+" "+vowel;
        }
        foreach(var (kana,consonant) in new[]{('ふ',"p\\"),('う',"w"),('つ',"ts"),('ゔ',"b")})
            for(int i=0;i<5;i++)map[$"{kana}{"ぁぃぅぇぉ"[i]}"]=(i==1&&kana=='ふ'?"p\\'":consonant)+" "+"aiMeo"[i];
        map["てぃ"]="t' i";map["でぃ"]="d' i";map["とぅ"]="t M";map["どぅ"]="d M";
        map["てゅ"]="t' M";map["でゅ"]="d' M";map["いぇ"]="j e";
        return map;
    }
    internal static string? Sound(string lyric,string previous="")
    {
        var kana=Kana.Hiragana(lyric.Trim());
        if(kana is "ー" or "-")return previous is "a" or "i" or "M" or "e" or "o"?previous:null;
        return sounds.GetValueOrDefault(kana);
    }
}
