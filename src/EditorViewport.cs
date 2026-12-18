using System.Windows.Threading;
namespace OtoRoom;

// WPF controls occupy separate grid cells. A ScrollViewer cannot clip a
// foreign HWND; move the child inside its local native viewport instead.
internal sealed class EditorViewport:Grid,IDisposable
{
    readonly EditorAnchor anchor=new(){Focusable=false};
    readonly ScrollBar horizontal=new(){Orientation=Orientation.Horizontal,SmallChange=32,Visibility=Visibility.Collapsed};
    readonly ScrollBar vertical=new(){Orientation=Orientation.Vertical,SmallChange=32,Visibility=Visibility.Collapsed};
    bool adjusting,pending;
    internal VstEditorWindow? Editor {get;private set;}
    internal bool EditorFocused=>Editor?.Focused==true;
    internal nint AnchorHandle=>anchor.Handle;
    internal bool Embedded=>Editor?.Attached==true;
    internal EditorViewport()
    {
        Background=B(Base);ClipToBounds=true;
        RowDefinitions.Add(new());RowDefinitions.Add(new(){Height=GridLength.Auto});
        ColumnDefinitions.Add(new());ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        Children.Add(anchor);
        Children.Add(vertical);SetColumn(vertical,1);
        Children.Add(horizontal);SetRow(horizontal,1);
        horizontal.ValueChanged+=(_,_)=>Fit();
        vertical.ValueChanged+=(_,_)=>Fit();
        anchor.Resized=ScheduleFit;
        anchor.Releasing=()=>Release(false);
        anchor.IsVisibleChanged+=(_,_)=>ScheduleFit();
        anchor.DpiChanged+=(_,_)=>ScheduleFit();
    }
    internal bool Embed(VstEditorWindow editor)
    {
        if(Editor==editor&&Embedded)return true;
        Release(false);
        if(anchor.Handle==0||!editor.Attach(anchor.Handle))return false;
        Editor=editor;
        horizontal.Value=vertical.Value=0;
        Fit();ScheduleFit();
        return Embedded;
    }
    internal void Release(bool show)
    {
        var old=Editor;
        Editor=null;
        old?.Restore(show);
        horizontal.Visibility=vertical.Visibility=Visibility.Collapsed;
    }
    void ScheduleFit()
    {
        if(pending||Editor==null)return;
        pending=true;
        _=Dispatcher.BeginInvoke(()=>{pending=false;Fit();},DispatcherPriority.Loaded);
    }
    void Fit()
    {
        if(adjusting||!Embedded||!anchor.IsVisible)return;
        adjusting=true;
        try{
            var (w,h)=VstEditorWindow.SizeOf(anchor.Handle);
            if(w<=1||h<=1)return;
            var scale=VisualTreeHelper.GetDpi(anchor);
            var editor=Editor!;
            var (width,height)=editor.Extent(w,h,scale.DpiScaleX);
            int x=(int)horizontal.Value,y=(int)vertical.Value;
            editor.Move(-x,-y,width,height);
            var size=editor.Client;
            Configure(horizontal,w,size.W);
            Configure(vertical,h,size.H);
            // A resize can clamp the previous offset to a new, smaller range.
            if(x!=(int)horizontal.Value||y!=(int)vertical.Value)
                editor.Move(-(int)horizontal.Value,-(int)vertical.Value,size.W,size.H);
        }finally{adjusting=false;}
    }
    static void Configure(ScrollBar bar,int viewport,int size)
    {
        bar.ViewportSize=viewport;bar.LargeChange=Math.Max(1,viewport-32);
        bar.Maximum=Math.Max(size-viewport,0);
        bar.Visibility=bar.Maximum>0?Visibility.Visible:Visibility.Collapsed;
    }
    internal void Dragging(bool moving)=>anchor.Visibility=moving?Visibility.Hidden:Visibility.Visible;
    public void Dispose(){Release(false);anchor.Dispose();}
}
