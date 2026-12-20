using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal VisualPanel VisualTool{get;private set;}=null!;
    internal string FilmTitle=>title=="無題"?"":title;
    void BuildVisualizer()
    {
        VisualTool=new(this);
        Workspace.AddTool("visual","楽曲ビジュアライザー","\uE9D9",VisualTool,"arrange");
        ModelChanged+=VisualTool.Sync;
        VisualTool.Play.Click+=(_,_)=>PlayPause();
        VisualTool.Export.Click+=(_,_)=>ExportVideoSettings(false);
    }
    internal void SetVisualStyle(VisualStyle value)
    {
        if(!value.Valid())throw new InvalidDataException("映像の配色と設定値を確認してください。");
        if(value==(Song.Visuals??new()))return;
        Checkpoint();Song.Visuals=value;
        UpdateTitle();ModelChanged?.Invoke();
    }
}

internal sealed class VisualPanel:DockPanel
{
    readonly Studio s;
    readonly Button mode,palette,lyrics;
    FilmScript? subtitles;
    readonly CheckBox glow,particles,headline,progress,sections;
    readonly TextBox title,credit;
    readonly ValueBox gain,release,count;
    readonly TextBlock state;
    internal readonly Button Play,Export;
    internal readonly SpectralArt Art;
    VisualStyle Options=>s.Song.Visuals??new();
    long last;
    bool listening;
    int lastPosition=-1;
    internal VisualPanel(Studio studio)
    {
        s=studio;Background=B(Bg);
        var top=Toolbar(this);
        Play=top.Put(Btn(Glyph("\uE768",14,Dark),()=>{},"再生 / 一時停止",32,25,Accent),margin:3);
        mode=top.Put(Picker(148,()=>ToolsUI.List(Enumerable.Range(0,VisualStyle.Modes.Length),n=>VisualStyle.Modes[n],Options.Mode,
            n=>Set(Options with{Mode=n}))),margin:2);
        palette=top.Put(Picker(122,Themes,"映像のテーマカラー"),margin:2);
        top.Put(Divider());
        top.Put(Label("感度",11.5,Muted),margin:3);
        gain=top.Put(new ValueBox(10,300,105,54,"音の変化に対する反応の強さ"),margin:1);
        top.Put(Label("滑らかさ",11.5,Muted),margin:4);
        release=top.Put(new ValueBox(0,100,54,51,"音が小さくなったときの残り方"),margin:1);
        top.Put(Label("密度",11.5,Muted),margin:4);
        count=top.Put(new ValueBox(12,160,72,53,"バーや粒子の数"),margin:1);
        gain.Edited+=n=>Set(Options with{Sensitivity=n});release.Edited+=n=>Set(Options with{Smoothing=n});count.Edited+=n=>Set(Options with{Density=n});
        glow=top.Put(Check("光",true,n=>Set(Options with{Glow=n})),margin:5);
        particles=top.Put(Check("星",true,n=>Set(Options with{Particles=n})),margin:5);
        Export=top.Put(Btn(Pair("\uE714","動画 MP4…",Accent,12),()=>{},"映像、音声、出力範囲を選んで保存",111,25,Edge),margin:4);
        var foot=Row();foot.Margin=new(5,3,5,3);this.Put(Scroll(foot,true),Dock.Bottom);
        headline=foot.Put(Check("曲名",true,n=>Set(Options with{ShowTitle=n})),margin:4);
        TextBox FieldText(double width,string help)
        {
            var b=foot.Put(new TextBox{MaxLength=100,ToolTip=help,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,
                Width=width,FontSize=12,Height=25,Padding=new(5,0,5,0),VerticalContentAlignment=VerticalAlignment.Center},margin:2);
            b.LostKeyboardFocus+=(_,_)=>Labels();
            b.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){Labels();e.Handled=true;}};
            return b;
        }
        title=FieldText(176,"空欄にするとプロジェクト名を使います。");
        foot.Put(Label("アーティスト",11.5,Muted),margin:3);
        credit=FieldText(139,"歌手名・作者名・サブタイトル");
        progress=foot.Put(Check("再生バー",true,n=>Set(Options with{Progress=n})),margin:7);
        sections=foot.Put(Check("区間名",false,n=>Set(Options with{Sections=n}),"タイムスタンプの名前を映像に表示します。"),margin:4);
        lyrics=foot.Put(Btn("歌詞字幕…",OpenCaptions,"歌詞のトラック・色送り・表示用の歌詞を設定",119,24,Edge),margin:4);
        state=foot.Put(Label("停止中　・　見本を表示",11,Muted),margin:5);
        Art=this.Put(new SpectralArt{Margin=new(3,0,3,0)});
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();};
    }
    void OpenCaptions()
    {
        var dialog=new LyricsWindow(Window.GetWindow(this)??s,s.Song,Options.Lyrics);
        if(dialog.ShowDialog()==true)Set(Options with{Lyrics=dialog.Result});
    }
    void Labels()
    {
        if(title==null||credit==null)return;
        Set(Options with{Title=title.Text.Trim(),Artist=credit.Text.Trim()});
    }
    internal void Set(VisualStyle options)=>s.SetVisualStyle(options);
    ContextMenu Themes()=>DesignMenu(s,Options,Set);
    internal static ContextMenu DesignMenu(Studio s,VisualStyle options,Action<VisualStyle> apply)
    {
        var menu=ToolsUI.List(Enumerable.Range(0,VisualStyle.Palettes.Length),i=>VisualStyle.Palettes[i].Name,
            options.Color==null?options.Palette:-1,i=>apply(options with{Palette=i,Color=null}));
        for(int i=0;i<menu.Items.Count;i++){
            var theme=VisualStyle.Palettes[i];
            ((MenuItem)menu.Items[i]).Icon=new Border{Width=16,Height=13,Background=new LinearGradientBrush(Raw(theme.A).Color,Raw(theme.C).Color,30)};
        }
        menu.Items.Add(new Separator());
        var track=new MenuItem{Header="選択トラックの色を使う",IsChecked=options.Color!=null,Icon=new Border{Width=16,Height=13,Background=B(s.Current.Tint)}};
        track.Click+=(_,_)=>apply(options with{Color=s.Current.Tint});menu.Items.Add(track);
        return menu;
    }
    internal void Sync()
    {
        if(!IsVisible)return;
        var o=Options;
        Name(mode,VisualStyle.Modes[o.Mode],Accent);Name(palette,o.Color==null?VisualStyle.Palettes[o.Palette].Name:"トラック色",o.Color??Ink);
        gain.Value=o.Sensitivity;release.Value=o.Smoothing;count.Value=o.Density;
        glow.IsChecked=o.Glow;particles.IsChecked=o.Particles;
        headline.IsChecked=o.ShowTitle;progress.IsChecked=o.Progress;sections.IsChecked=o.Sections;
        if(!title.IsKeyboardFocused)title.Text=o.Title;
        if(!credit.IsKeyboardFocused)credit.Text=o.Artist;
        title.IsEnabled=credit.IsEnabled=o.ShowTitle;
        subtitles=o.Lyrics==null?null:new FilmScript(s.Song,o.Lyrics);
        lyrics.Content=o.Lyrics==null?"歌詞字幕…":"字幕　"+o.Lyrics.Label+"…";
        lyrics.Foreground=B(o.Lyrics==null?Ink:Accent);
        Art.SetPalette(o);Update(true);
    }
    internal void Update(bool force=false)
    {
        if(!IsVisible)return;
        int tick=s.PositionTick;
        bool live=s.Audio.Playing||s.Audio.PreviewSound!=-1;
        if(!force&&!live&&!listening&&tick==lastPosition)return;
        var options=Options;
        double seconds=s.Song.Clock.Sample(tick)/Synth.Rate;
        double ratio=seconds*Synth.Rate/Max(1,s.Song.Clock.Sample(s.Song.Duration));
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        if(live){
            if(!listening)Art.Sound.Clear();
            s.Audio.ReadMonitor(Art.Sound.Audio);
            Art.Sound.Analyze(options,seconds,last==0?.033:System.Diagnostics.Stopwatch.GetElapsedTime(last,now).TotalSeconds);
        }else{
            Art.Sound.Illustration(options);
        }
        if(live!=listening||force){
            state.Text=subtitles?.Lines.Length==0?"字幕の音符がありません":live?"再生音に連動":"停止中　・　見本を表示";
            state.Foreground=B(live?Accent:Muted);
        }
        ((TextBlock)Play.Content).Text=s.Audio.Playing?"\uE769":"\uE768";
        last=now;lastPosition=tick;listening=live;
        var mark=options.Sections?s.Song.Markers.Where(m=>m.Tick<=tick).MaxBy(m=>m.Tick):null;
        Art.Picture(s.FilmTitle,mark?.Name??"",ratio,seconds,subtitles?.Cue(s.Song.Frame(tick))??default);
    }
}
