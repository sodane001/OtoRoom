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
    internal static string[] SingingWords(string value,VoiceBank? bank,int pitch,ISet<int>? breaks=null)
    {
        string text=value.Trim();
        if(text.Length==0)return [];
        if(text.Length<=128&&bank?.Resolve(text,pitch)!=null)return [text];
        var words=new List<string>();
        // Brackets preserve a multi-character alias (for example [a か]).
        // Otherwise Japanese words are split by mora, including after spaces.
        foreach(Match m in Regex.Matches(text,@"\[([^\[\]\r\n]+)\]|([,、|。！？!?\r\n]+)|[^\s,、|。！？!?\[\]]+")){
            if(m.Groups[2].Success){if(words.Count>0)breaks?.Add(words.Count-1);continue;}
            string word=m.Groups[1].Success?m.Groups[1].Value.Trim():m.Value;
            if(word.Length==0)continue;
            bool kana=word.All(c=>c is >= 'ぁ' and <= 'ゖ' or >= 'ァ' and <= 'ヺ' or 'ー');
            if(m.Groups[1].Success||!kana||bank?.Resolve(word,pitch)!=null)words.Add(word);
            else words.AddRange(Split(word));
        }
        return words.ToArray();
    }
    public static string ReadText(string path)
    {
        if(new FileInfo(path).Length>32*1024*1024)throw new InvalidDataException("設定ファイルが大きすぎます。");
        try{return File.ReadAllText(path,new UTF8Encoding(false,true));}
        catch(DecoderFallbackException){return File.ReadAllText(path,Japanese);}
    }
    public static Encoding Japanese {get;}=CodePagesEncodingProvider.Instance.GetEncoding(932)!;
}

