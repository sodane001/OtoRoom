namespace OtoRoom;

// Shared line icons make the same tool recognizable in the menu, the
// searchable window list and the dock tab, including on older Windows fonts.
internal static class ToolMark
{
    static readonly Dictionary<string,Geometry> marks=new(){
        ["motion"]=Shape("M1,16 l3,-3 3,3 -3,3 Z M17,4 l3,-3 3,3 -3,3 Z M7,15 C14,15 10,5 17,5 M3,4 H8 M16,16 H21"),
        ["tempo"]=Shape("M2,20 L8,3 H14 L20,20 Z M11,16 L20,6 M6,16 H16 M9,7 H11 M8,11 H11"),
        ["visual"]=Shape("M1,12 v2 M5,8 v8 M9,2 v20 M13,6 v12 M17,9 v6 M21,6 v12"),
        ["progression"]=Shape("M1,3 H10 V12 H1 Z M14,10 H23 V19 H14 Z M14,3 H19 V6 M9,19 H4 V16"),
        ["master"]=Shape("M3,19 A10,10 0 1 1 21,19 Z M11,16 L17,8 M5,13 H6 M12,6 V7 M18,13 H19"),
        ["expression"]=Shape("M3,7 C3,1 10,1 12,6 C14,1 21,1 21,7 C21,11 18,15 12,21 C9,18 7,16 5,13 M1,11 H7 L9,8 L12,15 L14,11 H17"),
        ["history"]=Shape("M3,3 V9 H9 M3,9 A9,9 0 1 1 4,17 M12,6 V12 L16,15"),
        ["monitor"]=Shape("M2,3 H22 V18 H2 Z M8,22 H16 M12,18 V22 M5,11 H8 L10,6 14,15 16,10 H19"),
        ["scale"]=Shape("M2,3 H22 V20 H2 Z M7,12 V20 M12,12 V20 M17,12 V20 M6,3 V12 H8 V3 M11,3 V12 H13 V3 M16,3 V12 H18 V3"),
        ["backing"]=Shape("M6,15 V5 L17,2 V13 M6,15 a3,2.4 0 1 1 -6,0 a3,2.4 0 0 1 6,0 M17,13 a3,2.4 0 1 1 -6,0 a3,2.4 0 0 1 6,0 M21,9 V19 H12"),
        ["record"]=Shape("M12,2 A10,10 0 1 1 11.99,2 M12,8 A4,4 0 1 1 11.99,8"),
        ["presets"]=Shape("M3,2 H17 L21,6 V21 H3 Z M8,2 V9 H15 V2 M7,21 V13 H17 V21"),
        ["mix"]=Shape("M4,1 V10 M4,14 V21 M2,10 H6 V14 H2 Z M12,1 V5 M12,9 V21 M10,5 H14 V9 H10 Z M20,1 V14 M20,18 V21 M18,14 H22 V18 H18 Z"),
        ["synth"]=Shape("M2,13 Q7,-4 12,12 T22,11 M2,20 H8 V15 H15"),
        ["tune"]=Shape("M1,16 H6 V11 H11 V6 H18 M6,20 C16,20 12,10 22,10"),
        ["fxpanel"]=Shape("M4,19 A10,10 0 1 1 20,19 M12,9 A6,6 0 1 1 11.99,9 M12,14 L15,11")
    };
    static Geometry Shape(string d){var g=Geometry.Parse(d);g.Freeze();return g;}
    internal static FrameworkElement Draw(DockWorkspace.Tool tool,double size,string ink)
    {
        if(!marks.TryGetValue(tool.Id,out var g))return Glyph(tool.Icon,size,ink);
        var picture=new System.Windows.Shapes.Path{Data=g,Stroke=B(ink),StrokeThickness=1.85,
            StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round,
            Width=24,Height=24};
        return new Viewbox{Width=size,Height=size,Child=picture,VerticalAlignment=VerticalAlignment.Center};
    }
    internal static StackPanel Caption(DockWorkspace.Tool tool,string color,double size)
    {
        var row=Row();row.Put(Draw(tool,size+1,color));
        row.Put(Label(tool.Title,size,color,true)).Margin=new(7,0,0,0);return row;
    }
}
