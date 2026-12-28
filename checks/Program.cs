using VergeQuality4;
using static VergeQuality4.Data;
Console.OutputEncoding=Encoding.UTF8;
var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Clash Verge","verge-mihomo.exe");
if(!args.Contains("--isolated")){
var real=Yaml(Path.Combine(DefaultRoot,"clash-verge.yaml"));
if(args.Contains("--chat-check")){
    using var api=new Api(real);
    var groups=await api.Groups();var plan=new Plan(DefaultRoot);
    var region=groups[Menu].Text("now");
    var recent=Load<History>("scores.json").Changes.Take(2).Select((log,i)=>("pick"+i,log.To));
    var sessions=(await api.Call("/connections")).List("connections").Where(c=>Chat.Host(c?["metadata"].Text("host")??"")&&c.Strings("chains").Contains(region))
        .Select(c=>c.Strings("chains").First()).Distinct().Take(2).Select((name,i)=>("active"+i,name));
    foreach(var (role,name) in recent.Concat(sessions).Append(("current",groups[region].Text("now"))).DistinctBy(x=>x.Item2).Where(x=>plan.Nodes.ContainsKey(x.Item2))){
        var check=await Chat.Check(exe,real,plan,name,default);
        int page=check==200?await Chat.Check(exe,real,plan,name,default,"/"):0;
        Console.WriteLine($"{role}: robots={check}, home={page}");
    }
    return;
}
if(args.Contains("--inspect-switches")){
    var view=new View{Install=Path.GetDirectoryName(exe)!,Root=DefaultRoot};
    using var live=new Api(real);
    foreach(var kind in new[]{"tun","proxy"}){
        var key=kind=="tun"?"enable_tun_mode":"enable_system_proxy";
        bool Saved()=>Yaml(Path.Combine(DefaultRoot,"verge.yaml")).Flag(key);
        async Task<bool> Active()=>kind=="tun"?(await live.Call("/configs"))["tun"].Flag("enable"):Gateways.ProxyOn();
        var item=VergeTray.Switch(view.Install,kind,Saved(),true,true);
        Console.WriteLine($"{kind}: saved={Saved()} tray={item.On} enabled={item.Enabled} actual={await Active()}");
        Ensure(item.On==await Active()&&item.On==Saved(),"sync failed");
    }
    return;
}
using(var api=new Api(real)){
    var rt=await api.Call("/configs");var groups=await api.Groups();var providers=await api.Providers();
    var plan=new Plan(DefaultRoot);
    Console.WriteLine($"READ ONLY: live groups {groups.Count}, {plan.Sources.Count} sources / {plan.Nodes.Count} nodes / {plan.AreaCount} regions, health {History.Health(providers,groups).Count}");
    Ensure(plan.Members[All].Length==plan.Nodes.Count,"incomplete full pool");
    var b=File.ReadAllBytes(Engine.Script(DefaultRoot));if(Encoding.UTF8.GetString(b).Contains("VergeQuality 2"))Console.WriteLine("3.0 backup: "+Engine.LegacyOriginal(DefaultRoot,b).Length);
    var mon=new MonitorData();var snap=await mon.Read(api,true);Console.WriteLine($"Flows {snap.Count}, recognized {snap.Flows.Count(f=>f.App!="未识别应用")}");
    if(args.Contains("--ip")){var info=await new ExitLookup().Get(api,rt,false);Console.WriteLine("IP lookup: "+(info.Text("ip")!=""));}
    foreach(bool file in new[]{false,true}){
        var merged=plan.Merge(real,rt,file);
        var ps=new ProcessStartInfo(exe){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8};
        foreach(string a in new[]{"-d",DefaultRoot,"-t","-f","-"})ps.ArgumentList.Add(a);
        using var verify=Process.Start(ps)!;var stdout=verify.StandardOutput.ReadToEndAsync();var stderr=verify.StandardError.ReadToEndAsync();
        await verify.StandardInput.WriteAsync(Payload(merged));verify.StandardInput.Close();await verify.WaitForExitAsync();
        if(verify.ExitCode!=0){
            var lines=(await stdout+"\n"+await stderr).Split('\n').Where(s=>s.Contains("error")||s.Contains("fatal")||s.Contains("failed"));
            foreach(string l in lines.Take(2))Console.WriteLine(Regex.Replace(l,@"(https?://\S+|[\w-]{20,})","***")[..Math.Min(Regex.Replace(l,@"(https?://\S+|[\w-]{20,})","***").Length,180)]);
            throw new Exception("validation");
        }
    }
    Console.WriteLine("Both configs passed Mihomo -t");
}
}
Regression();
foreach(int length in new[]{0,71039,1048576,1048577}){
    int count=0;
    bool valid=await Speed.ReadPayload(new MemoryStream(new byte[length]),bytes=>count+=bytes,default);
    Ensure(valid==(length>=1048576)&&count==Math.Min(1048576,length),"payload accounting");
}
var tmp=Directory.CreateTempSubdirectory("vq4-test-").FullName;Home=Path.Combine(tmp,"data");var root=Path.Combine(tmp,"verge");
Engine.TestCore=exe;Engine.TestMode=true;
Directory.CreateDirectory(Path.Combine(root,"profiles"));
var doc=new JsonObject{["mode"]="rule",["log-level"]="warning",["external-controller-pipe"]=@"\\.\pipe\verge-mihomo-test-"+Guid.NewGuid().ToString("N"),
    ["rules"]=ArrayOf(["MATCH,出口"]),["proxy-groups"]=new JsonArray(new JsonObject{["name"]="出口",["type"]="select",["proxies"]=ArrayOf(["REJECT","DIRECT"])})};
