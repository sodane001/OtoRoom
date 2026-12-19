using static System.Math;
namespace OtoRoom;

// Write ordinary tempo events so MIDI, UST, VST, playback, video and audio
// all follow the same clock. Never quantize note or meter positions.
internal sealed record TempoRamp(int Start,int End,int From,int To,MotionKind Shape=MotionKind.Ease,int Unit=0,bool Clear=false)
{
    internal static readonly MotionKind[] Shapes=[MotionKind.Linear,MotionKind.Ease,MotionKind.Accelerate,MotionKind.Decelerate];
    internal static readonly string[] Steps=["細かく（1 BPM）","拍ごと","小節ごと"];
    internal Song Build(Song song)
    {
        if(Start<0||Start>=End||End>=song.Limit)throw new InvalidDataException("終了位置を開始位置より後に指定してください。");
        if(From is <30 or >300||To is <30 or >300||Unit<0||Unit>=Steps.Length||!Shapes.Contains(Shape))
            throw new InvalidDataException("BPM、移動方法、間隔を確認してください。");
        var next=song.TimingCopy();
        var points=new SortedDictionary<int,TempoChange>();
        foreach(var p in song.Changes){
            if(p.Tick<Start||p.Tick>End)points[p.Tick]=p;
            else if(p.Numerator!=null)points[p.Tick]=p with{Bpm=null};
        }
        if(Clear){
            next.TempoMap=points.Values.ToArray();
            return next;
        }
        int prior=-1;
        void Put(int at,int bpm,bool endpoint=false){
            if(!endpoint&&bpm==prior)return;
            prior=bpm;
            if(at==0)next.Bpm=bpm;
            else points[at]=points.TryGetValue(at,out var m)?m with{Bpm=bpm}:new(at,bpm);
        }
        Put(Start,From,true);
        var curve=new MotionLane("bpm",[new(Start,From,Shape),new(End,To)]);
        int Value(int t)=>(int)Round(curve.Value(t),MidpointRounding.AwayFromZero);
        if(From!=To&&Unit==0){
            // Monotonic curves have at most 270 transitions regardless of the
            // length of the song. Locate integer BPM boundaries by binary
            // search, coalescing changes which fall on the same score tick.
            int dir=Sign(To-From);
            for(int step=1;step<Abs(To-From);step++){
                int a=Start+1,b=End;
                while(a<b){
                    int mid=a+(b-a)/2;
                    if((Value(mid)-From)*dir<step)a=mid+1;else b=mid;
                }
                if(a==End)break;
                int value=Value(a);
                if(value==To)break;
                Put(a,value);
            }
        }else if(From!=To){
            for(int tick=Start;tick<End;){
                var m=song.MeasureAt(tick);
                tick=Unit==1?Min(m.End,m.BeatAt(tick)+m.Pulse):m.End;
                if(tick<End&&Value(tick)!=To)Put(tick,Value(tick));
            }
        }
        Put(End,To,true);
        if(points.Count>TempoClock.MaxChanges)throw new InvalidDataException("変更点が登録上限を超えます。間隔を広げてください。");
        next.TempoMap=points.Values.ToArray();
        return next;
    }
}

public partial class Studio
{
    internal bool ChangeRamp(TempoRamp request)
    {
        if(Recorder?.Active==true||loading!=null||rendering!=null){Status("録音やファイル処理の終了後に変更できます。");return false;}
        try{
            if(!CommitTiming(request.Build(Song),request.Start))return false;
            var action=request.Clear?"BPM 変更を解除":$"{request.From} → {request.To} BPM";
            Status($"テンポ変化　｜　{action}　　{Song.Position(request.Start)} 〜 {Song.Position(request.End)}　　拍子は維持");
            return true;
        }catch(InvalidDataException ex){Status(ex.Message);return false;}
    }
    internal void RampDialog(int start,int? finish=null)
    {
        if(Recorder?.Active==true||loading!=null||rendering!=null){Status("録音やファイル処理の終了後に変更できます。");return;}
        start=Clamp(start,0,Song.Limit-2);
        int end=finish??Song.Clock.BarStart(Min(MaxBars,Song.MeasureAt(start).Index+2));
        end=Clamp(end,start+1,Song.Limit-1);
        int from=Song.TempoAt(start),to=Song.TempoAt(end);
        if(to==from)to=from>60?from-12:from+12;
        var pane=new TempoRampPanel(Song,new(start,end,from,to));
        var w=Dialog("テンポマップ　｜　徐々に変更",pane,578);
        w.Closing+=(_,e)=>{if(w.DialogResult==true&&!pane.Accept())e.Cancel=true;};
        if(w.ShowDialog()==true&&pane.Accept())ChangeRamp(pane.Request);
    }
}
