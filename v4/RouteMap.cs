using System.Globalization;
using System.Net;
namespace VergeQuality4;

internal sealed record RouteRule(int Number,string Type,string Value,string Target,bool Guarded=false);
internal sealed record Prediction(RouteRule? Rule,string[] Chain,bool Uncertain,bool Cycle){
    internal string Path=>string.Join(" → ",Chain);
    internal string Exit=>Cycle?"循环引用":Chain.LastOrDefault()??"待确认";
}
internal sealed record FollowChange(string Profile,string Group,string Previous,bool Enable,string[] Affected,
    string Current,bool Retry,bool HasMenu);

// One read-only snapshot. Domain predictions never resolve DNS or send requests.
internal sealed class RouteMap
{
    internal readonly string Main;
    internal readonly RouteRule[] Rules;
    internal readonly Dictionary<string,string> Now=new();
    internal readonly Dictionary<string,string[]> Choices=new();
    internal readonly Dictionary<string,string> Saved;
    internal readonly string[] Groups;
    internal readonly string Profile;
    internal readonly Dictionary<string,string> Conflicts=new();
    internal readonly bool ProcessBarrier;
    internal static IEnumerable<RouteRule> ReadRules(JsonObject doc){
        int i=0;
        foreach(var r in doc.List("rules")){
            i++;
            if(r?["extra"].Flag("disabled")==true)continue;
            string type=r.Text("type").Replace("-","").ToUpperInvariant(),payload=r.Text("payload"),target=r.Text("proxy");
            bool guarded=type=="AND"&&Routing.Reserved.Contains(target);
            if(guarded){
                var m=Regex.Match(payload,@"^\(\((DomainSuffix|ProcessName),([^()]+)\) && \(NOT,");
                if(m.Success){type=m.Groups[1].Value.ToUpperInvariant();payload=m.Groups[2].Value;}
            }
            yield return new(i,type,payload,target,guarded);
        }
    }
    internal RouteMap(string main,string profile,JsonObject groups,JsonObject doc,Dictionary<string,string>? saved=null){
        Main=main;Profile=profile;Rules=ReadRules(doc).ToArray();Saved=saved==null?new():new(saved);
        ProcessBarrier=Rules.Any(r=>r.Type=="PROCESSNAME"&&Routing.Reserved.Contains(r.Target)&&
            Rules.TakeWhile(x=>x.Number<r.Number).Any(x=>!Routing.Reserved.Contains(x.Target)&&
                x.Target is not ("DIRECT" or "REJECT" or "REJECT-DROP" or "REJECT-TINYGIF")));
        foreach(var (name,g) in groups){
            var now=g.Text("now");
            if(now!="")Now[name]=now;
            if(g.Text("type")=="Selector"&&Eligible(name,main))Choices[name]=g.Strings("all");
        }
        Groups=new[]{main}.Concat(Now.Keys.Where(n=>Eligible(n,main))).Concat(Saved.Keys).Distinct().ToArray();
        foreach(var site in Platform.Catalog.Where(s=>Now.ContainsKey(s.Group))){
            foreach(var host in site.Domains.Prepend(site.Host).Distinct()){
                var result=Lookup(host);
                if(result.Rule?.Target!=site.Group){
                    Conflicts[site.Name]=$"{host} · "+(result.Rule==null?"未找到平台规则":$"第 {result.Rule.Number} 条 → {result.Rule.Target}");
                    break;
                }
            }
        }
    }
    internal static bool Eligible(string n,string main)=>n!=main&&n!=Menu&&n!="GLOBAL"&&!n.StartsWith(Prefix,StringComparison.Ordinal)&&
        !PeerRule.Managed(n)&&!Routing.Reserved.Contains(n)&&n is not ("DIRECT" or "REJECT" or "REJECT-DROP" or "PASS" or "COMPATIBLE");
    internal static string Domain(string text){
        string raw=text.Trim().TrimEnd('.');
        if(raw.Length is 0 or >253||raw.Any(c=>char.IsWhiteSpace(c)||"/\\:@?#".Contains(c)))return "";
        try{
            var host=new IdnMapping{UseStd3AsciiRules=true}.GetAscii(raw).ToLowerInvariant();
            return !IPAddress.TryParse(host,out _)&&Uri.CheckHostName(host)==UriHostNameType.Dns?host:"";
        }catch(ArgumentException){return "";}
    }
    internal Prediction Trace(string start,RouteRule? rule=null,bool uncertain=false){
        var chain=new List<string>();
        while(start!=""){
            if(chain.Contains(start))return new(rule,[..chain,start],true,true);
            chain.Add(start);
            if(!Now.TryGetValue(start,out var next))break;
            start=next;
        }
        return new(rule,chain.ToArray(),uncertain,false);
    }
    static bool? Matches(RouteRule r,string host){
        string p=r.Value.ToLowerInvariant();
        return r.Type switch{
            "DOMAIN"=>host==p,
            "DOMAINSUFFIX"=>host==p||host.EndsWith("."+p,StringComparison.Ordinal),
            "DOMAINKEYWORD"=>host.Contains(p,StringComparison.Ordinal),
            "MATCH" or "FINAL"=>true,
            _=>null
        };
    }
    internal Prediction Lookup(string host){
        bool uncertain=false;
        foreach(var r in Rules){
            if(PeerRule.Managed(r.Target))continue; // domain preview is for the host
            bool? match=Matches(r,host);
            if(match==null){uncertain=true;continue;}
            if(!match.Value)continue;
            if(r.Guarded){
                // An exception sends the request back through all original rules.
                var guards=Rules.Where(g=>g.Number>r.Number&&g.Target is "DIRECT" or "REJECT" or "REJECT-DROP" or "REJECT-TINYGIF").ToArray();
                if(guards.Any(g=>Matches(g,host)==true))continue;
                uncertain|=guards.Any(g=>Matches(g,host)==null);
            }
            return Trace(r.Target,r,uncertain);
        }
        return new(null,[],true,false);
    }
    internal string[] Affected(string group)=>Groups.Where(n=>n!=group&&Trace(n).Chain.Contains(group)).Order().ToArray();
    internal bool Follows(string group)=>Trace(group).Chain.Contains(Menu);
    internal bool Attached(string name)=>Now.GetValueOrDefault(name)==Menu&&HasMenu(name);
    internal bool HasMenu(string name)=>Choices.TryGetValue(name,out var options)&&options.Contains(Menu);
    internal string[] Interrupted=>Saved.Keys.Where(n=>!Attached(n)).ToArray();
    internal int RuleCount(string name)=>Rules.Count(r=>r.Target==name);
    internal string Interruption(string name)=>$"{name} 跟随中断 · {RuleCount(name)} 条规则直接指向此组";
    internal bool Restorable(string name){
        var path=Trace(name);
        return Choices.ContainsKey(name)&&Now.ContainsKey(name)&&Eligible(name,Main)&&
            !path.Cycle&&!Trace(Menu).Chain.Contains(name)&&!Trace(Menu).Cycle&&
            path.Exit is not ("DIRECT" or "REJECT" or "REJECT-DROP" or "REJECT-TINYGIF" or "PASS" or "COMPATIBLE");
    }
    internal bool Changed(JsonObject live)=>Saved.Keys.Any(n=>
        live[n].Text("now")!=Now.GetValueOrDefault(n,"")||
        (live[n].Text("type")=="Selector"&&Eligible(n,Main))!=Choices.ContainsKey(n)||
        Choices.ContainsKey(n)&&HasMenu(n)!=live[n].Strings("all").Contains(Menu));
    internal string Impact(){
        bool moves(Prediction p)=>p.Chain.Any(x=>x==Main||x==Menu);
        var items=Groups.Where(Now.ContainsKey).Select(n=>(Name:n,Moves:moves(Trace(n)))).ToList();
        foreach(var site in Platform.Catalog.Where(s=>Now.ContainsKey(s.Group)||s.Name is "ChatGPT" or "GitHub" or "YouTube")){
            var p=Lookup(site.Host);
            items.Add((site.Name+(p.Uncertain?"*":""),moves(p)));
        }
        int count=Rules.Count(r=>r.Target==Routing.Proxy);
        if(count>0)items.Add(($"{count} 个代理进程",true));
        string List(bool follow)=>string.Join("、",items.Where(x=>x.Moves==follow).Select(x=>x.Name).Distinct());
        var keep=List(false);
        return "预计随主线路切换："+List(true)+(keep==""?"":"\n保持原选择："+keep)+
            (items.Any(x=>x.Name.EndsWith('*'))?"\n* 需实际连接确认":"");
    }
    internal FollowChange Change(string name,bool enable){
        Ensure(Eligible(name,Main),"该组不支持接管。");
        bool saved=Saved.ContainsKey(name);
        if(enable){
            Ensure(Restorable(name)&&(saved?!Attached(name):!Follows(name)),"该组已跟随、不可用、存在循环或需要保留直连与拦截。");
        }else Ensure(saved,"该组未接管。");
        return new(Profile,name,saved?Saved[name]:Now[name],enable,Affected(name),Now.GetValueOrDefault(name,""),saved&&enable,HasMenu(name));
    }
    internal string Summary(Platform site,Plan plan){
        var prediction=Lookup(site.Host);
        var exit=prediction.Exit;
        var area=plan.AreaOf.GetValueOrDefault(exit)??Plan.Region(exit);
        string place=exit switch{"DIRECT"=>"直连","REJECT" or "REJECT-DROP"=>"拦截",_=>area=="其他"?exit:area};
        string source=Conflicts.ContainsKey(site.Name)?"规则冲突":prediction.Chain.Contains(Menu)?"跟随":
            prediction.Rule?.Target==site.Group?"独立":prediction.Rule?.Target??"未知";
        return place+" · "+source+(prediction.Uncertain?" *":"");
    }
}
