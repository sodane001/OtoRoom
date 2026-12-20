using System.Globalization;

namespace OtoRoom;

public sealed record ParameterText(Func<int,string> Format,Func<string,int?> Parse,string Unit,string Range);
public sealed class ParameterPanel:StackPanel
{
    readonly Knob spec;
    readonly ParameterText? custom;
    int? setting;
    readonly TextBox input;
    readonly TextBlock notice;
    readonly Action<int> preview;
    public int Value {get;private set;}
    public bool InputOk {get;private set;}
    public event Action<bool>? ValidityChanged;
    public ParameterPanel(Knob knob,int value,Action<int> previewValue,string? help,ParameterText? text=null)
    {
        custom=text;spec=knob;Value=value;preview=previewValue;
        this.Put(Label(spec.Name,16,Ink,true));
        if(!string.IsNullOrEmpty(help))
        {
            var desc=this.Put(Label(help,12.5,Muted));
            desc.TextWrapping=TextWrapping.Wrap;desc.Margin=new(0,6,0,0);
        }
        var row=this.Put(new DockPanel{Height=45,Margin=new(0,12,0,4)});
        var less=row.Put(Btn("−",()=>Step(-1),"1 段階下げる",43,38,Edge));
        var more=row.Put(Btn("＋",()=>Step(1),"1 段階上げる",43,38,Edge),Dock.Right);
        less.FontSize=20;more.FontSize=20;
        input=row.Put(new TextBox{FontFamily=Mono,FontSize=21,TextAlignment=TextAlignment.Center,MaxLength=custom==null?10:32,Height=38},margin:5);
        var actions=this.Put(new UniformGrid{Columns=4,Rows=1,Margin=new(0,1,0,7)});
        actions.Put(Btn("最小",()=>Set(spec.Low),null,double.NaN,27,Edge),margin:1);
        actions.Put(Btn("初期値",()=>Set(spec.Initial),null,double.NaN,27,Edge),margin:1);
        actions.Put(Btn("元の値",()=>Set(value),null,double.NaN,27,Edge),margin:1);
        actions.Put(Btn("最大",()=>Set(spec.High),null,double.NaN,27,Edge),margin:1);
        notice=this.Put(Label("",12,Muted));
        notice.TextWrapping=TextWrapping.Wrap;
        this.Put(Label("↑ ↓ またはホイールで微調整　・　Shift で 10 段階",11,Muted)).Margin=new(0,5,0,0);
        input.TextChanged+=(_,_)=>Parse();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key is Key.Up or Key.Down){Step(e.Key==Key.Up?1:-1);e.Handled=true;}
        };
        PreviewMouseWheel+=(_,e)=>{Step(Math.Sign(e.Delta));e.Handled=true;};
        Set(value);
        Loaded+=(_,_)=>{input.Focus();input.SelectAll();};
    }
    void Step(int count)=>Set(Math.Clamp(Value+count*(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1),spec.Low,spec.High));
    public void Set(int value)
    {
        setting=value;
        try{
            string next=custom?.Format(value)??(value*spec.Scale).ToString("0.##");
            if(input.Text==next)Parse();else input.Text=next;
            input.SelectAll();
        }finally{setting=null;}
    }
    void Parse()
    {
        string range=custom?.Range??spec.Display(spec.Low)+" 〜 "+spec.Display(spec.High);
        int number;
        if(setting is int exact){number=exact;InputOk=true;}
        else if(custom!=null){
            int? result=custom.Parse(input.Text);
            number=result??Value;InputOk=result!=null;
        }else InputOk=TryParse(spec,input.Text,out number);
        if(InputOk)
        {
            if(number!=Value){Value=number;preview(number);}
            notice.Text=(custom==null?spec.Display(Value):input.Text.Trim()+" "+custom.Unit)+"　｜　"+range;notice.Foreground=B(Accent);
        }
        else
        {
            notice.Text=custom!=null?range+" の範囲で数値を入力してください。":range+" の範囲で "+spec.Display(1)+" 刻みの値を入力してください。";
            notice.Foreground=B(Hot);
        }
        ValidityChanged?.Invoke(InputOk);
    }
    public static bool TryParse(Knob knob,string value,out int result)
    {
        result=0;
        string text=value.Trim().Normalize(System.Text.NormalizationForm.FormKC).Replace('−','-');
        string unit=knob.Unit.Trim();
        if(unit.Length!=0&&text.EndsWith(unit,StringComparison.OrdinalIgnoreCase))text=text[..^unit.Length].TrimEnd();
        if(!double.TryParse(text,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double x))return false;
        x/=knob.Scale;
        if(!double.IsFinite(x)||Math.Abs(x-Math.Round(x))>1e-6||Math.Round(x)<knob.Low||Math.Round(x)>knob.High)return false;
        result=(int)Math.Round(x);return true;
    }
}

