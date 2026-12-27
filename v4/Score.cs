using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Net.Http;
namespace VergeQuality4;
internal record Sample(long At,double Mbps,double? Loss,string Fingerprint);
internal record Score(string Node,double Delay,double Jitter,double Base,double Points=0,Sample? Test=null);
internal sealed class History
{
    public Dictionary<string,Sample> Tests{get;set;}=new();
    public Dictionary<string,long> Rounds{get;set;}=new();
    public Dictionary<string,string> Owned{get;set;}=new();
    public string Day{get;set;}="";
    public int Used{get;set;}
    public string Region{get;set;}="";
    public string Active{get;set;}="";
    public bool UsingMenu{get;set;}
    public void Store()=>Save("scores.json",this);
    public void Clean(Plan plan)
    {
        if(Day!=DateTime.Today.ToString("yyyy-MM-dd")){Day=DateTime.Today.ToString("yyyy-MM-dd");Used=0;}
        foreach(var (n,t) in Tests.ToArray())if(t.Fingerprint!=plan.Fingerprints.GetValueOrDefault(n)||Now-t.At>604800)Tests.Remove(n);
        foreach(var (r,n) in Owned.ToArray())if(!plan.Members.TryGetValue(r,out var members)||!members.Contains(n))Owned.Remove(r);
        foreach(var r in Rounds.Keys.ToArray())if(!plan.Members.TryGetValue(r,out var members)||!members.Any(Tests.ContainsKey))Rounds.Remove(r);
    }
    static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public static Dictionary<string,Score> Health(JsonObject providers,JsonObject groups)
    {
        var result=new Dictionary<string,Score>();
        foreach(var kv in providers.Where(x=>Plan.ManagedKey(x.Key)))
        foreach(var n in kv.Value.List("proxies"))
        {
            var name=n.Text("name");var node=n?["extra"]?[Plan.TestUrl]??groups[name]?["extra"]?[Plan.TestUrl];
            var hist=node.List("history").TakeLast(10).ToArray();
            if(!node.Flag("alive")||hist.Length==0||hist[^1].Num("delay")==0||
               !DateTimeOffset.TryParse(hist[^1].Text("time"),out var stamp)||Now-stamp.ToUnixTimeSeconds()>720)continue;
            var delays=hist.Select(h=>h.Num("delay")).Where(d=>d>0).Order().ToArray();
            double mid=(delays[(delays.Length-1)/2]+delays[delays.Length/2])/2d;
            var jitter=delays.Average(d=>Math.Abs(d-mid));
            result[name]=new(name,mid,jitter,30/(1+mid/150)+25*delays.Length/(double)hist.Length/(1+jitter/65));
        }
        return result;
    }
    public List<Score> Rank(IEnumerable<Score> live)=>live.Select(x=>{
        var t=Tests.GetValueOrDefault(x.Node);if(t==null||Now-t.At>43200||t.Mbps<=0)return x;
        var points=x.Base+30*Math.Min(1,Math.Log(1+t.Mbps)/Math.Log(81))+15*(1-(t.Loss??.5));
        return x with{Points=Math.Round(points,2),Test=t};
    }).Where(x=>x.Test!=null).OrderByDescending(x=>x.Points).ToList();
    public static string? Winner(List<Score> list,string current)
    {
        if(list.Count==0)return null;
        var old=list.FirstOrDefault(s=>s.Node==current);
        return old!=null&&(old.Test?.Loss??0)<.3&&old.Points+4>=list[0].Points?current:list[0].Node;
    }
    public async Task Probe(Plan plan,string region,string current,List<Score> live,string core,JsonObject cfg,CancellationToken ct)
    {
        if(live.Count<2||Used>=32||Now-Rounds.GetValueOrDefault(region)<10800)return;
        var ready=live.OrderByDescending(s=>s.Base).Select(s=>s.Node).Where(n=>Now-(Tests.GetValueOrDefault(n)?.At??0)>=10800)
            .OrderBy(n=>n!=current).ThenBy(n=>Tests.GetValueOrDefault(n)?.At??0).ToArray();
        var picks=ready.DistinctBy(n=>n.Split(']')[0]).Concat(ready).Distinct().Take(Math.Min(4,32-Used)).ToArray();
        if(picks.Length==0)return;
        ct.ThrowIfCancellationRequested();Used+=picks.Length;Rounds[region]=Now;Store();
        await Speed.Measure(core,cfg,plan,picks,Tests,ct);Store();
    }
}
internal static class Speed
{
    const string Host="speed.cloudflare.com";
    static int Free(bool udp)
    {
        using var s=new Socket(AddressFamily.InterNetwork,udp?SocketType.Dgram:SocketType.Stream,udp?ProtocolType.Udp:ProtocolType.Tcp);
        s.Bind(new IPEndPoint(IPAddress.Loopback,0));return ((IPEndPoint)s.LocalEndPoint!).Port;
    }
    public static async Task<Process> Start(string exe,string dir,JsonObject cfg,bool validate=false)
    {
        var psi=new ProcessStartInfo(exe){WorkingDirectory=dir,CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false)};
        if(validate)psi.ArgumentList.Add("-t");
        foreach(var s in new[]{"-d",dir,"-f","-"})psi.ArgumentList.Add(s);
        var proc=Process.Start(psi)!;proc.BeginErrorReadLine();proc.BeginOutputReadLine();
        try
        {
            await proc.StandardInput.WriteAsync(Payload(cfg)).WaitAsync(TimeSpan.FromSeconds(10));proc.StandardInput.Close();
            return proc;
        }
        catch{Stop(proc);proc.Dispose();throw;}
    }
    public static void Stop(Process p){if(!p.HasExited){p.Kill();p.WaitForExit(2000);}}
    public static async Task Verify(string core,string root,JsonObject cfg)
    {
        using var proc=await Start(core,root,cfg,true);
        try{await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(25));Ensure(proc.ExitCode==0,"Mihomo 校验未通过，未应用新配置。");}
        finally{Stop(proc);}
    }
    public static async Task Measure(string exe,JsonObject cfg,Plan plan,string[] names,Dictionary<string,Sample> output,CancellationToken ct)
    {
        var work=FileAt("probe");Directory.CreateDirectory(work);
        var dns=new JsonObject();foreach(var key in new[]{"enable","ipv6","nameserver","proxy-server-nameserver"})
            if(cfg["dns"]?[key] is JsonNode n)dns[key]=n.DeepClone();
        JsonArray nodes=new(),listeners=new();var ports=new List<(string Name,int Tcp,int Udp)>();
        foreach(var name in names)
        {
            var node=plan.Nodes[name].DeepClone();var alias="probe"+nodes.Count;node["name"]=alias;nodes.Add(node);
            int tcp=Free(false),udp=Free(true);ports.Add((name,tcp,udp));
            foreach(var (proto,port,dest) in new[]{("tcp",tcp,Host+":443"),("udp",udp,"1.1.1.1:53")})
                listeners.Add(new JsonObject{["name"]=proto+alias,["type"]="tunnel",["listen"]="127.0.0.1",["port"]=port.ToString(),
                    ["network"]=ArrayOf([proto]),["target"]=dest,["proxy"]=alias});
        }
        var doc=new JsonObject{["proxies"]=nodes,["dns"]=dns,["listeners"]=listeners,["rules"]=ArrayOf(["MATCH,REJECT"]),["log-level"]="error",["ipv6"]=true};
        using var proc=await Start(exe,work,doc);
        try
        {
            await Task.Delay(750,ct);Ensure(!proc.HasExited,"短时测速内核未启动，保留原有线路。");
            var losses=ports.ToDictionary(x=>x.Name,x=>Udp(x.Udp,ct));
            foreach(var p in ports)
            {
                ct.ThrowIfCancellationRequested();
                var speed=await Download(p.Tcp,ct);
                output[p.Name]=new(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),speed,await losses[p.Name],plan.Fingerprints[p.Name]);
            }
        }finally{Stop(proc);}
    }
    static async Task<double> Download(int port,CancellationToken ct)
    {
        try{
            using var handler=new SocketsHttpHandler{UseProxy=false,AllowAutoRedirect=false,ConnectCallback=async (_,token)=>{
                var s=new Socket(SocketType.Stream,ProtocolType.Tcp);
                try{await s.ConnectAsync(IPAddress.Loopback,port,token);return new NetworkStream(s,true);}catch{s.Dispose();throw;}
            }};
            using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=1048576};
            var sw=Stopwatch.StartNew();var data=await client.GetByteArrayAsync($"https://{Host}/__down?bytes=1048576",ct);
            return data.Length==1048576?Math.Round(8.388608/sw.Elapsed.TotalSeconds,2):0;
        }catch{return 0;}
    }
    static async Task<double?> Udp(int port,CancellationToken ct)
    {
        using var s=new UdpClient(AddressFamily.InterNetwork);
        var sent=new HashSet<ushort>();var received=0;
        try{
            s.Connect(IPAddress.Loopback,port);var q=Convert.FromHexString("0000010000010000000000000573706565640A636C6F7564666C61726503636F6D0000010001");
            for(int i=0;i<10;i++){
                RandomNumberGenerator.Fill(q.AsSpan(0,2));sent.Add(BitConverter.ToUInt16(q));await s.SendAsync(q,ct);await Task.Delay(120,ct);
            }
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(2000);
            while(sent.Count>0){
                var b=(await s.ReceiveAsync(timeout.Token)).Buffer;
                if(b.Length>=q.Length&&(b[2]&128)!=0&&b.AsSpan(12).StartsWith(q.AsSpan(12))&&sent.Remove(BitConverter.ToUInt16(b)))received++;
            }
        }catch{}
        return received>0?1-received/10d:null;
    }
}
