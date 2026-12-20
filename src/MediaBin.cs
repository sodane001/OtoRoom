using Microsoft.Win32;
namespace OtoRoom;

public partial class Studio
{
    const string MaterialFormat="OtoRoom.MediaIndex";
    int dragMaterial=-1;
    void SetupDrop()
    {
        Timeline.AllowDrop=true;
        Timeline.DragOver+=(_,e)=>{
            if(dragMaterial<0||!e.Data.GetDataPresent(MaterialFormat))return;
            var point=e.GetPosition(Timeline);int? row=Timeline.CursorTrack(point);
            e.Effects=row.HasValue?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            if(row.HasValue)Status($"配置先　{row+1:00}  {Song.Tracks[row.Value].Name}　{Position(Timeline.DropTime(point.X))}");
        };
        Timeline.Drop+=(_,e)=>{
            if(dragMaterial<0||!e.Data.GetDataPresent(MaterialFormat))return;
            e.Handled=true;var point=e.GetPosition(Timeline);
            if(Timeline.CursorTrack(point) is int row)PlaceMaterial(dragMaterial,row,Timeline.DropTime(point.X));
        };
    }
    void MaterialRows(string[] query)
    {
        int pos=0;
        foreach(var entry in Song.Materials)
        {
            int id=pos++;
            string format=entry.Audio?.Source.Type??"MIDI";
            string details=entry.Audio is {} file?file.Seconds.ToString("0.00")+" 秒　"+file.Tags:
                entry.Parts.Count+" パート　"+entry.Parts.Sum(m=>m.Notes.Count)+" 音　"+entry.Bpm+" BPM"+(entry.Timing?.Changes.Length>0?"　♩+"+entry.Timing.Changes.Length:"");
            if(!query.All(q=>(entry.Name+" "+details+" "+format).Contains(q,StringComparison.OrdinalIgnoreCase)))continue;
            var row=mediaList.Put(new DockPanel{Height=48,Margin=new(4,2,4,1),Background=B("#323539")});
            row.Put(new Border{Width=3,Background=B(entry.Audio==null?"#AC9DE9":Accent)});
            row.Put(UI.Icon("\uE768",()=>{
                if(entry.Audio!=null)PreviewAudio(entry.Audio);
                else Audio.TryMidi(entry,!testing);
            },"試聴・停止",27,12,Accent));
            row.Put(UI.Icon("\uE8BB",()=>Edit(()=>Song.Materials.Remove(entry)),"素材一覧から外す。配置済みのアイテムは残ります",22,10),Dock.Right);
            row.Put(UI.Icon("\uE710",()=>PlaceMaterial(id,Index,Song.GridAt(PositionTick,GridTicks)),"選択したトラックの再生位置に追加",25,14),Dock.Right);
            if(entry.Timing!=null){
                var timing=row.Put(UI.Drop("♩ ▾",()=>MidiPlacement(id),"配置時に素材のテンポマップも使うか選べます。"),Dock.Right);
                timing.Width=38;timing.Padding=new(1);
            }
            var labels=new StackPanel();labels.Put(Label(entry.Name,12.5,Ink,true));labels.Put(Label(format+"　"+details,11,Muted));
            var grab=row.Put(Btn(labels,()=>Status("タイムラインにドラッグするか、＋ で配置できます。"),"ドラッグしてタイムラインに配置　"+entry.Name,double.NaN,47));
            grab.HorizontalContentAlignment=HorizontalAlignment.Stretch;grab.Cursor=Cursors.SizeAll;
            Point? origin=null;
            grab.PreviewMouseLeftButtonDown+=(_,e)=>origin=e.GetPosition(grab);
            grab.PreviewMouseMove+=(_,e)=>{
                if(origin==null||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(grab)-origin.Value).Length<5)return;
                origin=null;grab.ReleaseMouseCapture();dragMaterial=id;
                try{DragDrop.DoDragDrop(grab,new DataObject(MaterialFormat,id.ToString()),DragDropEffects.Copy);}
                finally{dragMaterial=-1;}
            };
            grab.PreviewMouseLeftButtonUp+=(_,_)=>origin=null;
        }
    }
    public bool PlaceMaterial(int material,int track,int at,bool useTempo=false)
    {
        if(material<0||material>=Song.Materials.Count||track<0||track>=Song.Tracks.Count||at<0||at>=Limit)return false;
        var entry=Song.Materials[material];
        if(entry.Audio is {} audio){
            if(useTempo)return false;
            if(Song.Clock.ClipEnd(at,audio.Frames)>Limit){Status("512 小節を超える音声です。");return false;}
            var c=audio.Copy();c.Tick=at;
            Edit(()=>{Index=track;Current.Clips.Add(c);Selected.Clear();ClipSelection=c;ItemFocus=false;});
        }else{
            Song? candidate=null;
            if(useTempo){
                if(Recorder.Active||entry.Timing==null||entry.Parts.Count==0){Status("録音を終了し、テンポ情報を含む MIDI 素材を選択してください。");return false;}
                try{candidate=entry.Timing.Overlay(Song,entry.Bpm,at,Math.Max(entry.Parts.Max(m=>m.End),entry.Timing.Duration));}
                catch(InvalidDataException ex){Status(ex.Message);return false;}
            }
            if(entry.Parts.Count==0||track+(entry.Lanes.Count==0?entry.Parts.Count-1:entry.Lanes.Max())>=64||entry.Parts.Any(m=>m.End>(candidate?.Limit??Limit)-at)){Status("64 トラックまたは 512 小節を超えます。");return false;}
            Checkpoint();
            if(candidate!=null)MaterialTiming.Install(Song,candidate);
            Index=track;ClipSelection=null;ItemFocus=true;Selected.Clear();
            for(int i=0;i<entry.Parts.Count;i++){
                var part=entry.Parts[i].Copy();
                int lane=track+entry.Lane(i);
                while(lane>=Song.Tracks.Count)Song.Tracks.Add(new Track{Name=part.Instrument,Color=Song.Tracks.Count%Music.Colors.Length});
                part.Name=entry.Name[..Math.Min(entry.Name.Length,96)]+" "+(i+1).ToString("00");
                part.Move(at+part.From);
                if(part.Span==0){part.Tick=part.From;part.Span=part.End-part.Tick;}
                PutPart(Song.Tracks[lane],part);
            }
            Commit();Roll.Center();Roll.Start=Song.MeasureAt(at).Start;
        }
        Timeline.Reveal();Timeline.Follow(at);Workspace.Activate("arrange");
        Status(entry.Name+(useTempo?" をテンポ・拍子と一緒に配置しました　":" を配置しました　")+Position(at));return true;
    }
    void BrowseMidiMaterials()
    {
        var dlg=new OpenFileDialog{Title="MIDI を音声素材ウィンドウに追加",Filter="MIDI シーケンス|*.mid;*.midi",Multiselect=true};
        if(dlg.ShowDialog(this)==true)_=ImportMaterials(dlg.FileNames);
    }
    void BrowseMaterials()
    {
        var dlg=new OpenFileDialog{Title="素材一覧に追加　｜　タイムラインにドラッグして配置",Filter="音声・MIDI|*.mp3;*.wav;*.mid;*.midi",Multiselect=true};
        if(dlg.ShowDialog(this)==true)_=ImportMaterials(dlg.FileNames);
    }
    public async Task<int> ImportMaterials(IEnumerable<string> paths,CancellationToken cancel=default,bool archive=true)
    {
        if(loading!=null||rendering!=null)return 0;
        using var cts=loading=CancellationTokenSource.CreateLinkedTokenSource(cancel);Busy(true);
        var added=new Song();
        try{
            var sources=Song.Sources.ToDictionary(a=>a.Key);
            long free=AudioAsset.MemoryLimit-sources.Values.Sum(a=>a.Cost);
            foreach(string path in paths){
                cts.Token.ThrowIfCancellationRequested();var name=Path.GetFileNameWithoutExtension(path);
                Status("素材を読み込み中　"+name);
                if(IsAudio(path)){
                    var data=await Task.Run(()=>AudioAsset.Read(path,cts.Token,free),cts.Token);
                    if(sources.TryGetValue(data.Key,out var previous))data=previous;
                    else{free-=data.Cost;sources.Add(data.Key,data);}
                    if(Song.Materials.All(m=>m.Audio?.AssetKey!=data.Key))added.RememberAudio(AudioClip.Create(data,name));
                }
                else if(Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi")
                {
                    added.RememberMidi(await Task.Run(()=>MidiIO.Read(path),cts.Token),name);
                    if(archive)await KeepOriginal(path,cts.Token);
                }
                else throw new InvalidDataException("MP3・WAV・MIDI を選択してください。");
            }
            if(archive)await KeepAudio(added.AllClips,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(added.Materials.Count>0)Edit(()=>Song.Materials.AddRange(added.Materials));
            mediaFilter.Clear();Workspace.Activate("media");Status($"素材一覧に {added.Materials.Count} 件追加　｜　タイムラインへドラッグして配置");return added.Materials.Count;
        }catch(OperationCanceledException){Status("読み込みを中止しました。");}
        catch(Exception e){Status("素材を読み込めません。"+e.Message);if(testing)throw;}
        finally{loading=null;Busy(false);}
        return 0;
    }
}
