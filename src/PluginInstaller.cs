using Microsoft.Win32;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;
namespace OtoRoom;

// Multiple projects may be open in different processes. A shared generation
// counter lets every editor observe changes independently, even while a modal
// dialog or an export is active. The message never contains a file path.
internal sealed class PluginChanges:IDisposable
{
    readonly MemoryMappedFile mapping;
    readonly MemoryMappedViewAccessor view;
    long seen;
    static string Name=>@"Local\OtoRoom.Plugins.v1."+Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.GetFullPath(Studio.SettingsFolder).ToUpperInvariant())));
    PluginChanges(MemoryMappedFile file)
    {
        mapping=file;
        view=file.CreateViewAccessor(0,sizeof(long));
        seen=view.ReadInt64(0);
    }
    static PluginChanges? Open(bool create)
    {
        MemoryMappedFile? file=null;
        try{
            file=create?MemoryMappedFile.CreateOrOpen(Name,sizeof(long)):MemoryMappedFile.OpenExisting(Name);
            return new(file);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){
            file?.Dispose();return null;
        }
    }
    internal static PluginChanges? Listen()=>Open(true);
    // Call under the store's writer lock, once the verified bytes are on disk.
    internal static bool Notify(bool show)
    {
        using var channel=Open(false);
        if(channel==null)return false;
        channel.view.Write(0,((channel.seen&~1L)+2)|(show?1L:0L));return true;
    }
    internal bool? Read()
    {
        long value=view.ReadInt64(0);
        if(value==seen)return null;
        seen=value;return (value&1)!=0;
    }
    public void Dispose(){view.Dispose();mapping.Dispose();}
}

