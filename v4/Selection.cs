using System.Net.NetworkInformation;
namespace VergeQuality4;

internal sealed partial class Engine
{
    // A test can supply deterministic outcomes without contacting any public host.
    internal Func<string,Task<bool>>? TestDelay {get;set;}
    internal Func<string,Task<int>>? TestChat {get;set;}
    internal Func<bool>? TestActive {get;set;}
    internal Func<bool> HasNetwork=NetworkInterface.GetIsNetworkAvailable;
    readonly Dictionary<string,long> retryAfter=new();

    internal async Task Optimize(Api api,View v,JsonObject cfg,string[] names,CancellationToken ct)
    {
        var plan=v.Plan!;
        string region=v.Region,pin=v.Pin;
        if(region==Manual||v.ManualPin){
            if(History.Owned.Remove(region))History.Store();
            v.Status=region==Manual?"手动选择中，请切换到综合组以恢复自动选线。":"已手动固定，本组暂停下载测速和自动切换。";
            if(!v.Health.ContainsKey(v.Node))v.Reason="当前节点缺少有效健康记录，请检查连接。";
            return;
        }
        v.Managed=pin!="";
        var live=names.Where(v.Health.ContainsKey).Select(n=>v.Health[n]).ToList();
        var primary=live.Where(s=>!plan.Backup(s.Node)&&!History.Cooldown.ContainsKey(s.Node)).ToList();
        var preferred=primary.Count==0?live:primary;
        var candidates=v.Candidates=History.Shortlist(preferred,v.Node);
        bool keep=Settings.ChatGuard&&(!TestMode||TestChat!=null);
        bool protect=keep&&v.Services.GetValueOrDefault("ChatGPT") is not {Active:true,Node.Length:>0};
        async Task<bool> BusyChat()=>TestActive?.Invoke()??Chat.InUse(await api.Call("/connections"),region);
        async Task<bool> Check(string name){
            ct.ThrowIfCancellationRequested();
            return TestDelay!=null?await TestDelay(name):await api.CheckNode(plan,name);
        }
        async Task<JsonObject> Verify(string expected){
            var groups=await api.Groups();
            var rt=await api.Call("/configs");
            ct.ThrowIfCancellationRequested();
            Ensure(rt.Text("mode")=="rule"&&groups[v.Main].Text("now")==Menu&&groups[Menu].Text("now")==region&&
                groups[region].Text("fixed")==expected&&groups[region].Strings("all").ToHashSet().SetEquals(names)&&
                (!Settings.Guard||(v.Proxy==Gateways.ProxyOn()&&v.Tun==rt["tun"].Flag("enable"))),
                "检测期间设置或线路发生变化，已停止本轮选择。");
            return groups;
        }
        async Task SetPin(string? next){
            await Verify(v.Pin);
            await api.Choose(region,next);
            if(next==null)History.Owned.Remove(region);else History.Owned[region]=next;
            History.Store();
            v.Pin=next??"";v.Managed=next!=null;
            v.Node=(await Verify(v.Pin))[region].Text("now");
            if(next==null)Log.Add(EventKind.交还内核);
        }
        bool delayOnly=region==Fast||Settings.Budget==0;
        if(delayOnly){
            if(pin!=""){
                await SetPin(null);History.Log(region,pin,v.Node,"切换为内核低延迟优选");
            }
            v.Status="内核低延迟优选中";v.Reason="由内核按延迟选线，本组不执行下载测速。";return;
        }
        bool online=HasNetwork();
        if(!online||History.Now<retryAfter.GetValueOrDefault(region)){
            Log.Add(online?EventKind.线路冷却:EventKind.网络不可用);
            v.Status="网络不可用或正在等待复测，保留当前线路。";return;
        }
        bool failure=pin!=""&&(!v.Health.ContainsKey(pin)||pin!=v.Node);
        if(failure){
            // A missing history is common after a core reload. Confirm twice before acting.
            if(await Check(pin)){v.Status="当前线路复测通过，等待健康记录更新。";return;}
            await Task.Delay(600,ct);
            if(await Check(pin)){v.Status="当前线路已恢复，保留原选择。";return;}
        }
        if(live.Count==0){
            Log.Add(EventKind.无健康线路);
            v.Status="暂无健康线路，等待内核复测。";
            if(failure)retryAfter[region]=History.Now+120;
            return;
        }
        if(!failure){
            var measurable=History.Shortlist(preferred.Where(s=>plan.CanProbe(s.Node)).ToList(),v.Node);
            v.Stage=EventKind.测速;
            v.ProbeStatus=await History.Probe(plan,region,v.Node,measurable,Settings.Budget,v.Core,cfg,ct,Log);
            v.Stage=EventKind.综合选线;
            v.Scores=History.Rank(live);
        }
        var ranked=v.Scores.Where(s=>!History.Cooldown.ContainsKey(s.Node)&&(primary.Count==0||!plan.Backup(s.Node))).ToList();
        var order=ranked.Select(s=>s.Node).Concat(candidates).Concat(live.OrderByDescending(s=>s.Base).Select(s=>s.Node))
            .Distinct().OrderBy(plan.Backup).ToList();
        string[] Spare(string primary)=>order.Where(n=>n!=primary&&!History.Cooldown.ContainsKey(n)).Take(2).ToArray();
        v.Backups=Spare(pin!=""?pin:v.Node);
        string? best=History.Winner(ranked,v.Node);
        if(primary.Count>0&&best==null&&live.Any(s=>plan.Backup(s.Node)))
            best=candidates.Contains(pin)?pin:candidates.FirstOrDefault();
        if(!failure&&keep&&(best??"")!=pin&&await BusyChat()){
            Log.Add(EventKind.保护暂缓);
            v.Status="ChatGPT 或 OpenCode 使用中，暂缓换线。";return;
        }
        if(!failure&&best==null){
            if(pin!=""){await SetPin(null);History.Log(region,pin,v.Node,"有效评分已过期，交还内核");}
            v.Status="内核低延迟优选中";v.Reason="暂无可用综合分，等待下一轮测速。";return;
        }
        if(!failure&&best==pin){
            v.Status="综合优选中";
            v.Reason=ranked.Count==0?"优先保留健康的主力线路。":ranked[0].Node==pin?"当前节点综合分最高。":"落后不超过 4 分且 UDP 丢包低于 30%，保留当前线路。";
            return;
        }
        if((!failure&&History.Now-History.LastSwitch<120)||
            History.Changes.Count(x=>x.Region==region&&x.At>=History.Now-600&&x.Failover)>=3){
            v.Status="切换间隔内，暂时保留当前线路。";return;
        }
        var attempts=failure?v.Backups:[best!];
        string original=v.Node;
        foreach(var target in attempts){
            if(!HasNetwork()||!await Check(target)){
                Log.Add(EventKind.候选复测失败);
                if(HasNetwork()&&!failure){History.Cooldown[target]=History.Now+300;History.Store();}
                continue;
            }
            if(protect){
                v.Stage=EventKind.服务检查;
                int status=TestChat!=null?await TestChat(target):await Chat.Check(v.Core,cfg,plan,target,ct);
                Log.Add(EventKind.服务检查,http:status);
                v.Stage=EventKind.综合选线;
                if(status!=200){
                    retryAfter[region]=History.Now+300;
                    v.Status="保留原线路：ChatGPT 检查"+(status==0?"未连通。":$"返回 HTTP {status}。");
                    v.Reason="已暂停本组切换 5 分钟，请检查服务可用性。";
                    History.Log(region,v.Node,v.Node,v.Status);return;
                }
            }
            if(!failure&&keep&&await BusyChat()){
                Log.Add(EventKind.保护暂缓);
                v.Status="ChatGPT 或 OpenCode 使用中，暂缓换线。";return;
            }
            if(failure){
                if(await Check(pin)){
                    if(v.Pin!=pin){
                        History.Cooldown.Remove(pin);
                        await SetPin(pin);History.Log(region,original,pin,"原线路复测恢复，停止故障转移");
                    }
                    Log.Add(EventKind.原线路恢复);
                    v.Status="原线路已恢复，取消故障转移。";return;
                }
                History.Cooldown[pin]=History.Now+600;
            }
            await SetPin(target);
            bool ok=v.Node==target&&await Check(target);
            var confirmed=await Verify(target);
            if(ok&&confirmed[region].Text("now")==target){
                History.LastSwitch=History.Now;
                v.Reason=failure?"原线路连续复测失败，备用线路验证通过。":
                    ranked.Count==0?"主力订阅已可用。":ranked[0].Node!=target?"分差在 4 分内，保持当前线路。":
                    target==original?"当前节点综合分最高，验证通过。":"按综合分选线，切换后验证通过。";
                History.Log(region,failure?pin:original,target,v.Reason,failure);
                Log.Add(failure?EventKind.故障转移:EventKind.自动固定);
                v.Status=failure?"已切换至备用线路":"综合优选中";v.Backups=Spare(target);return;
            }
            History.Cooldown[target]=History.Now+600;
            bool recover=pin!=""&&pin!=target&&await Check(pin);
            if(recover)History.Cooldown.Remove(pin);
            await SetPin(recover?pin:null);
            History.Log(region,target,v.Node,recover?"验证失败，回退原线路":"验证失败，解除助手固定");
            Log.Add(EventKind.验证回退);
            if(recover){v.Status="备用验证失败，已恢复原线路。";return;}
        }
        retryAfter[region]=History.Now+120;
        v.Backups=Spare(pin);v.Status=failure?"暂未找到可用备用线路，稍后复测。":"候选线路验证失败，暂缓切换。";
        if(failure){Log.Add(EventKind.备选耗尽);History.Log(region,pin,v.Node,v.Status);}
    }
}