void Populate(int count){
    var items=new JsonArray(new JsonObject{["type"]="script",["uid"]="Script",["file"]="Script.js"});
    for(int i=0;i<count;i++){
        items.Add(new JsonObject{["type"]="remote",["name"]="同名",["file"]="R"+i+".yaml",["uid"]="R"+i});
        File.WriteAllText(Path.Combine(root,"profiles","R"+i+".yaml"),"proxies:\n  - { name: '"+(i==2?"Finland 🇫🇮":"🇯🇵 日本")+" 01', type: http, server: 127.0.0.1, port: 61000 }");
    }
    File.WriteAllText(Path.Combine(root,"profiles.yaml"),new JsonObject{["current"]="R0",["items"]=items}.ToJsonString());
}
File.WriteAllText(Path.Combine(root,"clash-verge.yaml"),doc.ToJsonString());
var orig="// demo\r\nfunction main(config){return config;}\r\n";
File.WriteAllText(Engine.Script(root),orig);Populate(2);
using var core=await Speed.Start(exe,root,doc);
try{
    await Task.Delay(650);
    JournalTests();
    var e=new Engine();e.Settings.Config=root;
    e.Log.Enable(true);
    async Task<View> Test(string a="",string val=""){
        var v=await e.Refresh(a,val);Console.WriteLine($"{a}: {v.Status} {v.Ready} {v.Plan?.Nodes.Count}");
        Ensure(v.Ready,"not ready");return v;
    }
    await Test();var api=e.Pipe!;
    await Upgrade(api,e,doc,root,orig);
    await Feeds(e,api,root);
    Populate(3);await Test();
    var full=await Test("region",All);
    var plan=full.Plan!;
    var all=plan.Members[All];Ensure(all.Length==3&&all.Distinct().Count()==3&&plan.AreaCount==2,"duplicate/missing nodes");
    Ensure(full.Total==3&&full.Region==All&&plan.Matches(await api.Groups(),await api.Providers()),"full pool mismatch");
    Ensure(!await api.CheckNode(plan,all[0]),"loopback test should fail");
    Ensure((await Test("pick",all[1])).Node==all[1],"manual");
    Ensure((await Test("region",Fast)).Total==3,"fast");
    var restoredCfg=plan.Merge(doc,await api.Call("/configs"),true);
    File.WriteAllText(Path.Combine(root,"clash-verge.yaml"),restoredCfg.ToJsonString());
    foreach(bool paused in new[]{true,false}){
        e.Settings.Paused=paused;
        await e.Restore(false);
        Ensure(e.Settings.Disabled&&!e.Settings.Paused&&!(await e.Refresh()).Ready,"bad restore state");
        e.Settings.Paused=paused; // Simulate a pre-4.1 saved option.
        await Test("install");
        Ensure(!e.Settings.Paused&&!e.Settings.Disabled&&e.Settings.RestoredConfig=="","resume failed");
    }
    File.WriteAllText(Path.Combine(root,"clash-verge.yaml"),doc.ToJsonString());
    await Test("region",All);
    await api.Choose(All,all[0]);
    Ensure((await Test()).ManualPin,"unset manual protection");
    Ensure(!(await Test("unpin",All+"\n"+all[0])).ManualPin,"unpin");
    await e.Switches.Change(api,"mode","global");
    Ensure((await Test()).Pending,"external change");
    await Task.Delay(2600);
    var warned=await Test();Ensure(warned.Warning.Contains("模式"),"missing alert");
    Ensure((await Test("revert",warned.Warning)).Mode=="rule","restore protection");
    await api.Choose(Menu,Fast);
    Ensure((await Test()).Pending,"external area");
    await Task.Delay(2600);
    warned=await Test();
    Ensure(!(await Test("accept",warned.Warning)).Pending,"accept protection");
    await Test("region",All);
    await Failover(api,e,plan,all,doc);
    var report=e.Log.Report(60,"v1.19.35");
    Ensure(report.Text.Contains("服务检查  HTTP 403")&&report.Text.Contains("故障转移")&&
        report.Text.Contains("手动节点")&&report.Text.Contains("写入配置")&&report.Text.Contains("有变更提醒")&&
        !report.Text.Contains("同名")&&!report.Text.Contains("日本")&&!report.Text.Contains("127.0.0.1")&&!report.Text.Contains(root),"event integration");
    await api.Apply(plan.Merge(doc,await api.Call("/configs")));
    Console.WriteLine("4.1 PASS: full groups, manual choice, release, stale configuration, re-enable, guard, failover");
    var v=await Test("region",Prefix+"芬兰");Ensure(v.Region==Prefix+"芬兰","region failed");
    Populate(2);await Test();var g=await api.Groups();Ensure(g[Prefix+"芬兰"]==null,"stale region");
    string jp=Prefix+"日本";var n=g[jp].Strings("all");await api.Choose(jp,n[0]);e.History.Owned[jp]=n[0];await e.Release();
    Ensure((await api.Groups())[jp].Text("fixed")=="","release failed");await api.Choose(jp,n[1]);e.History.Owned[jp]=n[0];await e.Release();
    Ensure((await api.Groups())[jp].Text("fixed")==n[1],"manual pin lost");
    await e.Switches.Change(api,"mode","global");await e.Switches.Change(api,"mode","rule");
    Populate(0);var empty=await e.Refresh();Ensure(empty.Plan?.Sources.Count==0&&(await api.Groups())[Menu]==null,"last source removal failed");
    Populate(2);await Test();
    var managed=File.ReadAllText(Engine.Script(root));File.AppendAllText(Engine.Script(root),"\n// preserved edit");
    Ensure(!(await e.Refresh()).Ready,"failed to detect edit");
    var blocked=false;try{await e.Restore(true);}catch(Notice){blocked=true;}
    Ensure(blocked&&File.Exists(FileAt("original.js")),"unsafe edit cleanup");
    File.WriteAllText(Engine.Script(root),managed);
    await e.Restore(true);Ensure(File.ReadAllText(Engine.Script(root))==orig&&(await api.Groups())[Menu]==null&&!Directory.Exists(Home),"restore failed");
    var js="function main(config){config.ipv6=false;return config;}";File.WriteAllText(Engine.Script(root),js);
    e=new Engine();e.Settings.Config=root;var preview=await e.Refresh();Ensure(preview.Custom&&!preview.Installed,"custom script overwritten");
    await Test("install",preview.Approval);await e.Restore(true);Ensure(File.ReadAllText(Engine.Script(root))==js,"custom lost");
    var scores=new History();var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    scores.Tests["A"]=new(now,40,.1,"");scores.Tests["B"]=new(now,45,.1,"");
    var ranks=scores.Rank([new Score("A",60,4,41),new Score("B",60,4,41)]);
    Ensure(History.Winner(ranks,"A")=="A","unexpected small-difference switch");
    scores.Tests["A"]=new(now,1,.7,"");ranks=scores.Rank([new Score("A",60,4,41),new Score("B",60,4,41)]);
    Ensure(History.Winner(ranks,"A")=="B","rank failed");
    Console.WriteLine("PASS: deployment, add/delete/empty, switch, scoring, profiles, release, manual pin, mode changes, uninstall, custom and edited JS");
}finally{Speed.Stop(core);Directory.Delete(tmp,true);}

