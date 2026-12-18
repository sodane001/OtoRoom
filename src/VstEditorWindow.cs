using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
namespace OtoRoom;

// Only windows from this particular instrument's private VST host qualify.
// VOCALOID7 7.0.2 opens the sequencer in a second WPF window in that process.
// Its IPlugView is a different, much smaller window.
internal sealed class VstEditorWindow
{
    const int Style=-16,Extended=-20;
    const uint Child=0x40000000,Visible=0x10000000,ThickFrame=0x40000,MaxBox=0x10000;
    const uint WindowBits=0x80000000|0x00CF0000|0x20000000|0x01000000; // popup, frame, minimized/maximized
    const uint ClipChildren=0x02000000,ClipSiblings=0x04000000;
    const uint NoActivate=0x10,NoZOrder=4,FrameChanged=0x20,Show=0x40,Hide=0x80,NoSize=1,NoMove=2;
    const uint Quiet=NoZOrder|NoActivate;
    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct Placement {
        public int Length,Flags,ShowCmd,MinX,MinY,MaxX,MaxY;
        public Bounds Normal;
    }
    delegate bool Visit(nint h,nint data);
    [DllImport("user32")] static extern bool EnumWindows(Visit callback,nint data);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(nint h,StringBuilder buffer,int count);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint h,StringBuilder buffer,int count);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern bool IsWindowEnabled(nint h);
    [DllImport("user32")] static extern bool IsHungAppWindow(nint h);
    [DllImport("user32")] static extern nint GetParent(nint h);
    [DllImport("user32")] static extern nint SetParent(nint h,nint parent);
    [DllImport("user32")] static extern uint GetWindowLongW(nint h,int index);
    [DllImport("user32")] static extern uint SetWindowLongW(nint h,int index,uint style);
    [DllImport("user32")] static extern bool GetWindowPlacement(nint h,ref Placement data);
    [DllImport("user32")] static extern bool SetWindowPlacement(nint h,in Placement data);
    [DllImport("user32")] static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] static extern bool GetClientRect(nint h,out Bounds rect);
    [DllImport("user32")] static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] static extern bool ShowWindow(nint h,int command);
    [DllImport("user32")] static extern nint GetFocus();
    [DllImport("user32")] static extern bool IsChild(nint parent,nint h);

    internal readonly nint Handle;
    readonly int pid;
    readonly uint style,extended;
    readonly Placement original;
    readonly bool resizable;
    internal bool MainEditor {get;}
    internal bool Live=>Owned(Handle,pid);
    internal bool Hidden=>Live&&(GetWindowLongW(Handle,Style)&Visible)==0;
    internal bool Attached=>parent!=0&&Live&&GetParent(Handle)==parent;
    internal bool Focused{
        get{var h=GetFocus();return h!=0&&Attached&&(h==Handle||IsChild(Handle,h));}
    }
    internal bool Available=>Live&&IsWindowEnabled(Handle)&&!IsHungAppWindow(Handle);
    nint parent;
    internal (int W,int H) Client=>SizeOf(Handle);
    internal static (int W,int H) SizeOf(nint h)=>GetClientRect(h,out var r)?(r.Right,r.Bottom):(0,0);
    static bool Owned(nint h,int pid)=>h!=0&&pid>0&&GetWindowThreadProcessId(h,out var actual)!=0&&actual==pid;

    // Only query the sequencer state when its own modal dialogs have closed.
    // A WPF editor embedded as a child can stay enabled during an owned dialog.
    internal static bool DialogOpen(int pid)
    {
        bool found=false;
        EnumWindows((h,_)=>{
            if(!Owned(h,pid)||!IsWindowVisible(h))return true;
            var name=new StringBuilder(200);GetClassName(h,name,name.Capacity);
            string type=name.ToString();
            if(type=="#32770"||GetParent(h)!=0&&type.StartsWith("HwndWrapper[",StringComparison.Ordinal)&&(GetWindowLongW(h,Extended)&0x80)==0){
                found=true;return false;
            }
            return true;
        },0);
        return found;
    }
    internal static nint FindMain(int pid)
    {
        nint result=0;
        EnumWindows((h,_)=>{
            if(!Owned(h,pid)||!IsWindowVisible(h)||GetParent(h)!=0)return true;
            // Exclude splash, license prompt, file pickers and owned dialogs even
            // when they share the editor title and process.
            uint style=GetWindowLongW(h,Style);
            if((style&(Child|ThickFrame|MaxBox))!=(ThickFrame|MaxBox)||(GetWindowLongW(h,Extended)&0x80)!=0)return true;
            var name=new StringBuilder(256);
            GetClassName(h,name,name.Capacity);
            if(!name.ToString().StartsWith("HwndWrapper[",StringComparison.Ordinal))return true;
            GetWindowText(h,name,name.Capacity);
            if(!name.ToString().Contains("VOCALOID7",StringComparison.OrdinalIgnoreCase))return true;
            result=h;return false;
        },0);
        return result;
    }
    internal static VstEditorWindow? Find(VstSession session)
    {
        if(!session.Healthy)return null;
        var pid=session.ProcessId;
        var main=FindMain(pid);
        if(main!=0)return new(main,pid,true);
        if(session.ParkedEditor is {Live:true} prior&&prior.pid==pid&&GetParent(prior.Handle)==0)return prior;
        var wrapper=session.EditorHandle;
        if(!Owned(wrapper,pid))return null;
        // Never mistake a small controller/launcher for the Yamaha sequencer.
        var size=SizeOf(wrapper);
        if(session.Sequencer&&(size.W<720||size.H<350))return null;
        return new(wrapper,pid,false);
    }
    internal VstEditorWindow(nint h,int processId,bool main)
    {
        if(!Owned(h,processId)||GetParent(h)!=0)throw new InvalidOperationException("編集画面が切り替わりました。もう一度開いてください。");
        Handle=h;pid=processId;MainEditor=main;
        style=GetWindowLongW(h,Style);extended=GetWindowLongW(h,Extended);
        resizable=(style&ThickFrame)!=0;
        var placement=new Placement{Length=Marshal.SizeOf<Placement>()};
        if((style&Child)!=0||!GetWindowPlacement(h,ref placement))throw new InvalidOperationException("編集画面の位置を取得できません。");
        original=placement;
    }
    internal bool Attach(nint anchor)
    {
        if(Attached)return parent==anchor;
        if(!Owned(anchor,Environment.ProcessId)||!Available||GetParent(Handle)!=0)return false;
        // Remember maximized placement, but lay the child out in normal state.
        if((style&0x21000000)!=0){
            var normal=original;normal.ShowCmd=4;normal.Flags=0;
            SetWindowPlacement(Handle,in normal);
        }
        var native=Client;
        SetWindowPos(Handle,0,0,0,0,0,Quiet|NoSize|NoMove|Hide);
        SetWindowLongW(Handle,Style,(style&~(WindowBits|Visible))|Child|ClipSiblings|ClipChildren);
        SetWindowLongW(Handle,Extended,extended&~0x40301u); // taskbar button and non-client edges
        SetParent(Handle,anchor);
        parent=anchor;
        if(!Attached){
            Restore(true);return false;
        }
        var (w,h)=SizeOf(anchor);
        var (width,height)=resizable?Extent(w,h,GetDpiForWindow(anchor)/96.0):native;
        if(!SetWindowPos(Handle,0,0,0,width,height,
            Quiet|FrameChanged|Show)){
            Restore(true);return false;
        }
        return true;
    }
    internal (int W,int H) Extent(int width,int height,double scale)
    {
        if(!resizable)return Client;
        // Keep the native menus, transport and keyboard reachable on short splits.
        return (Math.Max(width,(int)Math.Ceiling((MainEditor?940:480)*scale)),
                Math.Max(height,(int)Math.Ceiling((MainEditor?520:300)*scale)));
    }
    internal void Move(int x,int y,int width,int height)
    {
        if(!Attached||IsHungAppWindow(Handle))return;
        SetWindowPos(Handle,0,x,y,width,height,Quiet|Show|(resizable?0:NoSize));
    }
    internal void Restore(bool show)
    {
        if(parent==0||!Live){parent=0;return;}
        nint prior=parent;parent=0;
        // Never change a window taken back by the plug-in or a recycled handle.
        var current=GetParent(Handle);
        if(current!=0&&current!=prior)return;
        SetWindowPos(Handle,0,0,0,0,0,Quiet|NoMove|NoSize|Hide);
        SetParent(Handle,0);
        SetWindowLongW(Handle,Style,style&~(Visible|0x21000000u));
        SetWindowLongW(Handle,Extended,extended);
        SetWindowPos(Handle,0,0,0,0,0,Quiet|NoMove|NoSize|FrameChanged);
        var placement=original;
        placement.ShowCmd=show?(original.ShowCmd==3?3:4):0;
        SetWindowPlacement(Handle,in placement);
    }
    internal void BringForward()
    {
        if(!Live||GetParent(Handle)!=0)return;
        ShowWindow(Handle,(GetWindowLongW(Handle,Style)&0x20000000)!=0?9:5);
        SetForegroundWindow(Handle);
    }
}

// HwndHost owns this local clipping window only. WPF reparents it to its
// parking window when switching tabs. The instrument and its UI stay alive.
internal sealed class EditorAnchor: HwndHost
{
    [DllImport("user32",CharSet=CharSet.Unicode)]
    static extern nint CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32")] static extern bool DestroyWindow(nint h);
    internal Action? Resized,Releasing;
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        var h=CreateWindowEx(4,"STATIC","",0x56000000,0,0,1,1,parent.Handle,0,0,0);
        return new(this,h);
    }
    protected override void DestroyWindowCore(HandleRef h)
    {
        Releasing?.Invoke();
        DestroyWindow(h.Handle);
    }
    protected override nint WndProc(nint h,int msg,nint w,nint l,ref bool handled)
    {
        if(msg==5)Resized?.Invoke(); // WM_SIZE from WPF, in device pixels
        return base.WndProc(h,msg,w,l,ref handled);
    }
}
