using OtoRoom;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static ExtendedChecks;
static partial class Studio14Checks
{
    static async Task CompareDelivery(Studio s)
    {
        var prior=s.DeliverySelection().ToDictionary(n=>n,n=>n.Delivery);
        foreach(bool commit in new[]{false,true}){
            Exception problem=null;
            async void Drive(){
                var dialog=s.OwnedWindows.Cast<Window>().Single(w=>w.Title.Contains("聴き比べ"));
                try{
                    dialog.UpdateLayout();
                    var editor=Find<DeliveryEditor>(dialog).Single();
                    var ok=Named(dialog,"適用");
                    Require(!ok.IsEnabled&&!Named(dialog,"▷ 変更後").IsEnabled,"no edit on open");
                    Press(Named(dialog,"つなぐ　くう → くー"));
                    var held=s.DeliverySelection().Where(editor.Pronounce).ToArray();
                    Require(ok.IsEnabled&&held.Length==1&&held[0].Lyric=="う","hold the marked vowel without an expression change");
                    Press(Named(dialog,"元のまま"));
                    Require(!ok.IsEnabled&&!s.DeliverySelection().Any(editor.Pronounce),"keep original vowel settings");
                    Press(Named(dialog,"つなぐ　くう → くー"));
                    foreach(var style in new[]{VocalDelivery.Whisper,VocalDelivery.Emotional}){
                        Press(Named(dialog,style.Label));dialog.UpdateLayout();
                        Require(ok.IsEnabled&&editor.Plan.Values.All(v=>v==style),"draft "+style.Style);
                        Require(prior.All(p=>p.Key.Delivery==p.Value),"no early change to "+style.Style);
                        if(!commit){
                            var image=(FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(dialog,0);
                            Smoke.Png(image,(int)image.ActualWidth,(int)image.ActualHeight,Folder+style.Style+".png");
                        }
                    }
                    Press(Named(dialog,"力強く"));
                    Require(ok.IsEnabled&&editor.Plan.Values.All(v=>v==VocalDelivery.Strong),"strong draft");
                    Press(Named(dialog,"だんだん弱く"));
                    var num=Find<TextBox>(editor.Expression).Single();
                    num.Text="155";Require(!ok.IsEnabled,"invalid expression blocked");
                    num.Text="１１２";Require(ok.IsEnabled,"full-width numbers accepted");
                    if(!commit){
                        void Capture(string name="DeliveryCompare"){
                            dialog.UpdateLayout();
                            var root=(FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(dialog,0);
                            Smoke.Png(root,(int)root.ActualWidth,(int)root.ActualHeight,Folder+name+".png");
                        }
                        Capture();
                        var graph=Find<DynamicsLane>(editor).Single();
                        var picks=s.DeliverySelection();var baseline=editor.Plan.ToDictionary(p=>p.Key,p=>p.Value);
                        graph.Begin(graph.Cell(1,72),false);graph.Paint(graph.Cell(5,132));graph.Finish();
                        Require(graph.Count==5&&editor.Plan[picks[0]]==baseline[picks[0]]&&editor.Plan[picks[6]]==baseline[picks[6]]&&
                            Enumerable.Range(1,5).All(i=>editor.Plan[picks[i]].Power==72+15*(i-1)&&editor.Plan[picks[i]].Strength==112),
                            "a single diagonal stroke fills all crossed columns only");
                        graph.Begin(graph.Cell(3,60),true);graph.Finish();
                        Require(graph.Count==4&&editor.Plan[picks[3]]==baseline[picks[3]],"erase one bar back to its ramp");
                        graph.Undo();Require(graph.Count==5&&editor.Plan[picks[3]].Power==102,"undo a single erasure");
                        graph.Begin(graph.Cell(2,140),false);graph.Finish();
                        Capture("DeliveryDraw");
                        graph.Clear();
                        Require(graph.Count==0&&baseline.All(x=>editor.Plan[x.Key]==x.Value),"return to the faders");
                        graph.Undo();
                        Require(graph.Count==5&&editor.Plan[picks[2]].Power==140,"restore a cleared stroke");
                        graph.Undo();graph.Undo();Require(!graph.CanUndo&&graph.Count==0,"brush history stays in the dialog");
                        Check(true,"draw, interpolate, erase, clear and undo per-note loudness");
                        var context=Find<CheckBox>(editor).First(v=>v.IsVisible);context.IsChecked=true;
                        await editor.Listen(false);
                        for(int frame=0;frame<5;frame++)s.RefreshPlayback();
                        Require(s.Audio.PreviewSound==Synth.PhrasePreview,"audition original survives a transport refresh");
                        float[] old=new float[Synth.Rate*3];s.Audio.Read(old,0,old.Length);
                        await editor.Listen(true);
                        s.RefreshPlayback();
                        Require(s.Audio.PreviewSound==Synth.PhrasePreview,"audition draft survives a transport refresh");
                        float[] fresh=new float[old.Length];s.Audio.Read(fresh,0,fresh.Length);
                        Require(old.Max(Math.Abs)>.001&&fresh.Max(Math.Abs)>.001&&!old.SequenceEqual(fresh),"comparison renders two distinct performances");
                        Require(prior.All(k=>k.Key.Delivery==k.Value),"audition never writes notes");
                        var pending=editor.Listen(false);editor.Stop();await pending;
                        Require(s.Audio.PreviewSound!=Synth.PhrasePreview,"cancellation prevents late playback");
                        Press(Named(dialog,"キャンセル"));
                    }else Press(ok);
                }catch(Exception e){problem=e;}
                finally{if(dialog.IsVisible)dialog.Close();}
            }
            _=s.Dispatcher.BeginInvoke(Drive,DispatcherPriority.ApplicationIdle);
            s.OpenDeliveryEditor();
            if(problem!=null)throw problem;
            if(!commit)Check(prior.All(k=>k.Key.Delivery==k.Value&&!k.Key.LongVowel)&&!s.Audio.Audible,"A/B audition, edit and cancel leave all notes unchanged");
            await Task.Yield();
        }
    }
}
