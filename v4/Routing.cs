namespace VergeQuality4;

internal sealed record Platform(string Name,string Host,string[] Domains,string Section="AI 服务",string Path="/robots.txt")
{
    internal string Group=>"VQ4 · "+Name;
    internal static readonly Platform[] Catalog=[
        new("ChatGPT","chatgpt.com",Chat.Domains),
        new("Gemini","gemini.google.com",["gemini.google.com","aistudio.google.com","generativelanguage.googleapis.com"]),
        new("Grok","grok.com",["grok.com","x.ai"]),
        new("Perplexity","www.perplexity.ai",["perplexity.ai","pplx.ai"]),
        new("GitHub","github.com",["github.com","githubusercontent.com","githubassets.com","github.io","ghcr.io"],"开发"),
        new("GitLab","gitlab.com",["gitlab.com","gitlab-static.net","gitlab.io"],"开发"),
        new("YouTube","www.youtube.com",["youtube.com","youtu.be","googlevideo.com","ytimg.com","youtubei.googleapis.com","youtube-nocookie.com"],"影音"),
        new("Netflix","www.netflix.com",["netflix.com","netflix.net","nflxvideo.net","nflximg.net","nflxso.net","nflxext.com"],"影音"),
        new("Spotify","open.spotify.com",["spotify.com","scdn.co","spotifycdn.com"],"影音"),
        new("TikTok","www.tiktok.com",["tiktok.com","tiktokcdn.com","tiktokv.com"],"影音"),
        new("Discord","discord.com",["discord.com","discord.gg","discordapp.com","discordapp.net","discord.media"],"社交"),
        new("Telegram 网页","telegram.org",["telegram.org","t.me","telegram.me","telesco.pe"],"社交","/"),
        new("Reddit","www.reddit.com",["reddit.com","redd.it","redditmedia.com","redditstatic.com"],"社交"),
        new("X","x.com",["x.com","twitter.com","twimg.com","t.co"],"社交")
    ];
    internal bool Matches(string host)=>Domains.Any(d=>host.Equals(d,StringComparison.OrdinalIgnoreCase)||
        host.EndsWith("."+d,StringComparison.OrdinalIgnoreCase));
}

