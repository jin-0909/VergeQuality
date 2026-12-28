global using System.Text.Json.Nodes;
global using System.Text.Json;
global using System.Diagnostics;
global using System.Text.RegularExpressions;
global using System.Text;
global using static VergeQuality4.Data;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Net;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Core;

namespace VergeQuality4;
internal sealed class Notice(string message,int status=0) : Exception(message)
{
    public int Status {get;}=status;
}
internal static class Data
{
    public const string Menu="按国家/地区选择", Prefix="地区 · ", Sign="// VergeQuality 4 | 自动生成，请勿手改。";
    public const string All=Prefix+"全部节点 · 综合", Fast=Prefix+"全部节点 · 低延迟", Manual=Prefix+"全部节点 · 手动";
    public static bool IsArea(string key)=>key!=All&&key!=Fast&&key!=Manual;
    public static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string DefaultRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"io.github.clash-verge-rev.clash-verge-rev");
    public static string Home=Path.Combine(Local,"VergeQuality4");
    public static string FileAt(string name)=>Path.Combine(Home,name);
    public static string Hash(byte[] bytes)=>Convert.ToHexStringLower(SHA256.HashData(bytes));
    public static string Hash(string text)=>Hash(Encoding.UTF8.GetBytes(text));
    // The core parses the JSON payload as YAML; escaped UTF-16 surrogate pairs are invalid YAML.
    public static string Payload(JsonNode node)=>Regex.Replace(node.ToJsonString(),@"(?<!\\)((?:\\\\)*)\\u([dD][89aAbB][\da-fA-F]{2})\\u([dD][c-fC-F][\da-fA-F]{2})",
        m=>m.Groups[1].Value+(char)Convert.ToInt32(m.Groups[2].Value,16)+(char)Convert.ToInt32(m.Groups[3].Value,16));
    public static void Ensure(bool ok,string reason){if(!ok) throw new Notice(reason);}
    public static string Text(this JsonNode? n,string key)=>n is JsonObject o?o[key]?.ToString()??"":"";
    public static bool Flag(this JsonNode? n,string key)=>bool.TryParse(n.Text(key),out var b)&&b;
    public static int Num(this JsonNode? n,string key)=>int.TryParse(n.Text(key),out var b)?b:0;
    public static JsonArray List(this JsonNode? n,string key)=>n is JsonObject o&&o[key] is JsonArray a?a:new();
    public static string[] Strings(this JsonNode? n,string key)=>n.List(key).Select(x=>x!.ToString()).ToArray();
    public static JsonArray ArrayOf(IEnumerable<string> names)=>new(names.Select(x=>(JsonNode)JsonValue.Create(x)!).ToArray());
    public static T Load<T>(string name) where T:new()=>File.Exists(FileAt(name))?JsonSerializer.Deserialize<T>(File.ReadAllBytes(FileAt(name)))??new():new();
    public static void Write(string path,byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+".vq4.tmp";
        try { File.WriteAllBytes(tmp,bytes); File.Move(tmp,path,true); }
        finally { File.Delete(tmp); }
    }
    public static void Save<T>(string name,T value)=>Write(FileAt(name),JsonSerializer.SerializeToUtf8Bytes(value));
    public static JsonObject Yaml(string path)
    {
        using var r=File.OpenText(path);
        var stream=new YamlStream();stream.Load(r);int budget=300000;
        JsonNode? ConvertNode(YamlNode node,int level)
        {
            if(level>45||--budget<0)throw new InvalidDataException();
            if(node is YamlSequenceNode seq) return new JsonArray(seq.Children.Select(child=>ConvertNode(child,level+1)).ToArray());
            if(node is YamlMappingNode map)
            {
                var o=new JsonObject();
                foreach(var pair in map.Children)
                {
                    var k=((YamlScalarNode)pair.Key).Value!;
                    var v=ConvertNode(pair.Value,level+1);
                    if(k=="<<" && v is JsonObject merged){foreach(var p in merged)o.TryAdd(p.Key,p.Value?.DeepClone());}
                    else o[k]=v;
                }
                return o;
            }
            var scalar=(YamlScalarNode)node;string? s=scalar.Value;
            if(scalar.Style==ScalarStyle.Plain && !scalar.Tag.ToString().EndsWith(":str"))
            {
                if(s is null or "" or "null" or "~")return null;
                if(bool.TryParse(s,out var b))return b;
                if(long.TryParse(s,out var i)&&i.ToString()==s)return i;
                if(s.Contains('.') && double.TryParse(s,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var f)&&double.IsFinite(f))return f;
            }
            return s;
        }
        return ConvertNode(stream.Documents[0].RootNode,0)!.AsObject();
    }
}