public partial class Studio
{
    void EditParameter(Knob knob,int value,Action<int> update,string? explanation)
    {
        var panel=new ParameterPanel(knob,value,n=>{update(n);Audio.SetSong(Song);},explanation);
        var dialog=Dialog("パラメーター調整　｜　"+knob.Name,panel,389);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        panel.ValidityChanged+=valid=>ok.IsEnabled=valid;
        bool accepted=false;
        try{accepted=dialog.ShowDialog()==true&&panel.InputOk;}
        finally
        {
            if(panel.Value!=value){update(value);Audio.SetSong(Song);}
        }
        if(accepted&&panel.Value!=value)Edit(()=>update(panel.Value));
    }
    ContextMenu QuickSounds()
    {
        var menu=new ContextMenu();
        void Group(string group,IEnumerable<int> indices,ItemsControl? parent=null)
        {
            var category=new MenuItem{Header=group,InputGestureText="▶"};
            foreach(int i in indices)
            {
                var entry=new MenuItem{Header=Sounds[i],InputGestureText=i==Current.Sound&&Item.Tone?.Plugin==null?"✓":"",
                    ToolTip=Instruments.All[i].Detail is {Length:>0} detail?detail+"\n"+Instruments.All[i].Keywords:Instruments.All[i].Keywords};
                entry.Click+=(_,_)=>{
                    ApplySound(i,false);
                    if(Prefs.Preview&&!Audio.Playing)PreviewPhrase(i);
                };
                category.Items.Add(entry);
            }
            (parent??menu).Items.Add(category);
        }
        var ids=Enumerable.Range(0,Sounds.Length).ToList();
        var favorites=ids.Where(i=>Library.Stars.Contains("i."+i)).ToList();
        if(favorites.Count>0)Group("★ お気に入り",favorites);
        if(SoundBrowser.Extensions.Any()){
            var extra=new MenuItem{Header=RoomPlugin.Category,InputGestureText="▶"};
            foreach(var sound in SoundBrowser.Extensions){
                var entry=new MenuItem{Header=sound.Name,ToolTip=sound.Description,InputGestureText=
                    Item.Tone?.Plugin is {} origin&&sound.Id=="i.otoroomp:"+origin.Key?"✓":sound.Package};
                entry.Click+=(_,_)=>{ApplySound(sound.Index,false);if(Prefs.Preview&&!Audio.Playing)PreviewPhrase(sound.Index);};
                extra.Items.Add(entry);
            }
            menu.Items.Add(extra);
        }
        foreach(var family in ids.GroupBy(i=>Instruments.All[i].Category)){
            if(family.Key!="シンセ"){Group(family.Key,family);continue;}
            var synth=new MenuItem{Header=family.Key,InputGestureText="▶"};
            foreach(var role in SynthBank.Roles)
                Group(role,family.Where(i=>Instruments.All[i].Role==role),synth);
            menu.Items.Add(synth);
        }
        menu.Items.Add(new Separator{Opacity=.3});
        var list=new MenuItem{Header="一覧で検索・試聴…",InputGestureText=ShortcutText("sounds")};
        list.Click+=(_,_)=>OpenSounds();menu.Items.Add(list);
        return menu;
    }
}
