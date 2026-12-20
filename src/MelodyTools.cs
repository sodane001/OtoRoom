using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal bool AddMelody(MusicItem item,string title,string operation)
    {
        if(Song.Tracks.Count>=64){Status("トラックは最大 64 本です。");return false;}
        if(Recorder.Active||item.Notes.Count==0||!item.Valid(Limit)){Status("音符の位置や長さを確認してください。");return false;}
        Audio.StopPreview();
        Edit(()=>{
            Song.Tracks.Add(new Track{Name=title,Color=Song.Tracks.Count%Music.Colors.Length,Items=[item]});
            Index=Song.Tracks.Count-1;ClipSelection=null;ItemFocus=false;Selected.Clear();
        },operation);
        Timeline.Reveal();Workspace.Activate("roll");Roll.Center();Roll.Reveal(item.Notes[0]);
        Status($"{title} に {item.Notes.Count} 音を追加しました。"+
            (item.Singer==VoiceLibrary.Unassigned.Id?"UTAU エディターで音源を選んでください。":"元のデータは残っています。"));
        return true;
    }

    internal void PreviewMelody(IReadOnlyList<Note> notes)
    {
        if(notes.Count==0)return;
        try{Audio.AuditionScore([new MusicItem{Sound=0,Notes=notes.Select(n=>n.Copy()).ToList()}],Song.Bpm,!testing,Song.Clock);}
        catch(Exception e){if(testing)throw;Error(e);}
    }
}

// A single set of controls is used for transcription, voice transfer and
// tuning so that the preview and the commit always reference the same notes.
internal static class MelodyTools
{
    internal static Button Accept(Window dialog,string caption)
    {
        var actions=(StackPanel)((StackPanel)dialog.Content).Children[1];
        var ok=(Button)actions.Children[1];
        ok.Width=Max(116,caption.Length*14+22);ok.Content=Label(caption,13,Dark,true);
        return ok;
    }
    internal static Button Choice<T>(Panel panel,string title,T[] choices,T initial,Func<T,string> text,Action<T> change,double width)
    {
        var box=panel.Put(new StackPanel{Margin=new(0,5,10,5)});
        box.Put(Label(title,11.5,Muted)).Margin=new(0,0,0,4);
        T value=initial;
        Button picker=null!;
        picker=box.Put(Picker(width,()=>ToolsUI.List(choices,text,value,p=>{
            value=p;ToolsUI.Name(picker,text(p));change(p);
        })));
        ToolsUI.Name(picker,text(value));return picker;
    }
    internal static MusicItem ItemFor(Note[] notes,VoiceRef? voice,string title)
    {
        int from=notes.Min(n=>n.Tick),until=notes.Max(n=>n.End);
        return new(){Name=title,Tags=voice==null?"メロディー":"歌声 UTAU",Singer=voice?.Id??"",SingerName=voice?.Name??"",
            Tick=from,Span=until-from,Sound=0,Notes=[..notes]};
    }
}

internal sealed class MelodyGraph:FrameworkElement
{
    Note[] notes=[];
    bool yamaha;
    internal MelodyGraph(){Height=140;ClipToBounds=true;Margin=new(0,9,0,6);}
    internal void Show(Note[] melody,bool useVocaloid=false)
    {
        notes=melody;yamaha=useVocaloid;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        dc.Rect(Field,0,0,w,h);
        if(notes.Length==0||w<80){dc.Txt("音符なし",12,h/2);return;}
        int first=notes.Min(n=>n.Tick),until=notes.Max(n=>n.End);
        int bottom=notes.Min(n=>n.Pitch),top=notes.Max(n=>n.Pitch);
        double dx=(w-58)/Max(1,until-first),dy=Min(19,(h-30)/Max(1,top-bottom));
        double X(double tick)=>46+(tick-first)*dx;
        double Y(double pitch)=>h*.5+((bottom+top)*.5-pitch)*dy;
        int step=Max(1,(int)Ceiling(16/dy));
        for(int key=bottom;key<=top;key+=step){
            dc.Txt(yamaha?Vocaloid7.KeyLabel(key):KeyName(key),7,Y(key),11,Muted,false,Mono);
            dc.Rect("#34383D",40,Y(key),w-40,1);
        }
        int grid=Beat;
        while(grid*dx<28)grid*=2;
        for(int k=(first/grid+1)*grid;k<until;k+=grid)dc.Rect("#35393C",X(k),0,1,h);
        var line=new Pen(B("#FFC473"),1.9);line.Freeze();
        double lastX=-1;
        foreach(var n in notes){
            double x=X(n.Tick),y=Y(n.Pitch),length=Max(1,dx*n.Length-2);
            if(x-lastX<.45&&notes.Length>2000)continue;
            lastX=x;
            double bar=Clamp(dy*.76,2,15);
            dc.Rect(n.Tune.Pitch==null?Accent:"#458F96",x,y-bar/2,length,bar);
            if(n.Tune.Pitch is {} curve&&length>=2){
                double YAt(double t)=>Y(n.Pitch+curve.Evaluate(t)/100d);
                int samples=Clamp((int)length,2,160);
                Point previous=new(x,YAt(0));
                for(int i=1;i<=samples;i++){
                    double t=i/(double)samples;
                    Point next=new(x+t*length,YAt(t));
                    dc.DrawLine(line,previous,next);previous=next;
                }
            }else if(length>29&&bar>12&&n.Lyric!=null)dc.Txt(n.Lyric,x+4,y,10,Dark,true,max:length-6);
        }
    }
}
