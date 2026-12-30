using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinRT.Interop;
namespace VergeQuality4;

internal sealed class Native : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Point {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct Rect {public int X,Y,R,B;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct IconData{
        public int Size;public nint Window;public uint Id,Flags,Callback;public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Tip;
        public uint State,Mask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string Label;
        public uint InfoFlags;public Guid Guid;public nint Balloon;
    }
    [StructLayout(LayoutKind.Sequential)]struct Identifier{public int Size;public nint Window;public uint Id;public Guid Guid;}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern bool Shell_NotifyIconW(uint msg,ref IconData data);
    [DllImport("shell32.dll")]static extern int Shell_NotifyIconGetRect(ref Identifier id,out Rect rect);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint LoadImageW(nint inst,string name,uint type,int width,int height,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(nint h);
    [DllImport("user32.dll")]static extern nint CreatePopupMenu();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool AppendMenuW(nint menu,uint flags,nuint id,string text);
    [DllImport("user32.dll")]static extern int TrackPopupMenu(nint menu,uint flags,int x,int y,int reserved,nint hwnd,nint rect);
    [DllImport("user32.dll")]static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")]static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")]static extern bool GetClientRect(nint h,out Rect r);
    [DllImport("user32.dll")]public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]static extern nint GetWindowLongPtrW(nint hwnd,int index);
    [DllImport("user32.dll")]static extern nint SetWindowLongPtrW(nint hwnd,int index,nint value);
    [DllImport("user32.dll")]public static extern uint GetDpiForWindow(nint h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int MessageBoxW(nint h,string text,string title,int flags);
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(nint h,int attr,ref int value,int size);
    delegate nint Handler(nint h,uint msg,nuint w,nint l,nuint id,nuint data);
    [DllImport("comctl32.dll")]static extern bool SetWindowSubclass(nint h,Handler fn,nuint id,nuint data);
    [DllImport("comctl32.dll")]static extern bool RemoveWindowSubclass(nint h,Handler fn,nuint id);
    [DllImport("comctl32.dll")]static extern nint DefSubclassProc(nint h,uint msg,nuint w,nint l);
    public static void Alert(string text)=>MessageBoxW(0,text,"Verge 优选",0x30);
    readonly uint taskbar=RegisterWindowMessageW("TaskbarCreated");
    readonly Handler handler;
    IconData data;
    readonly Action<int> activate;
    bool light;
    static bool Light()=>Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",0) is 1;
    nint Icon()=>LoadImageW(0,Path.Combine(AppContext.BaseDirectory,(light=Light())?"light.ico":"dark.ico"),1,32,32,16);
    public Native(Window owner,Action<int> activated)
    {
        activate=activated;var hwnd=WindowNative.GetWindowHandle(owner);
        data=new(){Size=Marshal.SizeOf<IconData>(),Window=hwnd,Id=1,Flags=7,Callback=0x8294,
            Icon=Icon(),Tip="Verge 优选 4.4.2",Info="",Label=""};
        handler=Callback;SetWindowSubclass(hwnd,handler,1,0);Shell_NotifyIconW(0,ref data);
    }
    int notificationPage=1;
    public void FollowWarning(int count){
        var note=data;note.Flags=16;note.InfoFlags=2;notificationPage=6;
        note.Label="Verge 优选 · 跟随中断";
        note.Info=$"{count} 个策略组未选中优选。点击核对或恢复跟随。";
        Shell_NotifyIconW(1,ref note);
    }
    public void HotspotWarning(string message){
        var note=data;note.Flags=16;note.InfoFlags=2;notificationPage=5;
        note.Label="Verge 优选 · 热点绑定";note.Info=message;
        Shell_NotifyIconW(1,ref note);
    }
    public void Warn(int subscriptions=0){
        var note=data;note.Flags=16;note.InfoFlags=2;
        notificationPage=subscriptions==0?1:4;
        note.Label="Verge 优选 · 网络设置变更";
        note.Info="检测到外部修改。点击查看差异，可接受变化或恢复上次状态。";
        if(subscriptions!=0){
            note.Label="Verge 优选 · 订阅提醒";
            note.Info=$"{subscriptions} 个订阅需要关注。点击查看到期、用量或更新异常。";
        }
        Shell_NotifyIconW(1,ref note);
    }
    nint Callback(nint h,uint message,nuint w,nint l,nuint id,nuint refData)
    {
        if(message==taskbar)Shell_NotifyIconW(0,ref data);
        if(message==0x001A&&light!=Light()){
            var old=data.Icon;data.Icon=Icon();Shell_NotifyIconW(1,ref data);DestroyIcon(old);
        }
        if(message==data.Callback){
            if(l==0x405)activate(notificationPage);
            else if(l==0x202||l==0x401)activate(0);
            else if(l==0x205){
                var menu=CreatePopupMenu();AppendMenuW(menu,0,1,"打开 Verge 优选");AppendMenuW(menu,0,4,"订阅管理");AppendMenuW(menu,0,2,"设置");
                AppendMenuW(menu,0x800,0,"");AppendMenuW(menu,0,3,"退出并交还内核选线");
                GetCursorPos(out var pos);SetForegroundWindow(h);
                int action=TrackPopupMenu(menu,0x102,pos.X,pos.Y,0,h,0);DestroyMenu(menu);
                if(action>0)activate(action);
            }
            return 0;
        }
        return DefSubclassProc(h,message,w,l);
    }
    public static void Frameless(Window window)
    {
        window.AppWindow.IsShownInSwitchers=false;
        var p=(OverlappedPresenter)window.AppWindow.Presenter;
        p.IsMaximizable=p.IsMinimizable=p.IsResizable=false;p.SetBorderAndTitleBar(true,false);p.IsAlwaysOnTop=true;
        var h=WindowNative.GetWindowHandle(window);
        SetWindowLongPtrW(h,-20,(GetWindowLongPtrW(h,-20)|0x80)&~0x40000);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
            const int DWMWA_WINDOW_CORNER_PREFERENCE=33, DWMWA_BORDER_COLOR=34, DWMWCP_ROUND=2;
            int corners=DWMWCP_ROUND,systemBorder=-1;
            DwmSetWindowAttribute(h,DWMWA_WINDOW_CORNER_PREFERENCE,ref corners,sizeof(int));
            DwmSetWindowAttribute(h,DWMWA_BORDER_COLOR,ref systemBorder,sizeof(int));
        }
    }
    public static double Dpi(Window w)=>GetDpiForWindow(WindowNative.GetWindowHandle(w))/96d;
    public static void MenuTheme(Window w,bool dark){
        int theme=dark?1:0;
        DwmSetWindowAttribute(WindowNative.GetWindowHandle(w),20,ref theme,4);
    }
    public static void Show(Window w)
    {
        if(w.AppWindow.Presenter is OverlappedPresenter op&&op.State==OverlappedPresenterState.Minimized)op.Restore();
        w.AppWindow.Show();w.Activate();SetForegroundWindow(WindowNative.GetWindowHandle(w));
    }
    public void Position(Window window)
    {
        GetCursorPos(out var cursor);
        Identifier icon=new(){Size=Marshal.SizeOf<Identifier>(),Window=data.Window,Id=1};
        if(Shell_NotifyIconGetRect(ref icon,out var rect)==0){cursor.X=(rect.X+rect.R)/2;cursor.Y=(rect.Y+rect.B)/2;}
        var r=DisplayArea.GetFromPoint(new PointInt32(cursor.X,cursor.Y),DisplayAreaFallback.Primary).WorkArea;
        window.AppWindow.Move(new PointInt32(r.X+r.Width-400,r.Y+12));
        var d=Dpi(window);
        var target=new SizeInt32((int)(368*d),Math.Min((int)(530*d),Math.Max(100,r.Height-(int)(32*d))));
        window.AppWindow.ResizeClient(target);
        var width=window.AppWindow.Size.Width;var height=window.AppWindow.Size.Height;
        // ResizeClient can reserve a caption even though this presenter has no title bar.
        if(GetClientRect(WindowNative.GetWindowHandle(window),out var actual)){
            width+=target.Width-actual.R;height+=target.Height-actual.B;
        }
        var margin=(int)(10*d);
        int x=Math.Clamp(cursor.X-width/2,r.X+margin,Math.Max(r.X+margin,r.X+r.Width-width-margin));
        int y=cursor.Y<r.Y+20?r.Y+margin:r.Y+r.Height-height-margin;
        window.AppWindow.MoveAndResize(new RectInt32(x,y,width,height));
    }
    public void Dispose(){
        Shell_NotifyIconW(2,ref data);RemoveWindowSubclass(data.Window,handler,1);DestroyIcon(data.Icon);
    }
}
