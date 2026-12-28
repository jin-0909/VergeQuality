namespace VergeQuality4;

public partial class App
{
    Hotspot? hotspot;
    internal HotspotStatus Sharing=new();
    internal bool HotspotChanging;
    bool checkingHotspot;
    long nextHotspot;
    internal bool CanShare=>!HotspotChanging&&!Quitting&&(Sharing.Enabled||CanControl&&State.Tun);
    internal string HotspotDetail=>HotspotChanging?"正在更新 Windows 移动热点…":
        Sharing.Message!=""||Sharing.Enabled?Sharing.Detail:!State.Online?"等待连接 Clash Verge":
        !State.Tun?"请先开启 TUN 模式":"开启时通过 TUN 共享 Windows 移动热点";

    void CheckHotspot(long now){
        if(!Sharing.Enabled||HotspotChanging||checkingHotspot||now<nextHotspot)return;
        nextHotspot=now+5000;
        UpdateHotspot(null);
    }
    void ShowHotspot(){
        if(main.VisibleNow)main.RefreshHotspot();
        if(panel?.VisibleNow==true)panel.Paint();
    }
    internal async void UpdateHotspot(bool? on){
        if(Program.Preview||Quitting||HotspotChanging)return;
        if(on.HasValue){
            if(!CanShare||on.Value==Sharing.Enabled){ShowHotspot();return;}
            HotspotChanging=true;ShowHotspot();
        }else checkingHotspot=true;
        hotspot??=new(new WindowsHotspot(()=>Engine.Pipe));
        var before=Sharing;
        try{
            if(on.HasValue)while(checkingHotspot)await Task.Delay(50);
            if(Quitting)return;
            var result=await Task.Run(()=>hotspot.Update(on));
            if(Quitting||!on.HasValue&&HotspotChanging)return;
            Sharing=result;
            if(!result.Verified||result.Clients==0)UpdatePeers(PeerSnapshot.Empty);
            if(on.HasValue||before.Clients!=result.Clients)nextPeers=0;
            if(result.Alert&&(result!=before||on.HasValue)){
                Engine.Log.Add(EventKind.热点异常);
                if(!on.HasValue||!main.VisibleNow&&panel?.VisibleNow!=true)Tray.HotspotWarning(result.Detail);
            }else if(on.HasValue)Engine.Log.Add(on.Value?EventKind.热点绑定:EventKind.热点解除);
        }catch(Exception ex){
            Engine.Log.Add(EventKind.热点异常,ex);
            Sharing=before with{Message="请在 Windows 中核对移动热点状态。",Alert=true};
        }finally{
            if(on.HasValue)HotspotChanging=false;else checkingHotspot=false;
            if(!Quitting&&(on.HasValue||before!=Sharing))ShowHotspot();
        }
    }
    async Task ReleaseHotspot(){
        if(hotspot==null)return;
        try{
            while(HotspotChanging||checkingHotspot)await Task.Delay(60);
            var result=await Task.Run(()=>hotspot.Update(false));
            if(result.Alert)Native.Alert(result.Detail);
            if(Sharing.Enabled)Engine.Log.Add(result.Alert?EventKind.热点异常:EventKind.热点解除);
        }catch(Exception ex){
            Engine.Log.Add(EventKind.热点异常,ex);Native.Alert("请在 Windows 设置中检查移动热点是否已关闭。");
        }
    }
    internal void WifiSettings(){
        if(Program.Preview)return;
        panel?.HidePanel();
        try{Process.Start(new ProcessStartInfo("ms-settings:network-mobilehotspot"){UseShellExecute=true});}
        catch{notice="请在 Windows 设置 → 网络和 Internet 中打开移动热点。";Paint();}
    }
    internal StackPanel HotspotPanel(bool compact){
        var status=Sharing;
        var toggle=new ToggleSwitch{IsOn=status.Enabled,OnContent="开启",OffContent="关闭",MinWidth=94,IsEnabled=CanShare};
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle,"将 Windows 移动热点绑定到 Clash TUN");
        toggle.Toggled+=(_,_)=>UpdateHotspot(toggle.IsOn);
        var title=Illustrated(Glyph("\uE701",19),Txt("热点绑定",16,true));
        var details=Txt(HotspotDetail,13,status.Alert,!status.Alert,true);
        var settings=Btn("热点设置",WifiSettings,false,true);
        var info=Btn(Glyph("\uE946"),()=>{},false,true);
        info.Flyout=new Flyout{Content=new TextBlock{
            Text="连接电脑热点即可共用 Clash 模式与分流。手机应用不匹配电脑的进程规则。热点名称和密码沿用 Windows 设置，连接设备会消耗订阅流量。\n\n关闭绑定或退出时，仅关闭由助手开启的热点。不会在下次启动时自动开启。",
            TextWrapping=TextWrapping.Wrap,MaxWidth=275}};
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(info,"热点绑定说明");
        var actions=Line(settings,info);
        var body=compact?Stack(Row(title,toggle),details,actions):Stack(Row(Stack(title,details),Line(actions,toggle)));
        if(!status.Enabled&&!State.Tun&&CanControl)body.Children.Add(Btn("开启 TUN 模式",()=>Run("tun","on")));
        if(compact){
            body.Spacing=10;
            body.Children.Add(Btn("热点设备分流",()=>{Open(5);main.ShowDevices();}));
            if(status.Enabled&&State.Online)
                body.Children.Add(Txt(ModeName(State.Mode)+(State.Region==""?"":" · 主线路 "+CountryName(State.Region)),14,true,false,true));
            body.Children.Add(Txt("设备连接电脑热点后共用 Clash 分流。名称和密码在 Windows 中设置。",13,false,true,true));
            if(status.Enabled)body.Children.Add(Txt(status.Owned?"关闭绑定或退出时将关闭热点。":"当前热点由系统管理，解除绑定不会关闭它。",13,false,true,true));
        }
        return body;
    }
}

internal sealed partial class Dashboard
{
    internal void RefreshHotspot(){if(index is 0 or 5)Paint();else Status();}
}
