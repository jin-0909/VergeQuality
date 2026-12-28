using System.Net;
using System.Net.Sockets;
namespace VergeQuality4;

internal static class Chat
{
    public static bool Host(string host){
        var h=host.TrimEnd('.').ToLowerInvariant();
        return new[]{"chatgpt.com","openai.com","oaistatic.com","oaiusercontent.com"}.Any(d=>h==d||h.EndsWith("."+d,StringComparison.Ordinal));
    }
    public static bool InUse(JsonObject connections,string region)=>connections.List("connections").Any(c=>
        Host(c?["metadata"].Text("host")??"")&&c.Strings("chains").Contains(region));

    // Separate, temporary core. No system proxy change, cookies, redirects or user credentials.
    public static async Task<int> Check(string exe,JsonObject cfg,Plan plan,string node,CancellationToken ct,string path="/robots.txt"){
        if(!plan.Nodes.ContainsKey(node))return 0;
        var dir=Directory.CreateTempSubdirectory("vq-chat-").FullName;
        try{
            int port=Speed.Free(false);
            var proxy=plan.Nodes[node].DeepClone();proxy["name"]="sample";
            var dns=new JsonObject();
            foreach(string k in new[]{"enable","nameserver","proxy-server-nameserver","ipv6"})
                if(cfg["dns"]?[k] is JsonNode value)dns[k]=value.DeepClone();
            var listener=new JsonObject{["name"]="check",["type"]="tunnel",["listen"]="127.0.0.1",["port"]=port.ToString(),
                ["network"]=ArrayOf(["tcp"]),["target"]="chatgpt.com:443",["proxy"]="sample"};
            var doc=new JsonObject{["proxies"]=new JsonArray(proxy),["dns"]=dns,["listeners"]=new JsonArray(listener),
                ["rules"]=ArrayOf(["MATCH,REJECT"]),["log-level"]="error",["ipv6"]=true};
            using var process=await Speed.Start(exe,dir,doc);
            try{
                await Task.Delay(750,ct);if(process.HasExited)return 0;
                using var handler=new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,
                    ConnectCallback=async (_,token)=>{
                        var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                        try{await s.ConnectAsync(IPAddress.Loopback,port,token);return new NetworkStream(s,true);}
                        catch{s.Dispose();throw;}
                    }};
                using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(6)};
                using var response=await client.GetAsync("https://chatgpt.com"+path,HttpCompletionOption.ResponseHeadersRead,ct);
                return (int)response.StatusCode;
            }finally{Speed.Stop(process);}
        }catch(Exception) when(!ct.IsCancellationRequested){return 0;}
        finally{try{Directory.Delete(dir,true);}catch(IOException){}}
    }
}
