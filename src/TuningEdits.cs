namespace OtoRoom;

public partial class Studio
{
    internal TuningPanel Tuner {get;private set;}=null!;
    void BuildTuner()
    {
        Tuner=new(this);
        Workspace.AddPanel("tune","手動調声","\uE9D9",Tuner,Row());
    }
    internal void OpenTuner()
    {
        if(EditingVocaloid){TuneVocaloid();return;}
        if(ClipSelection==null){
            var voices=SelectedVoices();
            if(voices.Length==0&&Item.Vocal)PickTuningNote();
            else if(voices.Length>0&&!voices.Any(Item.Notes.Contains)&&NoteOwner(voices[0]) is {} part)FocusRollItem(part);
        }
        Workspace.Activate("tune");Tuner.Refresh();
    }
    internal void PickTuningNote()
    {
        if(!Item.Vocal||ClipSelection!=null){Workspace.Activate("utau");return;}
        var ordered=VocalOrder().Where(n=>!VoiceCurve.Rest(n)).ToArray();
        var note=ordered.FirstOrDefault(n=>n.Tick<=PositionTick&&n.End>PositionTick)??
            ordered.FirstOrDefault(n=>n.Tick>=PositionTick)??ordered.LastOrDefault();
        if(note!=null)FocusLyric(note,null);
        else Workspace.Activate("utau");
    }
    internal async void TuneSelected(Action<Note> update)
    {
        var selected=SelectedVoices();
        if(selected.Length==0||loading!=null||rendering!=null||VstBusy)return;
        if(Audio.PreviewSound==Synth.PhrasePreview){Audio.StopPreview();UpdatePhrasePreview();}
        bool prepare=selected.Length>=24;
        void Apply(){
            Checkpoint();
            past[^1]=past[^1] with{Selection=SelectionIndices()};
            foreach(var n in selected)update(n);
            Commit();
            if(prepare)Tuner.Refit();
            Status($"手動調声　｜　歌声 {selected.Length} 音に反映しました。　{ShortcutText("voiceSolo")} で試聴");
        }
        if(prepare)await WarmNotes(selected,(_,copy)=>update(copy),Apply);
        else Apply();
    }
    internal VoiceCurve NoteCurve(MusicItem part,Note n)
    {
        if(Audio.VoiceOf(part) is {} line&&line.Curves.TryGetValue(n,out var detail))return detail.Curve;
        var order=part.Notes.OrderBy(x=>x.Tick).ToArray();
        int i=Array.IndexOf(order,n);
        order=VocalReading.Resolve(order,Song.Frame);
        var curve=VoiceCurve.Create(part,i<0?n:order[i],i>0?order[i-1]:null,i+1<order.Length?order[i+1]:null,Song.Frame(n.End)-Song.Frame(n.Tick),Song.Frame);
        return i<0?curve:curve with{Phrase=VocalPhrasing.Plan(part,order,Song.Frame)[i]};
    }
}

internal enum VocalControl { Pitch, Scoop, Attack, Fall, Depth, Rate, Start, Volume }
internal sealed record VocalSetting(VocalControl Id,string Label,int Low,int High,string Unit,string Help)
{
    internal static readonly VocalSetting[] All=[
        new(VocalControl.Pitch,"音程",-1200,1200,"cent","音符全体の高さ。100 cent で半音です。"),
        new(VocalControl.Scoop,"しゃくり",-1200,1200,"cent","歌い出しの高さ。マイナスで下から、プラスで上から入ります。"),
        new(VocalControl.Fall,"語尾",-1200,1200,"cent","音の終わりでどれだけ上げ下げするかを決めます。"),
        new(VocalControl.Depth,"深さ",0,200,"cent","ビブラートの幅。0 にすると自動の揺れも止まります。"),
        new(VocalControl.Rate,"速さ",20,120,"Hz","1 秒間に何回揺らすかを調整します。"),
        new(VocalControl.Start,"開始",0,100,"%","音符の長さに対するビブラート開始位置。0 % で先頭から、100 % で無効です。"),
        new(VocalControl.Attack,"しゃくり時間",10,500,"ms","歌い出しから目標音程に戻るまでの長さを調整します。"),
        new(VocalControl.Volume,"強さ",1,127,"","音符ごとの歌声の強さ（ベロシティ）を調整します。")];
    internal int Value(Note n,VoiceCurve curve)=>Id switch{
        VocalControl.Pitch=>n.Detune,
        VocalControl.Scoop=>(int)Math.Round(curve.Scoop),
        VocalControl.Attack=>n.Tune.AttackMs??Math.Clamp((int)Math.Round(curve.SlideSeconds*1000),10,500),
        VocalControl.Fall=>(int)Math.Round(curve.Release),
        VocalControl.Depth=>(int)Math.Round(curve.Depth),
        VocalControl.Rate=>(int)Math.Round(curve.Speed*10),
        VocalControl.Start=>(int)Math.Round(100*curve.VibratoOn/curve.Length),
        _=>n.Velocity
    };
    internal bool Inherits(Note n)=>Id switch{
        VocalControl.Scoop=>n.Slide==0&&!n.Tune.NoScoop,
        VocalControl.Attack=>!n.Tune.AttackMs.HasValue,
        VocalControl.Fall=>!n.Tune.Fall.HasValue,
        VocalControl.Depth=>n.Vibrato==0&&!n.Tune.Straight,
        VocalControl.Rate=>!n.Tune.RateTenths.HasValue,
        VocalControl.Start=>!n.Tune.StartPercent.HasValue,
        _=>false
    };
    internal string Display(int v)=>Id==VocalControl.Rate?(v/10d).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture):v.ToString();
    internal int? Parse(string text)
    {
        text=text.Normalize(System.Text.NormalizationForm.FormKC).Trim().Replace('−','-');
        if(!double.TryParse(text,System.Globalization.NumberStyles.AllowLeadingSign|System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture,out double number)||!double.IsFinite(number))return null;
        if(Id==VocalControl.Rate)number*=10;
        return number>=Low&&number<=High?(int)Math.Round(number):null;
    }
    internal void Apply(Note note,int? value)
    {
        if(value<Low||value>High)throw new ArgumentOutOfRangeException(nameof(value));
        switch(Id){
            case VocalControl.Pitch:note.Detune=value??0;break;
            case VocalControl.Scoop:
                note.Slide=value??0;note.ApplyTuning(note.Tune with{NoScoop=value==0});break;
            case VocalControl.Fall:note.ApplyTuning(note.Tune with{Fall=value});break;
            case VocalControl.Depth:
                note.Vibrato=value??0;note.ApplyTuning(note.Tune with{Straight=value==0});break;
            case VocalControl.Rate:note.ApplyTuning(note.Tune with{RateTenths=value});break;
            case VocalControl.Start:note.ApplyTuning(note.Tune with{StartPercent=value});break;
            case VocalControl.Attack:note.ApplyTuning(note.Tune with{AttackMs=value});break;
            case VocalControl.Volume:note.Velocity=value??94;break;
        }
    }
}
