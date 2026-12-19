using System.Windows.Automation;
namespace OtoRoom;

public sealed class Dial:FrameworkElement
{
    public readonly Knob Spec;
    public int Value {get;private set;}
    readonly string color;
    double y,raw;
    bool changed;
    public Action? Begin,Done;
    public Action<int>? Change;
    public Dial(Knob spec,int value,string tint)
    {
        Spec=spec;Value=value;color=tint;Height=69;MinWidth=48;Cursor=Cursors.SizeNS;Focusable=true;
        ToolTip=spec.Name+"　｜　上下ドラッグ・ホイールで調整、Shift で微調整、ダブルクリックで初期値";
        AutomationProperties.SetName(this,spec.Name);
    }
    protected override void OnRender(DrawingContext d)
    {
        double cx=ActualWidth*.5,cy=ActualHeight*.5,r=Math.Min(cx-5,cy-5);
        if(r<6)return;
        d.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        Point At(double a,double k)=>new(cx+Math.Sin(a)*k,cy-Math.Cos(a)*k);
        Point center=new(cx,cy);
        double normal=(double)(Value-Spec.Low)/(Spec.High-Spec.Low);
        const double range=Math.PI*.77;
        double angle=(normal*2-1)*range,start=Spec.Low<0?0:-range;
        void Arc(double a,double b,string ink){
            if(Math.Abs(a-b)<.001)return;
            var path=new StreamGeometry();
            using(var c=path.Open()){
                c.BeginFigure(At(a,r-5),false,false);
                c.ArcTo(At(b,r-5),new Size(r-5,r-5),0,Math.Abs(b-a)>Math.PI,b>a?SweepDirection.Clockwise:SweepDirection.Counterclockwise,true,false);
            }
            d.DrawGeometry(null,new Pen(B(ink),3.5),path);
        }
        Arc(-range,range,"#51575C");Arc(start,angle,color);
        for(int i=0;i<=20;i++){
            double a=range*(i*.1-1);
            d.DrawLine(new Pen(B(i%5==0?"#ADB5C0":"#64696F"),1),At(a,r-1),At(a,r+(i%5==0?3:1)));
        }
        d.DrawEllipse(B("#14171A"),null,new Point(cx,cy+1),r-8,r-8);
        d.DrawEllipse(B("#353A40"),new Pen(B(IsKeyboardFocused?color:"#555B61"),1),center,r-9,r-9);
        d.DrawLine(new Pen(B(color),2.6),At(angle,4),At(angle,r-9));
    }
    internal void Reflect(int next){if(!changed&&next!=Value){Value=next;InvalidateVisual();}}
    public void Apply(int next)
    {
        next=Math.Clamp(next,Spec.Low,Spec.High);if(next==Value)return;
        if(!changed){Begin?.Invoke();changed=true;}
        Value=next;Change?.Invoke(next);InvalidateVisual();
    }
    public void Finish(){if(!changed)return;changed=false;Done?.Invoke();}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        Focus();e.Handled=true;
        if(e.ClickCount==2){Apply(Spec.Initial);Finish();return;}
        y=e.GetPosition(this).Y;raw=Value;CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(!IsMouseCaptured)return;
        double now=e.GetPosition(this).Y;
        double step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?.25:Math.Max(.1,(Spec.High-Spec.Low)/144.0);
        raw=Math.Clamp(raw+(y-now)*step,Spec.Low,Spec.High);y=now;Apply((int)Math.Round(raw));
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e)=>Finish();
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e){Apply(Spec.Initial);Finish();e.Handled=true;}
    protected override void OnMouseWheel(MouseWheelEventArgs e){
        int amount=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?1:Math.Max(1,(Spec.High-Spec.Low)/100);
        Apply(Value+Math.Sign(e.Delta)*amount);Finish();e.Handled=true;
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e){base.OnGotKeyboardFocus(e);InvalidateVisual();}
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e){base.OnLostKeyboardFocus(e);InvalidateVisual();}
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home){
            Apply(e.Key==Key.Home?Spec.Initial:Value+(e.Key is Key.Up or Key.Right?1:-1));Finish();e.Handled=true;
        }
    }
}

