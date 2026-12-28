using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Globalization;
namespace VergeQuality4;

internal sealed class Gateways
{
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    public static bool ProxyOn(){using var k=Registry.CurrentUser.OpenSubKey(Key);return k?.GetValue("ProxyEnable") is 1;}
    static void CheckProxy(JsonObject rt,JsonObject pref)
    {
        int port=rt.Num("mixed-port");if(port<=0)port=rt.Num("port");
        Ensure(port>0,"Clash 尚未开启 HTTP 或混合端口。");
        using var k=Registry.CurrentUser.OpenSubKey(Key)!;
        string server=k.GetValue("ProxyServer")?.ToString()??"";
        Ensure(!pref.Flag("proxy_auto_config")&&string.IsNullOrEmpty(k.GetValue("AutoConfigURL")?.ToString())&&
            (server==""&& !ProxyOn()||server==$"127.0.0.1:{port}"||server==$"localhost:{port}"),"检测到其他代理或 PAC，请在 Clash 中切换。");
    }
    public async Task Change(Api api,string kind,string target,View? state=null)
    {
        if(kind=="mode"&&target is "rule" or "global" or "direct"){
            await api.Call("/configs","PATCH",new{mode=target});
            await Task.Delay(420);
            Ensure((await api.Call("/configs")).Text("mode")==target,"内核模式切换未生效。");
            return;
        }
        if(state==null||Engine.TestMode||kind is not ("proxy" or "tun")||target is not ("on" or "off"))
            throw new Notice("未连接到 Clash Verge。");
        var file=Path.Combine(state.Root,"verge.yaml");
        var key=kind=="tun"?"enable_tun_mode":"enable_system_proxy";
        var rt=await api.Call("/configs");var pref=Yaml(file);
        if(kind=="proxy")CheckProxy(rt,pref);
        bool wanted=target=="on",saved=pref.Flag(key);
        bool Live(JsonObject config)=>kind=="proxy"?ProxyOn():config["tun"].Flag("enable");
        // The tray actions toggle, so never repeat a command on a slow acknowledgement.
        if(saved==wanted){
            Ensure(Live(rt)==wanted,"Clash 设置与实际状态不一致，请在 Clash 中重新应用此开关。");
            return;
        }
        VergeTray.Switch(state.Install,kind,saved,wanted);
        var timer=Stopwatch.StartNew();
        do{
            await Task.Delay(160);
            try{
                var current=Yaml(file);
                if(!bool.TryParse(current.Text(key),out bool persisted)||persisted!=wanted)continue;
                var active=await api.Call("/configs");
                if(Live(active)!=wanted)continue;
                if(kind=="proxy")CheckProxy(active,current);
                return;
            }catch(Exception e) when(e is IOException or HttpRequestException or YamlDotNet.Core.YamlException){}
        }while(timer.ElapsedMilliseconds<8000);
        throw new Notice("未确认 Clash 设置与实际状态同步，请检查 Clash 服务和权限。");
    }
}
internal sealed class ExitLookup
{
    internal Journal? Log {get;set;}
    JsonObject? cache;string key="";DateTime retry,stamp;
    public async Task<JsonObject> Get(Api api,JsonObject rt,bool force)
    {
        var error=new JsonObject{["error"]="出口暂不可用"};
        int port=rt.Num("mixed-port");if(port<=0)port=rt.Num("port");
        if(port==0||rt.Text("mode")=="direct"||DateTime.Now<retry||Engine.TestMode)return error;
        try{
            var current=api.Name+":"+port+":"+rt.Text("mode");
            if(!force&&cache!=null&&current==key&&(DateTime.Now-stamp).TotalMinutes<5&&await Follows(api,cache.Strings("chain")))return cache;
            cache=null;
            const string host="api.ipquery.io";
            using var timer=new CancellationTokenSource(6500);var ct=timer.Token;
            string[] chain=[];int local=0;
            using var handler=new SocketsHttpHandler{
                UseProxy=false,AllowAutoRedirect=false,
                ConnectCallback=async (_,token)=>{
                    var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                    try{
                        await s.ConnectAsync(IPAddress.Loopback,port,token);
                        var stream=new NetworkStream(s,true);local=((IPEndPoint)s.LocalEndPoint!).Port;
                        await stream.WriteAsync(Encoding.ASCII.GetBytes($"CONNECT {host}:443 HTTP/1.1\r\nHost: {host}:443\r\n\r\n"),token);
                        var line=new byte[4096];int len=0;
                        while(len<line.Length){
                            var n=await stream.ReadAsync(line.AsMemory(len,1),token);if(n==0)throw new IOException();
                            len+=n;if(len>=4&&line.AsSpan(len-4,4).SequenceEqual("\r\n\r\n"u8))break;
                        }
                        if(!Encoding.ASCII.GetString(line,0,len).StartsWith("HTTP/1.1 200"))throw new IOException();
                        return stream;
                    }catch{s.Dispose();throw;}
                },
                PlaintextStreamFilter=async (context,token)=>{
                    chain=(await api.Call("/connections")).List("connections").FirstOrDefault(c=>c?["metadata"].Num("sourcePort")==local&&c["metadata"].Text("host")==host).Strings("chains");
                    if(!MonitorData.Proxy(chain))throw new IOException();
                    return context.PlaintextStream;
                }};
            using var client=new HttpClient(handler){MaxResponseContentBufferSize=32768};
            using var resp=await client.GetAsync("https://"+host+"/?format=json",ct);
            if((int)resp.StatusCode is 429 or 403){Log?.Add(EventKind.查询出口,http:(int)resp.StatusCode);retry=DateTime.Now.AddMinutes(30);return error;}
            resp.EnsureSuccessStatusCode();var info=JsonNode.Parse(await resp.Content.ReadAsByteArrayAsync(ct))!.AsObject();
            if(!IPAddress.TryParse(info.Text("ip"),out _)||!await Follows(api,chain))return error;
            info["chain"]=ArrayOf(chain);info["time"]=DateTime.Now.ToString("HH:mm:ss");
            stamp=DateTime.Now;key=current;return cache=info;
        }catch(Exception ex){
            Log?.Add(EventKind.查询出口,ex);
            return error;
        }
    }
    static async Task<bool> Follows(Api api,string[] chain)
    {
        var g=await api.Groups();
        for(int i=1;i<chain.Length;i++)if(g[chain[i]].Text("now")!=chain[i-1])return false;
        return chain.Length>0;
    }
}
internal record Flow(string App,string Host,string Network,string Exit,long Down,long Up,double D,double U,bool IsProxy,string Rule="",string Path="");
internal record Snapshot(List<Flow> Flows,int Count,double D,double U);
internal sealed class MonitorData
{
    public static bool Proxy(string[] chain)=>chain.Length>0&&chain[0] is not ("DIRECT" or "PASS" or "REJECT" or "REJECT-DROP" or "COMPATIBLE" or "");
    readonly Dictionary<string,(long D,long U)> last=new();
    long clock;
    public static string Rate(double n)=>n>=1048576?$"{n/1048576:F2} MB/s":n>=1024?$"{n/1024:F1} KB/s":$"{n:F0} B/s";
    public async Task<Snapshot> Read(Api api,bool apps,bool onlyProxy=true)
    {
        var doc=await api.Call("/connections");var now=Stopwatch.GetTimestamp();
        var seconds=Stopwatch.GetElapsedTime(clock,now).TotalSeconds;clock=now;
        var rows=new List<Flow>();var keys=new HashSet<string>();int count=0;double d=0,u=0;
        var sockets=apps?new Owners():null;
        foreach(var c in doc.List("connections").OfType<JsonObject>()){
            var chain=c.Strings("chains");bool proxy=Proxy(chain);
            var m=c["metadata"]!;var id=c.Text("id");keys.Add(id);
            long down=c["download"]!.GetValue<long>(),up=c["upload"]!.GetValue<long>();
            bool exists=last.TryGetValue(id,out var old);last[id]=(down,up);
            double elapsed=seconds is >0 and <4?seconds:0;
            var dd=elapsed==0?0:Math.Max(0,down-(exists?old.D:0))/elapsed;
            var du=elapsed==0?0:Math.Max(0,up-(exists?old.U:0))/elapsed;
            if(proxy){count++;d+=dd;u+=du;}
            if(!apps||!proxy&&onlyProxy)continue;
            var app=m.Text("process");if(app=="")app=Path.GetFileName(m.Text("processPath"));
            if(app=="")app=sockets!.Find(m);
            var host=m.Text("host");if(host=="")host=m.Text("sniffHost");if(host=="")host=m.Text("destinationIP");
            string exit=chain.FirstOrDefault()??"未知";
            var custom=chain.FirstOrDefault(Routing.Reserved.Contains);
            if(custom!=null)exit=custom["VQ4 · ".Length..]+" · "+exit;
            rows.Add(new(app==""?"未识别应用":app,host,m.Text("network").ToUpperInvariant(),exit,down,up,dd,du,proxy,
                c.Text("rule"),string.Join(" → ",chain.Reverse())));
        }
        foreach(var id in last.Keys.Where(k=>!keys.Contains(k)).ToArray())last.Remove(id);
        return new(rows,count,d,u);
    }
}
internal class Owners
{
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(nint ptr,ref int len,bool sort,int family,int type,int reserved);
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(nint ptr,ref int len,bool sort,int family,int type,int reserved);
    readonly Dictionary<(string Network,int Port),List<(string Address,int Pid,int Remote)>> map=new();
    readonly Dictionary<int,string> names=new();
    public Owners(){foreach(int family in new[]{2,23})foreach(bool tcp in new[]{true,false})Read(family,tcp);}
    void Read(int family,bool tcp)
    {
        int len=0;bool v6=family==23;
        uint Query(nint p)=>tcp?GetExtendedTcpTable(p,ref len,false,family,5,0):GetExtendedUdpTable(p,ref len,false,family,1,0);
        Query(0);if(len<=4||len>16777216)return;var ptr=Marshal.AllocHGlobal(len);
        try{
            if(Query(ptr)!=0)return;
            int size=tcp?(v6?56:24):(v6?28:12),count=Marshal.ReadInt32(ptr);
            for(int i=0;i<count&&4+(i+1)*size<=len;i++){
                var row=ptr+4+size*i;
                if(tcp&&Marshal.ReadInt32(row,v6?48:0)!=5)continue;
                var addr=new byte[v6?16:4];Marshal.Copy(row+(tcp&&!v6?4:0),addr,0,addr.Length);
                int Port(int offset)=>Marshal.ReadByte(row,offset)*256+Marshal.ReadByte(row,offset+1);
                var k=(tcp?"tcp":"udp",Port(v6?20:tcp?8:4));
                if(!map.ContainsKey(k))map[k]=new();
                map[k].Add((new IPAddress(addr).ToString(),Marshal.ReadInt32(row,size-4),tcp?Port(v6?44:16):0));
            }
        }finally{Marshal.FreeHGlobal(ptr);}
    }
    public string Find(JsonNode m)
    {
        if(!map.TryGetValue((m.Text("network"),m.Num("sourcePort")),out var candidates))return "";
        var ids=candidates.Where(x=>x.Pid>0&&(x.Address==m.Text("sourceIP")||x.Address is "::" or "0.0.0.0")&&
            (x.Remote==0||m.Text("type")!="Tun"||m.Num("destinationPort")==x.Remote)).Select(x=>x.Pid).Distinct().ToArray();
        if(ids.Length!=1)return "";
        int pid=ids[0];if(names.TryGetValue(pid,out var name))return name;
        try{using var p=Process.GetProcessById(pid);return names[pid]=p.ProcessName+".exe";}catch{return "";}
    }
}
