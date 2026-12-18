using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace OtoRoom;

public static class Kana
{
    static readonly string[] rows=["あぁかがさざただなはばぱまゃやらわゎゕ","いぃきぎしじちぢにひびぴみりゐ","うぅくぐすずつづぬふぶぷむゅゆるゔ","えぇけげせぜてでねへべぺめれゑゖ","おぉこごそぞとどのほぼぽもょよろを"];
    public static string Hiragana(string text)=>new(text.Normalize(NormalizationForm.FormKC)
        .Select(c=>c is >= 'ァ' and <= 'ヶ'?(char)(c-0x60):c).ToArray());
    public static string Vowel(string lyric)
    {
        foreach(char c in Hiragana(lyric).Reverse()){
            if(c=='ん'||c is 'n' or 'N')return "n";
            for(int i=0;i<5;i++)if(rows[i].Contains(c)||"aiueo"[i]==char.ToLowerInvariant(c))return "aiueo"[i].ToString();
        }
        return "-";
    }
    public static string[] Split(string text)
    {
        text=text.Trim();
        if(text.Length==0)return [];
        if(text.Any(char.IsWhiteSpace)||text.IndexOfAny([',','、','|'])>=0)
            return text.Split([' ','　','\n','\r','\t',',','、','|'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var parts=new List<string>();
        foreach(Match m in Regex.Matches(text,@"[A-Za-z0-9_#-]+|[^\s][ぁぃぅぇぉゃゅょゎァィゥェォャュョヮ]?"))
            parts.Add(m.Value);
        return parts.ToArray();
    }
    public static string ReadText(string path)
    {
        if(new FileInfo(path).Length>32*1024*1024)throw new InvalidDataException("設定ファイルが大きすぎます。");
        try{return File.ReadAllText(path,new UTF8Encoding(false,true));}
        catch(DecoderFallbackException){return File.ReadAllText(path,Japanese);}
    }
    public static Encoding Japanese {get;}=CodePagesEncodingProvider.Instance.GetEncoding(932)!;
}

public sealed record VoiceRef(string Id,string Name,string Folder);
public sealed record VoiceAlias(string Alias,string File,double Offset,double Fixed,double Cutoff,double Pre,double Overlap);
public sealed class VoiceBank
{
    public VoiceRef Ref {get;}
    readonly Dictionary<string,List<VoiceAlias>> aliases=new(StringComparer.Ordinal);
    readonly Dictionary<int,(string head,string tail)> mapping=[];
    public int Count=>aliases.Count;
    public IEnumerable<string> Aliases=>aliases.Keys;
    VoiceBank(VoiceRef source){Ref=source;}
    static double Num(string[] p,int n)=>p.Length>n&&double.TryParse(p[n],NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?Math.Clamp(v,-60000,60000):0;
    void Add(VoiceAlias entry)
    {
        string key=entry.Alias.Trim();
        if(key.Length is 0 or >128)return;
        if(!aliases.TryGetValue(key,out var list))aliases[key]=list=[];
        if(list.Count<16)list.Add(entry);
    }
    static readonly EnumerationOptions options=new(){
        RecurseSubdirectories=true,MaxRecursionDepth=8,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System,
        MatchCasing=MatchCasing.CaseInsensitive
    };
    static bool ValidWave(string root,string file)
    {
        if(!file.StartsWith(root,StringComparison.OrdinalIgnoreCase)||!file.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))return false;
        if(!File.Exists(file))return false;
        for(string? p=file;p!=null&&p.Length>=root.Length;p=Path.GetDirectoryName(p))
            if(File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))return false;
        return true;
    }
    public static VoiceBank Open(string folder,CancellationToken cancel=default)
    {
        string dir=Path.GetFullPath(File.Exists(folder)?Path.GetDirectoryName(Path.GetFullPath(folder))!:folder);
        dir=Path.TrimEndingDirectorySeparator(dir);
        if(!Directory.Exists(dir)||Directory.GetParent(dir)==null)throw new InvalidDataException("歌声音源のフォルダーを選択してください。");
        var info=Path.Combine(dir,"character.txt");
        string name=Path.GetFileName(dir);
        if(File.Exists(info))foreach(var line in Kana.ReadText(info).Split('\n')){
            var kv=line.Split('=',2,StringSplitOptions.TrimEntries);
            if(kv.Length==2&&kv[0].Equals("name",StringComparison.OrdinalIgnoreCase)&&kv[1].Length>0){name=kv[1];break;}
        }
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name+"|"+Path.GetFileName(dir))))[..24];
        var bank=new VoiceBank(new(id,name[..Math.Min(name.Length,80)],dir));
        var map=Path.Combine(dir,"prefix.map");
        if(File.Exists(map))foreach(var line in Kana.ReadText(map).Split('\n')){
            var p=line.TrimEnd('\r').Split('\t');
            if(p.Length<2)continue;
            for(int pitch=0;pitch<128;pitch++){
                if(!KeyName(pitch).Replace('♯','#').Equals(p[0].Trim(),StringComparison.OrdinalIgnoreCase))continue;
                bank.mapping[pitch]=(p[1],p.Length>2?p[2]:"");break;
            }
        }
        int count=0;
        foreach(string oto in Directory.EnumerateFiles(dir,"oto.ini",options).Take(1024))
        {
            cancel.ThrowIfCancellationRequested();
            foreach(string line in Kana.ReadText(oto).Split('\n',StringSplitOptions.TrimEntries)){
                if(++count>250000)throw new InvalidDataException("音源の設定が多すぎます。");
                int eq=line.IndexOf('=');
                if(eq<1||line[0] is ';' or '#')continue;
                string wav=line[..eq].Trim().Trim('"');
                if(wav.Length==0||Path.IsPathRooted(wav)||wav.Contains(':')||wav.IndexOfAny(Path.GetInvalidPathChars())>=0)continue;
                string file=Path.GetFullPath(wav,Path.GetDirectoryName(oto)!);
                if(!ValidWave(dir+Path.DirectorySeparatorChar,file))continue;
                var p=line[(eq+1)..].Split(',');
                string alias=p[0].Trim();
                if(alias.Length==0)alias=Path.GetFileNameWithoutExtension(file);
                bank.Add(new(alias,file,Num(p,1),Num(p,2),Num(p,3),Num(p,4),Num(p,5)));
            }
        }
        // Many CV libraries also include bare .wav files without explicit aliases.
        foreach(string file in Directory.EnumerateFiles(dir,"*.wav",options).Take(50000)){
            cancel.ThrowIfCancellationRequested();
            var key=Path.GetFileNameWithoutExtension(file);
            if(!bank.aliases.ContainsKey(key))bank.Add(new(key,file,0,55,0,38,8));
        }
        if(bank.Count==0)throw new InvalidDataException("音源が見つかりません。展開済みの oto.ini と WAV があるフォルダーを選択してください。");
        return bank;
    }
    public VoiceAlias? Resolve(string lyric,int pitch,string previous="-")
    {
        var (prefix,suffix)=mapping.GetValueOrDefault(pitch,("",""));
        string raw=lyric.Trim(),kana=Kana.Hiragana(raw);
        if(kana=="ー"||kana=="-")kana=previous switch{"i"=>"い","u"=>"う","e"=>"え","o"=>"お","n"=>"ん",_=>"あ"};
        foreach(string body in new[]{raw,kana}.Distinct()){
            foreach(var key in new[]{previous+" "+body,body,"- "+body,"_"+body})
                if(aliases.TryGetValue(prefix+key+suffix,out var list)||aliases.TryGetValue(key,out list))return list[0];
        }
        // If the bank only has VCV takes, permit a vowel other than the exact predecessor.
        foreach(string vowel in new[]{"a","i","u","e","o","n"}){
            var key=vowel+" "+kana;
            if(aliases.TryGetValue(prefix+key+suffix,out var group)||aliases.TryGetValue(key,out group))return group[0];
        }
        return null;
    }
}

