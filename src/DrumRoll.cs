using static System.Math;
namespace OtoRoom;

// The step view edits existing GM notes in place. It never quantizes a MIDI
// import on open and it keeps off-grid hits and other overlapping items.
public sealed partial class PianoRoll
{
    static readonly int[] drumKeys=[..BeatSequence.Rows,..Enumerable.Range(0,128).Where(n=>n is <35 or >81)];
    static readonly int[] drumIndices=Enumerable.Range(0,128).Select(n=>Array.IndexOf(drumKeys,n)).ToArray();
    internal bool StepsVisible {get;private set;}=true;
    internal bool DrumMode=>StepsVisible&&this==S.Roll&&T.Drums;
    int drumStart,hoverDrum=-1,hoverStep=-1;
    bool paintDrum;
    int strokeVelocity;
    readonly HashSet<(MusicItem Item,int Tick,int Pitch)> stroked=[];
    internal void UseDrumSteps(bool value)
    {
        StepsVisible=value;Center();S.SyncDrumSwitch();
        S.Status(value?"ビート表示　｜　クリックで打点をオン・オフ　・　ドラッグで連続入力　・　Alt ＋ ホイールで縦移動":
            "通常表示　｜　ノートの位置や長さを自由に編集できます。");
    }
    void CenterDrums()
    {
        drumStart=0;
        var pressed=T.Item.Notes.Select(n=>drumIndices[n.Pitch]).ToArray();
        if(pressed.Length==0)return;
        int min=pressed.Min(),max=pressed.Max();
        drumStart=Clamp(max-min<Rows?max-Rows+1:min-1,0,Max(0,128-Rows));
    }
    int DrumRow(int key)=>drumIndices[Clamp(key,0,127)]-drumStart;
    int DrumKey(double y)=>drumKeys[Clamp(drumStart+(int)Floor((y-GridTop)/RowH),0,127)];
    int DrumAt(double x)=>Song.GridAt(Max(0,(int)Floor((x-Gutter)/Pixels+Start+1e-6)),S.GridTicks,true);
    int DrumEnd(int tick)=>Min(tick+S.GridTicks,Song.MeasureAt(tick).End);
    internal Point DrumCell(int tick,int key)=>new(X((tick+DrumEnd(tick))*.5),Y(key)+RowH*.5);
    bool InColumn(Note n,int at)=>n.Tick>=at&&n.Tick<DrumEnd(at);
    void DrawDrumCells(DrawingContext d)
    {
        d.Rect("#1A1C1E",0,GridTop,W,Max(0,Line-GridTop));
        int playing=S.Audio.Playing?Song.GridAt(S.PositionTick,S.GridTicks,true):-1;
        int end=Min(Limit,Time(W)+S.GridTicks);
        for(int t=Song.GridAt(Start,S.GridTicks,true);t<end;){
            var m=Song.MeasureAt(t);
            int next=Min(m.End,t+S.GridTicks);
            double x=X(t),w=X(next)-x;
            if(x>=W)break;
            string fill=t==playing?"#47595C":(t-m.Start)/m.Pulse%2==0?"#36393E":"#2B2F34";
            if(t>=Song.Duration)fill="#24272B";
            for(int r=0;r<=Rows&&r+drumStart<128;r++){
                bool hover=t==hoverStep&&drumKeys[r+drumStart]==hoverDrum;
                d.Rect(hover?"#535D61":fill,x+Min(1,w*.2),GridTop+r*RowH+1,Max(.5,w-Min(2,w*.4)),RowH-2);
            }
            if((t-m.Start)%m.Pulse==0)d.Rect(t==m.Start?"#9DA3AC":"#666B73",x,GridTop,1,Max(0,Line-GridTop));
            t=next;
        }
        for(int i=0;i<=Rows&&i+drumStart<128;i++){
            int p=drumKeys[i+drumStart];double top=GridTop+i*RowH,h=RowH;
            bool hot=p==hoverDrum;
            d.Rect(hot?"#40484E":"#2B2E31",0,top,Gutter-1,h-1);
            d.Rect(BeatSurface.ColorFor(p),1,top+1,3,h-3);
            d.Txt("\uE767",9,top+h*.5,11,hot?Ink:Muted,false,Icons);
            d.Txt(KeyName(p,true),25,top+h*.5,Min(12,h-3),Ink,hot,max:Gutter-29);
        }
    }
    void DrawHits(DrawingContext d,MusicItem owner)
    {
        foreach(var n in owner.Notes){
            int r=DrumRow(n.Pitch);if(r<0||r>Rows)continue;
            int at=Song.GridAt(n.Tick,S.GridTicks,true),next=DrumEnd(at);
            if(next<=Start||at>=Last)continue;
            double x=X(at)+1,y=GridTop+r*RowH+1,w=Max(1,X(next)-X(at)-2),h=RowH-2;
            bool selected=S.Selected.Contains(n),active=owner==T.Item;
            string keyColor=BeatSurface.ColorFor(n.Pitch);
            string color=selected?keyColor:Alpha(keyColor,!active?"87":n.Velocity>110?"FF":n.Velocity>83?"DF":n.Velocity>57?"AF":"8F");
            d.Rect(color,x,y,w,h);
            if(w>=7){
                d.Rect("#73202B31",x+2,y+h-5,w-4,2);
                d.Rect(selected?"#FF193036":active?"#FFFCFFFF":"#BE80ACCC",x+2,y+h-5,(w-4)*n.Velocity/127,2);
                if(n.Tick!=at)d.Rect("#FF493D3F",X(n.Tick),y+1,1.4,h-6);
                if(n.Velocity>=111)d.Rect(Dark,x+3,y+3,Min(9,w-5),2);
                if(w>=25&&hoverDrum==n.Pitch&&at==hoverStep)d.Txt(n.Velocity.ToString(),x+3,y+h*.4,10,Dark,true,Mono,max:w-4);
            }
            if(selected)d.DrawRectangle(null,new Pen(B("#F2FDFF"),1.4),new(x+.4,y+.4,Max(.5,w-.8),h-.8));
        }
    }
    MusicItem DrumOwner(int tick)=>HitOrder(false).FirstOrDefault(m=>m.Drums&&Covers(m,tick))??T.Item;
    bool StartDrum(Point p,MouseButton button,ModifierKeys mods)
    {
        int t=DrumAt(p.X);if(t>=Limit)return false;
        int key=DrumKey(p.Y);
        var owner=DrumOwner(t);
        strokeVelocity=mods==ModifierKeys.Shift?122:mods==ModifierKeys.Control?46:0;
        paintDrum=button==MouseButton.Left&&Tool==RollTool.Draw&&(strokeVelocity>0||!owner.Notes.Any(n=>n.Pitch==key&&InColumn(n,t)));
        mode="drum";stroked.Clear();S.Selected.Clear();
        StrokeDrum(p,p);return true;
    }
    void StrokeDrum(Point a,Point b)
    {
        double delta=Max(Abs(a.X-b.X)/Max(.5,Pixels*S.GridTicks*.36),Abs(a.Y-b.Y)/(RowH*.4));
        int steps=Clamp((int)Ceiling(delta),1,65536);
        bool touched=false;
        for(int i=0;i<=steps;i++){
            Point p=a+(b-a)*(i/(double)steps);
            if(p.X<Gutter||p.X>W||p.Y<GridTop||p.Y>=Line)continue;
            int at=DrumAt(p.X),key=DrumKey(p.Y);
            if(at>=Limit)continue;
            var owner=DrumOwner(at);
            if(!stroked.Add((owner,at,key)))continue;
            var prior=owner.Notes.LastOrDefault(n=>n.Pitch==key&&InColumn(n,at));
            if(paintDrum&&prior!=null&&strokeVelocity!=0){
                if(strokeVelocity!=prior.Velocity){
                    BeginEdit();dragPart=owner;prior.Velocity=strokeVelocity;
                    if(stroked.Count==1)S.Preview(key,prior.Velocity,prior);
                }
                S.Selected.Add(prior);touched=true;continue;
            }
            if(paintDrum==(prior!=null))continue;
            BeginEdit();dragPart=owner;touched=true;
            if(paintDrum){
                int tick=at,step=S.GridTicks;
                if(owner.BeatGrid is {} grid&&grid.Step==step&&((at-owner.From)/step&1)!=0)
                    tick+=(int)Round(Min(step,DrumEnd(at)-at)*(grid.Swing-50)*.02);
                tick=Min(tick,Min(Limit-1,DrumEnd(at)-1));
                int duration=Min(24,DrumEnd(at)-tick);
                if(owner.Span>0&&at<owner.End&&at>=owner.From){
                    tick=Min(tick,owner.End-1);duration=Min(duration,owner.End-tick);
                }
                var n=new Note{Tick=tick,Pitch=key,Length=Max(1,duration),Velocity=strokeVelocity>0?strokeVelocity:S.DefaultVel};
                owner.Notes.Add(n);S.Selected.Add(n);
                if(stroked.Count==1)S.Preview(key,n.Velocity,n);
            }else{
                owner.Notes.Remove(prior!);S.Selected.Remove(prior!);
            }
        }
        if(touched){S.UpdateSelection();InvalidateVisual();}
    }
    internal bool AdjustHit(Point p,int steps)
    {
        if(!DrumMode||p.X<Gutter||p.Y<GridTop||p.Y>=Line||mode!=""||IsMouseCaptured)return false;
        var (owner,n)=NoteAt(p);
        if(owner?.Drums!=true||n==null)return false;
        int v=Clamp(n.Velocity+Clamp(steps,-26,26)*5,1,127);
        if(v==n.Velocity)return true;
        if(owner!=T.Item)S.FocusRollItem(owner,true);
        S.Edit(()=>{n.Velocity=v;S.Selected.Clear();S.Selected.Add(n);});
        S.Preview(n.Pitch,v,n);HoverDrum(p);
        S.Status($"{KeyName(n.Pitch,true)}　｜　強さ {v}　・　Ctrl ＋ ホイールで変更");
        return true;
    }
    bool HoverDrum(Point p)
    {
        int key=p.Y>=GridTop&&p.Y<Line?DrumKey(p.Y):-1,at=p.X>=Gutter?DrumAt(p.X):-1;
        if(key!=hoverDrum||at!=hoverStep){hoverStep=at;hoverDrum=key;InvalidateVisual();}
        if(key<0||Tool is not (RollTool.Draw or RollTool.Erase))return false;
        Cursor=p.X<Gutter||Tool==RollTool.Draw?Cursors.Hand:Cursors.No;
        var hit=at>=0?DrumOwner(at).Notes.LastOrDefault(n=>n.Pitch==key&&InColumn(n,at)):null;
        ToolTip=KeyName(key,true)+(at<0?"　｜　試聴":hit!=null?$"　｜　{Song.Position(hit.Tick)}　強さ {hit.Velocity}　Ctrl ＋ ホイールで調整":"　｜　"+Song.Position(at)+"　Shift で強く、Ctrl で弱く入力");
        return true;
    }
}