static void JournalTests(){
    var file=FileAt("diagnostics-v1.jsonl");
    string secret="PRIVATE-EXAMPLE https://test.invalid/key?token=fake 192.0.2.5";
    long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    var log=new Journal{Clock=()=>now};
    log.Enable(true);
    log.Add(EventKind.启动);
    now+=8L*86400000;
    log.Add(EventKind.服务检查,http:403);
    now+=3600000;
    var view=new View{Region=secret,Node=secret,Status=secret,Mode=secret,Warning=secret,Version=secret,Root=secret};
    var summary=HealthSummary.From(view,new Options());
    var error=new HttpRequestException(secret,null,System.Net.HttpStatusCode.TooManyRequests);
    for(int i=0;i<10;i++)log.Add(Journal.Action(secret),error,EventKind.连接内核,elapsed:10+i,summary:summary);
    string raw=File.ReadAllText(file);
    Ensure(!raw.Contains("PRIVATE")&&!raw.Contains("invalid")&&File.ReadLines(file).Count()==2,"log rotation or suppression");
    var snapshot=log.Report(60,secret);
    Ensure(snapshot.Lines.Length==2&&snapshot.Lines[0].Contains("HTTP 429")&&snapshot.Lines[1].Contains("HTTP 403")&&
        !snapshot.Text.Contains("PRIVATE")&&!snapshot.Text.Contains("192.0.2.5")&&!snapshot.Text.Contains("invalid"),"report range or redaction");
    now++;
    Ensure(log.Report(60,"").Lines.Length==1&&log.Report(15,"").Lines.Length==1&&log.Report(10080,"").Lines.Length==2,"range precision");
    File.AppendAllText(file,secret+"\n"+JsonSerializer.Serialize(new{At=now,Kind=(int)EventKind.启动,Unexpected=secret})+"\n");
    var filtered=log.Report(15,"");
    Ensure(!filtered.Text.Contains("PRIVATE")&&filtered.Lines.Length==2&&log.Incomplete,"ignore unknown fields and malformed lines");
    log.Enable(false);log.Add(EventKind.退出);
    Ensure(log.Report(15,"").Lines.Length==2,"disabled");
    var resumed=new Journal{Clock=()=>now};
    resumed.Enable(true);
    Parallel.For(0,40,i=>resumed.Add(EventKind.服务检查,http:200));
    Ensure(resumed.Report(15,"").Lines.Length==42,"concurrent journal");
    resumed.Clear();
    Ensure(!File.Exists(file)&&resumed.Report(60,"").Lines.Length==0&&snapshot.Lines.Length==2,"clear or preview mutated");
    foreach(int minutes in new[]{15,60,360,1440,4320,10080}){
        resumed.Add(EventKind.启动);
        now+=minutes*60000L;
        Ensure(resumed.Report(minutes,"").Lines.Length==1,"inclusive time boundary");
        now++;
        Ensure(resumed.Report(minutes,"").Lines.Length==0,"exclusive time boundary");
        resumed.Clear();
    }
    var line=JsonSerializer.Serialize(new JournalEntry(now,EventKind.启动))+"\n";
    File.WriteAllText(file,string.Concat(Enumerable.Repeat(line,(2*1024*1024-10)/line.Length)));
    resumed.Add(EventKind.退出);
    Ensure(new FileInfo(file).Length<1100000&&resumed.Report(60,"").Lines.First().Contains("退出"),"size trim");
    resumed.Clear();
    Directory.CreateDirectory(file);
    resumed.Add(EventKind.启动);
    Ensure(resumed.Incomplete,"unwritable log");
    Directory.Delete(file);
    Console.WriteLine("4.2.2 PASS: time windows, retention, size cap, deduplication, privacy, malformed rows, restart, opt-out, concurrent writes, clear, I/O failure");
}

