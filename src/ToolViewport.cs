using static System.Math;
namespace OtoRoom;

// An ordinary dock uses all available space. If the user makes a split very
// small, offer scrolling in that dimension instead of clipping action buttons.
// Measure the document within finite bounds so charts can still scale to fit.
internal sealed class ToolViewport:ScrollViewer
{
    readonly FrameworkElement body;
    readonly double minWidth,minHeight;
    internal ToolViewport(string id,FrameworkElement content)
    {
        body=content;Content=body;
        if(TryFindResource("ToolScrolling") is ControlTemplate scroll)Template=scroll;
        (minWidth,minHeight)=id switch{
            "plugins"=>(356,200),
            "history"=>(310,165),
            "monitor"=>(336,180),
            "scale"=>(274,156),
            "presets"=>(344,220),
            "master"=>(375,194),
            "record"=>(375,245),
            "progression"=>(406,239),
            "backing"=>(430,264),
            "expression"=>(386,254),
            "motion"=>(340,162),
            "tempo"=>(354,170),
            _=>(326,157)
        };
        VerticalScrollBarVisibility=HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;
        CanContentScroll=false;Focusable=false;
        HorizontalContentAlignment=HorizontalAlignment.Stretch;VerticalContentAlignment=VerticalAlignment.Stretch;
    }
    internal static Size Floating(string id)=>id switch{
        "plugins"=>new(680,575),
        _ when DockWorkspace.PluginTab(id)=>new(435,545),
        "monitor"=>new(630,488),
        "history"=>new(460,568),
        "scale"=>new(440,602),
        "record"=>new(918,495),
        "master"=>new(997,638),
        "motion"=>new(884,463),
        "progression"=>new(990,469),
        "tempo"=>new(899,542),
        "backing"=>new(964,516),
        "presets"=>new(790,520),
        "expression"=>new(1020,528),
        _=>new(1016,637)
    };
    protected override Size MeasureOverride(Size constraint)
    {
        double w=double.IsFinite(constraint.Width)?Floor(constraint.Width):minWidth;
        double h=double.IsFinite(constraint.Height)?Floor(constraint.Height):minHeight;
        // The theme uses 11 DIP scrollbars. Account for one scrollbar causing
        // the other axis to overflow at the boundary.
        double rail=TryFindResource("ToolScrolling")==Template?11:Max(11,SystemParameters.VerticalScrollBarWidth);
        bool x=w<minWidth,y=h<minHeight;
        x|=y&&w-rail<minWidth;y|=x&&h-rail<minHeight;
        var width=Max(minWidth,w-(y?rail:0));var height=Max(minHeight,h-(x?rail:0));
        if(body.Width!=width)body.Width=width;
        if(body.Height!=height)body.Height=height;
        return base.MeasureOverride(constraint);
    }
}
