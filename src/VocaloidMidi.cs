using System.Text;
using NAudio.Midi;
using Microsoft.Win32;
using Note=OtoRoom.Note;

namespace OtoRoom;

// VOCALOID's SMF import expects one melodic line per voice. Keep time from
// bar 1 so a phrase that starts after an intro stays aligned to the VSTi.
public static class VocaloidMidi
{
    static readonly Encoding StrictUtf8=new UTF8Encoding(false,true);
    public static string Decode(byte[] data)
    {
        try{return StrictUtf8.GetString(data).TrimStart('\uFEFF');}
        catch(DecoderFallbackException){return Kana.Japanese.GetString(data);}
    }
    const int Ppq=480;
    public static int Save(string path,Song song,IEnumerable<Note> notes,string defaultLyric="あ",int origin=0)
    {
        var voices=new List<List<Note>>();
        foreach(var n in notes.OrderBy(n=>n.Tick).ThenByDescending(n=>n.Pitch)){
            if(n.Tick<origin)throw new InvalidDataException("歌声の開始位置より前の音があります。曲頭から書き出してください。");
            var line=voices.FirstOrDefault(v=>v[^1].End<=n.Tick);
            if(line==null){
                if(voices.Count>=64)throw new InvalidDataException("音の重なりが 64 声を超えています。範囲を絞ってください。");
                voices.Add(line=[]);
            }
            line.Add(n);
        }
        if(voices.Count==0)throw new InvalidDataException("メロディのノートがありません。");
        var midi=new MidiEventCollection(1,Ppq);
        midi.AddTrack();
        MidiIO.WriteTime(midi,song,Ppq,origin);
        int track=0;
        foreach(var voice in voices){
            midi.AddTrack();track++;
            midi.AddEvent(new TextEvent($"OtoRoom Vocal {track}",MetaEventType.SequenceTrackName,0),track);
            foreach(var n in voice){
                long start=(long)(n.Tick-origin)*(Ppq/Beat);
                var lyric=string.IsNullOrWhiteSpace(n.Lyric)?defaultLyric:n.Lyric;
                if(!string.IsNullOrWhiteSpace(lyric)){
                    var bytes=Encoding.UTF8.GetBytes(lyric.ReplaceLineEndings(" ").Trim());
                    midi.AddEvent(new TextEvent("",MetaEventType.Lyric,start){Data=bytes},track);
                }
                var ev=new NoteOnEvent(start,1,n.Pitch,n.Velocity,n.Length*(Ppq/Beat));
                midi.AddEvent(ev,track);midi.AddEvent(ev.OffEvent,track);
            }
        }
        midi.PrepareForExport();
        Atomic(path,tmp=>MidiFile.Export(tmp,midi));
        return voices.Count;
    }
}