public partial class Studio
{
    Button drumView=null!;
    readonly StackPanel melodicTools=Row(),drumTools=Row();
    internal ValueBox DrumVelocity=null!;
    void DrumSwitch(StackPanel toolbar)
    {
        drumView=toolbar.Put(Btn("ビート表示",()=>Roll.UseDrumSteps(!Roll.StepsVisible),
            "ビート表示と通常のノートを切り替えます。Alt ＋ ホイールで縦移動。",83,23,Edge),margin:3);
    }
    void DrumEntryTools(StackPanel parent)
    {
        parent.Put(drumTools);
        drumTools.Put(Label("強さ",11.5,Muted),margin:6);
        DrumVelocity=drumTools.Put(new ValueBox(1,127,DefaultVel,56,"新しい打点の強さ　｜　Shift で強く、Ctrl で弱く入力"));
        DrumVelocity.Edited+=n=>{
            DefaultVel=Prefs.Velocity=n;SavePreferences();
            Status($"これから入力する音の強さ　{n}　｜　入力済みの打点は Ctrl ＋ ホイールで調整");
        };
        drumTools.Put(HintFor(Btn(Pair("\uE80A","ビート",Accent,12),()=>Workspace.Activate("beat"),"パターンを選んでドラムを配置",70,23,"#37504E"),"beat"),margin:6);
        drumTools.Put(Btn("強弱 ▾",DrumHelp,"強弱を変える・選択中の音を調整",54,23,Field)).Click+=(_,e)=>{
            if(e.Source is Button b)ShowMenu(b,StrengthMenu());
        };
        void DrumHelp()=>Status("Shift で強く、Ctrl で弱く入力　｜　打点の上で Ctrl ＋ ホイールを回して強さを調整");
        ContextMenu StrengthMenu()
        {
            var active=Current.Items.Where(m=>m.Drums).SelectMany(m=>m.Notes).Where(Selected.Contains).ToArray();
            void Apply(int amount){
                if(active.Any(n=>n.Velocity!=amount))Edit(()=>{foreach(var n in active)n.Velocity=amount;});
            }
            return MenuOf(
                ($"選択した {active.Length} 音を {DefaultVel} に","",active.Length==0?null:()=>Apply(DefaultVel)),
                ("選択した音を強く  (122)","",active.Length==0?null:()=>Apply(122)),
                ("選択した音を弱く  (46)","",active.Length==0?null:()=>Apply(46)),
                ("-","",null),("強く入力","Shift ＋ ドラッグ",null),("弱く入力","Ctrl ＋ ドラッグ",null),("打点の強さを調整","Ctrl ＋ ホイール",null));
        }
    }
    internal void SyncDrumSwitch()
    {
        if(drumView==null||DrumVelocity==null)return;
        drumView.Visibility=Current.Drums?Visibility.Visible:Visibility.Collapsed;
        drumTools.Visibility=Roll.DrumMode?Visibility.Visible:Visibility.Collapsed;
        melodicTools.Visibility=Roll.DrumMode?Visibility.Collapsed:Visibility.Visible;
        if(!DrumVelocity.IsKeyboardFocusWithin&&DrumVelocity.Value!=DefaultVel)DrumVelocity.Value=DefaultVel;
        Mark(drumView,Roll.DrumMode);
    }
}
