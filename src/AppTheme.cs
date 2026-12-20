using static System.Math;
using C=System.Windows.Media.Color;
namespace OtoRoom;

// The editor chrome has its own palette. Images, film frames, notation,
// user track colours and worker threads keep their literal colours.
internal static class AppTheme
{
    internal sealed record Palette(string Title,string Back,string Surface,string Bar,string Input,string Border,string Main,string Text,string Hint,string Select);
    internal static readonly Palette[] Choices=[
        new("チャコール（標準）",Base,Bg,Header,Field,Edge,Accent,Ink,Muted,"#305954"),
        new("ミッドナイト","#080E1B","#162339","#233653","#0F192A","#364E70","#75C7FF","#F1F7FF","#ADC4DB","#224C71"),
        new("フォレスト","#0B1615","#19332E","#25443C","#10231F","#35564D","#94E59F","#F0FCF1","#BBCECA","#295A43"),
        new("アメジスト","#180F24","#2C203D","#412D55","#21162D","#57416A","#D4ACFF","#FBF1FF","#CCBEDB","#593979"),
        new("ウォルナット","#1C1311","#342620","#49352B","#271B15","#654C3A","#FFD18C","#FFF5E4","#DBC9B9","#654722"),
        new("スレート","#1B2632","#354658","#425469","#283646","#586C82","#75F1D8","#FFFFFF","#D0DFEC","#2A656A"),
        new("ハイコントラスト","#000000","#101010","#232323","#050505","#535353","#FFE568","#FFFFFF","#DFDFDF","#594715")
    ];
    // A brush already held by an inactive or floating panel updates in place.
    // Worker dispatchers always use UI.Raw (frozen) to avoid a thread affinity.
    [ThreadStatic] static Dictionary<string,SolidColorBrush>? active;
    [ThreadStatic] static int literalDepth;
    [ThreadStatic] static int selection;
    internal static bool Literal=>literalDepth!=0;
    internal readonly struct LiteralScope:IDisposable
    {
        public LiteralScope(){literalDepth++;}
        public void Dispose()=>literalDepth--;
    }
    internal static LiteralScope Artwork()=>new();
    internal static int Current=>selection;
    internal static bool Valid(int id)=>id>=0&&id<Choices.Length;

    static string? Translate(string hex,Palette p)=>hex switch{
        Base or "#17191B" or "#15191F" or "#171A1F"=>p.Back,
        Field or "#1B1C1E" or "#1E1F21" or "#1A1C1E" or "#202224" or "#202327" or "#202226" or "#212326" or "#202326"=>p.Input,
        Bg or "#242629" or "#2D2F32" or "#242628" or "#222426" or "#222427" or "#222528" or "#232629" or "#26292D" or "#26292E" or "#24272B" or "#292B2E" or "#2B2E31" or "#2B2E32" or "#2B2E33"=>p.Surface,
        Header or "#2E3033" or "#303235" or "#303336" or "#2D2E31" or "#343944" or "#2D3033" or "#303338" or "#33373C" or "#36393E" or "#3A3C40"=>p.Bar,
        Edge or "#4C4F52" or "#434854" or "#53565B" or "#555D66" or "#56585A" or "#636569" or "#3E4248" or "#303438" or "#444A50"=>p.Border,
        "#57595D" or "#63707D" or "#59606B" or "#555B60" or "#515866"=>Mix(p.Border,p.Hint,.32),
        Accent or "#5BDECA"=>p.Main,
        Ink or "#D9DEE7" or "#E9EDF3" or "#EEF1F6" or "#F6FAFF"=>p.Text,
        Muted or "#AFBAC6" or "#C4CCDA"=>p.Hint,
        "#39867E" or "#242E34" or "#364145" or "#38504F" or "#40515B" or "#254840" or "#285147" or "#28514D" or "#305954" or "#2A645C" or "#315957" or "#275655" or "#355251" or "#37484B"=>p.Select,
        _=>null
    };
    static string Mix(string low,string high,double amount){
        var a=Raw(low).Color;var b=Raw(high).Color;
        byte F(int x,int y)=>(byte)Round(x+(y-x)*amount);
        return $"#{F(a.R,b.R):X2}{F(a.G,b.G):X2}{F(a.B,b.B):X2}";
    }
    static C Value(string name)=>Raw(selection==0?name:Translate(name,Choices[selection])??name).Color;
    internal static SolidColorBrush Brush(string name)
    {
        if(literalDepth!=0)return Raw(name);
        if(active==null){
            if(Application.Current?.Dispatcher.CheckAccess()!=true)return Raw(name);
            active=new(StringComparer.Ordinal);
        }
        if(active.TryGetValue(name,out var saved)&&!saved.IsFrozen)return saved;
        if(Translate(name,Choices[0])==null)return Raw(name);
        return active[name]=new SolidColorBrush(Value(name));
    }
    internal static void Apply(int id)
    {
        selection=Valid(id)?id:0;
        active??=new(StringComparer.Ordinal);
        foreach(var (name,brush) in active)if(!brush.IsFrozen)brush.Color=Value(name);
        if(Application.Current is {} app){
            foreach(string hex in new[]{"1B1C1E","2D2E31","343944","39867E","40515B","53565B","555D66","56585A","57595D",
                "5BDECA","636569","AFBAC6","D9DEE7","E9EDF3","EEF1F6","F6FAFF"}){
                var b=new SolidColorBrush(Value("#"+hex));b.Freeze();
                app.Resources["Chrome"+hex]=b;
            }
        }
        ClearTextCache();
    }
}

public partial class Studio
{
    Action? syncTheme;
    internal void SetTheme(int id)
    {
        if(!AppTheme.Valid(id))return;
        AppTheme.Apply(id);Prefs.Theme=id;syncTheme?.Invoke();
        SavePreferences();
        Timeline.InvalidateVisual();Roll.InvalidateVisual();PitchEditor.Graph.InvalidateVisual();
        foreach(var tool in Workspace.All)tool.Body.InvalidateVisual();
        Status("テーマを変更しました　｜　"+AppTheme.Choices[id].Title);
    }
    void ThemeRow(StackPanel stack)
    {
        Heading(stack,"外観");
        var row=stack.Put(new DockPanel{Height=34});
        row.Put(Label("テーマ",12.5,Ink)).Width=98;
        Button selector=null!;
        StackPanel Sample(int i){
            var p=AppTheme.Choices[i];var sample=Row();
            foreach(string color in new[]{p.Back,p.Surface,p.Bar,p.Main})
                sample.Put(new Border{Background=Raw(color),Width=12,Height=15});
            sample.Put(Label(p.Title,12,Ink),margin:8);
            return sample;
        }
        void Refresh(){
            var area=new DockPanel();area.Put(Glyph("\uE70D",10),Dock.Right,3);
            area.Put(Sample(Prefs.Theme));selector.Content=area;
        }
        selector=row.Put(UI.Drop("",()=>{
            var menu=new ContextMenu();
            for(int i=0;i<AppTheme.Choices.Length;i++){
                int id=i;
                var item=new MenuItem{Header=Sample(i),InputGestureText=i==Prefs.Theme?"✓":""};
                item.Click+=(_,_)=>SetTheme(id);
                menu.Items.Add(item);
            }
            return menu;
        },"すべてのプロジェクトで共通の配色です。映像の書き出し色は変わりません。"));
        selector.Background=B(Field);selector.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        syncTheme=Refresh;Refresh();
    }
}
