using Microsoft.Win32;
using System.Windows.Shell;
using System.Windows.Threading;
namespace OtoLoom;

public partial class Studio:Window
{
    public Song Song=Song.Demo();
    public int Index;
    public Track Current=>Song.Tracks[Index];
    public HashSet<Note> Selected=[];
    List<Note> clipboard=[];
    public readonly Synth Audio=new();
    public readonly Arrangement Timeline;
    public readonly PianoRoll Roll;
    public readonly DockWorkspace Workspace;
    public int PositionTick=>Math.Min(Song.Duration,Audio.Tick);
    public int GridTicks=24,LengthTicks=48,DefaultVel=94;
    public static readonly int[] Units=[384,192,96,48,32,24,16,12];
    public static string Unit(int n)=>n switch{32=>"1/8 T",16=>"1/16 T",_=>"1/"+(Bar/n)};
    record State(Song Song,int Track,long Id);
    readonly List<State> past=[],future=[];
    long revision,counter,saved;
    string? file;
    string title="星のしずく  (デモ)";
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(32)};
    readonly bool testing;
    bool wasPlaying;
    CancellationTokenSource? rendering;
    public Studio(bool test=false)
    {
        testing=test;
        Title="OtoLoom";Icon=Logo();FontFamily=Face;FontSize=13;Background=B(Base);Foreground=B(Ink);
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        Width=Math.Min(1490,SystemParameters.WorkArea.Width*.94);Height=Math.Min(925,SystemParameters.WorkArea.Height*.94);
        MinWidth=960;MinHeight=620;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=34,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        if(!test&&SystemParameters.WorkArea.Height<=900)WindowState=WindowState.Maximized;
        Timeline=new(this);Roll=new(this);Workspace=new(this);
        BuildUI();
        Workspace.Restore(!test);
        RefreshAll();
        Loaded+=(_,_)=>{Roll.Center();timer.Start();};
        timer.Tick+=(_,_)=>{
            if(Audio.Playing||wasPlaying)
            {
                int tick=PositionTick;Timeline.Follow(tick);Roll.Follow(tick);Transport();
                wasPlaying=Audio.Playing;
            }
            foreach(var m in meters)m.InvalidateVisual();
        };
        PreviewKeyDown+=Keys;
        Closing+=(_,e)=>{
            if(testing)return;
            if(rendering!=null){Status("書き出しの完了を待つか、キャンセルしてください。");e.Cancel=true;return;}
            e.Cancel=!Confirm();if(!e.Cancel)Workspace.Save();
        };
        Closed+=(_,_)=>{timer.Stop();Audio.Dispose();};
        AllowDrop=true;
        DragOver+=(_,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effects=DragDropEffects.Copy;};
        Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length>0)Open(paths[0]);};
    }
    public void Status(string text)=>status.Text=text;
    public void Checkpoint()
    {
        past.Add(new(Song.Copy(),Index,revision));
        int capacity=Math.Clamp(250000/Math.Max(1,Song.Tracks.Sum(t=>t.Notes.Count)),3,70);
        if(past.Count>capacity)past.RemoveRange(0,past.Count-capacity);
        future.Clear();revision=++counter;
    }
    public void Undo(bool redo=false)
    {
        var src=redo?future:past;var dest=redo?past:future;
        if(src.Count==0)return;
        dest.Add(new(Song,Index,revision));
        (Song,Index,revision)=src[^1];src.RemoveAt(src.Count-1);
        Selected.Clear();RefreshAll();Roll.Center();Timeline.Reveal();
        Status(redo?"やり直しました":"元に戻しました");
    }
    void RefreshAll()
    {
        Audio.SetSong(Song);UpdateTitle();Transport();Inspector();Mixer();UpdateSelection();
        lenBtn.Content=Unit(LengthTicks)+"  ▾";gridBtn.Content=Unit(GridTicks)+"  ▾";
        barsBtn.Content=Song.Bars+" 小節  ▾";
    }
    void UpdateTitle()
    {
        Title=(saved==revision?"":"* ")+title+"   —   OtoLoom";
        project.Text=(saved==revision?"":"●  ")+title;
        undoBtn.IsEnabled=past.Count>0;redoBtn.IsEnabled=future.Count>0;
    }
    public void Commit()
    {
        Song.Bars=Math.Max(Song.RequiredBars,Song.Bars);
        RefreshAll();
    }
    public void Edit(Action action){Checkpoint();action();Commit();}
    public void UpdateSelection()
    {
        Roll.InvalidateVisual();Timeline.InvalidateVisual();
        selection.Text=Selected.Count==0?$"{Current.Name}   /   {Current.Notes.Count} ノート":$"{Selected.Count} ノート選択中";
        selection.Foreground=B(Current.Tint);
        if(Selected.Count==1)
        {
            var n=Selected.First();
            Status($"{KeyName(n.Pitch,Current.Sound==11)}     位置  {Position(n.Tick)}     長さ  {n.Length} tick     ベロシティ  {n.Velocity}");
        }
    }
    public void SelectTrack(int i)
    {
        Index=i;Selected.Clear();RefreshAll();Timeline.Reveal();Roll.Center();Status(Current.Name+"  ・  "+Sounds[Current.Sound]);
    }
    public void Toggle(int i,bool solo)=>Edit(()=>{var t=Song.Tracks[i];if(solo)t.Solo=!t.Solo;else t.Mute=!t.Mute;});
    void AddTrack(int sound=0,bool duplicate=false)
    {
        if(Song.Tracks.Count>=64){Status("トラックは最大 64 本です。");return;}
        Checkpoint();
        var t=duplicate?Current.Copy():new Track{Sound=sound,Name=Sounds[sound]};
        if(duplicate)t.Name=t.Name[..Math.Min(36,t.Name.Length)]+" コピー";
        t.Color=Song.Tracks.Count%Music.Colors.Length;
        Song.Tracks.Add(t);SelectTrack(Song.Tracks.Count-1);
    }
    void RemoveTrack()
    {
        if(Song.Tracks.Count==1)return;
        Checkpoint();Song.Tracks.RemoveAt(Index);SelectTrack(Math.Min(Index,Song.Tracks.Count-1));
    }
    void ShiftTrack(int delta)
    {
        int i=Index+delta;if(i<0||i>=Song.Tracks.Count)return;
        Checkpoint();var t=Current;Song.Tracks.RemoveAt(Index);Song.Tracks.Insert(i,t);SelectTrack(i);
    }
    public void Rename()
    {
        var name=Prompt("トラック名",Current.Name,40)?.Trim();
        if(!string.IsNullOrEmpty(name))Edit(()=>Current.Name=name);
    }
    public void DeleteNotes()
    {
        if(Selected.Count==0)return;
        Edit(()=>{Current.Notes.RemoveAll(Selected.Contains);Selected.Clear();});Status("ノートを削除しました");
    }
    void CopyNotes(bool cut=false)
    {
        if(Selected.Count==0)return;
        clipboard=Selected.Select(n=>n.Copy()).ToList();
        if(cut)DeleteNotes();
        Status($"{clipboard.Count} ノートを"+(cut?"切り取りました":"コピーしました"));
    }
    void Paste(bool duplicate=false)
    {
        var list=duplicate?Selected.ToList():clipboard;
        if(list.Count==0)return;
        int start=list.Min(n=>n.Tick),last=list.Max(n=>n.End);
        int at=duplicate?((last+GridTicks-1)/GridTicks*GridTicks):Snap(PositionTick,GridTicks);
        if(at+last-start>Limit){Status("512 小節を超えます。");return;}
        Edit(()=>{
            Selected.Clear();
            foreach(var n in list){var copy=n.Copy();copy.Tick+=at-start;Current.Notes.Add(copy);Selected.Add(copy);}
        });
        Roll.Follow(at);Roll.Center();
    }
    void All(){Selected.Clear();Selected.UnionWith(Current.Notes);UpdateSelection();}
    void ChangeNotes(Action<Note> change)
    {
        if(Selected.Count>0)Edit(()=>{foreach(var n in Selected)change(n);});
    }
    void MoveNotes(int ticks,int pitch)
    {
        if(Selected.Any(n=>n.Tick+ticks<0||n.End+ticks>Limit||n.Pitch+pitch<0||n.Pitch+pitch>127))return;
        ChangeNotes(n=>{n.Tick+=ticks;n.Pitch+=pitch;});
        if(Selected.Count!=0){Roll.Follow(Selected.Min(n=>n.Tick));if(pitch!=0)Preview(Selected.First().Pitch);}
    }
    void Quantize()=>ChangeNotes(n=>n.Tick=Math.Min(Snap(n.Tick,GridTicks),Limit-n.Length));
    void Velocity()
    {
        if(Number("ベロシティ",Selected.FirstOrDefault()?.Velocity??DefaultVel,1,127) is int v){DefaultVel=v;ChangeNotes(n=>n.Velocity=v);}
    }
    public void Seek(int tick,Board? source=null)
    {
        tick=Math.Clamp(tick,0,Song.Duration);Audio.Seek(tick);
        if(source!=Roll)Roll.Follow(tick);
        if(source!=Timeline)Timeline.Follow(tick);
        Roll.InvalidateVisual();Timeline.InvalidateVisual();Transport();
    }
    public void Preview(int pitch,int? velocity=null)
    {
        if(testing||Audio.Playing)return;
        try{Audio.Preview(Current,pitch,velocity??DefaultVel);}catch(Exception e){Status("試聴できません　"+e.Message);}
    }
    void PlayPause()
    {
        try{if(Audio.Playing)Audio.Pause();else Audio.Play();Transport();}
        catch(Exception e){Error(e);}
    }
    void Stop(){Audio.Pause(true);Seek(0);}
    void Tempo(int bpm){if(bpm>=30&&bpm<=300&&bpm!=Song.Bpm)Edit(()=>Song.Bpm=bpm);}
    void SetBars()
    {
        if(Number("曲の長さ（小節）",Song.Bars,Song.RequiredBars,512) is int n)Edit(()=>Song.Bars=n);
    }
    bool Confirm()
    {
        if(revision==saved)return true;
        var answer=MessageBox.Show(this,"「"+title+"」の変更を保存しますか？","OtoLoom",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
        return answer==MessageBoxResult.No||answer==MessageBoxResult.Yes&&Save();
    }
    public void New(bool demo=false)
    {
        if(Confirm())Reset(demo?Song.Demo():new Song(),demo?"星のしずく  (デモ)":"無題",null);
    }
    void Reset(Song song,string name,string? path)
    {
        Stop();Song=song;Index=0;Selected.Clear();file=path;title=name;
        past.Clear();future.Clear();saved=revision=counter=0;
        Timeline.Zoom(0);Roll.Zoom(0);Timeline.Reveal();RefreshAll();Roll.Center();Status("クリックで入力　・　右クリックで削除　・　Space で再生");
    }
    const string ProjectFilter="OtoLoom プロジェクト|*.otoloom";
    void Browse(bool midi=false)
    {
        var dlg=new OpenFileDialog{Filter=ProjectFilter+"|MIDI ファイル|*.mid;*.midi",FilterIndex=midi?2:1};
        if(dlg.ShowDialog(this)==true)Open(dlg.FileName);
    }
    public void Open(string path)
    {
        if(!Confirm())return;
        try
        {
            bool midi=Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi";
            var song=midi?MidiIO.Read(path):Song.Load(path);
            Reset(song,Path.GetFileNameWithoutExtension(path),midi?null:path);
            if(midi){revision=++counter;UpdateTitle();Status("MIDI 読み込み完了　・　先頭テンポと 4/4 拍子で再生します");}
        }catch(Exception ex){Error(ex);}
    }
    void Error(Exception e)=>MessageBox.Show(this,e.Message,"OtoLoom",MessageBoxButton.OK,MessageBoxImage.Warning);
    bool Save(bool force=false)
    {
        string? path=file;
        if(path==null||force)
        {
            var dlg=new SaveFileDialog{Filter=ProjectFilter,FileName=title,DefaultExt=".otoloom"};
            if(dlg.ShowDialog(this)!=true)return false;
            path=dlg.FileName;
        }
        try{Song.Save(path);file=path;title=Path.GetFileNameWithoutExtension(path);saved=revision;UpdateTitle();Status("保存しました　"+path);return true;}
        catch(Exception ex){Error(ex);return false;}
    }
    async void Export(bool midi)
    {
        if(rendering!=null)return;
        var dlg=new SaveFileDialog{FileName=title,Filter=midi?"標準 MIDI ファイル|*.mid":"WAV オーディオ (44.1 kHz / 16 bit ステレオ)|*.wav",DefaultExt=midi?".mid":".wav"};
        if(dlg.ShowDialog(this)!=true)return;
        var song=Song.Copy();string path=dlg.FileName;
        if(midi)
        {
            try{MidiIO.Save(song,path);Status("MIDI を保存しました　"+path);}catch(Exception ex){Error(ex);}
            return;
        }
        using var cts=rendering=new();cancelBtn.Visibility=Visibility.Visible;
        try
        {
            var progress=new Progress<int>(n=>Status($"WAV 書き出し中    {n}%"));
            await Task.Run(()=>Synth.Export(song,path,progress,cts.Token));
            Status("WAV を保存しました　"+path);
        }catch(OperationCanceledException){Status("書き出しを中止しました");}
        catch(Exception ex){Error(ex);}
        finally{rendering=null;cancelBtn.Visibility=Visibility.Collapsed;}
    }
}
