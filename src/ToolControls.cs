using System.Text;
using static System.Math;
namespace OtoRoom;

// Shared, compact controls for docked editors. Enter accepts typed values,
// Escape restores the last accepted value. The wheel is active only on focus.
internal sealed class ValueBox:DockPanel
{
    readonly TextBox text;
    int value;
    internal int MinValue {get;set;}
    internal int MaxValue {get;set;}
    internal Knob? Parameter {get;set;}
    internal event Action<int>? Edited;
    internal int Value {
        get=>value;
        set{this.value=Clamp(value,MinValue,MaxValue);text.Text=Parameter is {} p?(this.value*p.Scale).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture):this.value.ToString();text.Foreground=B(Ink);}
    }
    bool Parse(out int n)=>Parameter is {} spec?ParameterPanel.TryParse(spec,text.Text,out n):
        int.TryParse(text.Text.Trim().Normalize(NormalizationForm.FormKC).Replace('−','-'),out n)&&n>=MinValue&&n<=MaxValue;
    internal bool Valid=>Parse(out _);
    internal ValueBox(int min,int max,int initial,double width=66,string? tip=null)
    {
        Width=width;Height=25;VerticalAlignment=VerticalAlignment.Center;MinValue=min;MaxValue=max;
        ToolTip=tip??$"{min} ～ {max}";
        var step=this.Put(new UniformGrid{Rows=2,Columns=1,Width=17},Dock.Right);
        void Shift(int direction){
            if(Valid)Accept();
            int before=value;
            Value=(int)Clamp((long)value+direction*(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1),MinValue,MaxValue);
            if(before!=value)Edited?.Invoke(value);
        }
        foreach(int dir in new[]{1,-1}){
            var b=step.Put(Btn(Glyph(dir==1?"\uE70E":"\uE70D",8.5),()=>Shift(dir),null,17,12,Edge));
            b.Padding=new(0);b.Focusable=false;
        }
        text=this.Put(new TextBox{MaxLength=11,TextAlignment=TextAlignment.Right,FontSize=12,FontFamily=Mono,
            VerticalContentAlignment=VerticalAlignment.Center,Padding=new(2,0,4,0)});
        Value=initial;
        text.GotKeyboardFocus+=(_,_)=>text.SelectAll();
        text.TextChanged+=(_,_)=>text.Foreground=B(Valid?Ink:Hot);
        text.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){if(Accept())text.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Escape){Value=value;text.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Up||e.Key==Key.Down){Shift(e.Key==Key.Up?1:-1);text.SelectAll();e.Handled=true;}
        };
        text.LostKeyboardFocus+=(_,_)=>{if(!Accept())Value=value;};
        PreviewMouseWheel+=(_,e)=>{if(text.IsKeyboardFocused){Shift(Sign(e.Delta));e.Handled=true;}};
    }
    internal bool Accept()
    {
        if(!Parse(out int number))return false;
        int before=value;
        Value=number;
        if(value!=before)Edited?.Invoke(value);
        return true;
    }
}

internal static class ToolsUI
{
    internal static ScrollViewer Scroll(UIElement element,bool across=false)=>new(){
        Content=element,CanContentScroll=false,
        HorizontalScrollBarVisibility=across?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility=across?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto};
    internal static Button Primary(string caption,Action run,double width=88,string? tip=null)=>
        Btn(Label(caption,12,Dark,true),run,tip,width,26,Accent);
    internal static Button Picker(double width,Func<ContextMenu> menu,string? tip=null)
    {
        var b=UI.Drop("",menu,tip);
        b.Width=width;b.Height=25;b.Padding=new(6,0,5,0);b.Background=B(Field);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;return b;
    }
    internal static void Name(Button b,string text,string color=Ink)
    {
        var body=new DockPanel();body.Put(Glyph("\uE70D",9,Muted),Dock.Right);
        body.Put(Label(text,12,color));b.Content=body;
    }
    internal static ContextMenu List<T>(IEnumerable<T> all,Func<T,string> title,T current,Action<T> pick,Func<T,string>? detail=null)
    {
        var menu=new ContextMenu();
        foreach(var entry in all){
            var item=new MenuItem{Header=title(entry),IsChecked=EqualityComparer<T>.Default.Equals(current,entry),InputGestureText=detail?.Invoke(entry)??""};
            item.Click+=(_,_)=>pick(entry);menu.Items.Add(item);
        }
        return menu;
    }
    internal static CheckBox Check(string caption,bool value,Action<bool>? set=null,string? tip=null)
    {
        var check=new CheckBox{Content=caption,IsChecked=value,VerticalAlignment=VerticalAlignment.Center,Foreground=B(Ink),
            FontSize=12,ToolTip=tip,Padding=new(4,0,0,0)};
        if(set!=null)check.Click+=(_,_)=>set(check.IsChecked==true);
        return check;
    }
    internal static TextBlock Note(string caption,string color=Muted)
    {
        var t=Label(caption,11.5,color);t.TextWrapping=TextWrapping.Wrap;t.Margin=new(6,4,6,4);return t;
    }
    internal static StackPanel Toolbar(DockPanel parent)
    {
        var row=Row();row.Margin=new(4,3,4,3);parent.Put(Scroll(row,true),Dock.Top);return row;
    }
    internal static void Line(DrawingContext d,Pen p,double x1,double y1,double x2,double y2)=>d.DrawLine(p,new(x1,y1),new(x2,y2));
}
