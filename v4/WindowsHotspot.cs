using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;
using Tethering=Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager;
namespace VergeQuality4;

internal sealed class WindowsHotspot(Func<Api?> pipe):IWifiDriver
{
    public async Task<Guid> Tunnel(){
        var api=pipe()??throw new Notice("请先连接 Clash Verge。");
        var config=await api.Call("/configs").WaitAsync(TimeSpan.FromSeconds(4));
        var tun=config["tun"];
        Ensure(tun.Flag("enable")&&tun.Flag("auto-route"),"请先在 Clash 开启 TUN 和自动路由。");
        var name=tun.Text("device");
        var ips=tun.Strings("inet4-address").Select(x=>x.Split('/')[0]).ToHashSet();
        var adapters=NetworkInterface.GetAllNetworkInterfaces().Where(a=>a.OperationalStatus==OperationalStatus.Up&&
            a.NetworkInterfaceType!=NetworkInterfaceType.Loopback&&a.Name.Equals(name,StringComparison.OrdinalIgnoreCase)&&
            a.GetIPProperties().UnicastAddresses.Any(u=>ips.Contains(u.Address.ToString()))).ToArray();
        Ensure(name!=""&&adapters.Length==1,"未找到正在工作的 Clash TUN 网卡，请检查 TUN。");
        return Guid.Parse(adapters[0].Id);
    }
    public IWifiSession Open(Guid adapter)=>new Session(adapter,Manager(adapter));
    static Tethering Manager(Guid adapter){
        var profile=NetworkInformation.GetConnectionProfiles().FirstOrDefault(p=>p.NetworkAdapter?.NetworkAdapterId==adapter&&
            p.GetNetworkConnectivityLevel()!=NetworkConnectivityLevel.None)??throw new Notice("Windows 尚未识别 TUN 网络，请稍后重试。");
        var capability=Tethering.GetTetheringCapabilityFromConnectionProfile(profile);
        Ensure(capability==TetheringCapability.Enabled,"Windows 不支持从当前 TUN 共享。请检查无线网卡、热点权限和组织策略。");
        // The single-profile overload uses this adapter as upstream and Wi-Fi as
        // downstream. Never fall back to GetInternetConnectionProfile (physical NIC).
        return Tethering.CreateFromConnectionProfile(profile);
    }
    internal static async Task<PeerSnapshot> Inspect(Api api,string salt,PeerSnapshot previous){
        var adapter=await new WindowsHotspot(()=>api).Tunnel();
        var manager=Manager(adapter);
        Ensure(SharedSource(adapter,out var downstream)==WifiSource.Tunnel&&manager.TetheringOperationalState==TetheringOperationalState.On,
            "请先开启热点绑定，核对 TUN 共享来源。");
        var interfaces=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up).ToArray();
        var lan=interfaces.SingleOrDefault(n=>Guid.TryParse(n.Id,out var id)&&id==downstream);
        var gateway=lan?.GetIPProperties().UnicastAddresses.SingleOrDefault(a=>Peers.Private(a.Address.ToString()));
        if(gateway==null)throw new Notice("未能核对热点内网地址，请稍后刷新。");
        var other=interfaces.Where(n=>n!=lan).SelectMany(n=>n.GetIPProperties().UnicastAddresses)
            .Where(a=>Peers.Private(a.Address.ToString())).ToArray();
        var clients=manager.GetTetheringClients().Select(c=>new PeerInfo(c.MacAddress,
            c.HostNames.Select(h=>h.CanonicalName).Where(Peers.Private).Distinct().ToArray())).ToArray();
        long sampledAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var rt=await api.Call("/configs");
        var flows=await api.Call("/connections");
        var port=rt.Flag("allow-lan")?(rt.Num("mixed-port")>0?rt.Num("mixed-port"):rt.Num("port")):0;
        return Peers.Read(salt,adapter+":"+downstream,gateway.Address.ToString(),gateway.PrefixLength,port,
            clients,flows,previous,ip=>other.Any(a=>Peers.SameNetwork(ip,a.Address.ToString(),a.PrefixLength)),sampledAt);
    }
    sealed class Session(Guid adapter,Tethering manager):IWifiSession
    {
        public Guid Adapter=>adapter;
        async Task Settle(){
            for(int retry=0;retry<12&&manager.TetheringOperationalState==TetheringOperationalState.InTransition;retry++)
                await Task.Delay(150);
        }
        public WifiReading Read(){
            var state=manager.TetheringOperationalState switch{
                TetheringOperationalState.On=>WifiState.On,
                TetheringOperationalState.Off=>WifiState.Off,
                TetheringOperationalState.InTransition=>WifiState.Busy,
                _=>WifiState.Unknown
            };
            return new(state,SharedSource(adapter),state==WifiState.On?(int)manager.ClientCount:0);
        }
        public async Task Start(){
            Ensure(manager.TetheringOperationalState==TetheringOperationalState.Off,"热点状态已变化，请重新确认。");
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(18));
            var result=await manager.StartTetheringAsync().AsTask(limit.Token);
            Ensure(result.Status==TetheringOperationStatus.Success,result.Status.ToString() switch{
                "WiFiDeviceOff"=>"请打开电脑的 WLAN 开关后重试。",
                "AlreadyOn"=>"热点已由其他程序开启，请在 Windows 中核对。",
                "NetworkLimitedConnectivity"=>"TUN 网络连接受限，请检查 Clash。",
                _=>"Windows 未能开启热点，请检查 WLAN 和移动热点设置。"
            });
            // Preserve ownership on success, even if the subsequent read fails.
            try{await Settle();}catch{}
        }
        public async Task Stop(){
            if(manager.TetheringOperationalState==TetheringOperationalState.Off)return;
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var result=await manager.StopTetheringAsync().AsTask(limit.Token);
            await Settle();
            Ensure(result.Status==TetheringOperationStatus.Success||manager.TetheringOperationalState==TetheringOperationalState.Off,
                "未能关闭移动热点。");
        }
    }
    // ICS is a read-only cross-check. Some Windows installations restrict it
    // even though WinRT permits tethering. Never change sharing through COM.
    internal static WifiSource SharedSource(Guid expected)=>SharedSource(expected,out _);
    static WifiSource SharedSource(Guid expected,out Guid downstream){
        downstream=Guid.Empty;
        object? service=null;
        try{
            service=Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.HNetShare",true)!);
            dynamic manager=service!;
            bool found=false;
            foreach(object connection in manager.EnumEveryConnection){
                object? config=null,properties=null;
                try{
                    config=manager.INetSharingConfigurationForINetConnection[connection];
                    dynamic share=config;
                    if(!(bool)share.SharingEnabled)continue;
                    properties=manager.NetConnectionProps[connection];
                    var id=Guid.Parse((string)((dynamic)properties).Guid);
                    if((int)share.SharingConnectionType!=0){
                        if(downstream!=Guid.Empty)return WifiSource.Other;
                        downstream=id;continue;
                    }
                    if(id!=expected)return WifiSource.Other;
                    found=true;
                }finally{Release(properties);Release(config);Release(connection);}
            }
            return found?WifiSource.Tunnel:WifiSource.Unknown;
        }catch{return WifiSource.Unknown;}
        finally{Release(service);}
        static void Release(object? value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
    }
}
