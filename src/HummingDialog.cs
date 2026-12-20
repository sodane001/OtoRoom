using Microsoft.Win32;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    void RecordHumming()
    {
        Workspace.Activate("record");
        Status(Recorder.Take==null?"伴奏を入れずに鼻歌を録音し、録音終了後に「鼻歌を採譜」を押してください。":"「鼻歌を採譜」でこの録音から音符を作れます。");
    }
    void OpenHumming()
    {
        var file=new OpenFileDialog{Title="鼻歌・単独の歌声を選択",Filter="音声ファイル|*.wav;*.mp3|WAV|*.wav|MP3|*.mp3"};
        if(file.ShowDialog(this)==true)_=Transcribe(null,file.FileName);
    }
    internal async Task Transcribe(AudioClip? source,string? path=null,CancellationToken? request=null)
    {
        if(loading!=null||rendering!=null||Recorder.Active||source==null&&path==null)return;
        if(Song.Tracks.Count>=64){Status("トラックは最大 64 本です。");return;}
        using var cts=loading=request.HasValue?CancellationTokenSource.CreateLinkedTokenSource(request.Value):new();
        var song=Song;int tick=PositionTick;
        Audio.StopPreview();Busy(true);
        try{
            Status("鼻歌を解析中…　伴奏のない単独の歌声に適しています。");
            var progress=new Progress<int>(n=>{if(loading==cts)Status($"鼻歌を解析中　{n}%");});
            var clip=source?.Copy()??AudioClip.Create(await Task.Run(()=>AudioAsset.Read(path!,cts.Token),cts.Token),
                Path.GetFileNameWithoutExtension(path!),tick);
            var pitch=clip.Correction??await Task.Run(()=>SingerAnalysis.Detect(clip,cts.Token,progress),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(song!=Song)return;
            if(pitch==null||!pitch.Regions.Any(n=>n.Meets(clip))){
                Status("音程を検出できません。伴奏を入れずに、少し長くはっきり歌ってください。");return;
            }
            Busy(false);loading=null;
            var view=new HummingDialog(this,clip,pitch,DefaultVoice);
            var dialog=Dialog("鼻歌から自動採譜",view,552);
            var ok=MelodyTools.Accept(dialog,"トラックを追加");
            view.CanApply=valid=>ok.IsEnabled=valid;ok.IsEnabled=view.Valid;
            dialog.Closed+=(_,_)=>Audio.StopPreview();
            if(dialog.ShowDialog()==true&&view.Valid&&song==Song)AddMelody(view.Result(),"鼻歌のメロディー","鼻歌を採譜");
            else Status("採譜を取り消しました。");
        }catch(OperationCanceledException){if(request.HasValue)throw;Status("鼻歌の解析を中止しました。");}
        catch(Exception e){if(testing||request.HasValue)throw;Error(e);}
        finally{if(loading==cts){loading=null;Busy(false);}}
    }
}

internal sealed class HummingDialog:StackPanel
{
    readonly Studio studio;
    readonly AudioClip clip;
    readonly SingerPitch pitch;
    readonly VoiceRef voice;
    readonly TextBlock summary=Label("",13,Accent,true);
    readonly TextBlock details=Label("",11.5,Muted);
    readonly MelodyGraph graph=new();
    internal readonly TextBox Words=new(){Height=28,MaxLength=8192};
    readonly Button play;
    int grid=24,minimum=80;
    internal bool Utau,Keep;
    Humming entry=new([],0,0);
    internal Action<bool>? CanApply;
    internal bool Valid {get;private set;}
    internal MusicItem Result()=>MelodyTools.ItemFor(entry.Notes,Utau?voice:null,"鼻歌");
    internal HummingDialog(Studio owner,AudioClip source,SingerPitch analysis,VoiceRef singer)
    {
        studio=owner;clip=source;pitch=analysis;voice=singer;
        var head=this.Put(new DockPanel());
        play=head.Put(Btn("▷  ピアノ試聴",()=>studio.PreviewMelody(entry.Notes),
            "最初の音から最大 10 秒。もう一度押すと停止します。",108,27,Edge),Dock.Right);
        head.Put(summary);
        this.Put(Label($"{clip.Name}　・　{clip.Seconds:0.0} 秒　・　開始 {studio.Song.Position(clip.Tick)}",11.7,Muted)).Margin=new(0,4,0,0);
        this.Put(graph);this.Put(details);
        var choices=this.Put(Row());choices.Margin=new(0,8,0,6);
        MelodyTools.Choice(choices,"追加先",new[]{false,true},Utau,x=>x?"UTAU  ／  "+voice.Name:"ピアノ",x=>{Utau=x;Refresh();},196);
        MelodyTools.Choice(choices,"リズムをそろえる",new[]{0,12,16,24,32,48,96},grid,x=>x==0?"歌ったまま":Studio.Unit(x),x=>{grid=x;Refresh();},139);
        MelodyTools.Choice(choices,"最短の音",new[]{50,80,120,180},minimum,x=>x+" ms",x=>{minimum=x;Refresh();},134);
        this.Put(Check("音程の揺れをカーブに残す",Keep,x=>{Keep=x;Refresh();},
            "採譜した基本音からの差を記録します。UTAU で再生したり、歌声の変換で VOCALOID7 に引き継げます。"));
        this.Put(Label("歌詞　　空欄の音には「あ」が入ります",12,Muted)).Margin=new(0,12,0,5);
        this.Put(Words);Words.TextChanged+=(_,_)=>UpdateWords();
        this.Put(ToolsUI.Note("元の音声はそのまま残り、音符は別トラックに追加されます。")).Margin=new(0,9,0,0);
        Refresh();
    }
    internal void Refresh()
    {
        studio.Audio.StopPreview();
        entry=Humming.Transcribe(studio.Song,clip,pitch,grid,minimum,Keep);UpdateWords();
    }
    void UpdateWords()
    {
        var notes=entry.Notes;
        play.IsEnabled=notes.Length!=0;
        var words=Kana.SingingWords(Words.Text,null,notes.FirstOrDefault()?.Pitch??60);
        Valid=notes.Length>0&&words.All(t=>t.Length<=128)&&words.Length<=notes.Length&&entry.Outside==0;
        for(int i=0;i<notes.Length;i++)notes[i].Lyric=i<words.Length?words[i]:"あ";
        graph.Show(notes);
        summary.Text=notes.Length==0?"音符を検出できません":$"{notes.Length} 音　　{KeyName(notes.Min(n=>n.Pitch))} 〜 {KeyName(notes.Max(n=>n.Pitch))}";
        details.Text=entry.Outside>0?"曲の上限を超えます。開始位置を前に移動するか、音声を短くしてください。":
            notes.Length==0?"最短の音を短くしてみてください。":
            words.Length>notes.Length?"歌詞が音符の数を超えています。":!Valid?"歌詞は 1 音あたり 128 文字までです。":
            $"短い音を {entry.Filtered} 個除外　・　歌詞 {words.Length} / {notes.Length}"+(Utau&&voice==VoiceLibrary.Unassigned?"　・　追加後に UTAU 音源を選択":"");
        details.Foreground=B(Valid?Muted:Hot);CanApply?.Invoke(Valid);
    }
}