static void Regression(){
    Ensure(Subscription.Rate("日本 01 · 0.5x")==.5&&Subscription.Rate("2倍率")==2&&Subscription.Rate("香港 x3")==3&&
        Subscription.Rate("BGP 01")==null&&Subscription.Rate("美国 1.5倍")==1.5,"multiplier");
    Ensure(Subscription.NextReset(31,new(2028,2,4))==new DateTime(2028,2,29),"short month");
    Ensure(Chat.Host("cdn.chatgpt.com")&&Chat.Host("api.openai.com")&&!Chat.Host("notopenai.com"),"domain boundary");
    Ensure(Chat.InUse(JsonNode.Parse("""{"connections":[{"metadata":{"host":"chatgpt.com"},"chains":["JP","test"]}]}""")!.AsObject(),"test"),"chat session");
    int total=0;
    foreach(var (name,expected,count,ai) in new[]{("🇺🇸 美国","美国",12,12),("🇯🇵 日本","日本",19,16),("🇰🇷 韩国","韩国",11,8),
        ("🇸🇬 新加坡","新加坡",11,8),("香港","香港",8,0),("其他","其他",11,0)})
        for(int i=0;i<count;i++){
            Ensure(Plan.Region(name+"移动专用|2倍率|"+(i<ai?"Ai视频网页|":"")+i)==expected,"misclassified");total++;
        }
    Ensure(total==72&&Plan.Region("🇦🇮 AI")=="安圭拉"&&Plan.Region("US|Ai视频")=="美国"&&Plan.Region("Ai视频")=="其他","AI");
    var h=new History();var now=History.Now;
    var live=Enumerable.Range(0,72).Select(i=>new Score("N"+i,40,1,55-i*.5)).ToList();
    var pool=h.Shortlist(live,"N70");Ensure(pool.Length==10&&pool.Contains("N70"),"shortlist");
    var picks=h.Picks(pool,"N70",32);
    Ensure(picks.Length==4&&picks.Contains("N70")&&picks.Any(pool.Skip(8).Contains),"rotation");
    h.Used=31;Ensure(h.Picks(pool,"N70",32).Length==1&&h.Picks(pool,"N70",0).Length==0,"quota");
    foreach(var (gap,loss,win) in new (double,double?,string)[]{(4,null,"B"),(4,.29,"A"),(4,.3,"B"),(4.01,.01,"B")})
        Ensure(History.Winner([new("B",20,2,40,80,new(now,10,0,"")),new("A",22,2,40,80-gap,new(now,9,loss,""))],"A")==win,"boundary");
    h.Tests["N0"]=new(now,10,null,"");h.Tests["N1"]=new(now-43201,10,.1,"");h.Tests["N2"]=new(now,0,.1,"");
    Ensure(h.Rank(live).Single().Node=="N0","ranking");
    var guard=new Protection();var a=new ControlState(false,true,"rule","Main",Menu,All);
    Ensure(!guard.Observe(a,"",0)&&!guard.Observe(a with{Proxy=true},"proxy",1),"own switch");
    Ensure(guard.Observe(a,"",2)&&guard.Warning==""&&!guard.Observe(a with{Proxy=true},"",1500),"transient");
    Console.WriteLine("PASS: 72 names, top 10, shared limit, rotation, score boundaries, guard debounce");
}
static async Task Failover(Api api,Engine e,Plan plan,string[] names,JsonObject doc){
    // Mihomo ignores a fixed node when it is marked dead. Provide a local 204 endpoint
    // for the isolated group's own health state; inject the assistant's faults separately.
    using var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
    listener.Start();
    var local="http://"+listener.LocalEndpoint+"/health";
    using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(30));
    async Task Serve(){
        try{
            while(!stop.IsCancellationRequested){
                using var client=await listener.AcceptTcpClientAsync(stop.Token);
                using var stream=client.GetStream();
                using var input=new StreamReader(stream,leaveOpen:true);
                while(await input.ReadLineAsync(stop.Token) is {Length:>0}){}
                await Task.Delay(12,stop.Token);
                await stream.WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(),stop.Token);
            }
        }catch(OperationCanceledException){}
    }
    var server=Serve();
    var cfg=plan.Merge(doc,await api.Call("/configs"));
    foreach(var p in cfg["proxy-providers"]!.AsObject()){
        p.Value!["health-check"]!["url"]=local;
        foreach(var node in p.Value.List("payload"))node!["type"]="direct";
    }
    foreach(var group in cfg.List("proxy-groups"))if(group.Text("type")=="url-test")group!["url"]=local;
    await api.Apply(cfg);await Task.Delay(800);
    await api.Choose(Menu,All);await api.Choose("出口",Menu);
    string a=names[0],b=names[1],c=names[2];
    Ensure(await api.CheckNode(plan,b,local),"health endpoint");
    e.HasNetwork=()=>true;
    async Task<View> Run(Func<string,bool> test){
        await api.Choose(All,a);e.History.Owned[All]=a;e.History.Cooldown.Clear();
        var view=new View{Main="出口",Mode="rule",Plan=plan,Region=All,Pin=a,Node=a,Proxy=Gateways.ProxyOn(),
            Health=new(){{b,new(b,20,1,44)},{c,new(c,25,1,40)}}};
        e.TestDelay=n=>Task.FromResult(test(n));
        await e.Optimize(api,view,new(),names,default);return view;
    }
    int calls=0;
    Ensure((await Run(_=>++calls>1)).Pin==a&&calls==2,"transient failure");
    e.HasNetwork=()=>false;
    Ensure((await Run(_=>throw new Exception("offline probe"))).Pin==a,"local outage");
    e.HasNetwork=()=>true;
    Ensure((await Run(n=>n==b)).Pin==b,"failover");
    int tries=0;
    Ensure((await Run(n=>n==b?++tries==1:n==c)).Pin==c,"second backup");
    tries=0;int first=0;
    Ensure((await Run(n=>n==a?++first>=4:n==b&&++tries==1)).Pin==a,"rollback");
    e.TestChat=n=>Task.FromResult(403);
    e.TestActive=()=>true;
    e.History.LastSwitch=0;
    e.History.Tests[b]=new(History.Now,60,.1,plan.Fingerprints[b]);
    e.History.Rounds[All]=History.Now;
    e.History.Cooldown.Clear();
    var view=new View{Main="出口",Mode="rule",Plan=plan,Region=All,Pin=a,Node=a,Proxy=Gateways.ProxyOn(),
        Health=new(){{a,new(a,120,11,20)},{b,new(b,20,1,44)}}};
    e.TestDelay=_=>Task.FromResult(true);
    await e.Optimize(api,view,new(),names,default);
    Ensure(view.Status.Contains("ChatGPT")&&view.Pin==a,"active GPT session switched");
    e.TestActive=()=>false;
    await e.Optimize(api,view,new(),names,default);
    Ensure(view.Status.Contains("403")&&(await api.Group(All)).Text("fixed")==a,"403 did not prevent switch");
    e.TestChat=null;e.TestActive=null;
    Console.WriteLine("4.2 PASS: active ChatGPT session and rejected candidate retained original pin");
    await e.Release();e.TestDelay=null;stop.Cancel();await server;
}
static async Task Feeds(Engine e,Api api,string root){
    var idx=Path.Combine(root,"profiles.yaml");
    var original=File.ReadAllBytes(idx);var index=Yaml(idx);
    var file=Path.Combine(root,"profiles","R0.yaml");
    var data=File.ReadAllBytes(file);
    var item=index.List("items")[1]!;
    item["extra"]=new JsonObject{["upload"]=300,["download"]=650,["total"]=1000,["expire"]=History.Now+86400};
    item["updated"]=History.Now;
    File.WriteAllText(idx,index.ToJsonString());
    var local=new Plan(root,e.Settings);
    var f=local.Feeds["R0"];var a=local.Inventory.Values.First(x=>x.Source=="R0");
    Ensure(f.Used==950&&f.Total==1000&&f.Alert!=""&&local.Feeds["R1"].Left==null,"metadata");
    e.Settings.Sources["R0"]=new(Off:true);
    var v=await e.Refresh("policy");
    Ensure(v.Ready&&v.Plan!.Nodes.Count==1&&!v.Plan.Nodes.ContainsKey(a.Name)&&
        !(await api.Group(All)).Strings("all").Contains(a.Name),"disable current source");
    e.Settings.Sources["R1"]=new(Off:true);
    v=await e.Refresh("policy");
    Ensure(!v.Ready&&!(await api.Groups()).ContainsKey(Menu),"all disabled");
    e.Settings.Sources.Clear();
    e.Settings.Sources["R0"]=new(ProtectAt:5);
    v=await e.Refresh("policy");Ensure(v.Ready&&v.Plan!.Nodes.Count==1,"quota protection");
    e.Settings.Sources["R0"]=new(Reserve:true,MaxRate:3,ProbeRate:1);
    e.Settings.Lines[a.Id]=new(true,false,"韩国",2);
    v=await e.Refresh("policy");var p=v.Plan!;
    Ensure(v.Ready&&p.Backup(a.Name)&&p.Inventory[a.Name].Policy.Favorite&&!p.CanProbe(a.Name)&&
        p.Members[Prefix+"韩国"].Contains(a.Name),"node overrides");
    e.Settings.Sources["R0"]=new(MaxRate:1);
    Ensure((await e.Refresh("policy")).Plan!.Nodes.Count==1,"rate cap");
    e.Settings.Sources.Clear();e.Settings.Lines[a.Id]=new(Block:true);
    Ensure(!(await e.Refresh("policy")).Plan!.Nodes.ContainsKey(a.Name),"blocked");
    e.Settings.Lines.Clear();e.Settings.Counts["R0"]=10;
    v=await e.Refresh("policy");Ensure(v.Ready&&v.Plan!.Quarantined&&v.Plan.Nodes.Count==1,"quarantine");
    e.Settings.Counts["R0"]=1;e.Settings.Sources["R0"]=new(Expiry:History.Now-5);
    Ensure((await e.Refresh("policy")).Plan!.Nodes.Count==1,"expired");
    Ensure(File.ReadAllBytes(file).SequenceEqual(data)&&File.ReadAllText(idx)==index.ToJsonString(),"original subscription touched");
    File.WriteAllBytes(idx,original);e.Settings.Sources.Clear();e.Settings.Store();
    v=await e.Refresh("policy");Ensure(v.Ready&&v.Plan!.Nodes.Count==2,"enable all");
    Console.WriteLine("4.2 PASS: usage, expiry, disable one/all, recovery, filters, manual region, favorites, quarantine, original subscription intact");
}
static async Task Upgrade(Api api,Engine engine,JsonObject doc,string root,string original){
    var plan=new Plan(root);string jp=Prefix+"日本";
    var cfg=plan.Merge(doc,await api.Call("/configs"));
    var list=cfg.List("proxy-groups");
    foreach(var x in list.ToArray()){
        if(!IsArea(x.Text("name")))list.Remove(x);
        if(x.Text("name")==Menu)x!["proxies"]=ArrayOf([jp]);
    }
    File.WriteAllText(Path.Combine(root,"clash-verge.yaml"),cfg.ToJsonString());
    await api.Apply(cfg);await api.Choose("出口",Menu);await api.Choose(Menu,jp);
    var choice=plan.Members[jp][1];await api.Choose(jp,choice);
    var legacy=Encoding.UTF8.GetBytes(Sign+"\n// version 4.0.2 fixture\n");
    Write(Engine.Script(root),legacy);
    Save("managed.json",Engine.Record()! with{LastHash=Hash(legacy)});
    engine.Guard.Reset();
    var active=await engine.Refresh();
    var groups=await api.Groups();
    Ensure(active.Ready&&active.ManualPin&&active.Region==jp&&groups[jp].Text("fixed")==choice&&
        groups.ContainsKey(All)&&File.ReadAllText(FileAt("original.js"))==original,"upgrade protection");
    File.WriteAllText(Path.Combine(root,"clash-verge.yaml"),doc.ToJsonString());
    Console.WriteLine("PASS: upgrade retains original backup, selected region and manual pin");
}
