using System.Text.Json.Nodes;

namespace OtoRoom;

// Normalized coordinates are shared with the UTAU renderer and the clipboard.
// Keep endpoints and the largest deviations rather than decimating every Nth
// sample. That would erase a short scoop when a long note is zoomed out.
internal static class VocalPitch
{
    internal static PitchEnvelope? Reduce(IEnumerable<PitchPoint> points)
    {
        var values=new SortedDictionary<int,int>();
        foreach(var p in points)values[Math.Clamp(p.At,0,1000)]=Math.Clamp(p.Cents,-1200,1200);
        if(values.Count==0)return null;
        var a=values.Select(p=>new PitchPoint(p.Key,p.Value)).ToArray();
        if(a.Length<=PitchEnvelope.MaxPoints)return new(a);
        var keep=new SortedSet<int>{0,a.Length-1};
        var queue=new PriorityQueue<(int lo,int mid,int hi),double>();
        void Split(int lo,int hi){
            double worst=0;int index=-1;
            for(int i=lo+1;i<hi;i++){
                double t=(a[i].At-a[lo].At)/(double)(a[hi].At-a[lo].At);
                double diff=Math.Abs(a[lo].Cents+(a[hi].Cents-a[lo].Cents)*t-a[i].Cents);
                if(diff>worst){worst=diff;index=i;}
            }
            if(index>=0&&worst>.35)queue.Enqueue((lo,index,hi),-worst);
        }
        Split(0,a.Length-1);
        while(keep.Count<PitchEnvelope.MaxPoints&&queue.TryDequeue(out var item,out _)){
            keep.Add(item.mid);Split(item.lo,item.mid);Split(item.mid,item.hi);
        }
        return new(keep.Select(i=>a[i]).ToArray());
    }
}

internal sealed partial class VocaloidSequence
{
    internal sealed partial class Part
    {
        readonly Dictionary<int,PitchEnvelope?> curves=[];
        // V7 stores *relative* positions and cents. The same stroke can be
        // repeated on adjacent rows at negative or out-of-note offsets.
        internal PitchEnvelope? PitchFor(int i)
        {
            var row=NoteAt(i);
            if(row["directPitches"] is not JsonArray points||points.Count==0)return null;
            if(curves.TryGetValue(i,out var cached))return cached;
            var length=Number(row,"duration");
            var values=new Dictionary<int,int>();
            bool active=false;int lastValue=0;
            foreach(var entry in points){
                if(entry is not JsonObject obj)continue;
                int at=Number(obj,"pos");
                if(at<0||at>=length||obj["value"] is not JsonValue v)continue;
                int phase=(int)Math.Round(at*1000d/Math.Max(1,length-1));
                if(v.TryGetValue<double>(out var amount)&&double.IsFinite(amount)){
                    if(!active&&phase>0)values.TryAdd(phase-1,0);
                    values[phase]=lastValue=(int)Math.Round(Math.Clamp(amount,-1200,1200));active=true;
                }else if(active&&v.TryGetValue<string>(out var word)&&word=="ZeroPitch"){
                    if(phase>0)values.TryAdd(phase-1,lastValue);
                    values.TryAdd(phase,0);active=false;
                }
            }
            // The instrument coalesces constant runs into a single event.
            if(active)values.TryAdd(1000,lastValue);
            return curves[i]=VocalPitch.Reduce(values.Select(v=>new PitchPoint(v.Key,v.Value)));
        }
        static bool PitchMatches(JsonObject left,JsonObject right)
        {
            // Compare the unrounded sample-and-hold events, not the reduced
            // display splines. V7 removes changes of less than one cent. A
            // removed flat point before a jump can shift an interpolated line
            // by much more than that even though every held pitch is correct.
            if(JsonNode.DeepEquals(left["directPitches"],right["directPitches"]))return true;
            int duration=Number(left,"duration");
            var events=new SortedDictionary<int,(int mask,double? a,double? b)>();
            bool Read(JsonNode? list,bool second){
                if(list==null)return true;
                if(list is not JsonArray sequence)return false;
                foreach(var node in sequence){
                    if(node is not JsonObject point)return false;
                    int pos=Number(point,"pos",int.MinValue);
                    if(pos==int.MinValue)return false;
                    if(pos<0||pos>=duration)continue;
                    if(point["value"] is not JsonValue data)return false;
                    double? value=null;
                    if(data.TryGetValue<double>(out double x)&&double.IsFinite(x))value=x;
                    else if(!data.TryGetValue<string>(out var s)||s!="ZeroPitch")return false;
                    var before=events.GetValueOrDefault(pos);
                    events[pos]=second?(before.mask|2,before.a,value):(before.mask|1,value,before.b);
                }
                return true;
            }
            if(!Read(left["directPitches"],false)||!Read(right["directPitches"],true))return false;
            double? a=null,b=null;
            foreach(var current in events.Values){
                if((current.mask&1)!=0)a=current.a;
                if((current.mask&2)!=0)b=current.b;
                if(a.HasValue!=b.HasValue||Math.Abs((a??0)-(b??0))>1.001)return false;
            }
            return true;
        }

