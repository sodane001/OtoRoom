using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace OtoRoom;

// Keep only a DPAPI blob between requests. Bind it to the same normalized
// endpoint (including port and path) that the HTTP client actually uses.
internal sealed class AiKey
{
    static string Root=>Path.Combine(Studio.SettingsFolder,"Credentials");
    static byte[] Scope(Uri url)=>SHA256.HashData(Encoding.UTF8.GetBytes("OtoRoom/API/v1\n"+url.AbsoluteUri));
    internal static string Location(Uri url)=>Path.Combine(Root,"api-"+Convert.ToHexString(Scope(url))+".dpapi");
    readonly byte[] encrypted,scope;

    AiKey(Uri url,byte[] blob){scope=Scope(url);encrypted=blob;}
    static AiKey Protect(Uri url,byte[] plain)
    {
        try{
            if(plain.Length is 0 or >2048||plain.Any(c=>c<'!'||c>'~'))throw Invalid();
            return new(url,ProtectedData.Protect(plain,Scope(url),DataProtectionScope.CurrentUser));
        }catch(CryptographicException){throw new AiApiException("Windows でキーを保護できません。接続を中止しました。");}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    static ArgumentException Invalid()=>new("有効な API キーを入力してください。");
    internal static AiKey Create(Uri url,string value)=>Protect(url,Encoding.UTF8.GetBytes(value.Trim()));
    internal static AiKey FromBox(Uri url,PasswordBox input,bool remember)
    {
        using var password=input.SecurePassword;
        if(password.Length==0&&remember&&Exists(url))return Load(url);
        if(password.Length is 0 or >2048)throw Invalid();
        var ptr=Marshal.SecureStringToGlobalAllocUnicode(password);
        try{
            int start=0,end=password.Length;
            char Get(int i)=>(char)Marshal.ReadInt16(ptr,i*2);
            while(start<end&&char.IsWhiteSpace(Get(start)))start++;
            while(end>start&&char.IsWhiteSpace(Get(end-1)))end--;
            for(int i=start;i<end;i++)if(Get(i) is <'!' or >'~')throw Invalid();
            byte[] bytes=new byte[end-start];
            for(int i=start;i<end;i++)bytes[i-start]=(byte)Get(i);
            return Protect(url,bytes);
        }finally{Marshal.ZeroFreeGlobalAllocUnicode(ptr);}
    }
    internal static bool Exists(Uri url)=>File.Exists(Location(url));
    static void CheckPath(Uri url)
    {
        if(Directory.Exists(Root)&&File.GetAttributes(Root).HasFlag(FileAttributes.ReparsePoint)||
            Exists(url)&&File.GetAttributes(Location(url)).HasFlag(FileAttributes.ReparsePoint))
            throw new AiApiException("キーの保管場所にリンクは使えません。");
    }
    internal void Save(Uri url)
    {
        if(!Scope(url).SequenceEqual(scope))throw new AiApiException("接続先が一致しません。");
        Directory.CreateDirectory(Root);CheckPath(url);
        Music.Atomic(Location(url),tmp=>File.WriteAllBytes(tmp,encrypted));
    }
    internal static void Delete(Uri url)
    {
        CheckPath(url);
        if(Exists(url))File.Delete(Location(url));
    }
    internal static AiKey Load(Uri url)
    {
        CheckPath(url);
        using var file=File.OpenRead(Location(url));
        if(file.Length is <1 or >16384)throw Unavailable();
        var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);
        var result=new AiKey(url,bytes);
        result.Use(_=>true);
        return result;
    }
    static AiApiException Unavailable()=>new("保存したキーを復号できません。Windows のユーザーを確認するか、キーを再入力してください。");
    T Use<T>(Func<byte[],T> action)
    {
        byte[] bytes;
        try{bytes=ProtectedData.Unprotect(encrypted,scope,DataProtectionScope.CurrentUser);}
        catch(CryptographicException){throw Unavailable();}
        try{
            if(bytes.Length is 0 or >2048||bytes.Any(c=>c<'!'||c>'~'))throw Unavailable();
            return action(bytes);
        }finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    internal bool Contains(string text)=>Use(plain=>{
        if(text.Length<plain.Length||plain.Length<8&&text.Length!=plain.Length)return false;
        Span<char> chars=stackalloc char[plain.Length];
        try{
            Encoding.ASCII.GetChars(plain,chars);
            return text.AsSpan().Contains(chars,StringComparison.Ordinal);
        }finally{CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(chars));}
    });
    internal bool InData(byte[] bytes)=>Use(plain=>plain.Length>=8&&bytes.AsSpan().IndexOf(plain)>=0);
    // HTTP headers require strings. Never retain these in the session or logs.
    internal string Header()=>Use(plain=>Encoding.ASCII.GetString(plain));
    internal string Redact(string text)=>Contains(text)?text.Replace(Header(),"[非表示]",StringComparison.Ordinal):text;
}
