namespace VergeQuality4;

public partial class App
{
    long nextPeers;
    bool readingPeers,peerSync;
    internal void RefreshDevices(){
        if(Program.Preview)return;
        nextPeers=0;CheckPeers(Environment.TickCount64);
    }
    async void CheckPeers(long now){
        if(Quitting||readingPeers||now<nextPeers||HotspotChanging)return;
        nextPeers=now+5000;
        var prior=Engine.Clients;
        if(!Options.DeviceRouting||!Sharing.Verified||Sharing.Clients==0||Engine.Pipe is not {} api){
            UpdatePeers(PeerSnapshot.Empty);return;
        }
        readingPeers=true;
        var salt=Options.DeviceSalt;
        PeerSnapshot snapshot;
        try{snapshot=await Task.Run(()=>WindowsHotspot.Inspect(api,salt,prior));}
        catch(Exception e){snapshot=new([],Warning:e is Notice n?n.Message:"暂时无法核对设备，请检查 Windows 热点权限。");}
        finally{readingPeers=false;}
        if(!Quitting&&api==Engine.Pipe&&Options.DeviceRouting&&salt==Options.DeviceSalt&&Sharing.Verified&&
            Sharing.Clients>0&&!HotspotChanging&&prior==Engine.Clients)UpdatePeers(snapshot);
    }
    void UpdatePeers(PeerSnapshot snapshot){
        var before=Engine.Clients;
        if(before==snapshot||before with{Items=snapshot.Items}==snapshot&&before.Items.SequenceEqual(snapshot.Items))return;
        Engine.Clients=snapshot;
        if(State.Plan is {} plan){
            PeerRule[] Active(PeerSnapshot s)=>PeerRule.Build(Options,s,plan,State.Main);
            var previous=Active(before);
            var current=Active(snapshot);
            if(!previous.SequenceEqual(current)){
                var gone=previous.Except(current).Select(r=>r.Group).ToHashSet();
                if(gone.Count>0&&Engine.Pipe is {} api)ReleaseGone(api,gone);
                if(Busy)peerSync=true;else nextSync=0;
            }
        }
        if(main.VisibleNow)main.RefreshDevices();
    }
    // Long-running speed tests must not delay removal of an old lease.
    async void ReleaseGone(Api api,HashSet<string> gone){
        try{
            var groups=await api.Groups();
            if(Quitting||api!=Engine.Pipe||State.Plan is not {} plan)return;
            var keep=PeerRule.Build(Options,Engine.Clients,plan,State.Main);
            await PeerRule.Release(api,groups,keep,Options.DeviceSalt,gone);
        }catch(Exception ex){
            Engine.Log.Add(EventKind.热点异常,ex);
            if(!Quitting)Tray.HotspotWarning("设备线路撤销未确认，请在 Clash 核对或重新应用订阅。");
        }
    }
}

