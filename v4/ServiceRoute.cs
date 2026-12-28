namespace VergeQuality4;

internal sealed record ChatResult(string Node,int Status,int Ms){
    public bool Passed=>Status==200;
}
internal sealed record ServicePolicy(string Source="",string Area="",double Rate=0,int Interval=30){
    public bool Allows(Plan p,string node)=>p.CanProbe(node)&&p.Inventory.TryGetValue(node,out var l)&&
        (Source==""||l.Source==Source)&&(Area==""||l.Area==Area)&&(Rate==0||l.Rate<=Rate);
}
internal sealed class ServiceView
{
    public string Node="",Message="";
    public bool Active,Manual,Connected;
    public long At,Next;
    public ChatResult[] Tests=[];
    public string[] Backups=>Tests.Where(t=>t.Passed&&t.Node!=Node).Take(2).Select(t=>t.Node).ToArray();
}

internal sealed partial class Engine
{
    internal Func<Platform,string,Task<ChatResult>>? ServiceTest {get;set;}
    sealed class ServiceCache{
        internal long Last,Next;
        internal int Rotation,Failures;
        internal string LastFailed="";
        internal ChatResult[] Results=[];
        internal Dictionary<string,string> Config=new();
        internal ServicePolicy Policy=new();
    }
    readonly Dictionary<string,ServiceCache> serviceCache=new();
    // A missing download or health sample is neutral. Use existing samples only.
    internal static double Cost(Platform site,ChatResult result,Score? score){
        double stability=score==null?.5:Math.Clamp(score.Stability/25,0,1);
        double speed=score?.Test==null?.5:score.DownloadPoints/30;
        double throughput=site.Section switch{"影音"=>.55,"开发"=>.4,_=>0};
        return result.Ms*(1+.30*(.5-stability)+throughput*(.5-speed));
    }
    internal static string[] Pool(Plan plan,View v,string current,int turn,ServicePolicy policy){
        var rank=v.Ranked.ToDictionary(x=>x.Node,x=>x.Points);
        var ordered=plan.Nodes.Keys.Where(n=>policy.Allows(plan,n)).OrderByDescending(n=>rank.GetValueOrDefault(n))
            .ThenByDescending(n=>v.Health.GetValueOrDefault(n)?.Base??0).ToArray();
        if(ordered.Length==0)return [];
        var primary=ordered.Where(n=>!plan.Backup(n)).ToArray();
        var reserve=ordered.Where(plan.Backup).ToArray();
        var rotated=ordered.Skip(turn%ordered.Length).Concat(ordered.Take(turn%ordered.Length));
        return ordered.Where(n=>n==current).Concat(primary.DistinctBy(n=>plan.ProviderOf[n]).Take(2))
            .Concat(reserve.Take(1)).Concat(rotated.Take(2)).Concat(primary).Concat(reserve).Distinct().Take(6).ToArray();
    }
    async Task RunServices(Api api,View v,JsonObject cfg,JsonObject groups,string action,string value,CancellationToken ct){
        var request=value.Split('\n',2);
        var plan=v.Plan!;
        var due=new List<Platform>();
        var connections=await api.Call("/connections");
        v.Ranked=History.Rank(v.Health.Values);
        foreach(var site in plan.Routes.Services){
            if(!serviceCache.TryGetValue(site.Name,out var cache))serviceCache[site.Name]=cache=new();
            var policy=Settings.ServicePrefs.GetValueOrDefault(site.Name)??new();
            if(cache.Policy!=policy){cache.Policy=policy;cache.Next=cache.Last=0;cache.Results=[];cache.Failures=0;}
            string current=groups[site.Group].Text("now");
            var state=v.Services[site.Name]=new(){
                Active=v.Mode=="rule"&&current!="",Node=current==v.Main?"":current,
                Manual=current!=v.Main&&current!=History.ServiceOwned.GetValueOrDefault(site.Name),
                Connected=TestActive?.Invoke()??connections.List("connections").Any(c=>c.Strings("chains").Contains(site.Group)),
                At=cache.Last,Next=cache.Next,
                Tests=cache.Results.Where(t=>plan.Fingerprints.TryGetValue(t.Node,out var fp)&&
                    fp==cache.Config.GetValueOrDefault(t.Node)&&policy.Allows(plan,t.Node)).ToArray()
            };
            if(!state.Active){state.Message="请切换到规则模式。";continue;}
            if(state.Manual)state.Message="已手动固定。";
            else if(state.Connected)state.Message="使用中，优先保持出口。";
            else if(state.Node=="")state.Message=state.Next>History.Now?"暂随主策略，等待重测。":"等待检测，暂随主策略。";
            else state.Message=state.Tests.Any(t=>t.Passed&&t.Node==current)?"当前线路检测通过。":"保留原出口，等待复测。";
            if(History.ServiceUsed>=Settings.ServiceLimit)state.Message="今日平台检测次数已用完。";
            else if(!state.Manual&&(History.Now>=cache.Next||state.Tests.Length!=cache.Results.Length))due.Add(site);
        }
        if(v.Mode!="rule"||TestMode&&ServiceTest==null)return;
        // Test at most one platform per refresh; changes to unrelated rules never start a batch.
        var target=action.StartsWith("route-",StringComparison.Ordinal)?
            plan.Routes.Services.FirstOrDefault(s=>s.Name==request[0]):
            action is "" or "refresh" or "pause"?due.OrderBy(s=>serviceCache[s.Name].Next).FirstOrDefault():null;
        if(target==null)return;
        await RunService(api,v,cfg,groups,target,action,request.ElementAtOrDefault(1)??"",ct);
    }
    async Task RunService(Api api,View v,JsonObject cfg,JsonObject groups,Platform site,string action,string value,CancellationToken ct){
        var p=v.Plan!;
        var state=v.Services[site.Name];
        var cache=serviceCache[site.Name];
        string current=groups[site.Group].Text("now");
        async Task<bool> Connected()=>TestActive?.Invoke()??(await api.Call("/connections")).List("connections").Any(c=>c.Strings("chains").Contains(site.Group));
        async Task Choose(string node,bool manual){
            ct.ThrowIfCancellationRequested();
            var latest=await api.Group(site.Group);
            Ensure(latest.Text("now")==current&&latest.Strings("all").Contains(node)&&
                (await api.Call("/configs")).Text("mode")=="rule"&&await p.Routes.Applied(api),"策略已变化，请重试。");
            if(!manual&&cache.Failures<2&&await Connected()){
                state.Next=cache.Next=History.Now+300;
                state.Connected=true;state.Message="使用中，暂缓换线。";return;
            }
            if(node!=current){
                await api.Choose(site.Group,node);
                Ensure((await api.Group(site.Group)).Text("now")==node,"平台线路未生效。");
                Log.Add(EventKind.专线切换);
            }
            state.Node=node;state.Manual=manual;
            if(manual)History.ServiceOwned.Remove(site.Name);else History.ServiceOwned[site.Name]=node;
            cache.Failures=0;History.Store();
        }
        if(action=="route-pick"){
            Ensure(History.Now-state.At<1800&&state.Tests.Any(t=>t.Node==value&&t.Passed),"检测已过期，请重新测试。");
            await Choose(value,true);state.Message="已手动固定。";return;
        }
        if(action=="route-auto"&&state.Node!=""){
            History.ServiceOwned[site.Name]=state.Node;History.Store();state.Manual=false;
        }
        if(!HasNetwork()){state.Message="网络不可用，保留原策略。";return;}
        int left=Math.Clamp(Settings.ServiceLimit,0,4032)-History.ServiceUsed;
        if(left<=0){state.Message="今日平台检测次数已用完。";return;}
        var pool=Pool(p,v,current,cache.Rotation,cache.Policy).Take(left).ToArray();
        History.ServiceUsed+=pool.Length;History.Store();
        cache.Rotation=(cache.Rotation+2)%Math.Max(1,p.Nodes.Count);
        using var slots=new SemaphoreSlim(2);
        async Task<ChatResult> Probe(string node){
            await slots.WaitAsync(ct);
            try{
                if(ServiceTest!=null)return await ServiceTest(site,node);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(8500);
                try{return await Chat.Measure(v.Core,cfg,p,node,timeout.Token,platform:site);}
                catch(OperationCanceledException) when(!ct.IsCancellationRequested){return new(node,0,0);}
            }finally{slots.Release();}
        }
        var results=await Task.WhenAll(pool.Select(Probe));
        ct.ThrowIfCancellationRequested();
        double Rank(ChatResult t)=>Cost(site,t,v.Ranked.FirstOrDefault(x=>x.Node==t.Node)??v.Health.GetValueOrDefault(t.Node));
        state.Tests=cache.Results=results.OrderByDescending(t=>t.Passed).ThenBy(t=>p.Backup(t.Node)).ThenBy(Rank).ToArray();
        cache.Config.Clear();
        foreach(var t in results){
            cache.Config[t.Node]=p.Fingerprints[t.Node];
            Log.Add(EventKind.服务检查,stage:EventKind.专线测试,http:t.Status,elapsed:t.Ms);
        }
        state.At=cache.Last=History.Now;
        var best=state.Tests.FirstOrDefault(t=>t.Passed);
        var old=state.Tests.FirstOrDefault(t=>t.Node==current&&t.Passed);
        state.Next=cache.Next=History.Now+(best==null?300:60*Math.Clamp(cache.Policy.Interval,15,120));
        if(state.Manual){state.Message="仅更新检测结果，保留手动固定。";return;}
        cache.Failures=old==null&&state.Tests.Any(t=>t.Node==current)?(cache.LastFailed==current?cache.Failures+1:1):0;
        cache.LastFailed=cache.Failures>0?current:"";
        if(best==null){
            state.Message=(pool.Length==0?"没有符合测速限制的候选。":"本轮均未通过，5 分钟后重试。")+
                (state.Node==""?"暂随主策略。":"保留原出口。");return;
        }
        if(old!=null&&p.Backup(old.Node)==p.Backup(best.Node)&&Rank(old)<=Rank(best)*1.15)best=old;
        if(current==best.Node){state.Message="当前线路检测通过。";return;}
        await Choose(best.Node,false);
        if(state.Node==best.Node)state.Message="已选用通过检测的线路。";
    }
}
