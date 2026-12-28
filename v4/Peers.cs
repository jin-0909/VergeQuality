using System.Net;
namespace VergeQuality4;

internal sealed record PeerInfo(string Mac,string[] Addresses);
internal sealed record PeerPolicy(string Alias="",string Mode="default",string Value=""){
    internal string Target(Plan plan,string main)=>Mode switch{
        "main"=>main,"direct"=>"DIRECT",
        "region" when Value.StartsWith(Prefix,StringComparison.Ordinal)&&IsArea(Value)&&plan.Members.ContainsKey(Value)=>Value,
        "node"=>plan.Nodes.Keys.FirstOrDefault(n=>plan.Inventory[n].Id==Value)??"",
        _=>""
    };
}
internal sealed record Peer(string Id,string Address,string Source="",int Hits=0,long Since=0);
internal sealed record PeerSnapshot(Peer[] Items,string Network="",string Gateway="",int Port=0,string Warning=""){
    internal static readonly PeerSnapshot Empty=new([]);
}
internal static class Peers
{
    internal static bool Private(string ip)=>IPAddress.TryParse(ip,out var a)&&a.ToString()==ip&&
        a.GetAddressBytes() is [10,_,_,_] or [172,>=16 and <=31,_,_] or [192,168,_,_];
    internal static bool SameNetwork(string ip,string gateway,int bits)=>
        bits is >=0 and <=32&&new System.Net.IPNetwork(IPAddress.Parse(gateway),bits).Contains(IPAddress.Parse(ip));
    internal static PeerSnapshot Read(string salt,string network,string gateway,int bits,int port,
        PeerInfo[] clients,JsonObject connections,PeerSnapshot previous,Func<string,bool> overlaps,long sampledAt){
        Ensure(salt.Length>=32&&Private(gateway)&&bits is >=8 and <=30,"无法核对热点网段。");
        var result=new List<Peer>();
        var seen=new HashSet<string>();
        var flow=connections.List("connections");
        foreach(var c in clients){
            string mac=c.Mac.Replace(":","").Replace("-","").ToUpperInvariant();
            if(!Regex.IsMatch(mac,"^[0-9A-F]{12}$")||mac=="000000000000"||(Convert.ToByte(mac[..2],16)&1)!=0)continue;
            string id=Hash(salt+":"+mac);
            if(!seen.Add(id)){result.RemoveAll(r=>r.Id==id);continue;}
            var address=c.Addresses.Length==1?c.Addresses[0]:"";
            if(!Private(address)||address==gateway||!SameNetwork(address,gateway,bits)||overlaps(address)||
                !HostAddress(address,bits)||
                clients.Count(x=>x.Addresses.Contains(address))!=1){
                result.Add(new(id,""));continue;
            }
            var prior=previous.Network==network&&previous.Gateway==gateway&&previous.Port==port?
                previous.Items.SingleOrDefault(p=>p.Id==id&&p.Address==address):null;
            long since=prior?.Since??sampledAt;
            var matches=flow.Where(f=>f?["metadata"].Text("sourceIP")==address&&
                DateTimeOffset.TryParse(f.Text("start"),out var start)&&start.ToUnixTimeMilliseconds()>=since).ToArray();
            // A NATed flow from the host's TUN address never proves device identity.
            var source=matches.Any(f=>f?["metadata"].Text("type").Equals("Tun",StringComparison.OrdinalIgnoreCase)==true)?"TUN":
                port>0&&matches.Any(f=>f?["metadata"].Num("inboundPort")==port&&
                    f?["metadata"].Text("type").ToUpperInvariant() is "HTTP" or "HTTPS" or "SOCKS5")?"代理":"";
            if(source=="")source=prior?.Source??"";
            result.Add(new(id,address,source,matches.Count(f=>f.Strings("chains").Any(PeerRule.Managed)),since));
        }
        return new(result.OrderBy(p=>p.Id).ToArray(),network,gateway,port,
            result.Count<clients.Length?"部分设备没有唯一标识，已跳过。":"");
    }
    static bool HostAddress(string ip,int prefix){
        uint mask=uint.MaxValue>>prefix;
        uint host=System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(IPAddress.Parse(ip).GetAddressBytes())&mask;
        return host!=0&&host!=mask;
    }
}

// Only the in-memory config receives these rules. PASS returns control to the
// subscription immediately on disconnect, without having to restart the TUN.
internal sealed record PeerRule(string Id,string Address,string Target,string Group)
{
    const string Start="VQ4 · 热点 #";
    internal static bool Managed(string name)=>name.StartsWith(Start,StringComparison.Ordinal)&&
        Regex.IsMatch(name[Start.Length..],@"\A[0-9a-f]{20}\z");
    internal static string Tag(string salt)=>Start+Hash("devices:"+salt)[..8];
    internal static PeerRule[] Build(Options settings,PeerSnapshot snapshot,Plan plan,string main){
        if(!settings.DeviceRouting||settings.Paused||settings.Disabled)return [];
        var result=new List<PeerRule>();
        foreach(var peer in snapshot.Items){
            if(peer.Source==""||!Peers.Private(peer.Address)||!settings.Devices.TryGetValue(peer.Id,out var policy))continue;
            var target=policy.Target(plan,main);
            if(target=="")continue;
            var group=Tag(settings.DeviceSalt)+Hash(snapshot.Network+"\n"+peer.Id+"\n"+peer.Address+"\n"+target)[..12];
            result.Add(new(peer.Id,peer.Address,target,group));
        }
        return result.ToArray();
    }
    internal string Rule=>"SRC-IP-CIDR,"+Address+"/32,"+Group;
    internal bool Matches(JsonObject live){
        var rules=RouteMap.ReadRules(live).Where(r=>r.Target==Group).ToArray();
        if(rules.Length!=1)return false;
        var rule=rules[0];
        return rule.Type=="SRCIPCIDR"&&rule.Value==Address+"/32"||
            rule.Type=="AND"&&rule.Value.StartsWith("((SrcIPCIDR,"+Address+"/32) && (NOT,",StringComparison.OrdinalIgnoreCase);
    }
    internal JsonObject Selector(Plan plan){
        var group=new JsonObject{["name"]=Group,["type"]="select",["proxies"]=ArrayOf(["PASS",Target])};
        if(plan.ProviderOf.TryGetValue(Target,out string? provider)){
            group["proxies"]=ArrayOf(["PASS"]);group["use"]=ArrayOf([provider]);
            group["filter"]=Plan.Pattern(["PASS",Target]);
        }
        return group;
    }
    internal bool Valid(JsonObject groups)=>groups[Group].Text("type")=="Selector"&&
        groups[Group].Strings("all").SequenceEqual(["PASS",Target]);
    internal static async Task Release(Api api,JsonObject groups,PeerRule[] keep,string salt,ISet<string>? only=null){
        if(salt=="")return;
        string tag=Tag(salt);
        foreach(var (name,g) in groups){
            if(!name.StartsWith(tag,StringComparison.Ordinal)||!Managed(name)||only!=null&&!only.Contains(name)||
                keep.Any(x=>x.Group==name&&x.Valid(groups))||g.Text("type")!="Selector"||
                g.Strings("all") is not ["PASS",var target]||g.Text("now")!=target)continue;
            await api.Choose(name,"PASS");
            Ensure((await api.Group(name)).Text("now")=="PASS","未能撤销热点设备线路，请在 Clash 重新应用订阅。");
        }
    }
}
