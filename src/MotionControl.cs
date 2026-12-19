using static System.Math;
namespace OtoRoom;

// When a curve is enabled, the knob represents the value heard at the red
// line. Capture time once, even if playback continues throughout a gesture.
// The static value is untouched and immediately available on bypass.
internal sealed class MotionControl
{
    readonly Studio studio;
    readonly IMotion owner;
    readonly string key;
    readonly Knob spec;
    readonly int first,length;
    readonly IMotion item;
    int tick=-1;
    MotionLane? original;
    int At(int position)=>Clamp(position-first,0,length);
    MotionLane? Current=>owner.Automation.Active(key);
    bool Valid=>ReferenceEquals((IMotion?)studio.ClipSelection??studio.Item,item)&&
        (owner is not Effect fx||studio.Chain.Contains(fx)||studio.Item.Generator==fx);
    internal string Tint=>owner is Effect?"#FFC77D":Motion.Synth.ContainsKey(key)?"#B6AEFF":Accent;
    internal int Reading=>(int)Round(Current?.Value(At(studio.PositionTick))??Motion.Initial(owner,key));
    internal static MotionControl? For(Studio s,IMotion? owner,string? key,Knob k)=>
        owner!=null&&key!=null&&owner.Automation.Active(key)!=null?new(s,owner,key,k):null;
    MotionControl(Studio s,IMotion target,string name,Knob knob)
    {
        studio=s;owner=target;key=name;spec=knob;
        item=(IMotion?)s.ClipSelection??s.Item;
        first=s.ClipSelection?.Tick??s.Item.From;
        length=s.ClipSelection is {} c?s.Song.ClipSpan(c):Max(1,s.Item.End-first);
    }
    internal void Follow(FrameworkElement view,Button number,Action<int> paint,Func<int,string>? display=null)
    {
        display??=spec.Display;
        number.Foreground=B(Tint);
        number.ToolTip="◆ 赤線の位置の中間点を数値で調整します。元の値を変えるには「中間点・移動方法」の「有効」をオフにします。";
        view.ToolTip="◆ 赤線の位置を調整　｜　ドラッグを始めた時刻に 1 点を書き込みます。";
        view.Tag="point."+key;
        int? last=null;
        void Update(int position)
        {
            if(tick>=0||view.IsMouseCaptured||!view.IsVisible||Current is not {} curve)return;
            int n=(int)Round(curve.Value(At(position)));
            if(last==n)return;
            last=n;paint(n);number.Content=display(n);
        }
        view.IsVisibleChanged+=(_,_)=>{
            studio.PositionChanged-=Update;
            if(view.IsVisible){studio.PositionChanged+=Update;Update(studio.PositionTick);}
        };
        if(view.IsVisible){studio.PositionChanged+=Update;Update(studio.PositionTick);}
    }
    internal bool Begin(int? at=null)
    {
        if(!Valid||Current is not {} curve)return false;
        int t=at??At(studio.PositionTick);
        int index=curve.Index(t);
        if(curve.Points.Length>=Motion.MaxPoints&&(index<0||curve.Points[index].Tick!=t)){
            studio.Status("中間点が上限に達しました。先に不要な点を外してください。");
            return false;
        }
        tick=t;original=curve;return true;
    }
    internal void Write(int value)
    {
        if(tick<0||original==null||!Valid)return;
        int i=original.Index(tick);
        var point=i>=0&&original.Points[i].Tick==tick?
            original.Points[i] with{Value=value}:new MotionPoint(tick,value);
        var next=original.WithPoint(point);
        owner.SetLane(key,next);
        studio.Audio.MoveControl(owner,key,first);
        studio.AutomationEditor?.Reflect(owner,key,point);
        studio.Timeline.InvalidateVisual();
    }
    internal void Done()
    {
        if(tick<0)return;
        int at=tick+first;tick=-1;original=null;
        studio.Status($"◆ {spec.Name}　｜　{studio.Song.Position(at)} の中間点を調整しました。");
    }
    internal void Apply(int n,int? at=null)
    {
        if(!Begin(at))return;
        if((int)Round(original!.Value(tick))==n){tick=-1;original=null;return;}
        studio.Checkpoint();Write(n);Done();studio.Commit();
    }
    internal void Number()=>studio.AdjustPoint(this,spec,first,At(studio.PositionTick),Reading);
}
public partial class Studio
{
    internal void AdjustPoint(MotionControl control,Knob spec,int start,int at,int value)
    {
        var body=new ParameterPanel(spec,value,_=>{},
            Song.Position(start+at)+" に中間点を追加します。同じ位置に点がある場合は、その値だけが変わります。");
        var dialog=Dialog("中間点　｜　"+spec.Name,body,395);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        body.ValidityChanged+=valid=>ok.IsEnabled=valid;
        if(dialog.ShowDialog()==true&&body.InputOk&&body.Value!=value)control.Apply(body.Value,at);
    }
}
public sealed partial class Synth
{
    internal void MoveControl(IMotion target,string key,int start)
    {
        if(target is MusicItem item&&Motion.Synth.ContainsKey(key)){UpdateTone(item);return;}
        lock(gate){
            if(target is Effect fx){
                if(units.TryGetValue(fx,out var insert))insert.Automate(fx,timebase,start);
                return;
            }
            foreach(var lane in tracks)lane.RefreshLevels(target);
        }
    }
    sealed partial class Channel
    {
        internal void RefreshLevels(IMotion target)
        {
            motion?.RefreshLevels(target);
            foreach(var part in clips)part.Motion?.RefreshLevels(target);
        }
    }
}
