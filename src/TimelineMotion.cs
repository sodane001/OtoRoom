using static System.Math;
namespace OtoRoom;

// Markers on the selected item and the graph are two handles on the same
// lane. A drag has one undo record. The edge grips stay available for trims.
public sealed partial class Arrangement
{
    MotionPoint? handle;
    MotionLane? handleLane;
    int handleTick,minTick,maxTick,handleAt;
    (MotionLane? Lane,Effect? Effect) DisplayLane(IMotion owner)
    {
        var tool=S.AutomationEditor;
        if(tool is {IsVisible:true})return (tool.Lane,tool.InsertTarget);
        if(owner.Automation?.FirstOrDefault(a=>a.Enabled&&(a.Key is "Gain" or "Pan" or "Pitch"||S.CanDesign)) is {} lane)
            return (lane,null);
        if(owner is MusicItem item&&item.Generator is {} gen&&gen.Automation?.FirstOrDefault(m=>m.Enabled) is {} g)
            return (g,gen);
        foreach(var effect in S.Chain)
            if(effect.Automation?.FirstOrDefault(m=>m.Enabled) is {} insert)return (insert,effect);
        return default;
    }
    internal ContextMenu AtMotion(ContextMenu menu,Point p)
    {
        var tool=S.AutomationEditor;
        var (lane,fx)=DisplayLane((IMotion?)S.ClipSelection??S.Item);
        bool shown=tool.IsVisible;
        string key=shown?tool.Current.Key:lane?.Key??"Gain";
        int time=Time(p.X);
        int at=Clamp(time,tool.First,tool.First+tool.Length);
        var item=new MenuItem{Header="ここに中間点を追加",InputGestureText=Song.Position(at)};
        item.Click+=(_,_)=>{
            S.OpenMotion(key,fx);
            if(!tool.Available)return;
            S.Seek(at,this);
            int local=at-tool.First;
            tool.PutPoint(tool.NewPoint(local,(int)Round(tool.Lane?.Value(local)??tool.Current.Base)));
            tool.FocusPoint();
        };
        menu.Items.Insert(0,item);return menu;
    }
    (MotionLane? Lane,MotionPoint? Point,Effect? Fx) HitMotion(Point p)
    {
        if(p.X<Gutter||p.X>=W||p.Y<Ruler||p.Y>=H||S.Index<first)return default;
        IMotion owner;
        int at,length;
        double bottom,height;
        if(S.ClipSelection is {} c){
            var region=ClipRegions(T,S.Index).FirstOrDefault(r=>r.clip==c);
            if(region.clip==null)return default;
            owner=c;at=c.Tick;length=Song.ClipSpan(c);bottom=region.top+region.height;height=region.height;
        }else{
            if(!S.Item.Listed)return default;
            var rect=Regions(T,S.Index).FirstOrDefault(r=>r.part==S.Item).bounds;
            owner=S.Item;at=S.Item.From;length=S.Item.End-at;bottom=rect.Bottom;height=rect.Height;
        }
        if(height<10||p.Y>bottom||p.Y<bottom-10||p.X<X(at)+6||p.X>X(at+length)-6)return default;
        var (lane,fx)=DisplayLane(owner);
        if(lane==null)return default;
        int i=lane.Index(Time(p.X)-at);
        MotionPoint? nearest=null;
        double distance=6;
        for(int j=Max(0,i-1);j<=Min(i+1,lane.Points.Length-1);j++){
            var v=lane.Points[j];
            if(v.Tick<=0||v.Tick>=length)continue;
            double d=Abs(X(at+v.Tick)-p.X);
            if(d<=distance){nearest=v;distance=d;}
        }
        return (lane,nearest,fx);
    }
    internal bool BeginMotionDrag(Point p,bool menu)
    {
        var (lane,point,fx)=HitMotion(p);
        if(lane==null||point==null)return false;
        var tool=S.AutomationEditor;
        if(!tool.IsVisible||tool.Lane!=lane)S.OpenMotion(lane.Key,fx);
        if(tool.Lane!=lane)return false;
        tool.PickPoint(point);
        S.Seek(tool.First+point.Tick,this);
        if(menu){
            var popup=tool.MethodMenu();
            popup.Items.Add(new Separator());
            var delete=new MenuItem{Header="この中間点を削除"};
            delete.Click+=(_,_)=>{if(tool.Lane==lane&&tool.Selected==point)tool.Delete();};
            popup.Items.Add(delete);
            ShowMenu(this,popup,true);return true;
        }
        int i=lane.Index(point.Tick);
        minTick=i>0?Max(0,lane.Points[i-1].Tick+1):0;
        maxTick=i+1<lane.Points.Length?Min(tool.Length,lane.Points[i+1].Tick-1):tool.Length;
        handle=point;handleTick=point.Tick;handleLane=lane;handleAt=Time(p.X);down=p;
        Cursor=Cursors.SizeWE;
        S.Status(tool.Current.Spec.Name+"　｜　左右にドラッグで移動　・　Alt で自由配置　・　右クリックで移動方法を選択");
        return true;
    }
    internal void DragMotion(Point p,ModifierKeys keys)
    {
        if(handle==null)return;
        var tool=S.AutomationEditor;
        bool original=Abs(p.X-down.X)<3;
        int local=Clamp(handle.Tick+Time(p.X)-handleAt,minTick,maxTick);
        if(!original&&tool.Step>1&&!keys.HasFlag(ModifierKeys.Alt))
            local=Song.GridAt(tool.First+local,tool.Step)-tool.First;
        handleTick=original?handle.Tick:Clamp(local,minTick,maxTick);
        S.Status($"◆　{tool.Current.Spec.Name}　{tool.Current.Spec.Display(handle.Value)}　｜　{Song.Position(tool.First+handleTick)}　　Esc で中止");
        InvalidateVisual();
    }
    internal void EndMotionDrag(bool apply)
    {
        var editor=S.AutomationEditor;
        bool valid=apply&&editor.Lane==handleLane;
        var point=handle;handle=null;handleLane=null;
        Cursor=Cursors.Arrow;InvalidateVisual();
        if(!valid||point==null){S.Status("中間点の移動を中止しました。");return;}
        if(point.Tick!=handleTick){
            editor.PutPoint(point with{Tick=handleTick},point.Tick);
            S.Seek(editor.First+handleTick,this);
        }
        editor.FocusPoint();
    }
}
