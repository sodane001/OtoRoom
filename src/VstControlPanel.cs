using System.Globalization;
using System.Text;
namespace OtoRoom;

public partial class Studio
{
    void AddControlPage(Effect fx,VstSession host,VstControl[] matches,int start)
    {
        const int pageSize=48;
        foreach(var control in matches.Skip(start).Take(pageSize)){
            var part=vstRows.Put(new StackPanel{Margin=new(0,1,0,1),Background=B("#303235")});
            var row=part.Put(new DockPanel{Height=24});
            bool toggle=control.Steps==1;
            void Activate(){
                if(toggle)CommitControl(fx,host,control,control.Value>=.5?0:1);
                else EditControl(fx,host,control);
            }
            string caption=toggle?(control.Value>=.5?"☑  ":"☐  ")+control.Caption:control.Caption;
            var number=row.Put(Btn(caption,Activate,control.Caption+"　｜　"+(toggle?"クリックで切り替え":"クリックで数値入力")+"　・　右クリックで初期値",99,21,Field),Dock.Right,3);
            if(toggle&&control.Value>=.5)number.Foreground=B(Accent);
            number.FontSize=11.6;number.MouseRightButtonDown+=(_,e)=>{e.Handled=true;CommitControl(fx,host,control,control.Default);};
            row.Put(Label(control.Title,12.5,Ink,true),margin:7).ToolTip=control.Title;
            if(toggle){row.Height=29;continue;}
            var slider=part.Put(new Fader(0,control.Maximum,control.Index(control.Value),Accent){Height=20,Margin=new(5,0,5,2)});
            slider.Begin=()=>editingVst=true;
            slider.Changed=v=>{
                try{
                    double x=v/(double)control.Maximum;
                    number.Content=control.CaptionFor(x,host.Set(control.Id,x));
                }catch(Exception e){Status(e.Message);}
            };
            slider.Done=()=>{
                editingVst=false;
                if(host.Healthy)CommitControl(fx,host,control,slider.Value/(double)control.Maximum);
            };
            slider.MouseRightButtonDown+=(_,e)=>{e.Handled=true;CommitControl(fx,host,control,control.Default);};
            slider.ToolTip=control.Title+"　｜　右クリックで初期値";
        }
        int after=start+pageSize;
        if(after<matches.Length){
            Button more=null!;
            more=vstRows.Put(Btn("さらに表示　（残り "+(matches.Length-after)+" 件）",()=>{
                vstRows.Children.Remove(more);AddControlPage(fx,host,matches,after);
            },null,double.NaN,28,Edge));
        }
    }
    public void CommitControl(Effect fx,VstSession host,VstControl control,double value)
    {
        if(!ReferenceEquals(Audio.Plugins.Get(fx),host))return;
        try{
            host.Set(control.Id,value);host.Refresh();RecordVst(fx,false);
            RefreshVstPanel();Status(fx.Info.Name+"　｜　"+control.Title+"　"+host.Controls.FirstOrDefault(c=>c.Id==control.Id)?.Caption);
        }catch(Exception e){Status("VST を調整できません。"+e.Message);}
    }
    // Use real plug-in units only if converting to text and back works. Some plug-ins
    // provide descriptive strings or implement only one direction of the conversion.
    ParameterText? PluginUnits(VstSession host,VstControl control)
    {
        if(control.Steps!=0)return null;
        string Clean(string text)
        {
            string t=text.Normalize(NormalizationForm.FormKC).Trim().Replace('−','-');
            if(control.Unit!=""&&t.EndsWith(control.Unit,StringComparison.OrdinalIgnoreCase))
                t=t[..^control.Unit.Length].Trim();
            return t;
        }
        bool Numeric(string text,out double x)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out x)&&double.IsFinite(x);
        string Read(int number)=>Clean(host.FormatValue(control.Id,number/(double)control.Maximum));
        string low=Read(0),high=Read(control.Maximum);
        if(!Numeric(low,out double a)||!Numeric(high,out double b)||a==b||
            !Numeric(Clean(control.Display),out _)||host.ParseValue(control.Id,Clean(control.Display)) is not double current||
            Math.Abs(control.Value-current)>.005||host.ParseValue(control.Id,high) is not double end||end<.995||
            host.ParseValue(control.Id,low) is not double start||start>.005)return null;
        string Format(int value){
            try{return Read(value);}catch(Exception e){Status(e.Message);return "—";}
        }
        int? Parse(string value)
        {
            var text=Clean(value);
            if(!Numeric(text,out double x)||x<Math.Min(a,b)||x>Math.Max(a,b))return null;
            try{
                if(host.ParseValue(control.Id,text) is double v)return control.Index(v);
            }catch(Exception e){Status(e.Message);}
            return null;
        }
        return new(Format,Parse,control.Unit,low+" 〜 "+high+" "+control.Unit);
    }
    void EditControl(Effect fx,VstSession host,VstControl control)
    {
        int ticks=control.Maximum;
        var knob=control.Steps>0&&control.Steps<=1000000?new Knob(control.Title,0,ticks,control.Index(control.Default)):
            new Knob(control.Title,0,10000,control.Index(control.Default)," %",.01);
        editingVst=true;
        try{
            var text=fx.External?.Format=="VST3"?PluginUnits(host,control):null;
            var edit=new ParameterPanel(knob,control.Index(control.Value),v=>{
                try{host.Set(control.Id,v/(double)ticks);}catch(Exception ex){Status(ex.Message);}
            },control.Caption+"　｜　"+(text!=null?"プラグインに表示される値を入力します。":
                control.Steps>0?"段階番号を指定します。":"最小値を 0 %、最大値を 100 % とした割合です。"),text);
            var dlg=Dialog("VST　｜　"+fx.Info.Name,edit,399);
            var ok=(Button)((StackPanel)((StackPanel)dlg.Content).Children[1]).Children[1];
            edit.ValidityChanged+=valid=>ok.IsEnabled=valid;
            if(dlg.ShowDialog()==true&&edit.InputOk)CommitControl(fx,host,control,edit.Value/(double)ticks);
            else host.Set(control.Id,control.Value);
        }
        catch(Exception ex){Status(ex.Message);}
        finally{editingVst=false;}
    }
    void RecordVst(Effect fx,bool group)
    {
        if(fx.External is not {} patch)return;
        if(Audio.Plugins.Get(fx) is {} editor&&Linked(fx,editor)){
            if(!SyncVocaloid(fx,editor,patch.SyncPaused||VocaloidInUse?VocaloidDirection.Capture:VocaloidDirection.Auto,true))
                throw new IOException(editor.Link.Issue);
            return;
        }
        byte[] old=patch.State;
        if(!Audio.Plugins.Capture(fx))return;
        long now=Environment.TickCount64;
        if(!group||lastRecordedFx!=fx||now-lastRecorded>750||revision==saved)
        {
            byte[] updated=patch.State;patch.State=old;Checkpoint();patch.State=updated;
        }
        lastRecorded=now;lastRecordedFx=group?fx:null;
        VocaloidStateChanged(fx);
        UpdateTitle();
    }
    internal bool FlushVst()
    {
        if(editingVst)return false;
        foreach(var (fx,host) in Audio.Plugins.Sessions){
            // A separate sequencer window can have unsignalled edits even after its
            // plug-in view is closed. Always ask for its current state on Save.
            if(!host.Healthy||(!Vocaloid7.IsEditor(fx)&&!Audio.Plugins.Pending(fx)&&!host.EditorOpen))continue;
            try{RecordVst(fx,true);}
            catch(Exception ex){
                Status(fx.Info.Name+" の状態を取得できません。"+ex.Message);
                if(Vocaloid7.IsEditor(fx))return false;
            }
        }
        return true;
    }
    const string CaptureIssue="VOCALOID7 の最新の歌声データを取得できませんでした。専用画面でもプロジェクトを保存し、処理が完了してからもう一度お試しください。";
    bool CaptureForSave()
    {
        if(FlushVst())return true;
        if(!testing)MessageBox.Show(this,CaptureIssue,"OtoRoom　｜　保存を中止しました",MessageBoxButton.OK,MessageBoxImage.Warning);
        return false;
    }
    void WatchVst()
    {
        long now=Environment.TickCount64;
        if(now<nextCheck||editingVst||loading!=null)return;
        warned.RemoveWhere(fx=>Audio.Plugins.Get(fx)==null);
        if(Audio.Plugins.Sessions.Count==0)return;
        nextCheck=now+200;
        bool redraw=false;
        foreach(var (fx,host) in Audio.Plugins.Sessions){
            if(!host.Healthy){
                if(warned.Add(fx)){Status(fx.Info.Name+" が停止しました。バイパスして再生します。");redraw=true;}
                continue;
            }
            if(!Audio.Plugins.Pending(fx))continue;
            if(Linked(fx,host)){
                if(!host.Link.Pending&&host.Link.Issue=="")host.Link.Due=0;
                continue;
            }
            try{
                RecordVst(fx,true);
                if(focusedVst==fx&&Workspace.IsCurrent("vst")){host.Refresh();RefreshVstPanel();}
            }catch(Exception e){Status("VST　"+e.Message);}
        }
        if(redraw){EffectRack();Inspector();UpdateVocaloidRoll();}
    }
}
