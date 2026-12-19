using Microsoft.Win32;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed class PresetShelf:DockPanel
{
    readonly Studio s;
    readonly Button[] modes;
    readonly Button save;
    readonly TextBlock target,hint;
    readonly CheckBox include,resize;
    readonly TextBox search;
    readonly StackPanel list=new();
    readonly ScrollViewer scroll;
    internal PresetKind Kind {get;private set;}
    PresetEntry[] presets=[];
    static readonly string[] titles=["シンセ音色","エフェクトチェーン","マスタリング"];
    const string Filter="OtoRoom プリセット|*.otopreset";
    internal PresetShelf(Studio studio)
    {
        s=studio;Background=B(Bg);
        var top=this.Put(new DockPanel{Background=B(Header),Height=28},Dock.Top);
        top.Put(UI.Icon("\uE72C",Refresh,"保存一覧を再読込",29,13),Dock.Right);
        top.Put(Btn("ファイルから読込",Import,".otopreset をこの PC に登録",118,23,Edge),Dock.Right,3);
        target=top.Put(Label("",12,Muted,true),margin:8);
        var tabs=this.Put(new UniformGrid{Columns=3,Height=32,Margin=new(4,2,4,1)},Dock.Top);
        modes=titles.Select((name,i)=>tabs.Put(Btn(name,()=>Select((PresetKind)i),name,double.NaN,26,Edge),margin:2)).ToArray();
        var actions=Toolbar(this);
        save=actions.Put(Primary("＋ 今の設定を保存",Save,137,"この PC に名前を付けて保存"),margin:2);
        include=actions.Put(Check("中間点も保存",true),margin:6);
        resize=actions.Put(Check("長さに合わせて読込",true,tip:"保存時の中間点を、選択中のアイテムの長さに合わせます。"),margin:5);
        var row=this.Put(new DockPanel{Height=27,Margin=new(6,0,6,5)},Dock.Top);
        row.Put(Label("検索",12,Muted),margin:4);
        row.Put(UI.Icon("\uE894",()=>search!.Clear(),"検索をクリア",24,12),Dock.Right);
        search=row.Put(new TextBox{VerticalContentAlignment=VerticalAlignment.Center,Padding=new(5,0,5,0),ToolTip="名前、音色、エフェクト名で検索"});
        search.TextChanged+=(_,_)=>Rebuild();
        hint=this.Put(Note(""),Dock.Bottom);
        scroll=this.Put(Scroll(list));
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Refresh();};
    }
    internal void Sync()
    {
        if(!IsVisible)return;
        bool can=Kind switch{PresetKind.Synth=>s.CanDesign,PresetKind.Chain=>s.Chain.Count>0,_=>true};
        save.IsEnabled=can;
        target.Text=Kind==PresetKind.Master?"マスター出力":s.Current.Name+"  /  "+s.FxTarget;
        target.Foreground=B(Kind==PresetKind.Master?Accent:s.Current.Tint);
        target.ToolTip=target.Text;
        hint.Text=!can?Kind==PresetKind.Chain?"アイテムにエフェクトを追加すると並びと設定をまとめて保存できます。":
            "シンセ音色を選ぶと、作った設定を保存できます。歌声や音声の選択時は新規アイテムに読み込みます。":
            "この PC の全プロジェクトで共通です。　「⋯」から名前変更、ファイルに書き出し、削除ができます。";
        hint.ToolTip=PresetFiles.Root;
        include.Visibility=resize.Visibility=Kind==PresetKind.Master?Visibility.Collapsed:Visibility.Visible;
    }
    void Guard(Action work)
    {
        try{work();}
        catch(Exception ex)when(ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {s.Status("プリセット　｜　"+ex.Message);}
    }
    internal void Select(PresetKind kind)
    {
        Kind=kind;search.Clear();Refresh();
    }
    internal void Refresh()
    {
        Guard(()=>presets=PresetFiles.List().OrderByDescending(p=>p.Modified).ToArray());
        for(int i=0;i<modes.Length;i++)Mark(modes[i],i==(int)Kind);
        Sync();Rebuild();
    }
    internal void Save()=>Guard(()=>{
        if(!save.IsEnabled)return;
        string title=Kind==PresetKind.Master?"マスター":Kind==PresetKind.Chain?"マイチェーン":s.ItemLabel;
        title+=" "+(presets.Count(p=>p.Kind==Kind)+1);
        string? name=s.Prompt(titles[(int)Kind]+"を保存",title[..Math.Min(title.Length,80)],80)?.Trim();
        if(string.IsNullOrWhiteSpace(name))return;
        var prior=Array.Find(presets,p=>p.Kind==Kind&&StringComparer.OrdinalIgnoreCase.Equals(p.Name,name));
        if(prior!=null&&MessageBox.Show(s,"「"+name+"」を上書きしますか？","マイプリセット",MessageBoxButton.OKCancel,
            MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        PresetFiles.Save(s.CapturePreset(Kind,name,include.IsChecked==true),prior?.Id);
        search.Clear();Refresh();s.Status("「"+name+"」をこの PC に保存しました。ほかのプロジェクトでも使えます。");
    });
    void Rebuild()
    {
        if(scroll==null)return;
        list.Children.Clear();
        var query=search.Text.Trim();
        var found=presets.Where(p=>p.Kind==Kind&&(p.Name+" "+p.Description).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(found.Length==0){
            var panel=list.Put(new StackPanel{Margin=new(10,10,10,3)});
            panel.Put(Label(query.Length>0?"一致する項目はありません":"保存した"+titles[(int)Kind]+"がありません",13,Ink,true));
            panel.Put(Note(query.Length>0?"短い単語でもう一度検索してください。":Kind switch{
                PresetKind.Chain=>"エフェクトを追加し、パネルでかかり方を調整してから「今の設定を保存」を押します。従来のセットはエフェクトの「チェーン」メニューから呼び出せます。",
                PresetKind.Synth=>"シンセサイザーで波形やフィルターを調整し、ここで名前を付けて保存します。ノートとエフェクトはそのままで音色を変更できます。",
                _=>"マスタリングウィンドウで全体の響きや音量を調整してから、ここで保存します。"
            }));
            return;
        }
        foreach(var item in found){
            var row=list.Put(new DockPanel{Height=58,Margin=new(6,0,6,3),Background=B("#2D3034")});
            var more=row.Put(UI.Drop("⋯",()=>MenuOf(("名前を変更…","",()=>Rename(item)),("ファイルに書き出し…","",()=>Export(item)),
                ("この PC から削除…","",()=>Delete(item)))),Dock.Right,2);
            more.Width=27;more.Padding=new(0);more.Height=25;
            void Recall(bool extra)=>Guard(()=>s.RecallPreset(PresetFiles.Load(item.Id),extra,resize.IsChecked==true));
            if(Kind!=PresetKind.Master)row.Put(Btn(Kind==PresetKind.Chain?"＋ 追加":"＋ 新規",()=>Recall(true),
                Kind==PresetKind.Chain?"今のチェーンの後に追加":"この音色でアイテムを追加",64,25,Edge),Dock.Right,2);
            row.Put(Btn(Kind==PresetKind.Chain?"置換":"適用",()=>Recall(false),"選択中の設定を置き換え。Ctrl+Z で元に戻せます。",55,25,"#315651"),Dock.Right,2);
            var body=row.Put(new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(10,0,5,0)});
            body.Put(Label((item.Moves?"◆  ":"")+item.Name,13,Ink,true)).ToolTip=item.Name;
            body.Put(Label(item.Description,11.5,Muted)).ToolTip=item.Description;
        }
        scroll.ScrollToTop();
    }
    void Import()=>Guard(()=>{
        var dlg=new OpenFileDialog{Title="プリセットをこの PC に登録",Filter=Filter,Multiselect=true};
        if(dlg.ShowDialog(s)!=true)return;
        var loaded=dlg.FileNames.Select(PresetFiles.Read).ToArray();
        foreach(var p in loaded)PresetFiles.Save(p);
        Select(loaded[^1].Kind);s.Status($"{loaded.Length} 件のプリセットを登録しました。");
    });
    void Export(PresetEntry item)=>Guard(()=>{
        var dlg=new SaveFileDialog{Title="プリセットを書き出す",Filter=Filter,DefaultExt=PresetFiles.Suffix,FileName=AudioExportPlan.SafeName(item.Name)};
        if(dlg.ShowDialog(s)!=true)return;
        PresetFiles.Write(dlg.FileName,PresetFiles.Load(item.Id));s.Status("プリセットを書き出しました　"+dlg.FileName);
    });
    void Rename(PresetEntry entry)=>Guard(()=>{
        var value=s.Prompt("プリセット名の変更",entry.Name,80)?.Trim();if(string.IsNullOrWhiteSpace(value))return;
        PresetFiles.Save(PresetFiles.Load(entry.Id) with{Name=value},entry.Id);Refresh();
    });
    void Delete(PresetEntry entry)=>Guard(()=>{
        if(MessageBox.Show(s,"「"+entry.Name+"」をこの PC の保存一覧から削除しますか？\n適用済みの曲には影響しません。","マイプリセット",
            MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        PresetFiles.Remove(entry.Id);Refresh();
    });
}
