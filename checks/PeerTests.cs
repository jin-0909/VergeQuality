using VergeQuality4;
using static VergeQuality4.Data;

internal static class PeerTests
{
    internal static void Verify(){
        const string phone="192.168.137.31",gateway="192.168.137.1",salt="1234567890abcdef1234567890abcdef";
        PeerInfo a=new("02-11-22-33-44-55",[phone]),b=new("02:11:22:33:44:66",["192.168.137.32"]);
        PeerSnapshot Read(PeerInfo[] clients,string ip,PeerSnapshot? old=null,string type="Tun",int port=0,bool overlap=false,long at=1000){
            var data=new JsonObject{["connections"]=new JsonArray(new JsonObject{
                ["start"]="1970-01-01T00:00:02.000Z",
                ["metadata"]=new JsonObject{["sourceIP"]=ip,["type"]=type,["inboundPort"]="7899"}})};
            return Peers.Read(salt,"net",gateway,24,port,clients,data,old??PeerSnapshot.Empty,_=>overlap,at);
        }
        var sample=Read([a,b],phone);
        var matched=sample.Items.Single(x=>x.Source=="TUN");
        Ensure(matched.Address==phone&&sample.Items.Length==2,"source matching");
        Ensure(Read([a],"198.18.0.1").Items.Single().Source=="","NAT address accepted");
        Ensure(Read([a],"",sample).Items.Single().Source=="TUN","idle peer");
        Ensure(Read([b with{Addresses=[phone]}],"",sample).Items.Single().Source=="","reused IP");
        Ensure(Read([b with{Addresses=[phone]}],phone,sample,at:3000).Items.Single().Source=="","old flow on reused IP");
        Ensure(Read([a,b with{Addresses=[phone]}],phone).Items.All(x=>x.Address==""),"duplicate ip");
        Ensure(Read([a,a],phone).Items.Length==0,"duplicate mac");
        Ensure(Read([a],phone,overlap:true).Items.Single().Address=="","overlapping networks");
        foreach(var ip in new[]{gateway,"127.0.0.1","192.168.138.1","0.0.0.0","10.0.0.1","::1","192.168.137.0","192.168.137.255"})
            Ensure(Read([a with{Addresses=[ip]}],ip).Items.Single().Address=="","invalid address");
        Ensure(Read([a],phone,type:"HTTPS",port:7899).Items.Single().Source=="代理"&&
            Read([a],phone,type:"HTTPS",port:1234).Items.Single().Source=="","proxy match");
        var opts=new Options{DeviceRouting=true,Devices={[matched.Id]=new("示例","main")}};
        var plan=new Plan();
        Ensure(PeerRule.Build(opts,sample,plan,"出口").Single().Target=="出口","main");
        opts.Devices[matched.Id]=new("示例","node","missing");
        Ensure(PeerRule.Build(opts,sample,plan,"出口").Length==0,"missing node");
        opts.Devices[matched.Id]=new("示例","direct");
        Ensure(PeerRule.Build(opts,sample,plan,"出口").Single().Rule.StartsWith("SRC-IP-CIDR,"+phone+"/32,"),"exact host");
        opts.DeviceRouting=false;
        Ensure(PeerRule.Build(opts,sample,plan,"出口").Length==0,"disabled");
        var json=JsonSerializer.Serialize(opts);
        Ensure(!json.Contains(a.Mac)&&!json.Contains(phone),"raw identity stored");
        Console.WriteLine("4.4.1 PASS: two clients, NAT, overlap, reassignment, ambiguity, existing proxy, unavailable target, privacy");
    }
}