public partial class Studio
{
    public Effect? SelectedEffect {get;private set;}
    readonly StackPanel controlRack=new(){Margin=new(7,5,7,7)};
    int fxIndex;
    void BuildEffectPanel()
    {
        Workspace.AddPanel("fxpanel","エフェクトパネル","\uE9D9",new ScrollViewer{Content=controlRack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false},Row());
    }
    public void ChooseEffect(Effect fx,bool open=true){
        if(!Chain.Contains(fx))return;
        SelectedEffect=fx;fxIndex=Chain.IndexOf(fx);
        if(open)Workspace.Activate("fxpanel");EffectRack();
    }
    void RefreshEffectPanel()
    {
        controlRack.Children.Clear();
        if(SelectedEffect==null||!Chain.Contains(SelectedEffect))SelectedEffect=Chain.ElementAtOrDefault(Math.Min(fxIndex,Chain.Count-1));
        if(SelectedEffect is not {} fx){
            controlRack.Put(Label(FxTarget,13,Current.Tint,true));
            var msg=controlRack.Put(Label("このアイテムにエフェクトを追加すると、ここに操作パネルが表示されます。",12.5,Muted));
            msg.TextWrapping=TextWrapping.Wrap;msg.Margin=new(2,8,2,12);
            controlRack.Put(Btn("＋ エフェクトを追加",BrowseEffects,null,double.NaN,32,Edge));return;
        }
        fxIndex=Chain.IndexOf(fx);
        var info=fx.Info;
        string tint=info.Category switch{"空間"=>"#75C4FF","歪み"=>"#FF966C","音量"=>"#FFC16C","フィルター"=>"#5EE4CA","揺らぎ"=>"#BBA3FF","ピッチ"=>"#FF9BD2","特殊"=>"#A6E36F",_=>Current.Tint};
        var bar=controlRack.Put(new DockPanel{Height=27,Background=B("#33373C")});
        bar.Put(UI.Icon("\uE7E8",()=>Edit(()=>fx.Enabled=!fx.Enabled),"有効 / 無効",28,15,fx.Enabled?tint:Muted));
        bar.Put(MotionButton(fx,"Mix",60),Dock.Right,1);
        bar.Put(Btn("初期化",()=>ResetEffect(fx),"初期値に戻す",57,22,Edge),Dock.Right,2);
        var select=bar.Put(UI.Drop("",()=>MenuOf(Chain.Select<Effect,(string,string,Action?)>((e,i)=>($"{i+1:00}  "+e.Info.Name,e==fx?"✓":"",()=>ChooseEffect(e))).ToArray())));
        select.Content=Label($"{fxIndex+1:00}  {info.Name}   ▾",13,fx.Enabled?Ink:Muted,true);
        select.HorizontalContentAlignment=HorizontalAlignment.Left;
        var desc=controlRack.Put(Label($"{FxTarget}　/　{(fx.Enabled?info.Category:"バイパス中")}",11.8,tint,true));
        desc.Height=23;desc.ToolTip=desc.Text;
        if(fx.External!=null){AddVstEditorButton(controlRack,fx);Parameter(controlRack,new("適用量",0,100,100," %"),fx.Mix,n=>fx.Mix=n,tint,effect:fx);return;}
        var paintRecipes=RecipeBar(fx,tint);
        var graph=controlRack.Put(new EffectGraph(fx,tint));
        var paintShortcuts=EffectShortcuts(fx,graph,tint);
        bool editing=false,pointEdit=false;
        void Begin(){if(editing)return;editing=true;Checkpoint();}
        void Finish(){
            if(!editing)return;editing=false;
            if(pointEdit){pointEdit=false;Commit();}else{UpdateTitle();EffectRack(false);}
        }
        var keys=controlRack.Put(new UniformGrid{Rows=1,Columns=info.B==null?2:3,Margin=new(0,6,0,5)});
        Dial AddKnob(Knob spec,int val,Action<int> set,string color)
        {
            var cell=keys.Put(new StackPanel{Margin=new(2,0,2,0)});
            string key=EffectKey(fx,spec);
            var motion=MotionControl.For(this,fx,key,spec);
            if(motion!=null){val=motion.Reading;color=motion.Tint;}
            cell.Put(MotionLabel(fx,key,spec.Name));
            var knob=cell.Put(new Dial(spec,val,color));
            void Adjust(){if(motion!=null)motion.Number();else EditParameter(spec,knob.Value,set,info.Description);}
            var number=cell.Put(Btn(spec.Display(val),Adjust,"数値で調整",double.NaN,23,Field));
            number.Foreground=B(color);number.FontSize=12;

            if(motion!=null){
                motion.Follow(knob,number,n=>{knob.Reflect(n);graph.FollowAutomation(Audio.Playing);});
                knob.Begin=()=>{if(motion.Begin()){Begin();pointEdit=true;}};
                knob.Change=n=>{motion.Write(n);number.Content=spec.Display(n);graph.FollowAutomation(Audio.Playing);};
                knob.Done=()=>{motion.Done();Finish();};return knob;
            }
            knob.Begin=Begin;
            knob.Change=n=>{set(n);number.Content=spec.Display(n);graph.InvalidateVisual();paintShortcuts();paintRecipes();Audio.UpdateEffect(Song,fx);};
            knob.Done=Finish;
            return knob;
        }
        graph.Frequency=AddKnob(info.A,fx.A,v=>fx.A=v,tint);
        if(info.B is {} second)graph.Second=AddKnob(second,fx.B,v=>fx.B=v,tint);
        graph.Mix=AddKnob(new("適用量",0,100,info.Mix," %"),fx.Mix,n=>fx.Mix=n,"#FFD699");
        var footer=controlRack.Put(Label(info.Description,11.8,Muted));footer.TextWrapping=TextWrapping.Wrap;
    }
}