// Dedicated single-choice groups identify generated process rules even if the
// original subscription has the same process with its own DIRECT or proxy rule.
internal sealed class Routing
{
    public const string Direct="VQ4 · 应用直连",Proxy="VQ4 · 应用代理";
    internal static readonly HashSet<string> Reserved=Platform.Catalog.Select(x=>x.Group).Append(Direct).Append(Proxy).ToHashSet();
    internal static bool ValidProcess(string name)=>name.Length<=160&&name.Trim()==name&&
        Regex.IsMatch(name,@"\A[\p{L}\p{M}\p{N} _+@().-]+\.exe\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal readonly Platform[] Services;
    readonly JsonArray groups=new();
    readonly List<string> rules=[];
    internal bool Any=>groups.Count!=0;
    internal Routing(Options? settings=null,JsonObject? providers=null){
        Services=Platform.Catalog.Where(x=>settings?.Platforms.Contains(x.Name)==true).ToArray();
        if(settings==null)return;
        var processes=settings.Processes;
        Ensure(processes.Count<=128&&processes.Keys.All(ValidProcess)&&processes.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()==processes.Count,
            "应用规则的进程名无效或重复。");
        foreach(bool proxy in new[]{false,true}){
            string name=proxy?Proxy:Direct;
            if(!processes.ContainsValue(proxy))continue;
            groups.Add(new JsonObject{["name"]=name,["type"]="select",["proxies"]=ArrayOf([proxy?Menu:"DIRECT"])});
            foreach(var pair in processes.Where(x=>x.Value==proxy).OrderBy(x=>x.Key,StringComparer.Ordinal))
                rules.Add($"PROCESS-NAME,{pair.Key},{name}");
        }
        foreach(var service in Services){
            groups.Add(new JsonObject{["name"]=service.Group,["type"]="select",["use"]=ArrayOf(providers!.Select(x=>x.Key))});
            rules.AddRange(service.Domains.Select(d=>$"DOMAIN-SUFFIX,{d},{service.Group}"));
        }
    }
    internal string Injection()=>"""
          const custom=__GROUPS__, extra=__RULES__, rules=config.rules||[];
          if(!groups.some(g=>custom.some(x=>x.name===g.name)) &&
             !rules.some(r=>r.split(",").some(s=>custom.some(x=>x.name===s.trim())))){
            let at=0;
            for(let i=0;i<rules.length;i++){
              if(/^\s*(MATCH|FINAL)\s*,/i.test(rules[i]))break;
              if(/,\s*REJECT(?:-DROP)?\s*(?:,|$)/i.test(rules[i]))at=i+1;
            }
            for(const g of custom) if(g.use) g.proxies=[main.name];
            config["proxy-groups"]=config["proxy-groups"].concat(custom);
            config.rules=rules.slice(0,at).concat(extra,rules.slice(at));
          }
        """.Replace("__GROUPS__",groups.ToJsonString()).Replace("__RULES__",JsonSerializer.Serialize(rules))+"\n";
    internal void Merge(JsonObject cfg,string main,JsonObject providers,bool hadMenu){
        var list=cfg.List("proxy-groups");
        var original=cfg.Strings("rules").ToList();
        var existing=list.Where(g=>Reserved.Contains(g.Text("name"))).ToArray();
        if(!Any&&existing.Length==0)return;
        foreach(var group in existing){
            string name=group.Text("name");
            var owned=original.Where(r=>r.EndsWith(","+name,StringComparison.Ordinal)).ToArray();
            var used=group.Strings("use");
            bool valid=name is Direct or Proxy?
                group.Strings("proxies").SequenceEqual([name==Proxy?Menu:"DIRECT"])&&used.Length==0&&
                owned.All(r=>r.Split(',') is ["PROCESS-NAME",var exe,_]&&ValidProcess(exe)):
                used.Length>0&&used.All(k=>Plan.ManagedKey(k)&&providers.ContainsKey(k))&&group.Strings("proxies").SequenceEqual([main])&&
                owned.SequenceEqual(Platform.Catalog.Single(s=>s.Group==name).Domains.Select(d=>$"DOMAIN-SUFFIX,{d},{name}"));
            Ensure(hadMenu&&group.Text("type")=="select"&&valid&&owned.Length>0,
                "应用自定义分组重名或已被编辑，停止同步。");
            list.Remove(group);
            foreach(string rule in owned)original.Remove(rule);
        }
        Ensure(!original.Any(r=>r.Split(',').Any(s=>Reserved.Contains(s.Trim()))),"已有规则引用同名策略，停止同步。");
        foreach(var g in groups){
            var clone=g!.DeepClone();
            if(clone["use"]!=null)clone["proxies"]=ArrayOf([main]);
            list.Add(clone);
        }
        int at=0;
        for(int i=0;i<original.Count;i++){
            if(Regex.IsMatch(original[i],@"^\s*(MATCH|FINAL)\s*,",RegexOptions.IgnoreCase))break;
            if(Regex.IsMatch(original[i],@",\s*REJECT(?:-DROP)?\s*(?:,|$)",RegexOptions.IgnoreCase))at=i+1;
        }
        original.InsertRange(at,rules);
        cfg["rules"]=ArrayOf(original);
    }
    internal bool Matches(JsonObject live,Dictionary<string,JsonObject> nodes){
        if(!live.Select(x=>x.Key).Where(Reserved.Contains).ToHashSet().SetEquals(groups.Select(g=>g.Text("name"))))return false;
        foreach(var g in groups){
            var actual=live[g.Text("name")];var names=actual.Strings("all");
            if(actual.Text("type")!="Selector")return false;
            if(g?["use"]!=null){
                if(names.Length!=nodes.Count+1||!names.Skip(1).ToHashSet().SetEquals(nodes.Keys))return false;
            }else if(!names.SequenceEqual(g.Strings("proxies")))return false;
        }
        return true;
    }
    internal async Task<bool> Applied(Api api){
        var active=(await api.Call("/rules")).List("rules").Where(r=>Reserved.Contains(r.Text("proxy")))
            .Select(r=>r.Text("type").Replace("-","")+","+r.Text("payload")+","+r.Text("proxy"));
        return active.SequenceEqual(rules.Select(r=>r[..r.IndexOf(',')].Replace("-","")+r[r.IndexOf(',')..]),StringComparer.OrdinalIgnoreCase);
    }
}
