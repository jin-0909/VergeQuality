using System.Net;
using System.Net.Sockets;
namespace VergeQuality4;

internal static class Chat
{
    public static readonly string[] Domains=["chatgpt.com","openai.com","oaistatic.com","oaiusercontent.com"];
    public static bool Host(string host){
        var h=host.TrimEnd('.').ToLowerInvariant();
        return Domains.Any(d=>h==d||h.EndsWith("."+d,StringComparison.Ordinal));
    }
    public static bool InUse(JsonObject connections,string region){
        Owners? owners=null;
        bool Relevant(string host){
            var h=host.TrimEnd('.');
            return Host(h)||h.Equals("opencode.ai",StringComparison.OrdinalIgnoreCase)||h.EndsWith(".opencode.ai",StringComparison.OrdinalIgnoreCase);
        }
        foreach(var c in connections.List("connections")){
            if(!c.Strings("chains").Contains(region)||c?["metadata"] is not JsonObject m)continue;
            if(Relevant(m.Text("host"))||Relevant(m.Text("sniffHost")))return true;
            var exe=m.Text("process");if(exe=="")exe=Path.GetFileName(m.Text("processPath"));
            if(exe==""&&m.Num("sourcePort")>0)exe=(owners??=new Owners()).Find(m);
            if(exe.ToLowerInvariant() is "opencode.exe" or "opencode-cli.exe" or "opencode-desktop.exe")return true;
        }
        return false;
    }

    // Separate, temporary core. No system proxy change, cookies, redirects or user credentials.
    public static async Task<int> Check(string exe,JsonObject cfg,Plan plan,string node,CancellationToken ct,string path="/robots.txt")=>
        (await Measure(exe,cfg,plan,node,ct,path)).Status;
    public static async Task<ChatResult> Measure(string exe,JsonObject cfg,Plan plan,string node,CancellationToken ct,string? path=null,Platform? platform=null){
        var failed=new ChatResult(node,0,0);
        string host=platform?.Host??"chatgpt.com";
        if(platform!=null&&platform.Name!="ChatGPT")path=platform.Path;
        if(!plan.Nodes.ContainsKey(node))return failed;
        var dir=Directory.CreateTempSubdirectory("vq-chat-").FullName;
        try{
            int port=Speed.Free(false);
            var proxy=plan.Nodes[node].DeepClone();proxy["name"]="sample";
            var dns=new JsonObject();
            foreach(string k in new[]{"enable","nameserver","proxy-server-nameserver","ipv6"})
                if(cfg["dns"]?[k] is JsonNode value)dns[k]=value.DeepClone();
            var listener=new JsonObject{["name"]="check",["type"]="tunnel",["listen"]="127.0.0.1",["port"]=port.ToString(),
                ["network"]=ArrayOf(["tcp"]),["target"]=host+":443",["proxy"]="sample"};
            var doc=new JsonObject{["proxies"]=new JsonArray(proxy),["dns"]=dns,["listeners"]=new JsonArray(listener),
                ["rules"]=ArrayOf(["MATCH,REJECT"]),["log-level"]="error",["ipv6"]=true};
            using var process=await Speed.Start(exe,dir,doc);
            try{
                await Task.Delay(750,ct);if(process.HasExited)return failed;
                using var handler=new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,
                    ConnectCallback=async (_,token)=>{
                        var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                        try{await s.ConnectAsync(IPAddress.Loopback,port,token);return new NetworkStream(s,true);}
                        catch{s.Dispose();throw;}
                    }};
                using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(6)};
                var watch=Stopwatch.StartNew();
                foreach(string url in path==null?new[]{"/robots.txt","/"}:new[]{path}){
                    using var response=await client.GetAsync("https://"+host+url,HttpCompletionOption.ResponseHeadersRead,ct);
                    if((int)response.StatusCode!=200)return new(node,(int)response.StatusCode,(int)watch.ElapsedMilliseconds);
                }
                return new(node,200,(int)watch.ElapsedMilliseconds);
            }finally{Speed.Stop(process);}
        }catch(Exception) when(!ct.IsCancellationRequested){return failed;}
        finally{try{Directory.Delete(dir,true);}catch(IOException){}}
    }
}