public static class VoiceLibrary
{
    public const string Demo="otoroom.demo";
    public const string DemoName="そよかぜ（内蔵デモ）";
    static string Config=>Path.Combine(Studio.SettingsFolder,"singers.json");
    static readonly object gate=new();
    static readonly Dictionary<string,VoiceBank> loaded=[];
    static List<VoiceRef>? entries;
    static List<VoiceRef> List()
    {
        if(entries!=null)return entries;
        try {if(File.Exists(Config))entries=JsonSerializer.Deserialize<List<VoiceRef>>(File.ReadAllText(Config))?.Where(r=>r!=null&&r.Name!=null&&r.Id!=null&&r.Folder!=null).ToList();}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){}
        return entries??=[];
    }
    public static VoiceRef[] All {get{lock(gate)return [new(Demo,DemoName,""),..List()];}}
    public static void Register(VoiceBank bank,bool persist)
    {
        lock(gate){
            var list=List();list.RemoveAll(r=>r.Id==bank.Ref.Id);list.Add(bank.Ref);loaded[bank.Ref.Id]=bank;
            if(persist){
                Directory.CreateDirectory(Studio.SettingsFolder);
                Atomic(Config,p=>File.WriteAllText(p,JsonSerializer.Serialize(list)));
            }
        }
    }
    public static VoiceBank? Get(string id)
    {
        if(id==Demo)return null;
        lock(gate){
            if(loaded.TryGetValue(id,out var b))return b;
            if(List().FirstOrDefault(r=>r.Id==id) is not {} found)return null;
            try{return loaded[id]=VoiceBank.Open(found.Folder);}
            catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){return null;}
        }
    }
}
