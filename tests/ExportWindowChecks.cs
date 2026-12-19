using OtoRoom;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using static ExtendedChecks;

static partial class Studio14Checks
{
    static async Task ExportDialog(Studio s,Action<string> view)
    {
        s.New();
        s.Edit(()=>{
            s.Song.Bars=4;s.Song.Bpm=120;
            s.Song.Markers=[new(0,"イントロ","#91DAFA"),new(384,"Aメロ","#55DCC7"),new(1152,"サビ","#FF8794")];
            for(int i=0;i<11;i++){
                var t=i==0?s.Current:new Track();
                if(i!=0)s.Song.Tracks.Add(t);
                t.Color=i%Music.Colors.Length;t.Mute=i==4;
                t.Name=new[]{"メインピアノ","リードシンセ","ドラム","ベース","ガイドメロディー","パッド","アルペジオ","ストリングス","コーラス","パーカッション","ベル"}[i];
                t.Item.Sound=i==2?11:i;t.Add(96+i*96,i==2?36:57+i,144);
            }
        });
        var dialog=s.ExportSettings();dialog.Show();view("");
        void Click(string name){Press(Named(dialog,name));dialog.UpdateLayout();}
        void Photo(string file){
            var content=(FrameworkElement)dialog.Content;dialog.UpdateLayout();
            Smoke.Png(content,(int)content.ActualWidth,(int)content.ActualHeight,Folder+file+".png");
        }
        try{
            Check(dialog.Result is {Output:TrackOutput.Mix,Format:AudioEncoding.Wave16}&&dialog.Summary.Contains("1 ファイル"),"audio settings open in legacy master mode");
            Photo("ExportDefault");Click("MP3");Click("トラック別");Click("すべて");
            Check(dialog.Result is {Format:AudioEncoding.Mp3,Output:TrackOutput.Separate,Tracks.Length:11}&&dialog.Summary.Contains("11 ファイル"),"MP3 and multi-stem routing in dialog");
            Click("解除");Check(!dialog.Ready&&dialog.Result==null,"dialog prevents an empty render");
            Click("現在のみ");
            Check(dialog.Result.Tracks.SequenceEqual(new[]{s.Index}),"current track shortcut");
            Click("選択ミックス");Click("すべて");
            void Select(ItemCollection items,string label){
                var option=items.OfType<MenuItem>().Single(t=>t.Header.ToString()==label);
                option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,option));dialog.UpdateLayout();
            }
            Select(dialog.QualityMenu().Items,"320 kbps");
            Select(((MenuItem)dialog.RangeMenu().Items[^1]).Items,"Aメロ");
            Check(dialog.Result is {Start:384,End:1152,Output:TrackOutput.Selected,BitRate:320},"timestamp segment ends at next marker and quality is applied");
            Photo("ExportMP3");
            Select(dialog.RangeMenu().Items,"小節を指定…");
            var boxes=Find<TextBox>(dialog).Where(b=>b.IsVisible).ToArray();boxes[0].Text="3";boxes[1].Text="2";
            Check(!dialog.Ready,"backwards range is blocked");
            boxes[1].Text="4";
            Check(dialog.Result is {Start:768,End:1536},"bar range includes last bar");
            dialog.Height=410;dialog.Width=715;Photo("ExportCompact");
            Click("WAV");Click("全体ミックス");Select(dialog.RangeMenu().Items,"最後の音まで");
            Check(dialog.Result.End==1200,"auto trim excludes trailing empty bars");
            Click("MP3");Click("現在のみ");
            await s.WriteAudio(Folder+"画面からの出力.mp3",dialog.Result);
            Check(AudioAsset.Read(Folder+"画面からの出力.mp3").Peak(0,100000)>.02,"exact studio export route writes a readable file");
        }finally{dialog.Close();}
    }
}
