using System.Globalization;
using System.Text;
using static System.Math;
namespace OtoRoom;

// One canonical sample or tick count. Formatting the linked fields never
// becomes input again, so cycling focus cannot accumulate rounding error.
internal sealed class LengthEditor:StackPanel
{
    readonly List<(TextBox Box,double Scale)> fields=[];
    readonly TextBlock preview,validation;
    readonly bool audio;
    readonly int maximum,original,start;
    readonly Song song;
    readonly double perTick;
    bool syncing;
    internal int Value {get;private set;}
    internal bool CanApply {get;private set;}
    internal Action<bool>? Changed;
    internal TextBox NumberAt(int i)=>fields[i].Box;
    string Unit=>audio?"フレーム":"tick";
    internal LengthEditor(Song song,int start,int length,int maximum,int playhead,bool audio,string title)
    {
        this.song=song;this.start=start;this.maximum=maximum;this.audio=audio;original=length;
        perTick=audio?song.FramesPerTick:1;
        double perSecond=audio?Synth.Rate:Synth.Rate/song.FramesPerTick;
        var header=this.Put(new DockPanel{Height=25});
        header.Put(Label($"{song.Numerator}/{song.Denominator}　♩ = {song.Bpm}",12,Muted),Dock.Right);
        header.Put(Label(title,13,Accent,true)).ToolTip=title;
        this.Put(Label("開始位置　"+song.Position(start)+"　　右端の位置を変更します。",12,Muted));
        var form=this.Put(new UniformGrid{Columns=2,Rows=2});form.Margin=new(0,13,0,9);
        void Add(string label,double scale){
            var cell=form.Put(new DockPanel{Height=32,Margin=new(0,2,8,2)});
            cell.Put(Label(label,12,Muted)).Width=66;
            var box=cell.Put(new TextBox{Height=28,MaxLength=20,HorizontalContentAlignment=HorizontalAlignment.Right,
                VerticalContentAlignment=VerticalAlignment.Center,Padding=new(5,0,6,0),ToolTip=label+"で指定"});
            fields.Add((box,scale));
            box.GotKeyboardFocus+=(_,_)=>box.SelectAll();
            box.TextChanged+=(_,_)=>{
                if(syncing)return;
                string text=box.Text.Trim().Normalize(NormalizationForm.FormKC);
                bool valid=double.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n);
                double v=Round(n*scale,MidpointRounding.AwayFromZero);
                Set(valid&&v>=1&&v<=maximum?(int)v:0,box);
            };
        }
        Add("小節",song.Bar*perTick);Add("拍",song.Pulse*perTick);Add("秒",perSecond);Add(Unit,1);
        var buttons=this.Put(new UniformGrid{Columns=4,Height=29});
        void Preset(string name,int size,string tip){
            var b=buttons.Put(Btn(name,()=>Set(size),tip,double.NaN,25,Edge),margin:2);
            b.IsEnabled=size>0&&size<=maximum;
        }
        int Count(double ticks)=>(int)Min(int.MaxValue,Round(ticks*perTick));
        Preset("1 小節",Count(song.Bar),"1 小節分の長さ");
        Preset("4 小節",Count(4*song.Bar),"4 小節分の長さ");
        Preset("赤線まで",Count(Max(0,playhead-start)),"再生位置までの長さ");
        Preset(audio?"素材の末尾":"変更前に戻す",audio?maximum:original,audio?"元の音声素材の範囲内で最大にする":"ダイアログを開いたときの長さに戻す");
        preview=this.Put(Label("",13,Ink,true));preview.Margin=new(2,14,0,5);
        validation=this.Put(Label("",11.5,Muted));validation.Margin=new(2,0,0,0);
        Set(length);
    }
    void Set(int value,TextBox? owner=null)
    {
        CanApply=value>=1&&value<=maximum;
        if(CanApply){
            Value=value;
            syncing=true;
            try{
                foreach(var (b,scale) in fields)if(b!=owner)b.Text=(value/scale).ToString("0.#########",CultureInfo.InvariantCulture);
            }finally{syncing=false;}
            double duration=Value/perTick;
            preview.Text=$"終了　{song.Position(start+(int)Round(duration))}　　{Value:N0} {Unit}　・　{duration*song.FramesPerTick/Synth.Rate:0.000} 秒";
        }else preview.Text="長さを入力してください。";
        preview.Foreground=B(CanApply?Accent:Hot);
        validation.Text=CanApply?
            audio?"音声は元の素材の範囲で伸縮できます。再生速度は変わりません。":"短くして隠れた音符は、アイテムの両端を広げると戻ります。":
            $"1 ～ {maximum:N0} {Unit} の範囲に入る長さを指定してください。";
        Changed?.Invoke(CanApply);
    }
    internal void FocusFirst(){
        var field=NumberAt(audio?2:0);
        field.Focus();field.SelectAll();
    }
}
