using Microsoft.Win32;
using System.Windows.Automation;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed partial class AiPanel
{
    readonly List<AiAttachment> files=[];
    readonly StackPanel fileRows=new();
    readonly CheckBox asVideo=Choice("YouTube を動画で送る"),remember=Choice("キーを暗号化して保存");
    readonly CheckBox compatible=Choice("MP4 互換モード（音声＋静止画）");
    readonly TextBlock route=Label("",11,Muted);
    Button attach=null!,mediaSettings=null!;
    ScrollViewer fileList=null!;
    CancellationTokenSource? reading;
    string[] videoLinks=[];

    static CheckBox Choice(string label)=>new(){Content=label,IsChecked=true,FontSize=12,FontFamily=Face,
        Foreground=B(Ink),VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
    void KeyOptions(StackPanel panel,PasswordBox field,Func<string> getUrl,TextBox? address=null,CheckBox? keep=null)
    {
        var save=keep??remember;
        save.ToolTip="Windows の現在のユーザー用に、接続先 URL ごとに暗号化して保存します。オフにしても以前の保存分は残ります。";
        var row=panel.Put(new DockPanel{Margin=new(0,3,0,0)});
        var remove=row.Put(Btn("保存分を削除",()=>{},null,99,24,Edge),Dock.Right);
        row.Put(save);
        var description=panel.Put(Note(""));description.Margin=new(0,2,0,1);
        Uri? Target(){
            try{return AiEndpoint.ParseUrl(getUrl());}catch(ArgumentException){return null;}
        }
        void Refresh(){
            bool stored=Target() is {} uri&&AiKey.Exists(uri);
            remove.IsEnabled=stored;
            using var value=field.SecurePassword;
            description.Text=save.IsChecked!=true?"今回のみ使用。以前の保存分は残ります。":
                !stored?"この Windows ユーザー用に保存します。":
                value.Length==0?"保存済み　空欄のまま接続できます。":"次の接続で保存済みのキーを更新します。";
            description.Foreground=B(stored?Accent:Muted);
        }
        remove.Click+=(_,_)=>{
            if(Target() is not {} uri)return;
            if(MessageBox.Show(Window.GetWindow(field),"この接続先の保存済み API キーを削除しますか？\n\n"+uri.AbsoluteUri,
                "保存したキーの削除",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{AiKey.Delete(uri);field.Clear();Refresh();}
            catch(Exception){description.Text="削除できません。保管場所を確認してください。";description.Foreground=B(Hot);}
        };
        field.PasswordChanged+=(_,_)=>Refresh();field.IsVisibleChanged+=(_,_)=>Refresh();
        save.Click+=(_,_)=>Refresh();
        if(address!=null)address.TextChanged+=(_,_)=>Refresh();
        Refresh();
    }
    void BuildAttachments()
    {
        var area=composer.Put(new StackPanel(),Dock.Top);
        fileList=area.Put(new ScrollViewer{Content=fileRows,MaxHeight=84,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed});
        compatible.IsChecked=false;
        compatible.ToolTip="オンなら MP4 本体をアップロードせず、20 分以内の動画から音声と時刻付きの静止画を取り出します。";
        compatible.Click+=(_,_)=>UpdateSend();
        area.Put(compatible);
        var row=area.Put(new DockPanel());
        mediaSettings=row.Put(Btn("動画用の設定",ConfigureMedia,"Google Gemini を動画・音声の解析に使用",100,24,Edge),Dock.Right);
        row.Put(asVideo);asVideo.Click+=(_,_)=>UpdateSend();
        area.Put(route);route.TextWrapping=TextWrapping.Wrap;
        AllowDrop=true;
        PreviewDragOver+=(_,e)=>{
            if(!useApi||!e.Data.GetDataPresent(DataFormats.FileDrop,false))return;
            e.Handled=true;e.Effects=attach.IsEnabled?DragDropEffects.Copy:DragDropEffects.None;
        };
        PreviewDrop+=async (_,e)=>{
            if(!useApi||e.Data.GetData(DataFormats.FileDrop,false) is not string[] paths)return;
            e.Handled=true;if(attach.IsEnabled)await Attach(paths);
        };
    }
    void ScanVideos()
    {
        try{videoLinks=YouTubeInput.Extract(prompt.Text);}
        catch(System.Text.RegularExpressions.RegexMatchTimeoutException){videoLinks=[];}
        asVideo.ToolTip=videoLinks.Length==0?null:
            "オンで公開動画を Gemini に渡します。オフで URL だけを送ります。\n"+string.Join('\n',videoLinks);
    }
    void UpdateAttachments(bool busy)
    {
        attach.IsEnabled=studio.Chat!=null&&!busy;
        bool movies=files.Any(f=>f.Kind=="video"&&studio.Chat?.DirectOpenAi(f)==true);
        compatible.Visibility=movies?Visibility.Visible:Visibility.Collapsed;
        compatible.IsEnabled=!busy;
        if(!movies)compatible.IsChecked=false;
        bool convert=movies&&compatible.IsChecked==true;
        asVideo.Visibility=videoLinks.Length>0?Visibility.Visible:Visibility.Collapsed;
        asVideo.IsEnabled=fileList.IsEnabled=!busy;
        asVideo.Content=$"動画として送信（{videoLinks.Length}）";
        bool youtube=videoLinks.Length>0&&asVideo.IsChecked==true;
        bool relay=studio.Chat?.NeedsMedia(files,youtube)==true;
        bool setup=studio.Chat?.MediaConfigured==true;
        mediaSettings.Visibility=relay||setup?Visibility.Visible:Visibility.Collapsed;
        mediaSettings.IsEnabled=!busy;
        mediaSettings.Content=setup?"Gemini 設定":"Gemini を設定";
        string target=youtube?files.Any(f=>studio.Chat?.ViaGemini(f)==true)?"YouTube と対象の添付":"YouTube":"対象の添付";
        route.Text=reading!=null?"添付を読み込み中…":
            relay?setup?$"{target}を Gemini で解析し、結果を接続先に送ります。":$"{target}の解析には Gemini の設定が必要です。":
            youtube?"公開動画を Google Gemini に送ります。":
            videoLinks.Length>0?"リンクを文字列として送ります。":
            files.Count>0?$"添付 {files.Count} 件　{files.Sum(f=>f.Size)/1e6:0.##} MB　今回の指示のみ":"";
        if(reading==null&&files.Count>0&&(relay||videoLinks.Length>0))route.Text=$"添付 {files.Count} 件　"+route.Text;
        if(movies)route.Text+=convert?"　MP4 本体は送りません。20 分まで。":"　動画入力を拒否された場合は互換モードで一度再送します。";
        if(studio.Chat is {} current){
            bool google=current.UsesUploads(files),openAi=files.Any(f=>(!convert||f.Kind!="video")&&current.OpenAiUpload(f));
            if(google||openAi){
                string where=google&&openAi?"Google（48 時間）と OpenAI（1 時間）":google?"Google（48 時間）":"OpenAI（1 時間）";
                route.Text+=$"　{where}に一時保存し、処理後に削除を要求します。";
            }
        }
        route.Visibility=route.Text==""?Visibility.Collapsed:Visibility.Visible;
    }
    void RenderFiles()
    {
        fileRows.Children.Clear();
        foreach(var file in files){
            var row=fileRows.Put(new DockPanel{Height=27,Background=B(Field),Margin=new(0,0,0,2)});
            var remove=row.Put(Btn("×",()=>{files.Remove(file);file.Dispose();RenderFiles();UpdateSend();},"添付を外す　"+file.Name,28,25,Edge),Dock.Right);
            AutomationProperties.SetName(remove,"添付を外す　"+file.Name);
            string via=studio.Chat?.ViaGemini(file)==true?"Gemini　":studio.Chat?.DirectOpenAi(file)==true?"OpenAI　":"";
            row.Put(Label(via+(file.Size>=1_000_000?$"{file.Size/1e6:0.##} MB":$"{Math.Ceiling(file.Size/1e3)} KB"),11,Muted),Dock.Right,5);
            var label=row.Put(Label(file.Name,12,Ink),margin:6);
            label.TextTrimming=TextTrimming.CharacterEllipsis;
            label.ToolTip=file.Name+(Path.GetExtension(file.Name).ToLowerInvariant() is ".mid" or ".midi" or ".otoroom"?"（音符情報を送信）":"");
        }
        fileList.Visibility=files.Count==0?Visibility.Collapsed:Visibility.Visible;
    }
    async void BrowseAttachments()
    {
        var session=studio.Chat;
        var picker=new OpenFileDialog{Title="AI に送るファイルを選ぶ",Multiselect=true,Filter=AiAttachment.Filter,DereferenceLinks=false};
        if(picker.ShowDialog(Window.GetWindow(this))==true&&studio.Chat==session)await Attach(picker.FileNames);
    }
    internal async Task Attach(string[] paths)
    {
        if(studio.Chat is not {} chat||reading!=null||chat.Running)return;
        using var current=reading=new CancellationTokenSource();
        var token=current.Token;
        UpdateSend();error.Visibility=Visibility.Collapsed;
        List<AiAttachment> added=[];
        try{
            long size=files.Sum(f=>f.Bytes.LongLength);
            await Task.Run(async ()=>{
                foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                    token.ThrowIfCancellationRequested();
                    var item=await AiAttachment.Read(path,token,chat.StreamMedia);
                    added.Add(item);
                    size+=item.Bytes.Length;
                    if(size>AiAttachment.MaxBytes)throw new AiApiException("添付の合計は 50 MB までです。");
                    if(chat.ContainsKey(item.Name)||item.Text!=null&&chat.ContainsKey(item.Text))
                        throw new AiApiException("API キーが含まれるファイルは添付できません。");
                }
            },token);
            if(token.IsCancellationRequested||studio.Chat!=chat)return;
            foreach(var item in added){
                if(!files.Any(f=>f.Same(item)))files.Add(item);
            }
            RenderFiles();showLog=true;ArrangePanes();prompt.Focus();
        }catch(Exception e){
            if(studio.Chat==chat){
                error.Text=e is AiApiException?e.Message:AiAccess.Error(e);error.Visibility=Visibility.Visible;
            }
        }finally{
            foreach(var item in added)if(!files.Any(f=>ReferenceEquals(f,item)))item.Dispose();
            if(reading==current){reading=null;UpdateSend();}
        }
    }
    void ClearFiles()
    {
        foreach(var item in files)item.Dispose();
        files.Clear();RenderFiles();
    }
    void DiscardAttachments()
    {
        reading?.Cancel();reading=null;ClearFiles();
        asVideo.IsChecked=true;videoLinks=[];
    }
    internal void Progress(int count,string service)
    {
        status.Text=$"●  {service}　通信 {count} 回目";
        status.ToolTip="処理を終了するには「中止」を押します。";
    }
    void ConfigureMedia()
    {
        if(studio.Chat is not {} session||session.Gemini||session.Running)return;
        var body=new StackPanel{Margin=new(18,14,18,15)};
        var dialog=new Window{Title="動画・音声の解析",Owner=Window.GetWindow(this),Icon=Logo(),FontFamily=Face,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=B(Bg),Foreground=B(Ink),Width=443,
            ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,ShowInTaskbar=false,Content=body};
        body.Put(Label("Google Gemini を併用",16,Ink,true)).Margin=new(0,0,0,8);
        body.Put(Note("今回の接続中、公開 YouTube 動画と、接続先で直接扱えない動画・音声を Google に送ります。解析結果を元の AI に渡します。両サービスで料金がかかる場合があります。",Ink));
        body.Put(Note("Google に渡すのは対象の動画 ID と対象の添付データ・ファイル名です。曲の情報や指示文、元の API キーは渡しません。大きな添付は Google に一時保存し、処理後に削除を要求します。")).Margin=new(0,5,0,9);
        var modelName=Input("動画解析モデル",AiEndpoint.GeminiModel);
        var secret=new PasswordBox{Height=28,MaxLength=2048,VerticalContentAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(secret,"Gemini API キー");
        FieldRow(body,"モデル",modelName);FieldRow(body,"API キー",secret);
        var keep=Choice("キーを暗号化して保存");
        KeyOptions(body,secret,()=>AiEndpoint.GeminiUrl,keep:keep);
        var hint=body.Put(Note("",Hot));
        var buttons=body.Put(Row());buttons.HorizontalAlignment=HorizontalAlignment.Right;buttons.Margin=new(0,9,0,0);
        if(session.MediaConfigured)buttons.Put(Btn("併用を解除",()=>{
            if(studio.Chat==session)Try(()=>session.ConfigureMedia(null));
            dialog.Close();
        },null,86,27,Edge),margin:4);
        buttons.Put(Btn("キャンセル",dialog.Close,null,84,27,Edge),margin:5).IsCancel=true;
        buttons.Put(Primary("併用する",()=>{
            if(studio.Chat!=session){dialog.Close();return;}
            try{
                session.ConfigureMedia(new(AiEndpoint.GeminiUrl,modelName.Text,secret,keep.IsChecked==true));
                dialog.DialogResult=true;
            }catch(Exception e){hint.Text=e is AiApiException?e.Message:AiAccess.Error(e);}
        },95));
        dialog.ShowDialog();secret.Clear();UpdateSend();
    }
}
