using static System.Math;
namespace OtoRoom;

// The band, including both boundaries, stays in item-local ticks. No change
// is made to the lane until the mouse is released or a command is confirmed.
internal readonly record struct MotionSpan(int Start,int End)
{
    internal bool Contains(int at)=>at>=Start&&at<=End;
    internal bool Has(MotionPoint point)=>Contains(point.Tick);
    internal int Width=>End-Start;
    internal (MotionLane Lane,MotionSpan Band) Moved(MotionLane lane,Knob spec,int length,int dt,int dv)
    {
        int left=-Start,right=length-End,down=int.MinValue,up=int.MaxValue;
        int first=-1,last=-1;
        var points=lane.Points;
        for(int j=0;j<points.Length;j++){
            var pt=points[j];
            if(!Has(pt))continue;
            if(first<0)first=j;
            last=j;
            down=Max(down,spec.Low-pt.Value);up=Min(up,spec.High-pt.Value);
        }
        if(first<0)return (lane,this);
        // Keep an unselected neighbour out of the translated band as well.
        if(first>0)left=Max(left,points[first-1].Tick+1-Start);
        if(last+1<points.Length)right=Min(right,points[last+1].Tick-1-End);
        dt=Clamp(dt,left,right);dv=Clamp(dv,down,up);
        if(dt==0&&dv==0)return (lane,this);
        var changed=(MotionPoint[])points.Clone();
        for(int j=first;j<=last;j++){
            var pt=points[j];changed[j]=pt with{Tick=pt.Tick+dt,Value=pt.Value+dv};
        }
        return (lane with{Points=changed},new(Start+dt,End+dt));
    }
}

internal sealed partial class MotionEditor
{
    readonly CheckBox rangeMode;
    internal bool RangeMode=>rangeMode.IsChecked==true;
    internal MotionSpan? Region {get;private set;}
    MotionSpan? copiedBand;
    internal void ClearRegion()
    {
        if(Region==null)return;
        Region=null;
        Show(Selected);s.Timeline.InvalidateVisual();
    }
    internal void ChooseRange(int a,int b)
    {
        var block=new MotionSpan(Clamp(Min(a,b),0,Length),Clamp(Max(a,b),0,Length));
        if(Lane?.Points.FirstOrDefault(block.Has) is not {} first){
            ClearRegion();
            s.Status("選んだ範囲に中間点がありません。");
            return;
        }
        pencil.IsChecked=false;
        Region=block;
        Show(first,true);s.Timeline.InvalidateVisual();
        s.Status($"中間点を {Lane.Points.Count(block.Has)} 個選択　｜　{block.Width} tick　　ドラッグでまとめて移動");
    }
    internal void SelectLane()=>ChooseRange(0,Length);
    internal void StoreRange(MotionLane lane,MotionSpan block)
    {
        if(!Available||lane.Key!=key)return;
        if(lane.Points.Length>Motion.MaxPoints){s.Status("中間点が上限を超えるため、変更できません。");return;}
        var first=lane.Points.FirstOrDefault(block.Has);
        if(first==null)return;
        Region=block;
        Store(lane,first.Tick,true);
        if(Lane!=lane&&Lane?.Points.SequenceEqual(lane.Points)!=true)Region=null;
    }
    internal void MoveRange(int dt,int dv)
    {
        if(Region is not {} r||Lane is not {} lane)return;
        var moved=r.Moved(lane,Current.Spec,Length,dt,dv);
        StoreRange(moved.Lane,moved.Band);
    }
    void AdjustRange(Func<MotionPoint,MotionPoint> edit)
    {
        if(Region is not {} r||Lane is not {} lane)return;
        StoreRange(lane with{Points=lane.Points.Select(p=>r.Has(p)?edit(p):p).ToArray()},r);
    }
    // Copy only recorded points. Interpolation outside the selected area
    // continues to be owned by the source/destination lane, respectively.
    void PasteBand(MotionLane origin,Knob spec,MotionSpan band,int start)
    {
        if(!Available||start<0||start+band.Width>Length){
            s.Status("貼り付ける範囲がアイテムの末尾を越えます。赤線の位置を確認してください。");return;
        }
        var dest=new MotionSpan(start,start+band.Width);
        var k=Current.Spec;
        int ConvertValue(int v)=>spec.Low==k.Low&&spec.High==k.High?v:
            (int)Round(k.Low+(double)(v-spec.Low)/Max(1,spec.High-spec.Low)*(k.High-k.Low));
        var copied=origin.Points.Where(band.Has).Select(p=>p with{Tick=start+(p.Tick-band.Start),Value=ConvertValue(p.Value)}).ToArray();
        if(copied.Length==0)return;
        var before=Lane;
        var points=(before?.Points??[]).Where(p=>!dest.Has(p)).Concat(copied).OrderBy(p=>p.Tick).ToArray();
        if(points.Length>Motion.MaxPoints){s.Status("中間点が上限を超えるため、貼り付けできません。");return;}
        pencil.IsChecked=false;
        StoreRange(new(key,points,before?.Enabled??true),dest);
        if(Region!=null)s.Status($"中間点を {copied.Length} 個配置　｜　{s.Song.Position(First+start)}　　Ctrl + Z で元に戻せます。");
    }
    internal void DuplicateRange()
    {
        if(Lane is not {} lane||Selected is not {} p)return;
        var part=Region??new(p.Tick,p.Tick);
        int to=part.Width>0?part.End:part.Start+Max(1,Step);
        PasteBand(lane,Current.Spec,part,to);
    }
    internal void CutRange()
    {
        if(Lane is not {} lane||Selected is not {} point)return;
        memory=(lane,Length,Current.Spec);
        copiedBand=Region??new(point.Tick,point.Tick);
        Delete();
        s.Status("選択した中間点を切り取りました。赤線の位置に貼り付けられます。");
    }
    internal void ShowOptions()=>ShowMenu(graph,Options(),true);
    internal bool MotionKey(string id)
    {
        switch(id){
            case "all":SelectLane();break;
            case "duplicate":DuplicateRange();break;
            case "copy":Copy();break;case "paste":Paste();break;case "delete":Delete();break;
            case "cut":CutRange();break;
            case "left":case "right":
                int t=id=="left"?-1:1;
                if(Region!=null)MoveRange(t*Step,0);else Navigate(t);
                break;
            case "up":case "down":
                int v=id=="up"?1:-1;
                if(Region!=null)MoveRange(0,v);
                else if(Selected is {} p)PutPoint(p with{Value=Clamp(p.Value+v,Current.Spec.Low,Current.Spec.High)},p.Tick);
                break;
            default:return false;
        }
        return true;
    }
}
