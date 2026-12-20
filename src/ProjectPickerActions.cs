using Microsoft.Win32;
namespace OtoRoom;

internal sealed partial class ProjectPicker
{
    readonly TextBlock listTitle=Label("",16,Ink,true);
    Button trashButton=null!,sortButton=null!;
    bool inTrash;
    int ordering;
    static readonly string[] SortNames=["最近順","名前順","場所順"];
    void BuildOrganizer(DockPanel heading)
    {
        trashButton=heading.Put(Btn("",()=>ShowTrash(!inTrash),"OtoRoom のごみ箱を表示 / プロジェクト一覧へ戻る",83,26,Edge),Dock.Right,3);
        trashButton.FontSize=12;trashButton.Focusable=true;
        sortButton=heading.Put(UI.Drop("最近順 ▾",SortMenu,"一覧を並べ替えます。固定した曲は先頭に残ります。"),Dock.Right);
        sortButton.Width=69;sortButton.FontSize=11.5;sortButton.Height=26;sortButton.Padding=new(0);
        heading.Put(listTitle);
        heading.Put(counter,margin:8);
        heading.SizeChanged+=(_,_)=>counter.Visibility=heading.ActualWidth<382?Visibility.Collapsed:Visibility.Visible;
    }
    ContextMenu SortMenu()=>MenuOf(SortNames.Select<string,(string,string,Action?)>((name,i)=>
        (name,ordering==i?"✓":"",()=>{ordering=i;sortButton.Content=name+" ▾";ShowRows();})).ToArray());
    IEnumerable<(ProjectEntry Item,RemovedProject? Deleted)> OrderedProjects()
    {
        if(inTrash)return index.Trash.OrderByDescending(t=>t.Removed).Select(t=>(t.Entry,(RemovedProject?)t));
        var items=index.Projects.OrderByDescending(p=>p.Pinned);
        var ordered=ordering switch{
            1=>items.ThenBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase),
            2=>items.ThenBy(p=>p.FullPath,StringComparer.CurrentCultureIgnoreCase),
            _=>items.ThenByDescending(p=>p.Opened)
        };
        return ordered.Select(p=>(p,(RemovedProject?)null));
    }
    internal void ShowTrash(bool show)
    {
        inTrash=show;selected=-1;search.Clear();RefreshList();scroll.ScrollToTop();
        Info(show?"元の場所に復元できます。ごみ箱のデータは元と同じドライブに残り、自動では消えません。":"「整理」から固定・名前変更・移動・削除ができます。");
    }
    bool Editing(ProjectEntry row)=>Owner is Studio studio&&string.Equals(row.FullPath,studio.ProjectFile,StringComparison.OrdinalIgnoreCase);
    internal ContextMenu OrganizerMenu(int i)
    {
        var (p,_,exists,removed)=shown[i];
        if(removed!=null)return MenuOf(("元の場所に戻す…","Enter",exists?()=>RestoreProject(removed):null),
            ("ごみ箱の保存場所を開く","",Directory.Exists(removed.Container)?()=>Studio.Explore(removed.Container,this):null),
            ("見つからない記録を外す","",exists?null:()=>Manage(()=>ProjectIndex.Forget(removed),"記録を一覧から外しました。")));
        bool available=exists&&!Editing(p);
        return MenuOf(("開く","Enter",exists?OpenSelection:null),
            (p.Pinned?"固定を解除":"先頭に固定","",()=>Manage(()=>ProjectIndex.Pin(p,!p.Pinned),p.Pinned?"固定を解除しました。":"先頭に固定しました。")),
            ("フォルダーを表示","",Directory.Exists(p.Folder)?()=>Studio.Explore(p.Folder,this):null),
            ("名前を変更…","F2",available?()=>RenameProject(p):null),
            ("作業フォルダーを移動…","",available&&p.Id!=Guid.Empty?()=>MoveProject(p):null),
            ("場所を指定し直す…","",()=>BrowseFile(p)),("-","",null),
            ("一覧から外す","",()=>Manage(()=>ProjectIndex.Remove(p),"一覧から外しました。曲とフォルダーはそのまま残ります。")),
            (Editing(p)?"編集中のため削除できません":"ごみ箱に移動（削除）…","Delete",available?()=>DeleteProject(p):null));
    }
    void Manage(Action operation,string success)
    {
        try{
            operation();index=ProjectIndex.Read();ShowRows();UpdatePath();Info(success);
        }catch(Exception ex){Info(ex.Message,true);}
    }
    bool ConfirmOperation(string title,string text,MessageBoxImage icon=MessageBoxImage.Question)=>
        MessageBox.Show(this,text,title,MessageBoxButton.YesNo,icon,MessageBoxResult.No)==MessageBoxResult.Yes;
    void DeleteProject(ProjectEntry p)
    {
        if(Editing(p)){Info("編集中の曲です。ほかの曲に切り替えてから削除してください。",true);return;}
        try{
            bool folder=ProjectIndex.WholeProject(p);
            var target=folder?p.Folder:p.FullPath;
            var scope=folder?"作業フォルダー全体が対象です。素材・音源・書き出し・設定・バックアップも一緒に移動します。":
                "対象は選択した .otoroom ファイルだけです。フォルダーとほかのファイルは残します。";
            if(!ConfirmOperation("プロジェクトの削除",$"「{p.Name}」を OtoRoom のごみ箱に移動しますか？\n\n{target}\n\n{scope}\n一覧の「ごみ箱」から元に戻せます。",MessageBoxImage.Warning))return;
            Manage(()=>ProjectIndex.Discard(p,folder),"ごみ箱に移動しました。右上の「ごみ箱」から元に戻せます。");
        }catch(Exception ex){Info(ex.Message,true);}
    }
    void RestoreProject(RemovedProject removed)
    {
        if(!ConfirmOperation("プロジェクトの復元","「"+removed.Entry.Name+"」を元の場所に戻しますか？\n\n"+removed.Entry.FullPath))return;
        Manage(()=>{
            ProjectIndex.Restore(removed);inTrash=false;selected=-1;search.Clear();
        },"プロジェクトを元に戻しました。");
        int i=shown.FindIndex(r=>r.Item.FullPath==removed.Entry.FullPath);
        if(i>=0)Select(i);
    }
    void MoveProject(ProjectEntry p)
    {
        try{
            if(!ProjectIndex.WholeProject(p)){
                Info("曲と同名の専用作業フォルダーだけ移動できます。ほかの曲やファイルがある場合は「名前を付けて保存」をお使いください。",true);return;
            }
            var dialog=new OpenFolderDialog{Title="移動先の親フォルダーを選択",InitialDirectory=Directory.GetParent(p.Folder)!.FullName};
            if(dialog.ShowDialog(this)!=true)return;
            var dest=Path.Combine(dialog.FolderName,Path.GetFileName(p.Folder));
            if(!ConfirmOperation("作業フォルダーの移動","素材・音源・書き出し・設定・バックアップを含むフォルダー全体を移動しますか？\n\n移動元　"+p.Folder+"\n移動先　"+dest))return;
            Manage(()=>ProjectIndex.MoveFolder(p,dialog.FolderName),"作業フォルダーを移動しました。　"+dest);
        }catch(Exception ex){Info(ex.Message,true);}
    }
    void RenameProject(ProjectEntry p)
    {
        if(Editing(p)){Info("編集中の曲です。ほかの曲に切り替えてから変更してください。",true);return;}
        try{
            bool folder=ProjectIndex.WholeProject(p);
            var body=new StackPanel{Margin=new(20,16,20,16)};
            var dialog=new Window{Owner=this,Title="プロジェクト名を変更",WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Icon=Logo(),ShowInTaskbar=false,Background=B(Bg),Foreground=B(Ink),FontFamily=Face,Width=470,
                ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,Content=body};
            body.Put(Label("新しい曲名",14,Ink,true));
            var input=body.Put(new TextBox{Text=Path.GetFileNameWithoutExtension(p.FileName),Height=32,MaxLength=100,Margin=new(0,8,0,6)});
            body.Put(ToolsUI.Note(folder?"曲ファイルと同名の作業フォルダーを一緒に変更します。":"曲ファイルだけ変更します。フォルダーの名前は変わりません。",Ink));
            body.Put(ToolsUI.Note(p.FullPath));
            var actions=body.Put(Row());actions.HorizontalAlignment=HorizontalAlignment.Right;actions.Margin=new(0,11,0,0);
            var cancel=actions.Put(Btn("キャンセル",dialog.Close,null,93,28,Edge),margin:6);cancel.IsCancel=true;cancel.Focusable=true;
            var ok=actions.Put(ToolsUI.Primary("変更",()=>dialog.DialogResult=true));ok.IsDefault=true;ok.Focusable=true;
            dialog.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};
            if(dialog.ShowDialog()!=true)return;
            Manage(()=>ProjectIndex.Rename(p,input.Text,folder),"曲名を変更しました。　"+input.Text);
        }catch(Exception ex){Info(ex.Message,true);}
    }
}