internal sealed partial class Dashboard
{
    bool devicesPage,helpExpanded;
    internal void ShowDevices(bool open=true){
        devicesPage=open;Heading.Text=open?"热点设备分流":"设置";
        Scroll.ChangeView(null,0,null);Paint();
        if(open)app.RefreshDevices();
    }
    internal void RefreshDevices(){if(index==5)Paint();}
    void DevicePage(View v){
        var options=app.Options;
        var peers=app.Engine.Clients;
        var enabled=Toggle(options.DeviceRouting,on=>app.SavePolicy(o=>{
            o.DeviceRouting=on;
            if(on&&o.DeviceSalt=="")o.DeviceSalt=Guid.NewGuid().ToString("N");
        },"devices"));
        enabled.IsEnabled=!app.Busy&&!app.HotspotChanging;
        Card(Row(Btn("←  设置",()=>ShowDevices(false),false,true),Btn("热点绑定",()=>Open(0))),
            Row(Illustrated(Glyph("\uE701",19),H("按设备分流")),enabled),
            Note(options.DeviceRouting?"平台专线优先，原直连和拦截规则保留。仅影响可识别的新连接。":
                "开启后核对 Windows 热点设备和 Clash 连接。偏好按本机设备标识保存，可随时移除。"));
        if(options.DeviceRouting){
            string message=!app.Sharing.Enabled?"请在运行总览开启热点绑定。":!app.Sharing.Verified?"等待核对热点来源。":
                v.Mode!="rule"?"请切换到规则模式。":!v.Ready?"请先恢复管理并同步 Clash。":
                peers.Warning!=""?peers.Warning:peers.Items.Length==0?app.Sharing.Clients>0?"正在核对设备地址…":"等待设备连接热点。":"";
            var rows=Stack();rows.Spacing=14;
            foreach(var peer in peers.Items)rows.Children.Add(DeviceRow(peer.Id,peer,v));
            if(message!="")rows.Children.Add(Note(message));
            Card(Row(H("已连接设备"),Note($"{peers.Items.Length} 台")),rows);
            if(peers.Items.Any(d=>d.Address!=""&&d.Source=="")){
                var more=new Expander{Header="未识别来源时如何设置？",HorizontalAlignment=HorizontalAlignment.Stretch,IsExpanded=helpExpanded,
                    Content=Stack(Note("先在设备上打开网页，再点「立即刷新」。Windows 可能合并来源地址，助手不会将电脑地址当成设备。"),
                        Note(peers.Port>0?$"若已限制局域网访问范围，可在设备的 Wi-Fi 中设置 HTTP 代理：{(options.Private?"地址已隐藏":peers.Gateway)}，端口 {peers.Port}。":
                            "当前未检测到可用的代理端口。如能将访问范围限制到可信设备，可在 Clash 设置中检查「允许局域网连接」。"),
                        Note("仅遵循该代理的应用可通过这种方式分流。助手不会更改局域网监听或防火墙。"))};
                more.Expanding+=(_,_)=>helpExpanded=true;
                more.Collapsed+=(_,_)=>helpExpanded=false;
                Card(more);
            }
        }
        var saved=options.Devices.Keys.Where(id=>!options.DeviceRouting||!peers.Items.Any(p=>p.Id==id)).ToArray();
        if(saved.Length>0){
            var rows=Stack();rows.Spacing=12;
            foreach(var id in saved)rows.Children.Add(DeviceRow(id,null,v));
            Card(H(options.DeviceRouting?"离线设备":"已保存偏好"),rows);
        }
    }
    Grid DeviceRow(string id,Peer? peer,View v){
        var pref=app.Options.Devices.GetValueOrDefault(id)??new();
        var title=pref.Alias!=""?pref.Alias:"设备 "+id[..Math.Min(6,id.Length)].ToUpperInvariant();
        var target=v.Plan==null?"":pref.Target(v.Plan,v.Main);
        var label=pref.Mode switch{"main"=>"跟随主线路","direct"=>"直连","region"=>pref.Value,"node"=>target==""?"指定节点":target,_=>"跟随原规则"};
        var status=peer==null?"未启用":peer.Address==""?"地址不唯一或不可用":peer.Source==""?"来源待核对":
            !v.Ready||v.Mode!="rule"?"等待规则模式和同步":pref.Mode=="default"?peer.Source+" 来源已核对":
            target==""?"目标已不可用":v.Plan!.Devices.Any(r=>r.Id==id&&r.Address==peer.Address&&r.Target==target)?
                $"{peer.Source} · 规则已加载 · {peer.Hits} 条活动连接":"等待同步";
        string address=peer==null||app.Options.Private||peer.Address==""?"":"   "+peer.Address;
        var actions=Line(Btn("设置线路",()=>EditDevice(id,title)));
        if(app.Options.Devices.ContainsKey(id))actions.Children.Add(Btn("移除",()=>RemoveDevice(id,title),false,true));
        return Row(Illustrated(Glyph("\uE8CC",20),Stack(Txt(title+address,14,true,false,true),Note(label+"  ·  "+status))),actions);
    }
    async void RemoveDevice(string id,string title){
        if(await Confirm("移除设备偏好",title+" 将恢复原规则，同时删除备注。"))
            app.SavePolicy(o=>o.Devices.Remove(id),"devices");
    }
    async void EditDevice(string id,string title){
        var old=app.Options.Devices.GetValueOrDefault(id)??new();
        var plan=app.State.Plan;
        var alias=Input("备注（可选）",old.Alias);
        string[] keys=["default","main","region","node","direct"];
        var mode=Filter(["跟随原规则","跟随主线路","指定地区","指定节点","直连"],Math.Max(0,Array.IndexOf(keys,old.Mode)),"线路策略");
        string[] areas=plan?.Members.Keys.Where(IsArea).ToArray()??[];
        string[] nodes=plan?.Nodes.Keys.Order().ToArray()??[];
        var region=Filter(areas.Select(CountryName).ToArray(),Array.IndexOf(areas,old.Value),"地区");
        var node=Filter(nodes,Array.FindIndex(nodes,n=>plan!.Inventory[n].Id==old.Value),"节点");
        region.PlaceholderText="选择地区";node.PlaceholderText="选择节点";
        void Update(){
            region.Visibility=mode.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            node.Visibility=mode.SelectedIndex==3?Visibility.Visible:Visibility.Collapsed;
        }
        mode.SelectionChanged+=(_,_)=>Update();Update();
        await Edit(title,Stack(alias,Note("线路策略"),mode,region,node,
            Note("来源核对后自动应用。平台专线优先，手机应用无法匹配电脑进程。新增分组时会重载内核配置。")),()=>{
            Ensure(mode.SelectedIndex>=0,"请选择线路策略。");
            var kind=keys[mode.SelectedIndex];
            Ensure(kind!="region"||region.SelectedIndex>=0,"请选择可用地区。");
            Ensure(kind!="node"||node.SelectedIndex>=0,"请选择可用节点。");
            var value=kind=="region"?areas[region.SelectedIndex]:kind=="node"?plan!.Inventory[nodes[node.SelectedIndex]].Id:"";
            var policy=new PeerPolicy(alias.Text.Trim(),kind,value);
            return o=>{if(policy==new PeerPolicy())o.Devices.Remove(id);else o.Devices[id]=policy;};
        },"devices");
    }
}
