using System.Windows.Shell;
namespace OtoLoom;
public partial class Studio
{
    readonly TextBlock project=Label("",13,Muted),status=Label("クリックで入力　・　右クリックで削除　・　Space で再生",12,Muted),
        selection=Label("",12),time=Label("",18,Accent,true,Mono),clock=Label("",13,Muted,false,Mono);
    readonly StackPanel properties=new(){Margin=new(12,7,12,5)};
    readonly UniformGrid channels=new(){Rows=1};
    readonly List<Meter> meters=[];
    Button undoBtn=null!,redoBtn=null!,play=null!,click=null!,repeat=null!,bpmBtn=null!,cancelBtn=null!,gridBtn=null!,lenBtn=null!,barsBtn=null!;
    Meter stereo=null!;
    void BuildUI()
    {
        var root=new DockPanel();
        Content=root;
        var top=root.Put(new DockPanel{Height=39,Background=B("#191C22")},Dock.Top);
        top.Put(new Image{Source=Logo(),Width=24,Height=24,Margin=new(12,3,8,0)});
        top.Put(Label("OtoLoom",17,Ink,true)).Margin=new(0,2,15,0);
        var menus=top.Put(Row());
        WindowChrome.SetIsHitTestVisibleInChrome(menus,true);
        menus.Put(UI.Drop("ファイル",Files));menus.Put(UI.Drop("編集",NoteMenu));menus.Put(UI.Drop("トラック",TrackMenu));
        menus.Put(UI.Drop("ツール",Tools));menus.Put(UI.Drop("表示",WindowsMenu));menus.Put(UI.Drop("ヘルプ",()=>MenuOf(
            ("操作ガイド","F1",Help),("OtoLoom について","",()=>MessageBox.Show(this,"OtoLoom   "+UI.Version+"   開発版\n\nWindows x64  •  内蔵シンセサイザー\nNAudio  © Mark Heath   /   MIT License","OtoLoom")))));
        var buttons=top.Put(Row(),Dock.Right);WindowChrome.SetIsHitTestVisibleInChrome(buttons,true);
        buttons.Put(UI.Icon("\uE921",()=>WindowState=WindowState.Minimized,"最小化",45,11));
        var max=buttons.Put(UI.Icon("\uE922",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized,"最大化 / 元に戻す",45,11));
        StateChanged+=(_,_)=>{((TextBlock)max.Content).Text=WindowState==WindowState.Maximized?"\uE923":"\uE922";};
        buttons.Put(UI.Icon("\uE8BB",Close,"閉じる",46,12));
        top.Put(project,margin:15).HorizontalAlignment=HorizontalAlignment.Center;
        var strip=root.Put(new DockPanel{Height=55,Background=B("#242831"),Margin=new(0,0,0,5)},Dock.Top);
        var left=strip.Put(Row(),margin:10);
        left.Put(UI.Icon("\uE710",()=>New(),"新規作成  Ctrl+N",32,16));left.Put(UI.Icon("\uE8B7",()=>Browse(),"開く  Ctrl+O",32,16));
        left.Put(UI.Icon("\uE74E",()=>Save(),"保存  Ctrl+S",32,16));left.Put(Divider());
        undoBtn=left.Put(UI.Icon("\uE7A7",()=>Undo(),"元に戻す  Ctrl+Z"));
        redoBtn=left.Put(UI.Icon("\uE7A6",()=>Undo(true),"やり直す  Ctrl+Y"));
        var right=strip.Put(Row(),Dock.Right,14);
        stereo=right.Put(new Meter(Audio,64,true){Width=83,Height=19});
        right.Put(Divider());
        var export=right.Put(UI.Drop("",()=>MenuOf(("WAV オーディオ…","Ctrl+E",()=>Export(false)),("MIDI ファイル…","",()=>Export(true)))));
        export.Content=Pair("\uE898","書き出し  ▾",Dark);export.Background=B(Accent);export.Height=31;export.Padding=new(13,2,13,2);
        var mid=strip.Put(Row());mid.HorizontalAlignment=HorizontalAlignment.Center;
        mid.Put(UI.Icon("\uE892",()=>Seek(0),"先頭へ  Home",34,16));
        play=mid.Put(UI.Icon("\uE768",PlayPause,"再生 / 一時停止  Space",36,17,Dark),margin:4);
        play.Background=B(Accent);play.Height=33;
        mid.Put(UI.Icon("\uE71A",Stop,"停止",35,16));
        repeat=mid.Put(UI.Icon("\uE8EE",()=>{Audio.Loop=!Audio.Loop;Transport();},"ループ再生",33,17));
        click=mid.Put(UI.Icon("\uE916",()=>{Audio.Click=!Audio.Click;Transport();},"メトロノーム",33,16));
        var readout=Row();readout.Put(time,margin:11);readout.Put(clock,margin:8);
        mid.Put(Box(readout,Base,5),margin:12).Height=35;
        mid.Put(Label("BPM",11,Muted,true),margin:2);mid.Put(UI.Icon("\uE738",()=>Tempo(Song.Bpm-1),"テンポを下げる",24,11));
        bpmBtn=mid.Put(Btn("",ChangeBpm,"テンポを指定",43,28,Field));bpmBtn.FontSize=15;bpmBtn.FontWeight=FontWeights.SemiBold;
        mid.Put(UI.Icon("\uE710",()=>Tempo(Song.Bpm+1),"テンポを上げる",24,11));
        mid.Put(Divider());mid.Put(Label("4 / 4",13,Ink,true));
        var foot=root.Put(new DockPanel{Height=27,Background=B("#191C22")},Dock.Bottom);
        foot.Put(Glyph("\uE946",13,Muted),margin:9);
        foot.Put(Label("OtoLoom   "+UI.Version+"   DEV",11,Muted,true),Dock.Right,12);
        foot.Put(Divider(),Dock.Right);
        foot.Put(Label("44.1 kHz   /   Stereo",11,Muted),Dock.Right,7);
        foot.Put(selection,Dock.Right,15).MaxWidth=240;
        cancelBtn=foot.Put(Btn("中止",()=>rendering?.Cancel(),null,50,22,Edge),Dock.Right);
        cancelBtn.Visibility=Visibility.Collapsed;
        foot.Put(status);
        root.Put(Workspace);
        var a=Row();
        a.Put(Divider());
        a.Put(Btn(Pair("\uE710","トラック",Ink,12),()=>AddTrack(),"トラックを追加  Ctrl+T"));
        a.Put(UI.Icon("\uE8C8",()=>AddTrack(0,true),"トラックを複製",28,13,Muted));
        a.Put(UI.Icon("\uE74D",RemoveTrack,"トラックを削除",28,13,Muted));
        a.Put(Divider());
        barsBtn=a.Put(Btn("",SetBars,"曲の長さを変更",79,23,Field));
        ZoomButtons(a,Timeline);
        Workspace.AddPanel("arrange","タイムライン","\uE8EF",Timeline,a);
        var r=Row();
        r.Put(Divider());
        Button pointer=null!,draw=null!,ghost=null!;
        void Mode(bool select){Roll.Pointer=select;Mark(pointer,select);Mark(draw,!select);}
        draw=r.Put(UI.Icon("\uE70F",()=>Mode(false),"ノートを描く",29,14));
        pointer=r.Put(UI.Icon("\uE762",()=>Mode(true),"範囲選択",29,14));Mode(false);
        ghost=r.Put(UI.Icon("\uE7B3",()=>{Roll.Ghost=!Roll.Ghost;Mark(ghost,Roll.Ghost);Roll.InvalidateVisual();},"他のトラックを透かして表示",30,15,Muted));
        r.Put(Divider());
        r.Put(Label("グリッド",11.5,Muted),margin:6);
        gridBtn=r.Put(UI.Drop("",()=>MenuOf(Units.Select<int,(string,string,Action?)>(n=>(Unit(n),"",(Action?)(()=>{GridTicks=n;gridBtn.Content=Unit(n)+"  ▾";Roll.InvalidateVisual();}))).ToArray())));
        r.Put(Label("音長",11.5,Muted),margin:8);
        lenBtn=r.Put(UI.Drop("",()=>MenuOf(Units.Select<int,(string,string,Action?)>(n=>(Unit(n),"",(Action?)(()=>{LengthTicks=n;lenBtn.Content=Unit(n)+"  ▾";ChangeNotes(note=>note.Length=Math.Min(n,Limit-note.Tick));}))).ToArray())));
        foreach(var btn in new[]{gridBtn,lenBtn}){btn.Width=72;btn.Height=23;btn.Background=B(Field);}
        r.Put(Btn("＋ コード",Chord,"コードを挿入  C"),margin:5);
        ZoomButtons(r,Roll);
        Workspace.AddPanel("roll","ピアノロール","\uE8F1",Roll,r);
        var inspect=new ScrollViewer{Content=properties,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
        Workspace.AddPanel("track","プロパティ","\uE9E9",inspect,Row());
        var mix=new ScrollViewer{Content=channels,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        Workspace.AddPanel("mix","ミキサー","\uE9D9",mix,Row());
    }
    static void ZoomButtons(StackPanel row,Board b)
    {
        row.Put(Divider());
        row.Put(UI.Icon("\uE71F",()=>b.Zoom(-1),"縮小",29,13,Muted));
        row.Put(UI.Icon("\uE71E",()=>b.Zoom(1),"拡大",29,13,Muted));
        row.Put(UI.Icon("\uE740",()=>b.Zoom(0),"標準倍率",29,13,Muted));
    }
    void Transport()
    {
        int pos=PositionTick;
        time.Text=Position(pos);var span=TimeSpan.FromSeconds(pos*60.0/(Beat*Song.Bpm));clock.Text=$"{(int)span.TotalMinutes:00}:{span.Seconds:00}.{span.Milliseconds/10:00}";
        bpmBtn.Content=Song.Bpm.ToString();((TextBlock)play.Content).Text=Audio.Playing?"\uE769":"\uE768";
        Mark(repeat,Audio.Loop);Mark(click,Audio.Click);
    }
    void Inspector()
    {
        var t=Current;properties.Children.Clear();
        DockPanel Line(string name,double h=32)
        {
            var line=properties.Put(new DockPanel{Height=h});
            line.Put(Label(name,12.5,Muted)).Width=81;return line;
        }
        void Heading(string text)
        {
            var row=properties.Put(new DockPanel{Height=26});
            row.Put(Label(text,11.5,"#BFC8D7",true)).Margin=new(0,0,10,0);
            row.Put(new Border{Height=1,Background=B(Edge)});
        }
        var row=properties.Put(new DockPanel{Height=36});
        var color=row.Put(UI.Drop("",()=>MenuOf(Music.Colors.Select<string,(string,string,Action?)>((c,i)=>("●   "+new[]{"ミント","ラベンダー","ブルー","オレンジ","ピンク","グリーン","コーラル","パープル"}[i],"",(Action?)(()=>Edit(()=>t.Color=i)))).ToArray()),"トラックカラー"));
        color.Width=12;color.Height=20;color.Background=B(t.Tint);
        var options=row.Put(UI.Drop("•••",TrackMenu),Dock.Right);
        row.Put(UI.Icon("\uE70F",Rename,"名前を変更  F2",26,13,Muted),Dock.Right);
        var name=row.Put(Btn(Label($"{Index+1:00}    {t.Name}",14,Ink,true),Rename,"名前を変更  F2"));
        name.HorizontalContentAlignment=HorizontalAlignment.Left;
        var sound=Line("音色",35);
        sound.Put(UI.Icon("\uE768",()=>Preview(t.Sound==11?36:60),"試聴",29,13,t.Tint),Dock.Right);
        var pick=sound.Put(UI.Drop("",()=>MenuOf(Sounds.Select<string,(string,string,Action?)>((v,i)=>(v,i==t.Sound?"✓":"",(Action?)(()=>{Edit(()=>t.Sound=i);Roll.Center();Preview(i==11?36:60);}))).ToArray())));
        pick.Background=B(Field);pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var titleBox=new DockPanel();titleBox.Put(Glyph("\uE70D",10),Dock.Right);titleBox.Put(Label(Sounds[t.Sound],12.5));pick.Content=titleBox;
        Heading("ミックス");
        void Param(string label,int min,int value,Action<int> set,Func<int,string> format)
        {
            var line=Line(label);var number=line.Put(Btn(format(value),()=>{
                if(Number(label,value,min,100) is int n)Edit(()=>set(n));
            },"数値を入力",54,23,Field),Dock.Right);
            number.FontSize=12;
            var slider=line.Put(new Fader(min,100,value,t.Tint));
            slider.Margin=new(0,0,8,0);
            slider.Begin=Checkpoint;slider.Changed=n=>{set(n);number.Content=format(n);Audio.SetSong(Song);};slider.Done=Commit;
        }
        Param("音量",0,t.Volume,v=>t.Volume=v,v=>v+" %");
        Param("パン",-100,t.Pan,v=>t.Pan=v,v=>v==0?"C":(v<0?"L ":"R ")+Math.Abs(v));
        Heading("エフェクト");
        Param("リバーブ",0,t.Reverb,v=>t.Reverb=v,v=>v+" %");Param("ディレイ",0,t.Delay,v=>t.Delay=v,v=>v+" %");
    }
    void Mixer()
    {
        channels.Children.Clear();meters.Clear();meters.Add(stereo);
        channels.Columns=Song.Tracks.Count+1;channels.MinWidth=channels.Columns*44;
        for(int i=0;i<=Song.Tracks.Count;i++)
        {
            int id=i;
            bool master=i==Song.Tracks.Count;
            var t=master?null:Song.Tracks[id];string tint=t?.Tint??"#DCE2EA";
            bool focus=!master&&Index==id;
            var strip=channels.Put(new DockPanel{Background=B(focus?"#2A343C":master?"#292D36":"#22262E"),Margin=new(0,0,1,0)});
            strip.Put(new Border{Height=3,Background=B(tint)},Dock.Top);
            string name=t?.Name??"Master";
            var top=strip.Put(Btn(Label(name,10,tint,true),()=>{if(!master)SelectTrack(id);},name,double.NaN,28),Dock.Top);
            top.Padding=new(1,0,1,0);top.MaxWidth=43;top.ToolTip=name;
            int volume=t?.Volume??Song.Master;
            var text=strip.Put(Label(volume.ToString(),11,Ink,true,Mono),Dock.Bottom);text.HorizontalAlignment=HorizontalAlignment.Center;text.Height=21;
            var actions=strip.Put(Row(),Dock.Bottom);actions.HorizontalAlignment=HorizontalAlignment.Center;actions.Height=28;
            if(t!=null)
            {
                var mute=actions.Put(Btn(Label("M",10,Ink,true),()=>Toggle(id,false),"ミュート",19,19,Edge),margin:1);
                var solo=actions.Put(Btn(Label("S",10,Ink,true),()=>Toggle(id,true),"ソロ",19,19,Edge),margin:1);
                if(t.Mute)Mark(mute,true,Hot);if(t.Solo)Mark(solo,true,"#FFD072");
            }
            else actions.Put(Glyph("\uE767",14,Ink));
            var pan=strip.Put(Label(t==null?"OUT":t.Pan==0?"C":(t.Pan<0?"L ":"R ")+Math.Abs(t.Pan),10,Muted),Dock.Top);
            pan.HorizontalAlignment=HorizontalAlignment.Center;pan.Height=19;
            var pair=strip.Put(new Grid{HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,4,0,5),Width=40});
            var meter=pair.Put(new Meter(Audio,master?64:id,false){Width=8,Margin=new(0,7,1,7),HorizontalAlignment=HorizontalAlignment.Right});
            meters.Add(meter);
            var f=pair.Put(new Fader(0,100,volume,tint,true){HorizontalAlignment=HorizontalAlignment.Left});
            f.Begin=Checkpoint;f.Changed=n=>{if(t!=null)t.Volume=n;else Song.Master=n;text.Text=n.ToString();Audio.SetSong(Song);};f.Done=Commit;
        }
    }
}
public sealed class Meter(Synth audio,int channel,bool horizontal):FrameworkElement
{
    protected override void OnRender(DrawingContext d)
    {
        int total=horizontal?19:Math.Max(1,(int)ActualHeight/5);
        for(int j=0;j<2;j++)
        {
            float level=audio.Peaks[channel==64?channel+j:channel];
            double k=Math.Clamp((20*Math.Log10(Math.Max(.001,level))+48)/48,0,1);
            for(int i=0;i<total;i++)
            {
                string c=i<total*k?(i>total*.9?"#FF927D":i>total*.77?"#FFCE75":Accent):"#39434B";
                if(horizontal)d.Rect(c,ActualWidth*i/total,j*10,ActualWidth/total-1,7,.6);
                else d.Rect(c,j*4,ActualHeight-i*5-4,3,4);
            }
        }
    }
}



