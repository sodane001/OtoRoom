using OtoRoom;
using System.Windows;
using System.Windows.Input;
using static ExtendedChecks;
static partial class Studio14Checks
{
    static void ItemLength(Studio s,Action<string> view)
    {
        s.New();s.Workspace.Activate("arrange");s.Workspace.Activate("track");
        s.Edit(()=>{
            s.Item.Tick=96;s.Item.Span=576;s.Item.Name="エッジの編集";s.Item.Effects.Add(Effect.Create("room",22));
            for(int i=0;i<6;i++){
                s.Current.Add(96+i*96,60+i,96);s.Item.Notes[^1].Lyric="み";s.Item.Notes[^1].Delivery=VocalDelivery.Soft;
            }
            s.Current.Items.Add(new MusicItem{Tick=288,Span=288,Name="重なり",Sound=11});
        });
        var t=s.Timeline;t.Start=0;t.Zoom(0);t.Zoom(2);view("");
        Rect Bounds()=>t.ItemRect(s.Item,0);
        void Edge(int side,double distance,bool free=false)
        {
            var rect=Bounds();double px=(rect.Width+2)/(s.Item.End-s.Item.From);
            var pt=new Point(side>0?rect.Right-1:rect.Left+1,rect.Top+rect.Height/2);
            Require(t.ItemEdge(pt,s.Item,0)==side,"handle");
            t.StartPartDrag(pt,s.Item,0,ModifierKeys.None);
            t.DragPart(new Point(pt.X+px*distance,pt.Y+50),free?ModifierKeys.Alt:ModifierKeys.None);
        }
        Edge(1,-146);
        Check(t.DragEnd==528&&s.Item.End==672&&s.Item.Notes.Count==6,"snap and non-destructive edge preview");
        view("ItemPreview");t.EndPartDrag(false);
        Check(s.Item.End==672&&s.Item.Crop==null,"cancel leaves no crop");
        Edge(1,-146);t.EndPartDrag(true);
        Check(s.Item.From==96&&s.Item.End==528&&s.Item.Notes.Count==5&&s.Item.Notes[^1].Length==48&&s.Item.Crop.Hidden.Count==1,"right edge keeps partial notes visible and full notes recoverable");
        Check(s.Current.Items.Count==2&&s.Current.Items[1].End==576&&s.Item.Effects.Count==1,"resizing between lanes leaves other items and effects intact");
        Edge(-1,139,true);t.EndPartDrag(true);
        Check(s.Item.From==235&&s.Item.Notes.Count==4&&s.Item.Notes[0].Tick==235&&s.Item.Notes[0].Length==53,"Alt bypasses snapping on the left edge");
        s.Song.Save(Folder+"trim.otoroom");var part=Song.Load(Folder+"trim.otoroom").Tracks[0].Item;
        Check(part.Crop.Hidden.Count==2&&part.End==528&&part.From==235,"trim history survives project round trip");
        var clone=part.Copy();clone.Move(600);clone.Resize(461,1037);
        Check(clone.Notes.Count==6&&clone.Notes.All(n=>n.Length==96&&n.Delivery==VocalDelivery.Soft)&&clone.Notes[0].Tick==461&&clone.Crop==null,"move and re-expand restores lyrics and expression at new timeline coordinates");
        Check(part.Crop.Hidden.Count==2&&part.Notes.Count==4&&part.Crop.Hidden.Min(n=>n.Tick)==-139,"copied hidden notes are independent");
        s.Seek(360);s.SplitPart();
        var left=s.Current.Items[0];var right=s.Item;
        Check(left.End==360&&right.From==360&&left.Crop.Hidden.Count==1&&right.Crop.Hidden.Count==1,
            "splitting preserves pre-existing hidden material on each outer edge");
        left.Resize(96,672);right.Resize(96,672);
        Check(left.Notes.All(n=>n.End<=360)&&right.Notes.All(n=>n.Tick>=360)&&
            left.Notes.Min(n=>n.Tick)==96&&right.Notes.Max(n=>n.End)==672&&
            left.Notes.Sum(n=>n.Length)+right.Notes.Sum(n=>n.Length)==576,
            "extending the halves restores only their own events and splits the crossing note");
        s.Undo();Check(s.Item.From==235&&s.Item.End==528&&s.Item.Crop.Hidden.Count==2,"one undo returns the trimmed original");
        s.RestoreItemEdges();view("ItemRestored");
        Check(s.Item.Notes.Count==6&&s.Item.Notes.All(n=>n.Length==96)&&s.Item.End==672&&s.Item.From==96&&s.Item.Crop==null,"restore both edges");
        s.Undo();Check(s.Item.From==235&&s.Item.Notes.Count==4,"undo restored edge state as a unit");
        s.Undo();Check(s.Item.From==96&&s.Item.End==528,"undo left crop");
        s.Undo();Check(s.Item.End==672&&s.Item.Crop==null,"undo right crop");
        Check(s.ResizeItem(s.Item,96,101)&&s.Item.Notes.Single().Length==5,"very short item stays editable");
        s.ResizeItem(s.Item,96,672);
        Check(s.Item.Notes.Count==6&&s.Item.Notes.All(n=>n.Length==96),"extend shortened part restores all source events");
        Check(!s.ResizeItem(s.Item,-1,180)&&!s.ResizeItem(s.Item,20,20)&&!s.ResizeItem(s.Item,10,s.Song.Limit+1),"invalid trims rejected");
        void LengthDialog(bool media){
            bool inspected=false;
            s.Dispatcher.BeginInvoke(()=>{
                var dialog=s.OwnedWindows.Cast<Window>().Single(w=>w.Title.Contains("長さ"));
                try{
                    dialog.UpdateLayout();
                    var edit=Find<LengthEditor>(dialog).Single();
                    var content=(FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(dialog,0);
                    if(media){
                        edit.NumberAt(2).Text="0.1";
                        Require(edit.CanApply&&edit.Value==4410,"seconds to frames");
                    }else{
                        edit.NumberAt(0).Text="１.５";
                        Require(edit.CanApply&&edit.Value==s.Song.Bar*3/2,"bar and decimal input");
                    }
                    dialog.UpdateLayout();
                    Smoke.Png(content,(int)content.ActualWidth,(int)content.ActualHeight,Folder+(media?"LengthAudio.png":"LengthNote.png"));
                    edit.NumberAt(3).Text="0";
                    Require(!edit.CanApply,"reject zero size");
                    edit.NumberAt(3).Text="4294967296";
                    Require(!edit.CanApply,"reject overflow");
                    edit.NumberAt(3).Text="15";
                    inspected=edit.CanApply&&edit.Value==15;
                }finally{dialog.Close();}
            },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            s.SetItemLength();Check(inspected,"length dialog linked bars, beats, seconds and exact units: "+media);
        }
        LengthDialog(false);
        var asset=AudioAsset.Read("tests/fixtures/試験 440Hz.mp3");var clip=AudioClip.Create(asset,"取り込み",0);
        int size=clip.Frames;s.Edit(()=>s.Current.Clips.Add(clip));s.SelectAudio(clip);
        LengthDialog(true);
        Check(clip.Frames==size,"cancel input leaves source unchanged");
        Check(s.SetAudioLength(clip,size/2)&&clip.Frames==size/2&&!s.SetAudioLength(clip,size+1),"audio frame length is limited to the source");
        Check(s.SetAudioLength(clip,size)&&clip.Source==asset&&clip.Frames==size,"audio is recoverable without re-importing");
        var random=new Random(841120);
        for(int test=0;test<80;test++){
            var source=new MusicItem{Tick=200,Span=1024};
            for(int j=0;j<100;j++){
                int at=random.Next(200,1120);
                source.Notes.Add(new(){Pitch=j,Tick=at,Length=random.Next(1,1224-at)});
            }
            var run=source.Copy();
            for(int j=0;j<20;j++){
                int x=random.Next(200,1222),y=random.Next(x+1,1225);
                run.Resize(x,y);
                Require(run.Valid(1300)&&run.From==x&&run.End==y,"intermediate crop must be valid");
                foreach(var n in source.Notes){
                    int len=Math.Min(y,n.End)-Math.Max(x,n.Tick);
                    var trimmed=run.Notes.SingleOrDefault(m=>m.Pitch==n.Pitch);
                    Require(len<=0?trimmed==null:trimmed!=null&&trimmed.Length==len&&trimmed.Tick==Math.Max(x,n.Tick),"intersection");
                }
            }
            run.Resize(200,1224);
            Require(run.Notes.Count==source.Notes.Count&&run.Crop==null&&run.Notes.All(t=>t.Crop==null),"all notes restored");
        }
        Check(true,"1,600 random two-sided crops preserve all 160,000 note intersections");
    }
}
