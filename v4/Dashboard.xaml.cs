using Microsoft.UI.Windowing;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace VergeQuality4;
internal sealed partial class Dashboard:Window
{
    readonly App app;
    int index;
    string selected="";
    bool only=true;
    TextBlock? down,up,total;
    StackPanel? connections;
    public bool VisibleNow=>AppWindow.IsVisible;
    public bool Detail=>index==1;
    public bool OnlyProxy=>!Detail||only;
    public FrameworkElement Surface=>Shell;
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
        Nav.SelectionChanged+=(_,e)=>{
            if(e.SelectedItem is NavigationViewItem item){
                index=int.Parse(item.Tag.ToString()!);selected="";Heading.Text=item.Content.ToString();Scroll.ChangeView(null,0,null);Paint();
            }
        };
        AppWindow.Closing+=(_,e)=>{if(!app.Quitting){e.Cancel=true;AppWindow.Hide();app.ResetMeter();}};
    }
    public void Open(int page){
        var item=page==5?Nav.FooterMenuItems[0]:Nav.MenuItems[page];
        if(Nav.SelectedItem==item)Paint();else Nav.SelectedItem=item;
        Native.Show(this);app.Sample();
    }
    void Reload(object s,RoutedEventArgs e)=>app.Run("refresh");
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
        Body.Children.Clear();connections=null;down=up=total=null;Status();
        var v=app.State;var p=v.Plan;
        if(index==0){
            if(!v.Ready||!v.Managed)Card(Row(Note(v.Status),Btn("查看设置",()=>Open(5))));
            var desc=CountryName(v.Region);
            Card(Row(Stack(Txt(desc==""?ModeName(v.Mode):desc+"   ·   "+ModeName(v.Mode),19,true),
                Txt(v.Node==""?"等待线路数据":v.Node,14,false,true,true)),Btn("切换地区",()=>Open(2),true)),
                Columns(Stack(Note("订阅来源"),Txt($"{p?.Sources.Count??0}",22,true)),Stack(Note("可选线路"),Txt($"{p?.Nodes.Count??0}",22,true)),
                    Stack(Note("覆盖地区"),Txt($"{p?.Members.Count??0}",22,true)),Stack(Note("当前地区可用"),Txt($"{v.Live} / {v.Total}",22,true))));
            Meter();
            var isp=v.Info?["isp"];var risk=v.Info?["risk"];var copy=Btn("复制",()=>{CopyAddress(v);Bottom.Text="已复制出口 IP";});
            copy.IsEnabled=!app.Options.Private&&PlainIp(v)!="";
            Card(Row(H("出口 IP"),Note(v.Info.Text("time")==""?"等待检测":"IPQuery   ·   "+v.Info.Text("time"))),
                Row(Txt(VisibleIp(v,app.Options.Private),21,true,false,true),Line(copy,Btn(app.Options.Private?"显示":"隐藏",app.Mask))),
                Columns(Stack(Note("归属地"),Txt(Location(v)==""?"—":Location(v),15,true)),Stack(Note("网络类型"),Txt(TypeLabel(v),15,true)),
                    Stack(Note("风险评估"),Txt(Quality(v),15,true))),
                Field(isp.Text("asn"),isp.Text("org")),Field("运营商",isp.Text("isp")),Field("时区",v.Info?["location"].Text("timezone")??""),
                Note(string.Join("     ",new[]{("机房","is_datacenter"),("移动","is_mobile"),("VPN","is_vpn"),("代理","is_proxy"),("Tor","is_tor")}
                    .Select(k=>k.Item1+" · "+(risk.Text(k.Item2)==""?"未知":risk.Flag(k.Item2)?"命中":"未命中")))),
                Note("检测线路："+(v.Info.Strings("chain").FirstOrDefault()??"未确认")+"。纯净度为 100 减风险分，仅供参考。"));
            var proxy=Btn("系统代理 · "+(v.Proxy?"开":"关"),()=>app.Run("proxy",v.Proxy?"off":"on"),v.Proxy);
            var tun=Btn("TUN · "+(v.Tun?"开":"关"),()=>app.Run("tun",v.Tun?"off":"on"),v.Tun);
            var mode=new ComboBox{ItemsSource=new[]{"规则模式","全局模式","直连模式"},SelectedIndex=Array.IndexOf(new[]{"rule","global","direct"},v.Mode)};
            mode.SelectionChanged+=(_,_)=>{if(mode.SelectedIndex>=0)app.Run("mode",new[]{"rule","global","direct"}[mode.SelectedIndex]);};
            proxy.IsEnabled=tun.IsEnabled=mode.IsEnabled=app.CanControl;
            Card(Row(H("网络控制"),Line(proxy,tun,mode)),Note("系统代理和 TUN 由 Clash Verge 切换并保存，面板显示实际运行状态。"));
        }else if(index==1){
            Meter();var sw=new ToggleSwitch{Header="连接范围",OnContent="仅代理",OffContent="全部",IsOn=only};
            sw.Toggled+=(_,_)=>{only=sw.IsOn;Traffic(app.Last);app.Sample();};
            connections=Stack();
            Card(Row(selected==""?H("按应用统计"):Btn("←   "+selected,()=>{selected="";Paint();}),sw),
                 Note("点击应用查看域名和连接类型。浏览器连接可能由多个标签页共享。仅统计当前活动连接，不保存访问记录。"),connections);
        }else if(index==2){
            var search=new TextBox{PlaceholderText="搜索国家或地区"};
            var list=Stack();
            if(!v.Ready||v.Mode!="rule")Card(Note("选择地区需要启用综合优选和 Clash 规则模式。"));
            Body.Children.Add(search);Card(list);
            void Draw(){
                list.Children.Clear();
                foreach(var region in SortedRegions(v,search.Text)){
                    var b=Entry(CountryName(region),RegionDetail(v,region),()=>app.Run("region",region),v.Region==region?"\uE73E":"\uE76C");
                    b.IsEnabled=v.Ready&&v.Mode=="rule";list.Children.Add(b);
                }
                if(list.Children.Count==0)list.Children.Add(Note("暂无匹配的地区。"));
            }
            search.TextChanged+=(_,_)=>Draw();Draw();
        }else if(index==3){
            Card(Row(H(CountryName(v.Region)+"   近期评分"),Note($"今日下载样本  {v.Used} / 32 MiB")),
                Note("当前地区约每 3 小时采样最多 4 条线路，优先选择综合分较高的节点。分差在 4 分内时优先保持稳定。"),
                Note("延迟 30 分   ·   下载 30 分   ·   稳定性 25 分   ·   UDP 回包率 15 分。无回包按不可测处理。"));
            if(v.Scores.Count==0)Card(Note("暂无近 12 小时的有效样本。请确认已选择地区并等待健康检查。"));
            foreach(var s in v.Scores){
                var test=s.Test!;
                Card(Row(Txt((v.Node==s.Node?"✓   ":"")+s.Node,14,true,false,true),H($"{s.Points:F2} 分")),
                    Note($"延迟 {s.Delay:F0} ms      抖动 {s.Jitter:F1} ms      下载 {test.Mbps:F2} Mbps      UDP 丢包 {(test.Loss==null?"不可测":test.Loss.Value.ToString("P0"))}      {DateTimeOffset.FromUnixTimeSeconds(test.At).LocalDateTime:HH:mm}"));
            }
        }else if(index==4){
            Card(H("已导入的远程订阅"),Note("在 Clash Verge 内新增、删除和更新订阅。助手每分钟重新读取，仅使用可解析的 proxies 节点列表。"));
            if(p!=null){
                foreach(var s in p.Sources)Card(Row(H(s.Key),Txt($"{s.Value} 条线路")));
                foreach(var s in p.Skipped)Card(Row(H(s),Note("未加载")));
            }
        }else{
            var o=app.Options;
            var manage=Btn(v.Custom?"确认接管脚本":o.Disabled?"重新启用":"检查并同步",()=>Install(v),true);
            var restore=Btn("还原脚本",Restore);restore.IsEnabled=v.Installed&&!v.Old;
            var pause=Btn(o.Paused?"恢复管理":"暂停管理",()=>app.Run("pause"));pause.IsEnabled=!v.Old&&v.Installed;
            manage.IsEnabled=!v.Old&&!app.Busy;
            var files=Btn("查看备份",()=>{if(Directory.Exists(Home))Process.Start(new ProcessStartInfo(Home){UseShellExecute=true});});
            files.IsEnabled=Directory.Exists(Home);
            Card(Row(H("Clash Verge Rev"),Note("Mihomo  "+v.Version)),Txt(v.Status,14,false,false,true),Line(manage,pause,restore,files),
                Note("暂停或正常退出时仅解除助手固定的节点。还原会移除优选分组，恢复安装前脚本并停用自动部署。"));
            var install=Btn("选择目录",()=>Folder(false));var config=Btn("选择目录",()=>Folder(true));
            config.IsEnabled=!v.Installed;
            Card(Row(Stack(H("安装目录"),Note(v.Install==""?"自动识别":v.Install)),install),Row(Stack(H("配置目录"),Note(v.Root==""?"自动识别":v.Root)),config),
                Note("已接管脚本时，请先还原再更换配置目录。"));
            var start=new ComboBox{ItemsSource=new[]{"手动运行","登录后启动","跟随 Clash"},SelectedIndex=Options.Startup(),Width=165};
            start.SelectionChanged+=(_,_)=>{if(!Program.Preview)try{Options.Startup(start.SelectedIndex);Bottom.Text="已保存启动方式";}catch{Bottom.Text="无法写入启动项。";}};
            Card(Row(H("启动方式"),start),Note("登录后启动会收进托盘。跟随 Clash 会在登录后待机，检测到 Clash 启动时开始工作。关闭窗口后仍在托盘运行。"));
            Card(H("隐私和流量"),Note("IPQuery 通过代理检测出口。健康检查访问 gstatic，短时测速访问 Cloudflare 和 1.1.1.1。每天最多 32 MiB 下载载荷，协议开销和倍率另计。应用和域名统计仅在内存中处理。"),
                Btn(o.Private?"显示出口 IP":"隐藏出口 IP",app.Mask));
            Card(Row(H("Verge 优选   4.0.2"),Line(Btn("卸载",Remove),Btn("退出助手",app.Quit))),Note("适配 Clash Verge Rev 2.6.0。非 Clash Verge 官方应用。"));
        }
        Traffic(app.Last);
    }
    void Meter(){
        down=Txt("—",20,true);up=Txt("—",20,true);total=Txt("—",20,true);
        Card(Columns(Stack(Note("↓  代理下载"),down),Stack(Note("↑  代理上传"),up),Stack(Note("代理连接"),total)));
    }
    public void Traffic(Snapshot snapshot){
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
