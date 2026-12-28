using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Net.Http;
namespace VergeQuality4;
internal record Sample(long At,double Mbps,double? Loss,string Fingerprint);
internal record Score(string Node,double Delay,double Jitter,double Base,double Points=0,Sample? Test=null)
{
    public double DelayPoints=>30/(1+Delay/150);
    public double Stability=>Base-DelayPoints;
    public double DownloadPoints=>30*Math.Min(1,Math.Log(1+(Test?.Mbps??0))/Math.Log(81));
    public double Loss=>Test?.Loss??.5;
    public double UdpPoints=>15*(1-Loss);
}
internal record ChangeLog(long At,string Region,string From,string To,string Reason,bool Failover=false);
internal sealed class History
{
    public Dictionary<string,Sample> Tests{get;set;}=new();
    public Dictionary<string,long> Rounds{get;set;}=new();
    public Dictionary<string,string> Owned{get;set;}=new();
    public Dictionary<string,string> ServiceOwned{get;set;}=new();
    public string Day{get;set;}="";
    public int Used{get;set;}
    public int ServiceUsed{get;set;}
    public string Month{get;set;}="";
    public long Downloaded{get;set;}
    public List<ChangeLog> Changes{get;set;}=[];
    public Dictionary<string,long> Cooldown{get;set;}=new();
    public long LastSwitch{get;set;}
    public void Log(string region,string from,string to,string reason,bool failover=false){
        Changes.Insert(0,new(Now,region,from,to,reason,failover));
        if(Changes.Count>100)Changes.RemoveRange(100,Changes.Count-100);
        Store();
    }
    public string Region{get;set;}="";
    public string Active{get;set;}="";
    public bool UsingMenu{get;set;}
    public void Store()=>Save("scores.json",this);
    public void Calendar(){
        string today=DateTime.Today.ToString("yyyy-MM-dd");
        if(Day!=today){Day=today;Used=ServiceUsed=0;}
        if(Month!=today[..7]){Month=today[..7];Downloaded=0;}
    }
    public void Clean(Plan plan)
    {
        Calendar();
        foreach(var (n,t) in Cooldown.ToArray())if(t<=Now||!plan.Nodes.ContainsKey(n))Cooldown.Remove(n);
        foreach(var (n,t) in Tests.ToArray())if((plan.Fingerprints.TryGetValue(n,out var fp)&&t.Fingerprint!=fp)||Now-t.At>604800)Tests.Remove(n);
        foreach(var (r,n) in Owned.ToArray())if(!plan.Members.TryGetValue(r,out var members)||!members.Contains(n))Owned.Remove(r);
        foreach(var r in Rounds.Keys.ToArray())if(!plan.Members.ContainsKey(r))Rounds.Remove(r);
    }
    public static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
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
        var s=x with{Test=t};
        return s with{Points=Math.Round(s.Base+s.DownloadPoints+s.UdpPoints,2)};
    }).Where(x=>x.Test!=null).OrderByDescending(x=>x.Points).ToList();
    public static string? Winner(List<Score> list,string current)
    {
        if(list.Count==0)return null;
        var old=list.FirstOrDefault(s=>s.Node==current);
        return old!=null&&old.Loss<.3&&old.Points+4>=list[0].Points?current:list[0].Node;
    }
    public string[] Shortlist(List<Score> live,string current)
    {
        var candidates=live.Where(s=>!Cooldown.ContainsKey(s.Node)).OrderByDescending(s=>s.Base).Select(s=>s.Node).ToArray();
        var top=candidates.OrderBy(n=>n!=current).Take(8);
        return top.Concat(candidates.OrderBy(n=>Tests.GetValueOrDefault(n)?.At??0)).Distinct().Take(10).ToArray();
    }
    public string[] Picks(string[] pool,string current,int limit){
        var ready=pool.Where(n=>Now-(Tests.GetValueOrDefault(n)?.At??0)>=10800)
            .OrderBy(n=>n!=current).ThenBy(n=>Tests.GetValueOrDefault(n)?.At??0).ToArray();
        // Always give an older / unmeasured candidate a slot, even with many sources.
        var rotation=ready.FirstOrDefault(n=>n!=current&&pool.Skip(8).Contains(n));
        var order=ready.Where(n=>n==current).Concat(ready.Where(n=>n==rotation))
            .Concat(ready.DistinctBy(n=>n.Split(']')[0])).Concat(ready);
        return order.Distinct().Take(Math.Clamp(limit-Used,0,4)).ToArray();
    }
    public async Task<string> Probe(Plan plan,string region,string current,string[] pool,int limit,string core,JsonObject cfg,CancellationToken ct,Journal? log=null)
    {
        if(limit==0)return "已关闭下载测速";
        if(Used>=limit){log?.Add(EventKind.测速额度用尽);return "今日共享测速额度已用完";}
        if(pool.Length<2)return "不足两条可测线路";
        long next=Rounds.GetValueOrDefault(region)+10800;
        if(Now<next)return $"下轮最早 {DateTimeOffset.FromUnixTimeSeconds(next).LocalDateTime:MM-dd HH:mm}";
        var picks=Picks(pool,current,limit);
        if(picks.Length==0)return "候选线路均在采样间隔内";
        ct.ThrowIfCancellationRequested();Used+=picks.Length;Rounds[region]=Now;Store();
        try{
            await Speed.Measure(core,cfg,plan,picks,Tests,ct,count=>{Calendar();Downloaded+=count;});
            log?.Add(EventKind.测速);
            if(picks.Any(n=>Tests[n].Mbps<=0))log?.Add(EventKind.下载未完成);
            if(picks.Any(n=>Tests[n].Loss==null))log?.Add(EventKind.UDP无回包);
            return $"本轮采样 {picks.Length} 条";
        }finally{Store();}
    }
}
internal static class Speed
{
    const string Host="speed.cloudflare.com";
    internal static int Free(bool udp)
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
    public static async Task Measure(string exe,JsonObject cfg,Plan plan,string[] names,Dictionary<string,Sample> output,CancellationToken ct,Action<int> count)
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
                var speed=await Download(p.Tcp,ct,count);
                output[p.Name]=new(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),speed,await losses[p.Name],plan.Fingerprints[p.Name]);
            }
        }finally{Stop(proc);}
    }
    static async Task<double> Download(int port,CancellationToken ct,Action<int> count)
    {
        try{
            using var handler=new SocketsHttpHandler{UseProxy=false,AllowAutoRedirect=false,ConnectCallback=async (_,token)=>{
                var s=new Socket(SocketType.Stream,ProtocolType.Tcp);
                try{await s.ConnectAsync(IPAddress.Loopback,port,token);return new NetworkStream(s,true);}catch{s.Dispose();throw;}
            }};
            using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=1048576};
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(8000);
            var sw=Stopwatch.StartNew();
            using var response=await client.GetAsync($"https://{Host}/__down?bytes=1048576",HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            response.EnsureSuccessStatusCode();
            using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
            return await ReadPayload(stream,count,timeout.Token)?Math.Round(8.388608/sw.Elapsed.TotalSeconds,2):0;
        }catch{return 0;}
    }
    internal static async Task<bool> ReadPayload(Stream stream,Action<int> count,CancellationToken token){
        var buffer=new byte[32768];int remaining=1048576;
        while(remaining>0){
            var size=await stream.ReadAsync(buffer.AsMemory(0,Math.Min(buffer.Length,remaining)),token);
            if(size==0)return false;
            remaining-=size;count(size);
        }
        return true;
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