public sealed record VoiceRef(string Id,string Name,string Folder)
{
    public string Digest {get;init;}="";
    public int Waves {get;init;}
    public int AliasCount {get;init;}
    public bool Preferred {get;init;}
    [System.Text.Json.Serialization.JsonIgnore] public bool Stored=>Digest is {Length:64};
}
public sealed record VoiceAlias(string Alias,string File,double Offset,double Fixed,double Cutoff,double Pre,double Overlap)
{
    // Only a matched prefix.map entry tells us where a pitch prefix ends.
    // Keep the complete alias for display and the actual body for transitions.
    internal string? MappedBody {get;init;}
    internal bool AlternateVowel {get;init;}
}
public sealed class VoiceBank
{
    public VoiceRef Ref {get;private set;}
    internal VoiceBank Identify(VoiceRef voice){Ref=voice;return this;}
    readonly Dictionary<string,List<VoiceAlias>> aliases=new(StringComparer.Ordinal);
    readonly Dictionary<int,(string head,string tail)> mapping=[];
    public int Count=>aliases.Count;
    public IEnumerable<string> Aliases=>aliases.Keys;
    VoiceBank(VoiceRef source){Ref=source;}
    internal void Relocate(string folder)
    {
        string before=Ref.Folder+Path.DirectorySeparatorChar;
        foreach(var group in aliases.Values)for(int i=0;i<group.Count;i++){
            var take=group[i];
            if(!take.File.StartsWith(before,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("原音の保存先が不正です。");
            group[i]=take with{File=Path.Combine(folder,take.File[before.Length..])};
        }
        Ref=Ref with{Folder=folder};
    }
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
    public static VoiceBank Open(string folder,CancellationToken cancel=default,string? sourceName=null)
    {
        string dir=Path.GetFullPath(File.Exists(folder)?Path.GetDirectoryName(Path.GetFullPath(folder))!:folder);
        dir=Path.TrimEndingDirectorySeparator(dir);
        if(!Directory.Exists(dir)||Directory.GetParent(dir)==null)throw new InvalidDataException("歌声音源のフォルダーを選択してください。");
        var info=Path.Combine(dir,"character.txt");
        string name=sourceName??Path.GetFileName(dir);
        if(File.Exists(info))foreach(var line in Kana.ReadText(info).Split('\n')){
            var kv=line.Split('=',2,StringSplitOptions.TrimEntries);
            if(kv.Length==2&&kv[0].Equals("name",StringComparison.OrdinalIgnoreCase)&&kv[1].Length>0){name=kv[1];break;}
        }
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name+"|"+(sourceName??Path.GetFileName(dir)))))[..24];
        var bank=new VoiceBank(new(id,name[..Math.Min(name.Length,80)],dir));
        var map=Path.Combine(dir,"prefix.map");
        int mapLines=0;
        if(File.Exists(map))foreach(var line in Kana.ReadText(map).Split('\n')){
            if(++mapLines>4096)throw new InvalidDataException("prefix.map の行数が多すぎます。");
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
        int waves=0;
        foreach(string file in Directory.EnumerateFiles(dir,"*.wav",options).Take(50000)){
            waves++;
            cancel.ThrowIfCancellationRequested();
            var key=Path.GetFileNameWithoutExtension(file);
            if(!bank.aliases.ContainsKey(key))bank.Add(new(key,file,0,55,0,38,8));
        }
        if(bank.Count==0)throw new InvalidDataException("音源が見つかりません。展開済みの oto.ini と WAV があるフォルダーを選択してください。");
        return bank.Identify(bank.Ref with{Waves=waves,AliasCount=bank.Count});
    }
    public VoiceAlias? Resolve(string lyric,int pitch,string previous="-")
    {
        var (prefix,suffix)=mapping.GetValueOrDefault(pitch,("",""));
        string raw=lyric.Trim(),kana=Kana.Hiragana(raw);
        if(kana=="ー"||kana=="-")kana=previous switch{"i"=>"い","u"=>"う","e"=>"え","o"=>"お","n"=>"ん",_=>"あ"};
        string full=kana switch{
            "ぁ"=>"あ","ぃ"=>"い","ぅ"=>"う","ぇ"=>"え","ぉ"=>"お","ゃ"=>"や","ゅ"=>"ゆ","ょ"=>"よ","ゎ"=>"わ",
            "を"=>"お","ぢ"=>"じ","づ"=>"ず","ゔ"=>"ぶ",_=>kana
        };
        VoiceAlias? Lookup(string key)
        {
            if((prefix.Length>0||suffix.Length>0)&&aliases.TryGetValue(prefix+key+suffix,out var mapped))
                return prefix.Length>0?mapped[0] with{MappedBody=key}:mapped[0];
            return aliases.TryGetValue(key,out var plain)?plain[0]:null;
        }
        foreach(string body in new[]{raw,kana,full}.Distinct()){
            foreach(var key in new[]{previous+" "+body,body,"- "+body,"_"+body})
                if(Lookup(key) is {} resolved)return resolved;
        }
        // An unnumbered breath can use a numbered recording. Explicit
        // choices such as 息3 must never silently change to a different take.
        if(kana is "息" or "息継ぎ" or "ぶれす" or "breath" or "br"){
            foreach(var name in new[]{"息","息1","_息1","息2","息3","ブレス","ブレス1","breath","br","BR"})
                if(Lookup(name) is {} breath)return breath;
        }
        // If the bank only has VCV takes, permit a vowel other than the exact predecessor.
        foreach(string body in new[]{kana,full}.Distinct())
        foreach(string vowel in new[]{"a","i","u","e","o","n"}){
            var key=vowel+" "+body;
            if(Lookup(key) is {} fallback)return fallback with{AlternateVowel=true};
        }
        return null;
    }
}