internal sealed class Api : IDisposable
{
    readonly HttpClient client;
    public readonly string Name;
    public Api(JsonObject cfg)
    {
        var path=cfg.Text("external-controller-pipe");
        Ensure(path.StartsWith(@"\\.\pipe\verge-mihomo-")&&Regex.IsMatch(path[9..],@"^[\w.-]+$"),"未找到兼容的 Clash 本地控制管道。");
        var side=path[9..]; var production=side.Replace("sidecar-release","production");
        Name=production!=side&&PipeExists(production)?production:side;
        client=new HttpClient(new SocketsHttpHandler{
            UseProxy=false,AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(2),
            ConnectCallback=async (_,token)=>{
                var pipe=new NamedPipeClientStream(".",Name,PipeDirection.InOut,PipeOptions.Asynchronous,
                    System.Security.Principal.TokenImpersonationLevel.Identification);
                try{await pipe.ConnectAsync(1500,token);return pipe;}catch{pipe.Dispose();throw;}
            }
        }){BaseAddress=new Uri("http://localhost"),Timeout=TimeSpan.FromSeconds(12)};
    }
    static bool PipeExists(string name)
    {
        try{return Directory.GetFiles(@"\\.\pipe\").Any(p=>p.EndsWith(@"\"+name,StringComparison.OrdinalIgnoreCase));}catch{return false;}
    }
    public async Task<JsonObject> Call(string uri,string method="GET",object? data=null)
    {
        using var req=new HttpRequestMessage(new HttpMethod(method),uri);
        req.Headers.ConnectionClose=true;
        if(data!=null)req.Content=new StringContent(JsonSerializer.Serialize(data),Encoding.UTF8,"application/json");
        using var resp=await client.SendAsync(req);
        if(!resp.IsSuccessStatusCode)throw new Notice($"内核未接受操作（{(int)resp.StatusCode}），请检查 Clash 状态。",(int)resp.StatusCode);
        var bytes=await resp.Content.ReadAsByteArrayAsync();
        return bytes.Length==0?new():JsonNode.Parse(bytes)!.AsObject();
    }
    public async Task<JsonObject> Groups()=> (await Call("/proxies"))["proxies"]!.AsObject();
    public Task<JsonObject> Group(string name)=>Call("/proxies/"+Uri.EscapeDataString(name));
    public async Task<bool> CheckNode(Plan plan,string name,string testUrl=Plan.TestUrl)
    {
        if(!plan.ProviderOf.TryGetValue(name,out var id))return false;
        var url=$"/providers/proxies/{id}/{Uri.EscapeDataString(name)}/healthcheck?timeout=3500&expected=204&url="+Uri.EscapeDataString(testUrl);
        try{return (await Call(url)).Num("delay")>0;}
        catch(Notice e) when(e.Status is 503 or 504){return false;}
    }
    public async Task<JsonObject> Providers()=> (await Call("/providers/proxies"))["providers"]!.AsObject();
    public Task Choose(string group,string? name)=>Call("/proxies/"+Uri.EscapeDataString(group),name==null?"DELETE":"PUT",name==null?null:new{name});
    public Task Apply(JsonObject cfg)=>Call("/configs","PUT",new{payload=Payload(cfg)});
    public void Dispose()=>client.Dispose();
}

internal sealed class Plan
{
    public const string TestUrl="https://www.gstatic.com/generate_204";
    public static readonly string[][] Regions=JsonSerializer.Deserialize<string[][]>(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"regions.json")))!;
    static readonly Dictionary<string,string> flags=Regions.ToDictionary(r=>r[1],r=>r[0]=="TW"?"CN":r[0]);
    public static string FlagCode(string area)=>flags.GetValueOrDefault(area,"");
    static readonly Dictionary<string,string> Aliases=new(StringComparer.OrdinalIgnoreCase);
    static readonly Regex Names;
    static Plan()
    {
        foreach(var row in Regions)
        {
            foreach(var term in string.Join("|",row).Split('|',StringSplitOptions.RemoveEmptyEntries))Aliases[term]=row[1];
            Aliases[string.Concat(row[0].Select(c=>char.ConvertFromUtf32(c+127397)))]=row[1];
        }
        foreach(var a in new[]{"香港:hongkong:hong kong:hong-kong:港区","美国:美区:san jose:new york:圣何塞:聖荷西","日本:日区:横滨:大阪:tokyo","台湾:新北"})
            foreach(var t in a.Split(':').Skip(1))Aliases[t]=a.Split(':')[0];
        Names=new Regex(string.Join("|",Aliases.Keys.OrderByDescending(k=>k.Length).Select(t=>t.All(char.IsAscii)?@"(?<![a-z])"+Regex.Escape(t)+"(?![a-z])":Regex.Escape(t))),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    }
    public static string Region(string s)
    {
        var found=Names.Matches(s.Replace("[SG.GS]","",StringComparison.OrdinalIgnoreCase)).Reverse().Select(x=>x.Value)
            .Where(x=>!new[]{"in","no","it","is","to","by","as","do","at","me","so","my","am","be"}.Contains(x));
        // Service labels (AI, Ai视频) are not evidence of a country.
        var t=found.FirstOrDefault(x=>char.IsSurrogate(x[0]))
            ??found.FirstOrDefault(x=>x.Length>2||!x.All(char.IsAscii))
            ??found.FirstOrDefault(x=>!x.Equals("AI",StringComparison.OrdinalIgnoreCase));
        return t==null?"其他":Aliases[t];
    }
    public readonly Dictionary<string,JsonObject> Nodes=new();
    public readonly Dictionary<string,string> Fingerprints=new();
    public readonly Dictionary<string,string> ProviderOf=new(),SourceOf=new(),AreaOf=new();
    public readonly Dictionary<string,Subscription> Feeds=new();
    public readonly Dictionary<string,LineInfo> Inventory=new();
    public bool Quarantined=>Feeds.Values.Any(f=>!f.Policy.Off&&f.Issue!="");
    public bool Backup(string n)=>Inventory.TryGetValue(n,out var info)&&Feeds[info.Source].Policy.Reserve;
    public bool CanProbe(string n)=>!Inventory.TryGetValue(n,out var info)||Feeds[info.Source].AcceptRate(info.Rate,true);
    public int AreaCount=>Members.Keys.Count(IsArea);
    public readonly Dictionary<string,string[]> Members=new();
    public readonly Dictionary<string,int> Sources=new();
    public readonly List<string> Skipped=new();
    public readonly JsonObject Providers=new(),Inline=new();
    public readonly JsonArray Additions=new();
    public readonly Routing Routes=new();
    internal readonly Dictionary<string,string> Follow=new();
    public string Active="",Script="";
    public bool Valid;
    internal PeerRule[] Devices=[];
    internal static string Pattern(IEnumerable<string> names)=>"^(?:"+string.Join('|',names.Select(n=>Regex.Replace(n,@"[\\.^$*+?{}\[\]()|]",m=>"\\"+m.Value)))+")$";
    public Plan(){}
    public Plan(string root,Options? settings=null)
    {
        settings??=new();
        var index=Yaml(Path.Combine(root,"profiles.yaml"));Active=index.Text("current");
        if(settings.Follow.TryGetValue(Active,out var saved))foreach(var pair in saved)Follow.Add(pair.Key,pair.Value);
        Ensure(index.List("items").Any(i=>i.Text("uid")=="Script"&&i.Text("file")=="Script.js"&&i.Text("type")=="script"),"请先在 Clash Verge 初始化全局脚本。");
        var buckets=new Dictionary<string,List<string>>();
        var labels=new HashSet<string>();
        foreach(var item in index.List("items").OfType<JsonObject>().Where(i=>i.Text("type")=="remote"))
        {
            var uid=item.Text("uid");var tail=uid[^Math.Min(6,uid.Length)..];var file=item.Text("file");
            var label=Regex.Replace(item.Text("name").Trim(' ','"','\'','\\'),@"\.ya?ml$","",RegexOptions.IgnoreCase);
            label=Regex.Replace(label,@"[\x00-\x1f\[\]`]","").Trim();
            if(label.Length==0||Regex.IsMatch(label,@"[:/@?&=]|[A-Za-z\d_-]{25,}"))label="订阅-"+tail;
            if(label.Length>30)label=label[..30];
            if(labels.Contains(label))label+="-"+tail;
            while(!labels.Add(label))label+="+";
            var feed=new Subscription(item,label,settings);
            Ensure(uid!=""&&Feeds.TryAdd(uid,feed),"订阅标识缺失或重复，未同步。");
            feed.Previous=settings.Counts.GetValueOrDefault(uid);
            Valid|=Active==uid;
            var path=Path.Combine(root,"profiles",file);
            if(!Regex.IsMatch(file,@"^[\w-]+\.ya?ml$",RegexOptions.IgnoreCase)||!File.Exists(path)||new FileInfo(path).LinkTarget!=null){feed.Issue="订阅文件不可用";Skipped.Add(label);continue;}
            JsonArray proxies;
            try {proxies=Yaml(path).List("proxies");}catch{feed.Issue="订阅解析失败";Skipped.Add(label);continue;}
            feed.Inspect(proxies);
            var payload=new JsonArray();var names=new List<string>();var prefix="["+label+"] ";
            var usable=new Dictionary<string,JsonObject>();
            foreach(var node in proxies.OfType<JsonObject>())
            {
                string n=node.Text("name"), display=prefix+n;
                if(string.IsNullOrWhiteSpace(n)||Nodes.ContainsKey(display)||node.Text("type")==""||node.Text("server")==""||node.Text("dialer-proxy")!=""||
                    Regex.IsMatch(n,@"[\x00-\x1f`]|剩余流量|剩餘流量|流量重置|距离下次重置|距離下次重置|套餐到期|订阅已过期|訂閱已過期|续费|續費|防失联|在线客服|售前/售后|大规模通报|到期时间|到期時間|流量用尽|订阅到期|官网地址|更新订阅|剩余天数|expire[sd]?[: ]|traffic left|://",RegexOptions.IgnoreCase)) continue;
                usable.TryAdd(n,node);
            }
            feed.Count=usable.Count;
            if(feed.Count==0)feed.Issue="没有有效节点";
            else if(feed.Previous>=4&&feed.Count*2<feed.Previous)feed.Issue=$"节点骤减 {feed.Previous} → {feed.Count}";
            foreach(var (n,node) in usable){
                var display=prefix+n;var id=Hash(uid+"\n"+n);
                var policy=settings.Lines.GetValueOrDefault(id)??new NodePolicy();
                var rate=policy.Rate>=0?policy.Rate:Subscription.Rate(n);
                string area=policy.Area!=""&&(policy.Area=="其他"||Regions.Any(row=>row[1]==policy.Area))?policy.Area:Region(n);
                string reason=feed.Policy.Off?"订阅已停用":feed.Issue!=""?feed.Issue:feed.Hold!=""?feed.Hold:
                    policy.Block?"已屏蔽":!feed.AcceptRate(rate,false)?"倍率限制":"";
                Inventory[display]=new(display,id,uid,area,rate,policy,reason);
                if(reason!="")continue;
                Nodes.Add(display,node);Fingerprints.Add(display,Hash(uid+node.ToJsonString()));
                names.Add(n);payload.Add(node.DeepClone());
                SourceOf[display]=label;AreaOf[display]=area;
                if(!buckets.ContainsKey(area))buckets[area]=new();buckets[area].Add(display);
            }
            if(names.Count==0){Skipped.Add(label);continue;}
            feed.Included=names.Count;Sources.Add(label,names.Count);
            var key="VQ4-"+Hash(uid+label+payload.ToJsonString())[..16];
            foreach(var name in names)ProviderOf[prefix+name]=key;
            var provider=new JsonObject{["override"]=new JsonObject{["additional-prefix"]=prefix},["health-check"]=new JsonObject{
                ["enable"]=true,["url"]=TestUrl,["interval"]=300,["lazy"]=false,["expected-status"]=204}};
            var pin=provider.DeepClone().AsObject();pin["type"]="inline";pin["payload"]=payload;Inline[key]=pin;
            provider["type"]="file";provider["path"]="./profiles/"+file;provider["interval"]=300;provider["filter"]=Pattern(names);Providers[key]=provider;
        }
        foreach(var region in Regions.Select(r=>r[1]).Append("其他").Distinct())
            if(buckets.TryGetValue(region,out var list))Members[Prefix+region]=list.ToArray();
        if(Members.Count>0){
            Routes=new(settings,Providers);
            var allNodes=Nodes.Keys.ToArray();
            Members[All]=allNodes;Members[Fast]=allNodes;Members[Manual]=allNodes;
            Additions.Add(new JsonObject{["name"]=Menu,["type"]="select",["proxies"]=ArrayOf(Members.Keys)});
        }
        foreach(var m in Members){
            var group=new JsonObject{["name"]=m.Key,["type"]=m.Key==Manual?"select":"url-test",
                ["use"]=ArrayOf(Providers.Select(p=>p.Key)),["empty-fallback"]="REJECT"};
            if(IsArea(m.Key))group["filter"]=Pattern(m.Value);
            if(m.Key!=Manual){
                group["url"]=TestUrl;group["interval"]=300;group["lazy"]=false;
                group["tolerance"]=0;group["expected-status"]=204;
            }
            Additions.Add(group);
        }
        Script=Sign+"\nconst vq = ["+Providers.ToJsonString()+","+Additions.ToJsonString()+"];\n"+"""
        function main(config){
          const groups=config["proxy-groups"]||[], menu="按国家/地区选择";
          if(!vq[1].length || groups.some(g=>vq[1].some(x=>x.name===g.name))) return config;
          const rule=(config.rules||[]).find(r=>/^\s*(MATCH|FINAL)\s*,/i.test(r));
          const target=rule && rule.split(",")[1].trim();
          const main=groups.find(g=>g.type==="select" && g.name===target)||groups.find(g=>g.type==="select");
          if(!main)return config;
          main.proxies=(main.proxies||[]).concat(menu);
          config["proxy-providers"]=Object.assign({},config["proxy-providers"]||{},vq[0]);
          config["proxy-groups"]=groups.concat(vq[1]);
          return config;
        }
        """;
        if(Routes.Any)Script=Script.Insert(Script.LastIndexOf("  return config;",StringComparison.Ordinal),Routes.Injection());
    }
    public static bool ManagedKey(string k)=>Regex.IsMatch(k,"^VQ[24]-[0-9a-f]{16}$");
    public static string Selector(JsonObject cfg)
    {
        var list=cfg.List("proxy-groups").Where(g=>g.Text("type")=="select"&&g.Text("name")!=Menu&&g.Text("name")!=Manual&&!Routing.Reserved.Contains(g.Text("name"))).ToArray();
        var target=cfg.Strings("rules").FirstOrDefault(r=>Regex.IsMatch(r,@"^\s*(MATCH|FINAL)\s*,",RegexOptions.IgnoreCase))?.Split(',')[1].Trim();
        Ensure(list.Length>0,"订阅缺少 select 主策略组。");
        return (list.FirstOrDefault(g=>g.Text("name")==target)??list.First()).Text("name");
    }
    public JsonObject Merge(JsonObject cfg,JsonObject rt,bool file=false)
    {
        var c=cfg.DeepClone().AsObject();var main=Selector(c);var groups=c.List("proxy-groups");
        var remove=groups.FirstOrDefault(g=>g.Text("name")==Menu).Strings("proxies").Where(n=>n.StartsWith(Prefix)).ToHashSet();
        var pp=c["proxy-providers"] as JsonObject??new();
        Ensure(Devices.Length==0||!groups.Any(g=>PeerRule.Managed(g.Text("name"))),"热点分组重名，请检查订阅。");
        Routes.Merge(c,main,pp,remove.Count>0,Devices);
        foreach(var k in pp.Select(k=>k.Key).Where(ManagedKey).ToList())pp.Remove(k);
        foreach(var g in groups.ToArray())
        {
            var n=g.Text("name");
            if(n==Menu||remove.Contains(n)){groups.Remove(g);continue;}
            if(Routing.Reserved.Contains(n))continue;
            Ensure(!Members.ContainsKey(n),"存在同名地区组，已停止写入。");
            if(g.Text("type")!="select")continue;
            bool follow=Follow.ContainsKey(n)&&RouteMap.Eligible(n,main);
            if(g!["proxies"]!=null||n==main||follow)g["proxies"]=ArrayOf(g.Strings("proxies").Where(x=>x!=Menu).Concat((n==main||follow)&&Members.Count>0?[Menu]:Array.Empty<string>()));
        }
        foreach(var a in Additions)groups.Add(a!.DeepClone());
        foreach(var device in Devices)groups.Add(device.Selector(this));
        foreach(var p in file?Providers:Inline)pp[p.Key]=p.Value!.DeepClone();
        c["proxy-providers"]=pp;c["mode"]=rt.Text("mode");c["log-level"]=rt.Text("log-level");
        if(c["tun"] is JsonObject tun&&rt["tun"]!=null)tun["enable"]=rt["tun"].Flag("enable");
        return c;
    }
    public bool Matches(JsonObject groups,JsonObject providers)=>
        Routes.Matches(groups,Nodes)&&
        groups[Menu].Strings("all").SequenceEqual(Members.Keys)&&providers.Select(p=>p.Key).Where(ManagedKey).ToHashSet().SetEquals(Providers.Select(p=>p.Key))&&
        Members.All(m=>groups[m.Key].Strings("all").ToHashSet().SetEquals(m.Value));
}
