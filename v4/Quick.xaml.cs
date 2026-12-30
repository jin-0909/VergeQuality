using Microsoft.UI.Windowing;
using Windows.Foundation;
namespace VergeQuality4;
internal sealed partial class Quick : Window
{
    readonly App app;
    readonly Queue<(double Down,double Up)> history=new();
    string section="",selected="";
    long lost;
    public bool VisibleNow{get;private set;}
    public bool OnlyProxy=>section!="apps"||Filter.IsOn;
    public FrameworkElement Surface=>Shell;
    public Quick(App host)
    {
        app=host;InitializeComponent();
        foreach(var button in new[]{Country,Proxy,Tun,Mode,Optimize,Refresh}){
            button.PointerEntered+=(_,_)=>{
                if(button.IsEnabled&&!app.Busy)Status.Text=Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button);
            };
            button.PointerExited+=(_,_)=>Status.Text=app.Message;
        }
        Native.Frameless(this);
        Backdrop();
        if(Program.Preview&&Environment.GetCommandLineArgs().Contains("--dark"))Shell.RequestedTheme=ElementTheme.Dark;
        Shell.ActualThemeChanged+=(_,_)=>Native.MenuTheme(this,Shell.ActualTheme==ElementTheme.Dark);
        Native.MenuTheme(this,Shell.ActualTheme==ElementTheme.Dark);
        Activated+=(_,e)=>{
            if(e.WindowActivationState==WindowActivationState.Deactivated&&VisibleNow&&!Program.Preview&&!VergeTray.Opening){
                lost=Environment.TickCount64;HidePanel();
            }
        };
        AppWindow.Closing+=(_,e)=>{if(!app.Quitting){e.Cancel=true;HidePanel();}};
    }
    bool? blur;
    void Backdrop(){
        bool use=app.Options.PanelBlur&&OperatingSystem.IsWindowsVersionAtLeast(10,0,22000);
        if(use!=blur){SystemBackdrop=use?new DesktopAcrylicBackdrop():null;blur=use;}
        // Solid full-client fill avoids the diagonal DWM acrylic composition seam on some drivers.
        MenuSurface.Visibility=use?Visibility.Collapsed:Visibility.Visible;
    }
    public void Toggle(){
        if(VisibleNow){HidePanel();return;}
        if(Environment.TickCount64-lost<270)return;
        Navigate("");Paint();app.Tray.Position(this);VisibleNow=true;Native.Show(this);app.Sample();
    }
    public void HidePanel(){
        if(!VisibleNow)return;VisibleNow=false;AppWindow.Hide();Body.Children.Clear();history.Clear();Down.Text=Up.Text="—";
        Graph.Points.Clear();Upload.Points.Clear();Shade.Points.Clear();app.ResetMeter();
    }
    void TileState(Button b,bool active,bool enabled=true){
        b.Style=(Style)Shell.Resources[active?"ActiveTile":"Tile"];
        b.Height=48;b.HorizontalAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(0);b.CornerRadius=new CornerRadius(5);b.IsEnabled=enabled;
    }
    public void Paint(){
        Backdrop();
        if(section is "feeds" or "platforms" or "hotspot")Navigate(section);
        if(section=="regions"&&!app.Busy)Navigate(section);
        var v=app.State;bool can=v.Ready&&!app.Busy;
        var loc=Location(v);Place.Text=v.Region!=""?"主线路 · "+CountryName(v.Region):v.Online?ModeName(v.Mode):"等待连接";
        Node.Text=v.Node!=""?(v.Mode=="rule"?v.Main+" · ":"")+v.Node:v.Status;ToolTipService.SetToolTip(Node,Node.Text);
        ScoreText.Text=v.Scores.FirstOrDefault(s=>s.Node==v.Node) is Score score?$"{score.Points:F1} 分":"";
        var hidden=app.Options.Private;Address.Text=VisibleIp(v,hidden);CopyIp.IsEnabled=!hidden&&PlainIp(v)!="";
        ShowIp.Content=Glyph(hidden?"\uED1A":"\uE7B3",15);
        var delay=v.Health.GetValueOrDefault(v.Node)?.Delay;
        Risk.Text=PlainIp(v)==""?"等待代理出口检测":"IPQuery · "+loc+" · "+Quality(v)+(delay!=null?$" · {delay:F0} ms":"");
        ToolTipService.SetToolTip(Risk,"仅检测请求 · "+TypeLabel(v));
        CountryText.Text=v.Region switch{""=>"选择地区",All=>"全量综合",Fast=>"全量低延迟",Manual=>"全量手动",_=>CountryName(v.Region)};
        ModeText.Text=ModeName(v.Mode);
        TileState(Country,v.Region!="",can);TileState(Proxy,v.Proxy,app.CanControl);TileState(Tun,v.Tun,app.CanControl||app.Sharing.Enabled);
        TunLabel.Text=app.Sharing.Enabled?"TUN · 热点绑定":"TUN 模式";
        var tip=app.Sharing.Enabled?"请先关闭热点绑定":"切换 TUN 模式";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Tun,tip);
        ToolTipService.SetToolTip(Tun,tip);
        WifiOn.Visibility=app.Sharing.Enabled?Visibility.Visible:Visibility.Collapsed;
        WifiOff.Visibility=app.Sharing.Enabled?Visibility.Collapsed:Visibility.Visible;
        ToolTipService.SetToolTip(Wifi,"热点绑定 · "+app.HotspotDetail);
        TileState(Mode,v.Mode!="direct"&&v.Online,app.CanControl);
        TileState(Optimize,v.Ready&&!v.Pending&&!v.ManualPin&&v.Region!=Manual&&v.Region!=Fast&&app.Options.Budget!=0&&v.Region!="",v.Installed&&!app.Busy&&!v.Old);Refresh.IsEnabled=!app.Busy;
        Status.Text=app.Message;ToolTipService.SetToolTip(Status,Status.Text);StatusGlyph.Glyph=app.Busy?"\uE895":v.Ready?"\uE73E":"\uE946";
    }
    void PlotSizeChanged(object sender,SizeChangedEventArgs args){
        Plot.Clip=new RectangleGeometry{Rect=new Rect(0,0,args.NewSize.Width,args.NewSize.Height)};
    }
    public void Traffic(Snapshot snap){
        if(!VisibleNow)return;
        Down.Text=MonitorData.Rate(snap.D);Up.Text=MonitorData.Rate(snap.U);
        Count.Text=snap.Flows.Where(f=>f.IsProxy).Select(f=>f.App).Distinct().Count()+" 个应用 · "+snap.Count+" 条";
        history.Enqueue((snap.D,snap.U));while(history.Count>30)history.Dequeue();
        var max=Math.Max(1024,history.Max(p=>Math.Max(p.Down,p.Up)));
        double w=Plot.ActualWidth;if(w>10){
            PointCollection dl=new(),ul=new(),area=new();area.Add(new Point(0,36));int i=0;
            foreach(var item in Enumerable.Repeat((Down:0d,Up:0d),30-history.Count).Concat(history)){
                double x=i++*w/29;var point=new Point(x,34-31*item.Down/max);dl.Add(point);area.Add(point);ul.Add(new Point(x,34-31*item.Up/max));
            }
            area.Add(new Point(w,36));Graph.Points=dl;Shade.Points=area;Upload.Points=ul;
        }
        if(section=="apps")ListApps(snap);
    }
    void ListApps(Snapshot snap){
        if(Body.Children.Count==0){Body.Children.Add(Txt("",12,false,true));Body.Children.Add(Stack());}
        ((TextBlock)Body.Children[0]).Text=$"代理速率    ↓ {MonitorData.Rate(snap.D)}     ↑ {MonitorData.Rate(snap.U)}";
        RenderRows((StackPanel)Body.Children[1],snap,selected,Filter.IsOn,key=>{selected=key;SubTitle.Text=key;Scroller.ChangeView(null,0,null);ListApps(app.Last);});
    }
    internal void TestPage(string key,bool onlyProxy=true){
        Filter.IsOn=onlyProxy;
        Navigate(key);
    }
    internal void TestHover(){
        for(int i=0;i<30;i++)Traffic(new([],0,0,i==18?1048576:0));
        if(!VisualStateManager.GoToState(Proxy,"PointerOver",false))throw new Exception("PointerOver");
    }
    readonly RegionList regions=new();
    void Navigate(string key){
        section=key;Front.Visibility=key==""?Visibility.Visible:Visibility.Collapsed;
        Sub.Visibility=key==""?Visibility.Collapsed:Visibility.Visible;
        Filter.Visibility=key=="apps"?Visibility.Visible:Visibility.Collapsed;
        Body.Children.Clear();selected="";Scroller.ChangeView(null,0,null);
        if(key=="hotspot"){
            SubTitle.Text="移动热点";
            Body.Children.Add(app.HotspotPanel(true));
        }else if(key=="regions"){
            SubTitle.Text="国家和地区";
            Body.Children.Add(regions.Build(app,true,r=>{if(r==Manual){app.Picker();return;}Navigate("");app.Run("region",r);}));
        }else if(key=="modes"){
            SubTitle.Text="代理模式";
            foreach(var (mode,detail) in new[]{("rule","根据订阅规则分流"),("global","使用全局策略组"),("direct","全部使用直连")})
                Body.Children.Add(Entry(ModeName(mode),detail,()=>{Navigate("");app.Run("mode",mode);},mode==app.State.Mode?"\uE73E":"\uE76C"));
            Body.Children.Add(Txt("模式切换作用于运行中的内核。重载配置后以 Clash 设置为准。",12,false,true,true));
        }else if(key=="platforms"){
            SubTitle.Text="应用自定义";
            Body.Children.Add(Line(Btn("平台优选",app.Platforms,true),Btn("分流管理",app.ManageRoutes)));
            var map=app.State.Mode=="rule"?app.State.Map:null;
            if(map!=null&&map.Interrupted.Length>0)
                Body.Children.Add(Entry($"跟随中断 · {map.Interrupted.Length} 组","查看并处理",app.ManageRoutes,"\uE7BA"));
            if(map!=null)Body.Children.Add(Txt("主策略 "+map.Main+" · "+(app.State.Region!=""?CountryName(app.State.Region):app.State.Node),13,true,false,true));
            foreach(var platform in Platform.Catalog.Where(p=>app.Options.Platforms.Contains(p.Name)||p.Name is "ChatGPT" or "GitHub" or "YouTube")){
                var state=app.State.Services.GetValueOrDefault(platform.Name);
                var detail=state==null?"等待同步":!state.Active?"等待规则模式":state.Node==""?"暂随主策略":state.Node;
                if(map!=null&&app.State.Plan!=null)detail="预计 "+map.Summary(platform,app.State.Plan);
                var entry=Illustrated(Logo(platform),Stack(Row(Txt(platform.Name,14,true),Txt(state?.Manual==true?"已固定":state?.Connected==true?"使用中":"",12,false,true)),
                    Txt(detail,13,false,true,true)));
                entry.Margin=new Thickness(0,10,0,0);Body.Children.Add(entry);
            }
            if(map!=null)Body.Children.Add(Txt(map.Impact(),12,false,true,true));
        }else if(key=="feeds"){
            SubTitle.Text="订阅管理";
            Body.Children.Add(Txt("开关仅控制是否参与优选。暂停时在恢复后应用。",12,false,true,true));
            if(app.State.Plan is {} plan)foreach(var f in plan.Feeds.Values){
                var sw=new ToggleSwitch{MinWidth=44,OnContent="",OffContent="",IsOn=!f.Policy.Off,IsEnabled=!app.Busy};
                sw.Toggled+=(_,_)=>app.ToggleFeed(f,sw.IsOn);
                Body.Children.Add(Row(Stack(Txt(f.Title,14,true),Txt(f.State+" · "+f.Usage,12,false,true,true)),sw));
            }
            Body.Children.Add(Btn("打开订阅管理",()=>app.Open(4)));
        }else if(key=="apps"){SubTitle.Text="应用连接";ListApps(app.Last);app.Sample();}
    }
    void Back(object sender,RoutedEventArgs e)=>Navigate(selected!=""?"apps":"");
    void OnKey(object sender,Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e){if(e.Key==Windows.System.VirtualKey.Escape)HidePanel();}
    void OpenMain(object s,RoutedEventArgs e)=>app.Open(0);
    void Subscriptions(object s,RoutedEventArgs e)=>Navigate("feeds");
    void CustomApps(object s,RoutedEventArgs e)=>Navigate("platforms");
    void WifiPage(object s,RoutedEventArgs e)=>Navigate("hotspot");
    void Settings(object s,RoutedEventArgs e)=>app.Open(5);
    void Countries(object s,RoutedEventArgs e){if(app.State.Mode=="rule")Navigate("regions");else Navigate("modes");}
    void Modes(object s,RoutedEventArgs e)=>Navigate("modes");
    void Applications(object s,RoutedEventArgs e)=>Navigate("apps");
    void FilterChanged(object s,RoutedEventArgs e){if(section=="apps"){ListApps(app.Last);app.Sample();}}
    void SwitchProxy(object s,RoutedEventArgs e)=>app.Run("proxy",app.State.Proxy?"off":"on");
    void SwitchTun(object s,RoutedEventArgs e){
        if(app.Sharing.Enabled)Navigate("hotspot");else app.Run("tun",app.State.Tun?"off":"on");
    }
    void Pause(object s,RoutedEventArgs e)=>app.Run("pause");
    void Reload(object s,RoutedEventArgs e)=>app.Run("refresh");
    void Mask(object s,RoutedEventArgs e)=>app.Mask();
    void Copy(object s,RoutedEventArgs e){CopyAddress(app.State);Status.Text="已复制出口 IP";}
}
