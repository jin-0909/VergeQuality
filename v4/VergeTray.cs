using System.Runtime.InteropServices;

namespace VergeQuality4;

// Clash Verge Rev 2.6 exposes these actions through its native tray menu.
// Resolve command IDs for each invocation: Tauri recreates the menu on changes.
internal static class VergeTray
{
    const uint TrayCallback=6002, RightUp=0x205, GetPopupMenu=0x1e1, CancelMode=0x1f, Command=0x111;
    const uint ByPosition=0x400, Checked=8, Disabled=3;
    const string Unavailable="未能读取 Clash 托盘菜单，请在 Clash 中切换。";
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindowExW(nint parent,nint after,string cls,string? title);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint window,out int pid);
    [DllImport("user32.dll")]static extern bool PostMessageW(nint window,uint message,nuint w,nint l);
    [DllImport("user32.dll")]static extern nint SendMessageTimeoutW(nint window,uint message,nuint w,nint l,uint flags,uint ms,out nint result);
    [DllImport("user32.dll")]static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetMenuStringW(nint menu,uint item,StringBuilder text,int size,uint flags);
    [DllImport("user32.dll")]static extern uint GetMenuItemID(nint menu,uint position);
    [DllImport("user32.dll")]static extern uint GetMenuState(nint menu,uint item,uint flags);
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint window);
    static volatile int openingPid;
    public static bool Opening {
        get{
            int pid=openingPid;if(pid==0)return false;
            var h=GetForegroundWindow();GetWindowThreadProcessId(h,out int owner);
            return h==0||pid==owner||owner==Environment.ProcessId;
        }
    }
    static nint Find(string cls,Func<int,uint,bool> match)
    {
        nint h=0;
        while((h=FindWindowExW(0,h,cls,null))!=0){
            var thread=GetWindowThreadProcessId(h,out var pid);
            if(match(pid,thread))return h;
        }
        return 0;
    }
    internal static string Kind(string text)=>text.Split('\t')[0].Replace("&","").Replace(" ","").ToLowerInvariant() switch {
        "系统代理" or "系統代理" or "systemproxy"=>"proxy",
        "tun模式" or "tunmode" or "虚拟网卡模式" or "虛擬網卡模式"=>"tun",
        _=>""
    };
    internal readonly record struct Item(uint Id,bool On,bool Enabled);
    static Item Read(nint menu,string kind)
    {
        var count=GetMenuItemCount(menu);var text=new StringBuilder(256);
        Item? found=null;
        for(uint i=0;i<count;i++){
            if(GetMenuStringW(menu,i,text,text.Capacity,ByPosition)<=0||Kind(text.ToString())!=kind)continue;
            uint id=GetMenuItemID(menu,i),state=GetMenuState(menu,i,ByPosition);
            Ensure(found==null&&id is >0 and <0xf000&&state!=uint.MaxValue,Unavailable);
            found=new(id,(state&Checked)!=0,(state&Disabled)==0);
        }
        return found??throw new Notice("未找到对应的 Clash 托盘开关，请检查菜单语言和布局。");
    }
    static nint Open(nint tray,int pid,uint thread)
    {
        nint Popup()=>Find("#32768",(p,t)=>p==pid&&t==thread);
        Ensure(Popup()==0,"请先关闭 Clash 的右键菜单。");
        var previous=GetForegroundWindow();GetWindowThreadProcessId(previous,out int owner);
        openingPid=pid;
        try{
            Ensure(PostMessageW(tray,TrayCallback,0,(nint)RightUp),Unavailable);
            var timer=Stopwatch.StartNew();
            try{
                do{
                    var popup=Popup();
                    if(popup!=0&&SendMessageTimeoutW(popup,GetPopupMenu,0,0,2,150,out var menu)!=0&&menu!=0)return menu;
                    Thread.Sleep(4);
                }while(timer.ElapsedMilliseconds<1200);
                throw new Notice(Unavailable);
            }finally{
                PostMessageW(tray,CancelMode,0,0);
                while(Popup()!=0&&timer.ElapsedMilliseconds<1500)Thread.Sleep(5);
                Ensure(Popup()==0,Unavailable);
            }
        }finally{
            if(owner==Environment.ProcessId&&Opening)SetForegroundWindow(previous);
            openingPid=0;
        }
    }
    internal static Item Switch(string install,string kind,bool saved,bool wanted,bool inspect=false)
    {
        Ensure((kind is "proxy" or "tun")&&!Engine.TestMode,Unavailable);
        var exe=Path.Combine(install,"clash-verge.exe");
        var version=FileVersionInfo.GetVersionInfo(exe);
        Ensure(version.ProductName=="Clash Verge"&&version.FileMajorPart==2&&version.FileMinorPart==6,
            "此版本的 Clash 暂不支持托盘联动，请在 Clash 中切换。");
        nint tray=Find("tray_icon_app",(pid,_)=>{
            try{
                using var p=Process.GetProcessById(pid);
                return string.Equals(p.MainModule?.FileName,exe,StringComparison.OrdinalIgnoreCase);
            }catch{return false;}
        });
        Ensure(tray!=0,Unavailable);
        uint thread=GetWindowThreadProcessId(tray,out int pid);
        var menu=Open(tray,pid,thread);
        var item=Read(menu,kind);
        Ensure(item.On==saved,"Clash 正在更新设置，请稍后重试。");
        if(inspect||item.On==wanted)return item;
        Ensure(item.Enabled,"Clash 已禁用此开关，请检查服务权限。");
        Ensure(GetWindowThreadProcessId(tray,out int current)==thread&&current==pid&&Read(menu,kind)==item,Unavailable);
        Ensure(PostMessageW(tray,Command,item.Id,0),Unavailable);
        return item;
    }
}
