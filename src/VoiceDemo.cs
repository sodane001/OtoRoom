namespace OtoRoom;

public sealed partial class Song
{
    public static Song VocaloidBacking()
    {
        var song=VoiceDemo();
        var guide=song.Tracks[0];
        guide.Name="歌詞見本（消音）";guide.Mute=true;guide.Tags="歌詞 見本";
        return song;
    }
    // An original 8-bar example using only the internal singing source and instruments.
    public static Song VoiceDemo()
    {
        var voice=new Track{Name="歌声",Volume=100,Color=4,Tags="主旋律 UTAU"};
        voice.Item.Name="ひかりのつぶ";voice.Item.Singer=VoiceLibrary.Demo;voice.Item.SingerName=VoiceLibrary.DemoName;
        voice.Item.Span=Whole*8;
        voice.Effects=[Effect.Create("comp",48),Effect.Create("room",23)];
        voice.Effects[0].A=-13;
        var keys=new Track{Name="鍵盤",Volume=45,Color=0,Pan=-18,Sound=12,Effects=[Effect.Create("room",29)]};
        keys.Item.Name="フェルトピアノ";keys.Item.Span=Whole*4;
        var bass=new Track{Name="ベース",Volume=52,Color=2,Sound=3};
        var chime=new Track{Name="きらめき",Volume=35,Color=3,Pan=25,Sound=7,Effects=[Effect.Create("ping",22)]};
        chime.Effects[0].A=278;
        var kit=new Track{Name="ドラム",Volume=51,Color=1,Sound=11,Effects=[Effect.Create("room",8)]};
        string[] words=["ひかりのつぶを","つないだら","ちいさなうたが","そらにまう","きみのまどまで","かぜにのせ","あしたのいろを","とどけよう"];
        int[][] notes=[[64,67,69,67,64,62,64],[65,64,62,60,62],[62,64,65,69,67,65,64],[64,67,71,69,67],
            [69,72,71,69,67,64,65],[67,69,67,64,64],[62,65,69,67,65,64,62],[64,67,64,62,60]];
        int[][] chords=[[48,55,59,64],[47,55,59,62],[45,52,57,60],[40,52,55,59],[41,53,57,60],[40,52,55,60],[43,53,59,62],[48,52,55,60]];
        for(int bar=0;bar<8;bar++){
            int at=bar*Whole;var chord=chords[bar];var pitches=notes[bar];
            int[] steps=bar%2==0?[0,1,2,3,4,5,6,8]:[0,1,2,3,4,7];
            for(int j=0;j<pitches.Length;j++){
                int len=(steps[j+1]-steps[j])*48;
                voice.Notes.Add(new(){Tick=at+steps[j]*48,Length=len,Pitch=pitches[j],Lyric=words[bar][j].ToString(),
                    Velocity=j%2==0?109:98,Vibrato=len>90?27:0,Slide=j==0?-62:0});
            }
            if(bar==4){
                keys.Items.Add(new(){Tick=at,Span=Whole*4,Sound=1,Name="エレピ",ViewColor=5,Effects=[Effect.Create("chorus",26),Effect.Create("hall",22)]});
                keys.ActiveItem=1;
            }
            foreach(int pitch in chord[1..]){
                keys.Add(at,pitch,bar==7?352:130,76);
                if(bar<7){keys.Add(at+144,pitch,42,58);keys.Add(at+240,pitch,110,70);}
            }
            bass.Add(at,chord[0]-12,bar==7?330:176,87);
            if(bar<7){bass.Add(at+192,chord[0]-12,86,79);bass.Add(at+336,chord[0],43,65);}
            if(bar%2==1){
                chime.Add(at+192,chord[1]+12,74,61);
                chime.Add(at+264,chord[2]+12,69,61);
                chime.Add(at+312,chord[3]+12,67,60);
            }
            kit.Add(at,36,30,bar==0?72:93);
            if(bar==7){kit.Add(at,49,96,65);continue;}
            for(int i=0;i<8;i++)kit.Add(at+i*48,i==7&&bar%2==1?46:42,28,i%2==0?53:37);
            kit.Add(at+96,37,25,69);kit.Add(at+192,36,30,80);kit.Add(at+288,bar<4?37:38,26,67);
            if(bar==3){kit.Add(at+312,50,20,69);kit.Add(at+336,47,20,71);kit.Add(at+360,45,20,76);}
        }
        keys.ActiveItem=0;
        return new Song{Bpm=108,Bars=8,Tracks=[voice,keys,bass,chime,kit]};
    }
}

public partial class Studio
{
    public void OpenVoiceDemo()
    {
        if(loading!=null||rendering!=null||!Confirm())return;
        Reset(Song.VoiceDemo(),"ひかりのつぶ  (歌声デモ)",null);
        Workspace.Activate("utau");SetRollTool(RollTool.Draw);VocalRoll.Zoom(0);VocalRoll.Center();
        Status("Space で再生　｜　歌詞はノートをダブルクリックして編集できます。音源は内蔵デモ「そよかぜ」です。");
    }
}
