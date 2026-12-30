using Microsoft.UI.Windowing;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace VergeQuality4;
internal sealed partial class Dashboard:Window
{
    readonly App app;
    readonly RegionList regions=new();
    int index;
    string selected="";
    bool only=true;
    TextBlock? down,up,total;
    StackPanel? connections;
    public bool VisibleNow=>AppWindow.IsVisible;
    public bool Detail=>index==1||index==6&&(processes||management);
    public bool OnlyProxy=>index==6&&Detail?false:!Detail||only;
    public FrameworkElement Surface=>Shell;
    internal async Task CheckNarrow(){
        var dpi=Native.Dpi(this);
        AppWindow.Resize(new SizeInt32((int)(780*dpi),(int)(620*dpi)));await Task.Delay(360);
        Nav.IsPaneOpen=true;await Task.Delay(480);
        var left=Heading.TransformToVisual(Shell).TransformPoint(new Windows.Foundation.Point(0,0)).X;
        if(left<Nav.OpenPaneLength)throw new InvalidOperationException($"Navigation overlap: {left}");
    }
    public Dashboard(App host)
    {
        app=host;InitializeComponent();
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))SystemBackdrop=new MicaBackdrop();
        else Shell.Background=(Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        ExtendsContentIntoTitleBar=true;SetTitleBar(TitleStrip);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory,"app.ico"));
        var a=DisplayArea.Primary.WorkArea;var d=Native.Dpi(this);
        var w=Math.Min((int)(1050*d),a.Width-32);var h=Math.Min((int)(765*d),a.Height-32);
        AppWindow.MoveAndResize(new RectInt32(a.X+(a.Width-w)/2,a.Y+(a.Height-h)/2,w,h));
        bool narrow=false;
        Shell.SizeChanged+=(_,e)=>{
            bool next=e.NewSize.Width<850;
            if(narrow!=next){narrow=next;Nav.IsPaneOpen=!narrow;}
            ContentArea.Padding=next?new Thickness(14,16,10,0):new Thickness(24,20,18,0);
        };
        Nav.SelectionChanged+=(_,e)=>{
            if(e.SelectedItem is NavigationViewItem item){
                index=int.Parse(item.Tag.ToString()!);devicesPage=false;if(index!=5)ForgetReport();selected="";Heading.Text=item.Content.ToString();Scroll.ChangeView(null,0,null);Paint();
            }
        };
        AppWindow.Closing+=(_,e)=>{if(!app.Quitting){e.Cancel=true;ForgetReport();AppWindow.Hide();app.ResetMeter();}};
    }
    public void Open(int page){
        var item=page==5?Nav.FooterMenuItems[0]:Nav.MenuItems.OfType<NavigationViewItem>().First(x=>x.Tag.ToString()==page.ToString());
        if(Nav.SelectedItem==item)Paint();else Nav.SelectedItem=item;
        if(app.State.Warning!="")Scroll.ChangeView(null,0,null);
        Native.Show(this);app.Sample();
    }
    void Reload(object s,RoutedEventArgs e){if(devicesPage)app.RefreshDevices();else app.Run("refresh");}
    void Card(params UIElement[] elements)
    {
        var content=Stack(elements);content.Spacing=11;Body.Children.Add(new Border{Style=(Style)Shell.Resources["Card"],Child=content});
    }
    static TextBlock Note(string text)=>Txt(text,13,false,true,true);
    static TextBlock H(string title)=>Txt(title,16,true);
    static Grid Field(string k,string v)=>Row(Txt(string.IsNullOrWhiteSpace(v)?"未知":v,14,false,false,true),Txt(k,12,false,true));
    static Grid Columns(params FrameworkElement[] items){
        var g=new Grid{ColumnSpacing=14};
        foreach(var x in items){Grid.SetColumn(x,g.ColumnDefinitions.Count);g.ColumnDefinitions.Add(new());g.Children.Add(x);}return g;
    }
    public void Status(){
        Bottom.Text=app.Message;Time.Text=app.State.Updated.ToString("HH:mm:ss");Refresh.IsEnabled=!app.Busy;
        Working.IsActive=app.Busy;ToolTipService.SetToolTip(Bottom,Bottom.Text);
    }
    public void Paint(){
        Body.Children.Clear();connections=activeApps=null;observed=null;down=up=total=null;Status();
        var v=app.State;var p=v.Plan;
        if(v.Warning!=""){
            Card(Row(H("检测到外部设置变化"),Glyph("\uE7BA")),Txt(v.Warning,14,true,false,true),
                Note("自动选线暂缓。确认后将继续管理；恢复操作可能短暂影响现有连接。"),
                Line(Btn("接受变化",()=>app.Run("accept",v.Warning),true),Btn("恢复上次状态",()=>app.Run("revert",v.Warning))));
        }
        if(index is 0 or 3&&v.ManualPin&&v.Ready){
            Card(Row(H("当前组已手动固定"),Btn("解除固定",()=>Unpin(v))),
                Note(v.Pin+" · 本组暂停下载测速和自动切换，健康检查仍会继续。"));
        }
        if(index==0){
            if(v.Mode=="rule"&&v.Map is {} groups&&groups.Interrupted.Length>0)
                Card(Row(Txt(groups.Interruption(groups.Interrupted[0])+(groups.Interrupted.Length>1?$" 等 {groups.Interrupted.Length} 组":""),14,true,false,true),
                    Btn("处理跟随中断",OpenRoutes,true)));
            if(!v.Ready||v.Region=="")Card(Row(Note(v.Status),Btn("查看设置",()=>Open(5))));
            var desc=CountryName(v.Region);
            Card(Row(Stack(Illustrated(Flag(v.Region),Txt(desc==""?ModeName(v.Mode):desc+"   ·   "+ModeName(v.Mode),19,true)),
                Txt(v.Node==""?"等待线路数据":(v.Mode=="rule"?"主策略 "+v.Main+" · ":"")+v.Node,14,false,true,true)),Btn("切换地区",()=>Open(2),true)),
                Columns(Stack(Note("订阅来源"),Txt($"{p?.Sources.Count??0}",22,true)),Stack(Note("可选线路"),Txt($"{p?.Nodes.Count??0}",22,true)),
                    Stack(Note("覆盖地区"),Txt($"{p?.AreaCount??0}",22,true)),Stack(Note("本组可用"),Txt($"{v.Live} / {v.Total}",22,true))));
            Card(app.HotspotPanel(false));
            if(v.Mode=="rule"&&v.Map!=null&&p!=null)OverviewRoutes(v.Map,p);
            if(v.Region!=""&&!v.Pending)Card(Row(H(v.Region==Manual?"手动选择":v.Region==Fast||app.Options.Budget==0?"低延迟优选":"综合优选"),
                Btn("评分与记录",()=>Open(3))),Note(Decision(v)));
            Meter();
            var isp=v.Info?["isp"];var risk=v.Info?["risk"];var copy=Btn("复制",()=>{CopyAddress(v);Bottom.Text="已复制出口 IP";});
            copy.IsEnabled=!app.Options.Private&&PlainIp(v)!="";
            Card(Row(H("出口 IP · 仅本次检测"),Note(v.Info.Text("time")==""?"等待检测":"IPQuery   ·   "+v.Info.Text("time"))),
                Row(Txt(VisibleIp(v,app.Options.Private),21,true,false,true),Line(copy,Btn(app.Options.Private?"显示":"隐藏",app.Mask))),
                Columns(Stack(Note("归属地"),Txt(Location(v)==""?"—":Location(v),15,true)),Stack(Note("网络类型"),Txt(TypeLabel(v),15,true)),
                    Stack(Note("风险评估"),Txt(Quality(v),15,true))),
                Field(isp.Text("asn"),isp.Text("org")),Field("运营商",isp.Text("isp")),Field("时区",v.Info?["location"].Text("timezone")??""),
                Note(string.Join("     ",new[]{("机房","is_datacenter"),("移动","is_mobile"),("VPN","is_vpn"),("代理","is_proxy"),("Tor","is_tor")}
                    .Select(k=>k.Item1+" · "+(risk.Text(k.Item2)==""?"未知":risk.Flag(k.Item2)?"命中":"未命中")))),
                Note("检测线路："+(v.Info.Strings("chain").FirstOrDefault()??"未确认")+"。IPQuery 风险参考分越低，估计风险越低，不能证明住宅属性。"));
            var proxy=Btn("系统代理 · "+(v.Proxy?"开":"关"),()=>app.Run("proxy",v.Proxy?"off":"on"),v.Proxy);
            var tun=Btn("TUN · "+(v.Tun?"开":"关"),()=>app.Run("tun",v.Tun?"off":"on"),v.Tun);
            var mode=new ComboBox{ItemsSource=new[]{"规则模式","全局模式","直连模式"},SelectedIndex=Array.IndexOf(new[]{"rule","global","direct"},v.Mode)};
            mode.SelectionChanged+=(_,_)=>{if(mode.SelectedIndex>=0)app.Run("mode",new[]{"rule","global","direct"}[mode.SelectedIndex]);};
            proxy.IsEnabled=tun.IsEnabled=mode.IsEnabled=app.CanControl;
            if(app.Sharing.Enabled){tun.IsEnabled=false;ToolTipService.SetToolTip(tun,"请先关闭热点绑定");}
            Card(Row(H("网络控制"),Line(proxy,tun,mode)),Note("系统代理和 TUN 由 Clash Verge 切换并保存，面板显示实际运行状态。"));
        }else if(index==1){
            Meter();var sw=new ToggleSwitch{Header="连接范围",OnContent="仅代理",OffContent="全部",IsOn=only};
            sw.Toggled+=(_,_)=>{only=sw.IsOn;Traffic(app.Last);app.Sample();};
            connections=Stack();
            UIElement sub=selected==""?Note("点应用查看当前连接。"):Row(Note("仅显示活动连接。"),Btn("设置分流",()=>EditProcess(selected)));
            Card(Row(selected==""?H("按应用统计"):Btn("←   "+selected,()=>{selected="";Paint();}),sw),sub,connections);
        }else if(index==2){
            Card(regions.Build(app,false,region=>{if(region==Manual)Picker();else app.Run("region",region);}));
        }else if(index==3){
            Scores(v);
        }else if(index==4){
            SubscriptionPage(v);
        }else if(index==6){
            RoutesPage(v);
        }else if(devicesPage){
            DevicePage(v);
        }else{
            var o=app.Options;
            var manage=Btn(v.Custom?"确认接管脚本":o.Disabled?"重新启用":"检查并同步",()=>Install(v),true);
            var restore=Btn("还原脚本",Restore);restore.IsEnabled=v.Installed&&!v.Old;
            var pause=Btn(o.Paused?"恢复管理":"暂停管理",()=>app.Run("pause"));pause.IsEnabled=!v.Old&&v.Installed;
            manage.IsEnabled=!v.Old&&!app.Busy;
            var files=Btn("查看备份",()=>{if(Directory.Exists(Home))Process.Start(new ProcessStartInfo(Home){UseShellExecute=true});});
            files.IsEnabled=Directory.Exists(Home);
            var project=new Uri("https://github.com/jin-0909/VergeQuality");
            Card(Row(Stack(H("Verge 优选   4.4.2"),
                new HyperlinkButton{Content=project.AbsoluteUri,NavigateUri=project,Padding=new Thickness(0)}),
                new HyperlinkButton{Content="☆  欢迎点个 Star",NavigateUri=project}));
            Card(Row(H("Clash Verge Rev"),Note("Mihomo  "+v.Version)),Txt(v.Status,14,false,false,true),Line(manage,pause),Line(restore,files),
                Note("暂停保留分组和规则。还原脚本会移除优选及应用分流。"));
            Card(Entry("热点设备分流",o.DeviceRouting?$"已开启 · {app.Engine.Clients.Items.Length} 台在线 · {o.Devices.Count} 条偏好":"按设备选择主线路、地区、节点或直连",()=>ShowDevices()));
            DiagnosticsCard();
            Preferences(v,o);
            var install=Btn("选择目录",()=>Folder(false));var config=Btn("选择目录",()=>Folder(true));
            config.IsEnabled=!v.Installed;
            Card(Row(Stack(H("安装目录"),Note(v.Install==""?"自动识别":v.Install)),install),Row(Stack(H("配置目录"),Note(v.Root==""?"自动识别":v.Root)),config),
                Note("已接管脚本时，请先还原再更换配置目录。"));
            var start=new ComboBox{ItemsSource=new[]{"手动运行","登录后启动","跟随 Clash"},SelectedIndex=Options.Startup(),Width=165};
            start.SelectionChanged+=(_,_)=>{if(!Program.Preview)try{Options.Startup(start.SelectedIndex);Bottom.Text="已保存启动方式";}catch{Bottom.Text="无法写入启动项。";}};
            Card(Row(H("启动方式"),start),Note("跟随 Clash：登录后在托盘等待 Clash 启动。"));
            Card(H("隐私和流量"),Note("IPQuery 通过代理检测出口。健康检查访问 gstatic，短时测速访问 Cloudflare 和 1.1.1.1。应用和域名统计仅在内存中处理。"),
                Btn(o.Private?"显示出口 IP":"隐藏出口 IP",app.Mask));
            Card(Row(H("关于"),Line(Btn("卸载",Remove),Btn("退出助手",app.Quit))),Note("适配 Clash Verge Rev 2.6.0。非官方应用。"));
        }
        Traffic(app.Last);
    }
    void Meter(){
        down=Txt("—",20,true);up=Txt("—",20,true);total=Txt("—",20,true);
        Card(Columns(Stack(Note("↓  代理下载"),down),Stack(Note("↑  代理上传"),up),Stack(Note("代理连接"),total)));
    }
    public void Traffic(Snapshot snapshot){
        UpdateActiveApps(snapshot);
        ObserveDomain(snapshot);
        if(down!=null){down.Text=MonitorData.Rate(snapshot.D);up!.Text=MonitorData.Rate(snapshot.U);total!.Text=snapshot.Count+" 条";}
        if(connections==null)return;
        RenderRows(connections,snapshot,selected,only,key=>{selected=key;Paint();});
    }
    async Task<bool> Confirm(string title,string message){
        var dialog=new ContentDialog{XamlRoot=Shell.XamlRoot,Title=title,Content=message,PrimaryButtonText="继续",CloseButtonText="取消",DefaultButton=ContentDialogButton.Close};
        return await dialog.ShowAsync()==ContentDialogResult.Primary;
    }
    async void Install(View v){
        if(v.Custom&&!await Confirm("接管全局脚本","将备份后替换现有脚本，自定义功能会暂停。若检测到 3.0，将沿用经校验的原始备份。请勿同时运行两个版本。"))return;
        app.Run("install",v.Approval);
    }
    async void Restore(){if(await Confirm("恢复安装前状态","将移除本程序的地区组并恢复原始脚本。若有自定义脚本，请在 Clash 内重新应用订阅。"))app.Run("restore");}
    async void Folder(bool config){
        if(Program.Preview||app.Busy)return;
        try{
            var picker=new FolderPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeFilter.Add("*");
            var f=await picker.PickSingleFolderAsync();if(f==null)return;
            if(!File.Exists(Path.Combine(f.Path,config?"profiles.yaml":"clash-verge.exe"))){Bottom.Text="目录缺少所需文件。";return;}
            if(config)app.Options.Config=f.Path;else app.Options.Install=f.Path;app.Options.Store();app.Run("refresh");
        }catch{Bottom.Text="无法选择此文件夹。";}
    }
    async void Remove(){
        if(Program.Preview)return;
        var path=Path.Combine(AppContext.BaseDirectory,"unins000.exe");
        if(!File.Exists(path)){Bottom.Text="请在 Windows 设置 → 已安装的应用中卸载。";return;}
        if(!await Confirm("卸载 Verge 优选","将退出助手、还原脚本并移除本程序的设置和缓存。保留 Clash Verge 和订阅。"))return;
        try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}catch{Bottom.Text="无法启动卸载程序。";}
    }
}