internal static class PluginInstaller
{
    internal const string Filter="OtoRoom 専用プラグイン|*.otoroomp";
    internal const string Guide="OtoRoom-Plugin-Guide.pdf";
    internal static string Samples=>Path.Combine(AppContext.BaseDirectory,"plugins");
    internal static string Example=>Path.Combine(Samples,"GlassGarden.otoroomp");
    internal static RoomPlugin? Confirm(Window owner,string path)=>Confirm(owner,path,out _);
    internal static RoomPlugin? Confirm(Window? owner,string path,out bool notified)
    {
        notified=false;
        MessageBoxResult Show(string text,string title,MessageBoxButton buttons,MessageBoxImage icon,MessageBoxResult focus)=>
            owner==null?MessageBox.Show(text,title,buttons,icon,focus):MessageBox.Show(owner,text,title,buttons,icon,focus);
        try{
            var file=PluginStore.Read(path);var pack=file.Package;
            var previous=PluginStore.Find(pack.Id);
            var action=previous==null?"登録":"更新";
            string info=$"「{pack.Name}」を{action}しますか？\n\n{pack.Id}   v{pack.Version}"+
                (pack.Author==""?"":"　/　"+pack.Author)+"\n"+pack.Summary+
                (pack.Description==""?"":"\n"+pack.Description)+
                (previous==null?"":$"\n\n同じ ID の「{previous.Package.Name}」v{previous.Package.Version} を置き換えます。"+
                    (previous.Enabled?"":"無効の設定は維持します。"))+
                "\n\n"+Path.GetFullPath(path)+"\n内容の確認できるファイルを選んでください。曲の設定は変更しません。";
            if(Show(info,"OtoRoom　｜　専用プラグインの"+action,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return null;
            notified=PluginStore.Install(file,previous,owner==null);
            return pack;
        }catch(Exception ex){
            Show("登録できませんでした。\n"+ex.Message,"OtoRoom　｜　専用プラグイン",MessageBoxButton.OK,MessageBoxImage.Warning,MessageBoxResult.OK);
            return null;
        }
    }
    internal static int Check(string path)
    {
        // A WinExe without an attached console defaults to the system ANSI
        // code page. Keep redirected diagnostics lossless on every locale.
        static void Report(string message,bool error=false)
        {
            if(error?Console.IsErrorRedirected:Console.IsOutputRedirected){
                using var output=new StreamWriter(error?Console.OpenStandardError():Console.OpenStandardOutput(),new UTF8Encoding(false));
                output.WriteLine(message);
            }else (error?Console.Error:Console.Out).WriteLine(message);
        }
        try{
            var pack=PluginStore.Read(path).Package;
            Report($"OK  {pack.Id}  {pack.Version}  {pack.Summary}");return 0;
        }catch(Exception ex){Report(ex.Message,true);return 1;}
    }
}

public partial class Studio
{
    internal PluginList RoomPlugins {get;private set;}
    internal PluginCenter PluginPanel {get;private set;}=null!;
    PluginPane[] pluginPanes=[];
    readonly PluginChanges? pluginSignal;
    bool? pluginRefresh;
    void BuildPluginTools()
    {
        PluginPanel=new(this);
        Workspace.AddTool("plugins","専用プラグイン","\uE74C",PluginPanel);
        SetPluginPanes(true);
    }
    void SetPluginPanes(bool initial)
    {
        pluginPanes=RoomPlugins.Active.SelectMany(p=>p.Windows.Select(w=>new PluginPane(this,p,w))).ToArray();
        Workspace.SetPluginTools(pluginPanes,initial);
        PluginPanel.RenderList();
    }
    void PollPlugins()
    {
        if(pluginSignal?.Read() is bool show)pluginRefresh=show||pluginRefresh==true;
        if(pluginRefresh is bool activate&&IsEnabled&&loading==null&&rendering==null&&!VstBusy&&
            Recorder?.Active!=true&&Mouse.Captured==null)ReloadPlugins(activate);
        foreach(var pane in pluginPanes)if(pane.IsVisible)pane.Update();
    }
    internal void ReloadPlugins(bool show=false)
    {
        pluginSignal?.Read();pluginRefresh=null;
        if(Audio.PreviewSound>=Sounds.Length)Audio.StopPreview();
        RoomPlugins=PluginStore.Load();
        SoundBrowser.ReloadPlugins();FxBrowser.ReloadPlugins();
        SoundBrowser.Refresh(true);FxBrowser.Refresh(true);
        SetPluginPanes(false);
        if(show)Workspace.Activate("plugins");
        Status($"専用プラグイン　｜　有効 {RoomPlugins.Active.Count()} / 登録 {RoomPlugins.Installed.Length} 件"+
            (RoomPlugins.Warnings.Length>0?"　・　読み込めないファイルがあります。専用プラグインの一覧を確認してください。":""));
    }
    internal void BrowsePlugin()
    {
        var dialog=new OpenFileDialog{Title="専用プラグインを読み込む",Filter=PluginInstaller.Filter};
        if(dialog.ShowDialog(this)==true)ImportPlugin(dialog.FileName);
    }
    internal void ImportPlugin(string path)
    {
        if(PluginInstaller.Confirm(this,path) is not {} pack)return;
        ReloadPlugins(true);PluginPanel.Reveal(pack.Id);
        Status($"「{pack.Name}」を登録しました。　{pack.Summary}");
    }
    internal void ChangePlugin(InstalledPlugin selected,bool remove)
    {
        if(remove&&MessageBox.Show(this,"「"+selected.Package.Name+"」の登録を削除しますか？\n\nOtoRoom の保管用コピーだけを削除します。元の配布ファイルと曲に保存済みの音色・エフェクトは残ります。",
            "専用プラグイン",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{PluginStore.Change(selected,remove);ReloadPlugins();if(!remove)PluginPanel.Reveal(selected.Package.Id);}
        catch(Exception e){Error(e);}
    }
    internal void OpenPluginGuide()
    {
        try{
            string file=Path.Combine(AppContext.BaseDirectory,"output","pdf",PluginInstaller.Guide);
            if(!File.Exists(file))throw new FileNotFoundException("プラグイン開発ガイドが見つかりません。　"+file);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){UseShellExecute=true})?.Dispose();
        }catch(Exception ex){Error(ex);}
    }
    internal void PluginAction(string package,string type,string target)
    {
        if(loading!=null||rendering!=null||VstBusy||Recorder?.Active==true){Status("現在の処理が完了してからお試しください。");return;}
        if(type=="command"){if(target=="playPause")PlayPause();else if(target=="stop")Stop();return;}
        if(type=="tool"){Workspace.Activate(target);return;}
        var browser=type=="effect"?FxBrowser:SoundBrowser;
        var item=browser.Extensions.FirstOrDefault(r=>r.Package==package&&r.Extension?.Id==target);
        if(item==null){Status("プラグインの登録内容を確認してください。");return;}
        if(type=="effect"){InsertEffect(item.Index);return;}
        if(type=="preview"){PreviewPhrase(item.Index);return;}
        ApplySound(item.Index,type=="newInstrument");
    }
}