public partial class Studio
{
    async void VocaloidLyrics()
    {
        if(Vocaloid7.IsEditor(Item.Generator)&&!EditingVocaloid){Status("「歌声」から編集するパートを選んでください。");return;}
        if(ClipSelection!=null||Item.Drums||Item.Notes.Count==0){
            Status("先にメロディを選択してください。");return;
        }
        var selection=EditingVocaloid?VocalTargets(LyricScope.Selection):Selected.ToArray();
        var notes=(selection.Length>1?selection.AsEnumerable():Item.Notes).OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToList();
        if(selection.Length==1)notes=notes.SkipWhile(n=>n!=selection[0]).ToList();
        if(notes.Count==0){Status("このアイテムの音符を選んでください。");return;}
        var panel=new StackPanel();
        panel.Put(Label($"先頭 {Position(notes[0].Tick)}　・　対象 {notes.Count} 音",13,Accent,true));
        var info=panel.Put(Label(EditingVocaloid?"かなを音符ごとに区切ります。発音記号は「調声」で変更できます。":Item.Vocal?"かなを音符ごとに区切ります。連続音の原音名は [a か] のように指定します。":"ひらがなは自動で区切ります。スペースで区切ると 1 区切りを 1 音に割り当てます。",12,Muted));
        info.TextWrapping=TextWrapping.Wrap;info.Margin=new(0,6,0,9);
        var text=panel.Put(new TextBox{Height=32,MaxLength=8000,Text=Item.Vocal?KeepWords(notes.Select(n=>n.Lyric??"あ")):string.Join(" ",notes.Select(n=>n.Lyric??"")).Trim()});
        var count=panel.Put(Label("",12,Muted));count.Margin=new(0,8,0,0);
        void Update(){
            var words=Item.Vocal||EditingVocaloid?Kana.SingingWords(text.Text,Item.Vocal?Item.ResolveVoice():null,notes[0].Pitch):Kana.Split(text.Text);
            count.Text=$"{words.Length} 音分　"+(words.Length>notes.Count?$"末尾の {words.Length-notes.Count} 音分は入りません":"　"+string.Join(" ・ ",words.Take(12)));
        }
        text.TextChanged+=(_,_)=>Update();Update();
        var dlg=Dialog("歌詞を流し込む",panel,450);
        dlg.Loaded+=(_,_)=>{text.Focus();text.SelectAll();};
        if(dlg.ShowDialog()==true)await SubmitLyrics(text.Text);
    }
    void VocaloidMelody()
    {
        var sources=new List<(string Label,Note[] Notes,int Origin)>();
        void Add(string title,IEnumerable<Note> data,int origin=0){
            var line=data.OrderBy(n=>n.Tick).ToArray();
            if(line.Length>0)sources.Add(($"{title}　（{line.Length} 音）",line,origin));
        }
        if(ClipSelection==null){
            if(Vocaloid7.IsEditor(Item.Generator))Add("VOCALOID7 の編集パート",Item.Notes,Item.From);
            Add("選択ノート",Selected);
            Add("このアイテム　"+ItemLabel,Item.Notes);
        }
        foreach(var i in Enumerable.Range(0,Song.Tracks.Count).OrderBy(i=>i!=Index)){
            var track=Song.Tracks[i];
            Add($"トラック {i+1:00}　{track.Name}",track.Items.Where(m=>!m.Drums).SelectMany(m=>m.Notes));
        }
        if(sources.Count==0){
            const string missing="OtoRoom 側にノートのあるメロディを用意してください。VOCALOID7 内で作成した歌声の MIDI は、専用画面側でエクスポートできます。";
            Status(missing);
            if(!testing)MessageBox.Show(this,missing,"歌詞付き MIDI",MessageBoxButton.OK,MessageBoxImage.Information);
            return;
        }
        var panel=new StackPanel();
        panel.Put(Label("メロディを選択",13,Ink,true)).Margin=new(0,0,0,5);
        int source=0;
        string Info()=>sources[source].Label;
        var preview=Label("",12,Accent);
        var caption=Label(Info());
        void Update(){
            var notes=sources[source].Notes;caption.Text=Info();caption.ToolTip=caption.Text;
            preview.Text=$"{Song.TempoAt(notes[0].Tick)} BPM　 {Song.MeasureAt(notes[0].Tick).Signature} 拍子　 開始 {Position(notes[0].Tick)}　 歌詞あり {notes.Count(n=>!string.IsNullOrWhiteSpace(n.Lyric))} 音";
        }
        var pick=panel.Put(UI.Drop("",()=>MenuOf(sources.Select<(string Label,Note[] Notes,int Origin),(string,string,Action?)>((s,i)=>(s.Label,source==i?"✓":"",()=>{source=i;Update();})).ToArray())));
        pick.Background=B(Field);pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var label=new DockPanel();label.Put(Glyph("\uE70D",12),Dock.Right);label.Put(caption);pick.Content=label;
        panel.Put(preview).Margin=new(0,6,0,10);Update();
        var line=panel.Put(new DockPanel());
        var fill=line.Put(new TextBox{Text="あ",Height=26,Width=112,MaxLength=48},Dock.Right);
        line.Put(Label("歌詞が空のノートに入れる文字",12.5));
        var note=panel.Put(Label("「VOCALOID7 の編集パート」はアイテムの先頭、ほかは曲頭を基準にします。重なる音は別々の声部に分けます。\nVOCALOID7 の「ファイル → インポート」で保存した MIDI を選び、文字コードを UTF-8 にします。",12,Muted));
        note.Margin=new(0,13,0,0);note.TextWrapping=TextWrapping.Wrap;note.LineHeight=19;
        if(Dialog("VOCALOID7　｜　歌詞付き MIDI を書き出す",panel,454).ShowDialog()!=true)return;
        var dlg=new SaveFileDialog{Title="VOCALOID7 用のメロディを保存",FileName=title+" - Vocal",Filter="歌詞付き MIDI（UTF-8）|*.mid",DefaultExt=".mid"};
        if(!SetExportDirectory(dlg)||dlg.ShowDialog(this)!=true)return;
        try{
            var voices=VocaloidMidi.Save(dlg.FileName,Song,sources[source].Notes,fill.Text,sources[source].Origin);
            Status($"歌詞付き MIDI を保存　{voices} 声部　｜　VOCALOID7 の「ファイル → インポート」で読み込めます。");
        }catch(Exception e){Error(e);}
    }
}