public static class VoiceLibrary
{
    // Legacy songs may still reference the retired voice. It is never offered
    // to new projects or chosen as a fallback for a missing recording.
    public const string Demo="otoroom.demo";
    public static readonly VoiceRef Unassigned=new("otoroom.unassigned","音源未指定","");
    public const string DemoName="そよかぜ（内蔵デモ）";
    static string Config=>Path.Combine(Studio.SettingsFolder,"singers.json");
    static readonly object gate=new();
    static readonly Dictionary<string,VoiceBank> loaded=[];
    static List<VoiceRef>? entries;
    static List<VoiceRef> ReadCatalog()
    {
        if(!File.Exists(Config))return [];
        var voices=JsonSerializer.Deserialize<List<VoiceRef>>(File.ReadAllText(Config))??throw new InvalidDataException("音源一覧が壊れています。");
        var result=new List<VoiceRef>();
        foreach(var voice in voices.Where(r=>r!=null&&!string.IsNullOrEmpty(r.Name)&&!string.IsNullOrEmpty(r.Id)&&r.Id!=Demo&&!string.IsNullOrEmpty(r.Folder)).DistinctBy(r=>r.Id)){
            if(!voice.Stored){result.Add(voice);continue;}
            // Resolve saved copies inside this profile, even after a backup is restored.
            string leaf=Path.GetFileName(voice.Folder);
            if(!voice.Digest.All(char.IsAsciiHexDigit)||!leaf.StartsWith(voice.Digest,StringComparison.Ordinal)||
                leaf.Length!=64&&(leaf.Length!=97||leaf[64]!='-'||!leaf[65..].All(char.IsAsciiHexDigit)))
                throw new InvalidDataException("保存済み音源のフォルダー名が不正です。");
            result.Add(voice with{Folder=Path.GetFullPath(Path.Combine(VoiceStorage.Root,leaf))});
        }
        return result;
    }
    static List<VoiceRef> List()
    {
        if(entries!=null)return entries;
        try{return entries=ReadCatalog();}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException){return [];}
    }
    public static VoiceRef[] All {get{lock(gate)return List().ToArray();}}
    public static VoiceRef Default=>All.FirstOrDefault(v=>v.Preferred)??All.FirstOrDefault()??Unassigned;
    internal static void Reload(){lock(gate){entries=null;loaded.Clear();}}
    // Re-read under an exclusive lock so imports in another instance are preserved.
    // Never replace a damaged catalogue with an empty one or publish a failed save.
    static void Update(Action<List<VoiceRef>> change,bool persist,Action? publish=null)
    {
        if(persist)Directory.CreateDirectory(Studio.SettingsFolder);
        using var lease=persist?new FileStream(Config+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose):null;
        var next=persist?ReadCatalog():new List<VoiceRef>(List());
        change(next);
        if(persist)Atomic(Config,p=>{
            File.WriteAllText(p,JsonSerializer.Serialize(next));
            publish?.Invoke();
        });
        entries=next;
        foreach(var id in loaded.Keys.ToArray()){
            var bank=loaded[id];
            if(next.FirstOrDefault(v=>v.Id==id&&v.Folder==bank.Ref.Folder) is {} updated)
                bank.Identify(updated with{Waves=bank.Ref.Waves,AliasCount=bank.Count});
            else loaded.Remove(id);
        }
    }
    public static void Prefer(string id,bool persist=true)
    {
        lock(gate)Update(list=>{
            if(id!=Demo&&!list.Any(v=>v.Id==id))throw new InvalidDataException("音源が見つかりません。");
            for(int i=0;i<list.Count;i++)list[i]=list[i] with{Preferred=list[i].Id==id};
        },persist);
    }
    public static void Register(VoiceBank bank,bool persist)
    {
        lock(gate){
            Update(list=>{list.RemoveAll(r=>r.Id==bank.Ref.Id);list.Add(bank.Ref);},persist);
            loaded[bank.Ref.Id]=bank;
        }
    }
    internal static void SaveCopy(VoiceBank bank,string digest,string? source,bool prefer,Action publish)
    {
        lock(gate){
            Update(list=>{
                var prior=list.Find(v=>v.Digest==digest)??list.Find(v=>!v.Stored&&v.Id==bank.Ref.Id&&
                    (string.Equals(v.Folder,source,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(v.Folder)));
                string name=prior?.Name??bank.Ref.Name,id=prior?.Id??bank.Ref.Id;
                if(prior==null){
                    if(list.Any(v=>v.Id==id))id=digest[..24];
                    if(list.Any(v=>v.Id==id))throw new InvalidDataException("同じ ID の音源がすでにあります。");
                    for(int i=2;list.Any(v=>v.Name==name);i++)name=bank.Ref.Name+" ("+i+")";
                }
                int index=prior==null?-1:list.IndexOf(prior);
                if(prefer)for(int i=0;i<list.Count;i++)list[i]=list[i] with{Preferred=false};
                var saved=bank.Ref with{Id=id,Name=name,Digest=digest,Preferred=prefer||prior?.Preferred==true};
                if(index>=0)list[index]=saved;else list.Add(saved);
                bank.Identify(saved);
            },true,publish);
            loaded[bank.Ref.Id]=bank;
        }
    }
    public static VoiceBank? Get(string id)
    {
        if(id==Demo)return null;
        lock(gate){
            if(loaded.TryGetValue(id,out var b))return b;
            if(List().FirstOrDefault(r=>r.Id==id) is not {} found)return null;
            try{
                var bank=VoiceBank.Open(found.Folder);
                return loaded[id]=bank.Identify(found with{Waves=bank.Ref.Waves,AliasCount=bank.Count});
            }
            catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return null;}
        }
    }
}
