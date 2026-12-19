using static System.Math;
namespace OtoRoom;

// One column per selected note, including simultaneous notes. Draft
// strokes live only inside the comparison dialog. Edits made to a single
// column override its underlying ramp until erased with the right button.
internal sealed class DynamicsLane:FrameworkElement
{
    const double Left=44,Bottom=26;
    const int Page=18;
    readonly Note[] notes;
    readonly Dictionary<Note,int> drawing=[];
    readonly List<(int Index,int? Before)[]> undo=[];
    internal Func<Note,bool>? LongVowel;
    Dictionary<Note,VocalDelivery?> plan=[];
    Dictionary<int,int?>? stroke;
    int first,focus=-1,last=-1,previous,playing=-1;
    bool erasing;
    int Visible=>Min(Page,notes.Length);
    double Step=>Max(1,(ActualWidth-Left-6)/Visible);
    double Y(int value)=>ActualHeight-Bottom-(ActualHeight-Bottom-13)*value/150.0;
    double X(int index)=>Left+(index-first)*Step;
    int Index(double x)=>Clamp((int)Floor((x-Left)/Step),0,Visible-1)+first;
    int Read(double y)=>Clamp((int)Round((ActualHeight-Bottom-y)*150/Max(1,ActualHeight-Bottom-13)),20,150);
    internal int? Value(Note n)=>drawing.TryGetValue(n,out int level)?level:null;
    internal Action? Edited;
    internal Action<string>? Hint;
    internal int Count=>drawing.Count;
    internal int Offset=>first;
    internal bool CanUndo=>undo.Count>0;
    internal int CursorTick
    {
        set{
            if(value<0)playing=-1;
            else{
                int lo=0,hi=notes.Length;
                while(lo<hi){int mid=(lo+hi)/2;if(notes[mid].Tick<=value)lo=mid+1;else hi=mid;}
                playing=Max(0,lo-1);
                if(playing<first||playing>=first+Visible)ScrollTo(playing-2);
            }
            InvalidateVisual();
        }
    }
    internal DynamicsLane(Note[] notes)
    {
        this.notes=notes;Focusable=true;Cursor=Cursors.Pen;
        ToolTip="左ドラッグで声量を描く　右ドラッグで手描きを解除\nホイールで横移動　← → で音を選び ↑ ↓ で声量を微調整";
        System.Windows.Automation.AutomationProperties.SetName(this,"選択した音符の声量を編集");
    }
    internal void Show(Dictionary<Note,VocalDelivery?> values){plan=values;Describe();InvalidateVisual();}
    int Level(int i)=>Value(notes[i])??plan.GetValueOrDefault(notes[i])?.Power??100;
    internal Point Cell(int i,int level)=>new(X(i)+Step*.5,Y(level));
    void Describe()
    {
        if(focus>=0){
            var note=notes[focus];
            var style=plan.GetValueOrDefault(note)?.Label;
            Hint?.Invoke($"{focus+1} / {notes.Length}　{Level(focus)}%　{note.Lyric??"あ"}"+(style==null?"":"　"+style));
        }else Hint?.Invoke(notes.Length>Visible?$"{first+1} ～ {first+Visible} / {notes.Length} 音　ホイールで移動":
            drawing.Count==0?"棒をドラッグで声量を調整":$"手描き {drawing.Count} 音を優先");
    }
    internal void ScrollTo(int i)
    {
        first=Clamp(i,0,notes.Length-Visible);
        focus=-1;Describe();InvalidateVisual();
    }
    void PutValue(int index,int? value)
    {
        var key=notes[index];
        var current=Value(key);
        if(current==value)return;
        stroke!.TryAdd(index,current);
        if(value.HasValue)drawing[key]=value.Value;else drawing.Remove(key);
    }
    internal void Begin(Point point,bool erase)
    {
        Finish();stroke=[];erasing=erase;last=-1;Paint(point);
    }
    internal void Paint(Point p)
    {
        if(stroke==null)return;
        int index=Index(p.X),level=Read(p.Y);
        if(last<0||last==index)PutValue(index,erasing?null:level);
        else{
            int step=Sign(index-last);
            for(int i=last+step;i!=index+step;i+=step){
                double u=(i-last)/(double)(index-last);
                PutValue(i,erasing?null:(int)Round(previous+u*(level-previous)));
            }
        }
        previous=level;focus=last=index;Edited?.Invoke();
    }
    internal void Finish()
    {
        if(stroke==null)return;
        if(stroke.Count!=0){
            undo.Add(stroke.Select(kv=>(kv.Key,kv.Value)).ToArray());
            if(undo.Count>40)undo.RemoveAt(0);
        }
        stroke=null;last=-1;
        if(IsMouseCaptured)ReleaseMouseCapture();
        Edited?.Invoke();
    }
    internal void Clear()
    {
        Finish();stroke=[];
        for(int i=0;i<notes.Length;i++)if(drawing.ContainsKey(notes[i]))PutValue(i,null);
        Finish();
    }
    internal void Undo()
    {
        Finish();if(undo.Count==0)return;
        foreach(var (i,value) in undo[^1])if(value.HasValue)drawing[notes[i]]=value.Value;else drawing.Remove(notes[i]);
        undo.RemoveAt(undo.Count-1);Edited?.Invoke();
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        var p=e.GetPosition(this);
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right)||p.X<Left)return;
        Focus();CaptureMouse();Begin(p,e.ChangedButton==MouseButton.Right);e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p=e.GetPosition(this);
        if(stroke!=null)Paint(p);
        else{focus=p.X<Left?-1:Index(p.X);Describe();InvalidateVisual();}
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if(!IsMouseCaptured){focus=-1;Describe();InvalidateVisual();}
    }
    protected override void OnMouseUp(MouseButtonEventArgs e){if(stroke!=null){Finish();e.Handled=true;}}
    protected override void OnLostMouseCapture(MouseEventArgs e)=>Finish();
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if(!IsMouseCaptured)ScrollTo(first-3*Sign(e.Delta));
        e.Handled=true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(stroke!=null)return;
        int i=focus<0?first:focus;
        if(e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control)Undo();
        else if(e.Key is Key.Left or Key.Right or Key.Home or Key.End){
            i=e.Key switch{Key.Home=>0,Key.End=>notes.Length-1,_=>Clamp(i+(e.Key==Key.Left?-1:1),0,notes.Length-1)};
            if(i<first||i>=first+Visible)ScrollTo(i-Visible/2);
            focus=i;Describe();InvalidateVisual();
        }else if(e.Key is Key.Up or Key.Down or Key.Delete or Key.Back){
            int step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?5:1;
            Begin(Cell(i,Level(i)+(e.Key==Key.Up?step:-step)),e.Key is Key.Delete or Key.Back);Finish();
        }else return;
        e.Handled=true;
    }
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<70||h<50)return;
        d.Rect(Field,0,0,w,h);
        foreach(int level in new[]{50,100,150}){
            d.Txt(level+"%",6,Y(level),10,Muted);
            d.Rect(Edge,41,Y(level),w-46,1);
        }
        for(int i=first;i<first+Visible;i++){
            var n=notes[i];
            int value=Level(i);
            double at=X(i),width=Max(1,Step-2),top=Y(value);
            string color=plan.GetValueOrDefault(n)?.Style switch{
                VoiceStyle.Whisper=>"#69D6E5",VoiceStyle.Emotional=>"#FF91B7",
                _=>value>102?"#F7AA72":value<98?"#80B8FF":Accent};
            if(focus==i)d.Rect("#33434A",at,0,width,h);
            d.Rect(Alpha(color,focus==i?"94":"65"),at,top,width,h-Bottom-top);
            d.Rect(color,at,top,width,2);
            d.Rect(Ink,at+1,Y(n.Delivery?.Power??100)+2,width-2,1);
            if(width>42)d.Txt(value+"%",at+4,h-Bottom-12,11.5,Ink,true,max:width-5);
            d.Txt(n.Lyric??"あ",at+2,h-13,11.5,i==playing?Hot:Ink,true,max:Max(1,width-3));
            if(LongVowel?.Invoke(n)==true)d.Rect(Accent,at-2,h-5,Math.Min(width,19),2);
            if(drawing.ContainsKey(n))d.Rect(color,at,h-3,width,2);
            if(playing==i)d.Rect(Hot,at,1,2,h-2);
        }
        if(notes.Length>Visible)d.Rect(Muted,Left+first*(w-Left)/notes.Length,h-1,(w-Left)*Visible/notes.Length,1);
    }
}