        sealed class PitchEdits
        {
            readonly HashSet<JsonObject> retained=[];
            readonly List<(int left,int right)> touched=[];
            int written;
            void Mark(JsonObject row){
                int pos=Number(row,"pos");touched.Add((pos,pos+Number(row,"duration")));
            }
            internal void Update(JsonObject row,Note note,JsonObject? source,PitchEnvelope? prior)
            {
                if(source!=null)retained.Add(source);
                var curve=note.Tune.Pitch;
                // Projects saved before the piano roll knew about direct
                // pitches carry only the unmodified copy in the VST state.
                if(curve==null&&note.Vocaloid is {CurveKnown:false})curve=prior;
                int duration=Number(row,"duration");
                bool moved=source!=null&&(Number(source,"pos")!=Number(row,"pos")||Number(source,"number")!=note.Pitch);
                bool resized=source!=null&&Number(source,"duration")!=duration;
                if(Equals(prior,curve)&&(!moved&&!resized||row["directPitches"]==null))return;
                if(source!=null)Mark(source);
                Mark(row);
                if(row["directPitches"] is {} existing&&existing is not JsonArray)
                    throw new InvalidDataException("ピッチデータの形式が異なるため、カーブを保持しました。");
                if(curve==null){row.Remove("directPitches");return;}
                // Include each hand-drawn point plus intermediate samples in
                // 480-PPQ time. Terminate explicitly to leave the next note free.
                var times=new SortedSet<int>{0,duration-1};
                foreach(var p in curve.Points)times.Add((int)Math.Round(p.At*(duration-1d)/1000));
                int step=Math.Max(4,(duration+511)/512);
                for(int t=step;t<duration;t+=step)times.Add(t);
                written+=times.Count+1;
                if(written>240000)throw new InvalidDataException("ピッチの点が多すぎます。編集範囲を分けてください。");
                var samples=new JsonArray();
                foreach(int tick in times)samples.Add(new JsonObject{
                    ["pos"]=tick,["value"]=(int)Math.Round(curve.Evaluate(tick/(double)Math.Max(1,duration-1))*100)*.01m
                });
                samples.Add(new JsonObject{["pos"]=duration,["value"]="ZeroPitch"});
                row["directPitches"]=samples;
            }

            // Remove only stale copies of an edited time span, never another
            // note's own pitch or a mirrored stroke outside those spans.
            internal void Finish(JsonArray result,JsonArray source)
            {
                foreach(var node in source)if(node is JsonObject row&&!retained.Contains(row)&&row["directPitches"]!=null)Mark(row);
                if(touched.Count==0)return;
                var spans=new List<(int left,int right)>();
                foreach(var r in touched.OrderBy(r=>r.left)){
                    if(spans.Count==0||spans[^1].right<r.left)spans.Add(r);
                    else spans[^1]=(spans[^1].left,Math.Max(spans[^1].right,r.right));
                }
                bool InStroke(long pos){
                    int lo=0,hi=spans.Count;
                    while(lo<hi){int mid=(lo+hi)/2;if(spans[mid].right<=pos)lo=mid+1;else hi=mid;}
                    return lo<spans.Count&&spans[lo].left<=pos;
                }
                foreach(var row in result.OfType<JsonObject>()){
                    if(row["directPitches"] is not JsonArray points)continue;
                    int from=Number(row,"pos"),length=Number(row,"duration");
                    var keep=new List<JsonNode?>();
                    foreach(var entry in points){
                        if(entry is JsonObject obj){
                            int at=Number(obj,"pos",int.MinValue);
                            if(at!=int.MinValue&&(at<0||at>=length)){
                                bool stop=obj["value"] is JsonValue v&&v.TryGetValue<string>(out var text)&&text=="ZeroPitch";
                                if(!(stop&&at==length)&&InStroke((long)from+at-(stop?1:0)))continue;
                            }
                        }
                        keep.Add(entry);
                    }
                    if(keep.Count==points.Count)continue;
                    points.Clear();foreach(var entry in keep)points.Add(entry);
                    if(points.Count==0)row.Remove("directPitches");
                }
            }
        }
    }
}
