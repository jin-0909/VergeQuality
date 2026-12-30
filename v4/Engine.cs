using Microsoft.Win32;
namespace VergeQuality4;
internal sealed class Options
{
    public string Config{get;set;}="";
    public string Install{get;set;}="";
    public bool Private{get;set;}
    public bool Paused{get;set;}
    public bool Disabled{get;set;}
    public bool Guard{get;set;}=true;
    public bool ChatGuard{get;set;}=true;
    public HashSet<string> Platforms{get;set;}=[];
    public Dictionary<string,bool> Processes{get;set;}=new();
    public bool DeviceRouting{get;set;}
    public string DeviceSalt{get;set;}="";
    public Dictionary<string,PeerPolicy> Devices{get;set;}=new();
    public Dictionary<string,ServicePolicy> ServicePrefs{get;set;}=new();
    public Dictionary<string,Dictionary<string,string>> Follow{get;set;}=new();
    public int ServiceLimit{get;set;}=576;
    public bool Notify{get;set;}=true;
    public bool PanelBlur{get;set;}
    public bool Diagnostics{get;set;}=true;
    public Dictionary<string,SourcePolicy> Sources{get;set;}=new();
    public Dictionary<string,NodePolicy> Lines{get;set;}=new();
    public Dictionary<string,int> Counts{get;set;}=new();
    public Dictionary<string,string> Notified{get;set;}=new();
    public int Budget{get;set;}=32;
    public string RestoredConfig{get;set;}="";
    public void Store()=>Save("options.json",this);
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    public static int Startup()
    {
        using var k=Registry.CurrentUser.OpenSubKey(Run);
        return k?.GetValue("VergeQuality4") is string cmd?(cmd.EndsWith("--follow")?2:1):0;
    }
    public static void Startup(int mode)
    {
        using var k=Registry.CurrentUser.CreateSubKey(Run);
        if(mode==0)k.DeleteValue("VergeQuality4",false);
        else k.SetValue("VergeQuality4","\""+Environment.ProcessPath+"\" "+(mode==2?"--follow":"--login"));
    }
}
internal sealed record Manifest(string Root,string OriginalHash,string LastHash,string Previous,string Core,string Pending="");
internal sealed class View
{
    public string Status="等待 Clash Verge 启动",Region="",Node="",Mode="",Main="",Core="",Root="",Install="",Version="",Approval="";
    public int Used,Live,Total,ServiceUsed;
    public bool Ready,Installed,Managed,Tun,Proxy,Old,Custom,Online;
    public JsonObject? Info;
    public Plan? Plan;
    public Dictionary<string,Score> Health=new();
    public List<Score> Scores=new();
    public List<Score> Ranked=new();
    public Dictionary<string,Sample> Samples=new();
    public ChangeLog[] Changes=[];
    public string[] Candidates=[],Backups=[];
    public string Reason="",ProbeStatus="",Pin="",Warning="";
    public bool ManualPin,Pending,RecheckFollow;
    public EventKind Stage;
    public readonly Dictionary<string,ServiceView> Services=new();
    public bool ProcessOff;
    public RouteMap? Map;
    public long Downloaded;
    public DateTime Updated=DateTime.Now;
}
internal sealed partial class Engine
{
    public Options Settings=Load<Options>("options.json");
    public History History=Load<History>("scores.json");
    internal readonly Journal Log=new();
    public volatile Api? Pipe;
    internal volatile PeerSnapshot Clients=PeerSnapshot.Empty;
    public readonly Gateways Switches=new();
    public readonly ExitLookup Lookup=new();
    public static bool TestMode=false;
    internal static string TestCore="";
    public readonly SemaphoreSlim Lock=new(1,1);
    public CancellationTokenSource Lifetime=new();
    public static bool ClashUp()=>TestMode||Process.GetProcessesByName("clash-verge").Length!=0;
    public static bool OldUp()=>!TestMode&&Process.GetProcessesByName("VergeQuality").Length>0;
    public static Manifest? Record()=>File.Exists(FileAt("managed.json"))?JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(FileAt("managed.json"))):null;
    static void Record(Manifest record)=>Save("managed.json",record);
    public static string Script(string root)=>Path.Combine(root,"profiles","Script.js");
    static string Config(string root)=>Path.Combine(root,"clash-verge.yaml");
    public static string Message(Exception e)=>e switch{
        Notice n=>n.Message, OperationCanceledException=>"操作已取消或内核响应超时。",FileNotFoundException=>"配置或内核文件缺失，请重新检查目录。",
        UnauthorizedAccessException=>"没有目录读写权限，请检查 Clash 安装设置。",HttpRequestException=>"Clash 本地控制接口未连通，请确认内核正在运行。",
        _=>"本轮同步未完成（"+e.GetType().Name+"），稍后自动重试。"};
    public static bool Blank(string js)=>Regex.IsMatch(Regex.Replace(js,@"(?m)^\s*//[^\n]*","").Trim(),
        @"^(?:function\s+main\s*\(\s*config\s*(?:,\s*profileName\s*)?\)\s*\{\s*return\s+config\s*;?\s*\}\s*;?)?$");
    static string Decode(byte[] b)=>Encoding.UTF8.GetString(b).TrimStart('\ufeff').Replace("\r\n","\n");
    static string LegacyDigest(string s)=>Hash(JsonSerializer.Serialize(s,new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}))[..16];
    public static byte[] LegacyOriginal(string root,byte[] js)
    {
        var dir=Path.Combine(Local,"VergeQualityDesktop",LegacyDigest(Path.GetFullPath(root).ToLowerInvariant()));
        var record=Path.Combine(dir,"install.json");
        Ensure(File.Exists(record),"无法确认 3.0 备份，请先在 3.0 恢复安装前脚本。");
        var old=JsonNode.Parse(File.ReadAllBytes(record))!;
        var name=old.Text("backup");Ensure(Path.GetFileName(name)==name&&name.EndsWith(".js"),"3.0 备份无效。");
        var bytes=File.ReadAllBytes(Path.Combine(dir,name));
        // Python's JSON string digest preserves supplementary characters literally.
        string normalized=Decode(js);
        string quoted="\""+normalized.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\n","\\n").Replace("\r","\\r").Replace("\t","\\t")+"\"";
        Ensure(Hash(quoted)[..16]==old.Text("digest")&&LegacyDigest(Convert.ToHexStringLower(bytes))==old.Text("backup_hash")
            &&!Decode(bytes).StartsWith("// VergeQuality"),"3.0 原始脚本校验失败，请先在旧版进行还原。");
        return bytes;
    }
    void Discover(View v,Manifest? record)
    {
        string? running=null;
        foreach(var p in Process.GetProcessesByName("clash-verge"))
            try{using(p){running=Path.GetDirectoryName(p.MainModule?.FileName);if(running!=null)break;}}catch{}
        var folders=new List<string?>{Settings.Install,running,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Clash Verge"),
            Path.Combine(Local,"Programs","Clash Verge"),Path.Combine(Local,"Clash Verge"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"scoop","apps","clash-verge-rev","current")};
        foreach(var h in new[]{Registry.CurrentUser,Registry.LocalMachine})
        foreach(var title in new[]{"Clash Verge","Clash Verge Rev"}){
            using var k=h.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\"+title);
            if(k?.GetValue("InstallLocation") is string dir)folders.Add(dir.Trim('"'));
        }
        v.Install=folders.FirstOrDefault(f=>!string.IsNullOrEmpty(f)&&File.Exists(Path.Combine(f,"clash-verge.exe")))??"";
        var roots=new[]{Settings.Config,DefaultRoot,Path.Combine(v.Install,"data"),Path.Combine(v.Install,"resources","data"),Path.Combine(v.Install,".config")};
        v.Root=record?.Root??roots.FirstOrDefault(x=>Path.IsPathFullyQualified(x)&&File.Exists(Path.Combine(x,"profiles.yaml")))??"";
        Ensure(v.Install!=""||TestMode,"未识别到 Clash Verge，请在设置中指定安装目录。");
        Ensure(v.Root!=""&&File.Exists(Config(v.Root)),"未找到配置，请先启动 Clash Verge 并导入远程订阅。");
        string pref=Path.Combine(v.Root,"verge.yaml");
        var alpha=File.Exists(pref)&&Yaml(pref).Text("clash_core")=="verge-mihomo-alpha";
        v.Core=TestMode?TestCore:Path.Combine(v.Install,alpha?"verge-mihomo-alpha.exe":"verge-mihomo.exe");
        Ensure(File.Exists(v.Core),"未找到配套 Mihomo 内核。");
    }
    public async Task<View> Refresh(string action="",string value="")
    {
        await Lock.WaitAsync();
        var v=new View{Stage=EventKind.读取配置};
        var started=Stopwatch.StartNew();
        Exception? failure=null;
        try{
            Settings.Budget=Math.Clamp(Settings.Budget,0,1024);
            History.Calendar();
            await Sync(v,action,value);
            return v;
        }
        catch(Exception ex){failure=ex;v.Status=Message(ex);v.Ready=false;return v;}
        finally{
            v.Used=History.Used;v.ServiceUsed=History.ServiceUsed;v.Downloaded=History.Downloaded;v.Changes=History.Changes.ToArray();
            v.Samples=new(History.Tests);v.Ranked=History.Rank(v.Health.Values);
            Log.Add(Journal.Action(action),failure,failure!=null?v.Stage:default,
                elapsed:started.ElapsedMilliseconds,summary:HealthSummary.From(v,Settings));
            v.Updated=DateTime.Now;Lock.Release();
        }
    }
    async Task Sync(View v,string action,string value)
    {
        var ct=Lifetime.Token;ct.ThrowIfCancellationRequested();
        var record=Record();v.Installed=record!=null;
        Discover(v,record);
        if(!ClashUp()){Pipe=null;Guard.Reset();Log.Add(EventKind.等待内核);return;}
        var cfg=Yaml(Config(v.Root));var api=new Api(cfg);
        v.Stage=EventKind.连接内核;
        if(Pipe?.Name==api.Name){api.Dispose();api=Pipe;}else Pipe=api;
        var rt=await api.Call("/configs");var version=await api.Call("/version");
        Ensure(version.Flag("meta")&&rt["mode"]!=null,"不兼容的 Mihomo 内核。");
        v.Mode=rt.Text("mode");v.Tun=rt["tun"].Flag("enable");v.Proxy=Gateways.ProxyOn();v.Online=true;
        v.ProcessOff=rt.Text("find-process-mode")=="off";
        v.Version=version.Text("version");var groups=await api.Groups();var providers=await api.Providers();
        v.Stage=EventKind.解析订阅;
        var plan=v.Plan=new Plan(v.Root,Settings);var main=v.Main=Plan.Selector(cfg);
        if(v.Mode=="rule"&&v.Tun)plan.Devices=PeerRule.Build(Settings,Clients,plan,main);
        if(plan.Quarantined||plan.Feeds.Values.Any(f=>f.Hold!=""))Log.Add(EventKind.订阅保护);
        Ensure(groups[main].Text("type")=="Selector","主策略组尚未就绪，请稍后重试。");
        v.Stage=EventKind.检查脚本;
        var path=Script(v.Root);
        Ensure(File.Exists(path)&&new FileInfo(path).LinkTarget==null&&new DirectoryInfo(Path.GetDirectoryName(path)!).LinkTarget==null,"全局脚本缺失或为链接，已停止自动写入。");
        var before=File.ReadAllBytes(path);var digest=Hash(before);var old=Decode(before);
        var legacy=old.StartsWith("// VergeQuality 2 |");
        v.Old=OldUp();
        bool conflict=record!=null&&record.LastHash!=digest&&record.Pending!=digest;
        if(conflict)Log.Add(EventKind.配置冲突);
        v.Custom=record==null&&!Blank(old);v.Approval=digest;
        string? tip=null;
        if(v.Old)tip="3.0 正在运行，当前只读。请从旧版托盘退出后再接管。";
        else if(conflict)tip="全局脚本已由其他程序修改，已停止管理。可在设置中解除关联。";
        else if(Settings.Disabled&&action!="install")tip="自动部署已停用，可在设置中重新启用。";
        else if(Settings.Paused&&!(action=="install"&&Settings.Disabled))tip="已暂停综合优选，内核独立运行。";
        else if(v.Custom&&!(action=="install"&&value==digest))tip=legacy?"发现 3.0 脚本，请到设置确认接管。":"发现自定义脚本，请到设置确认是否备份替换。";
        else if(plan.Nodes.Count==0&&plan.Feeds.Count!=0)tip=plan.Quarantined?"订阅更新异常，已暂停同步，请检查订阅管理。":"暂无参与优选的线路，请在订阅管理中启用。";
        else if(!plan.Valid)tip="请选择含 proxies 节点列表的远程订阅。";
        if(!v.Old&&record!=null)await PeerRule.Release(api,groups,tip==null?plan.Devices:[],Settings.DeviceSalt);
        if(!v.Old&&record!=null&&!conflict&&!Settings.Disabled&&!Settings.Paused&&plan.Nodes.Count==0&&!plan.Quarantined){
            v.Stage=EventKind.撤回配置;
            var empty=Encoding.UTF8.GetBytes(plan.Script);
            if(groups[Menu]!=null){
                var clean=plan.Merge(cfg,rt);await Speed.Verify(v.Core,v.Root,clean);
                await Release();
                var choices=groups[main].Strings("all").Where(n=>n!=Menu).ToArray();
                if(groups[main].Text("now")==Menu&&choices.Length>0)
                    await api.Choose(main,choices.Contains(record.Previous)?record.Previous:choices[0]);
                await api.Apply(clean);groups=await api.Groups();providers=await api.Providers();
                Ensure(!groups.ContainsKey(Menu),"未能撤回优选分组，请检查内核。");
            }
            if(digest!=Hash(empty)){
                Ensure(File.ReadAllBytes(path).SequenceEqual(before),"脚本已变化，停止同步。");
                Record(record with{Pending=Hash(empty)});Write(path,empty);
                Record(record with{LastHash=Hash(empty),Pending=""});
            }
            History.Clean(plan);History.Store();
            if(digest!=Hash(empty))Log.Add(EventKind.撤回配置);
        }
        if(tip!=null)
        {
            lastFollow=null;
            if(v.Mode=="rule")v.Map=new(main,plan.Active,groups,await api.Call("/rules"),plan.Follow);
            Guard.Reset();v.Status=tip;Describe(v,groups,providers);v.Info=await Lookup.Get(api,rt,action=="refresh");return;
        }
        if(record==null)
        {
            Ensure(!old.StartsWith(Sign),"缺少 4.0 安装记录，请先检查全局脚本备份。");
            var known=Settings.Disabled&&Settings.RestoredConfig==Hash(cfg.ToJsonString());
            Ensure(legacy||(!groups.ContainsKey(Menu)&&!providers.Any(p=>Plan.ManagedKey(p.Key))&&(known||!cfg.List("proxy-groups").Any(g=>g.Text("name")==Menu))),"发现冲突的策略组，请先在 Clash 重新应用订阅。");
            if(legacy&&!TestMode){
                using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                Ensure(key?.GetValue("VergeQualityDesktop")==null,"请先把 3.0 的启动方式改为手动并退出。");
            }
        }
        FollowChange? edit=null;
        var observed=plan.Follow.Count>0||action=="group"?new RouteMap(main,plan.Active,groups,await api.Call("/rules"),plan.Follow):null;
        if(action=="group"){
            edit=JsonSerializer.Deserialize<FollowChange>(value)??throw new Notice("请刷新分流管理。");
            var request=observed!.Change(edit.Group,edit.Enable);
            Ensure(v.Mode=="rule"&&SameEdit(edit,request),"分组已变化，请重新确认。");
            if(edit.Enable)plan.Follow[edit.Group]=edit.Previous;else plan.Follow.Remove(edit.Group);
        }
        var follow=observed==null?new HashSet<string>():DecideFollow(observed,plan,edit,action,v.Mode);
        bool needed=edit is {Retry:false}||plan.Devices.Any(x=>!x.Valid(groups))||follow.Any(n=>!groups[n].Strings("all").Contains(Menu))||
            !plan.Matches(groups,providers)||!groups[main].Strings("all").Contains(Menu)||
            plan.Routes.Any&&!await plan.Routes.Applied(api);
        if(groups.Any(g=>Routing.Reserved.Contains(g.Key)))
            Ensure(record!=null&&groups.ContainsKey(Menu),"应用自定义分组重名，请检查 Clash 配置。");
        var desired=Encoding.UTF8.GetBytes(plan.Script);
        // A 4.3.0 script can have all the right groups but the wrong rule order.
        if(plan.Routes.Any&&digest!=Hash(desired))needed=true;
        if(needed||digest!=Hash(desired)||record==null)
        {
            v.Stage=EventKind.校验配置;
            var merged=plan.Merge(cfg,rt);
            await Speed.Verify(v.Core,v.Root,merged);await Speed.Verify(v.Core,v.Root,plan.Merge(cfg,rt,true));
            ct.ThrowIfCancellationRequested();
            v.Stage=EventKind.写入配置;
            Ensure(File.ReadAllBytes(path).SequenceEqual(before)&&Yaml(Path.Combine(v.Root,"profiles.yaml")).Text("current")==plan.Active,"订阅正在变化，等待下次同步。");
            if(observed!=null){
                var latest=await api.Groups();
                var preview=new RouteMap(main,plan.Active,latest,await api.Call("/rules"),Settings.Follow.GetValueOrDefault(plan.Active));
                Ensure(!observed.Changed(latest)&&follow.All(n=>preview.Attached(n)||preview.Restorable(n))&&
                    (edit==null||SameEdit(edit,preview.Change(edit.Group,edit.Enable)))&&
                    (await api.Call("/configs")).Text("mode")==v.Mode,"分组已变化，请重新确认。");
                groups=latest;
            }
            if(record==null)
            {
                var backup=legacy?LegacyOriginal(v.Root,before):before;
                Write(FileAt("original.js"),backup);
                record=new(v.Root,Hash(backup),digest,groups[main].Text("now"),v.Core);
                if(legacy)ImportBudget(v.Root,groups);
            }
            var priorFollow=Settings.Follow.GetValueOrDefault(plan.Active);
            var previousGroups=groups;
            var undoTarget=edit==null?"":groups[edit.Group].Text("now");
            if(edit!=null&&undoTarget==Menu)undoTarget=edit.Previous;
            Record(record with{Pending=Hash(desired)});
            try{
                if(digest!=Hash(desired))Write(path,desired);
                if(needed)
                {
                    var prev=groups[main].Text("now");var region=groups[Menu].Text("now");if(region=="")region=History.Region;
                    await api.Apply(merged);var fresh=await api.Groups();providers=await api.Providers();
                    Ensure(plan.Matches(fresh,providers),"分组与订阅不一致，已撤回本轮修改。");
                    Ensure(await plan.Routes.Applied(api),"应用分流未生效，已请求还原。");
                    foreach(var (name,group) in groups){
                        if(!RouteMap.Eligible(name,main)||group.Text("type")!="Selector"||fresh[name].Text("type")!="Selector")continue;
                        var target=group.Text("now");
                        if(follow.Contains(name))target=Menu;
                        if(edit is {Enable:false}&&name==edit.Group&&target==Menu)target=edit.Previous;
                        if(target!=""&&fresh[name].Strings("all").Contains(target)&&fresh[name].Text("now")!=target)
                            await api.Choose(name,target);
                    }
                    foreach(var service in plan.Routes.Services){
                        var previousNode=groups[service.Group].Text("now");
                        var next=plan.Nodes.ContainsKey(previousNode)?previousNode:main;
                        if(fresh[service.Group].Text("now")!=next)await api.Choose(service.Group,next);
                    }
                    if(plan.Members.ContainsKey(region)&&fresh[Menu].Text("now")!=region)await api.Choose(Menu,region);
                    foreach(var m in plan.Members){
                        if(m.Key==Manual){
                            var picked=groups[Manual].Text("now");
                            if(m.Value.Contains(picked)&&fresh[Manual].Text("now")!=picked)await api.Choose(Manual,picked);
                            continue;
                        }
                        var pin=groups[m.Key].Text("fixed");
                        if(pin!=""&&m.Value.Contains(pin)&&fresh[m.Key].Text("fixed")!=pin)await api.Choose(m.Key,pin);
                    }
                    if(History.UsingMenu&&History.Active!=plan.Active)prev=Menu;
                    if(fresh[main].Strings("all").Contains(prev)&&fresh[main].Text("now")!=prev)await api.Choose(main,prev);
                    groups=await api.Groups();
                    if(observed!=null){
                        var check=new RouteMap(main,plan.Active,groups,await api.Call("/rules"),plan.Follow);
                        if(!follow.All(check.Attached)){
                            ReadFollow(check,action,null);
                            throw new Notice("跟随未生效，已请求还原。");
                        }
                    }
                    if(edit!=null){
                        var updatedGroup=groups[edit.Group];
                        Ensure(edit.Enable?updatedGroup.Text("now")==Menu:!updatedGroup.Strings("all").Contains(Menu)&&
                            (!updatedGroup.Strings("all").Contains(undoTarget)||updatedGroup.Text("now")==undoTarget),"分组核对失败。");
                        if(plan.Follow.Count==0)Settings.Follow.Remove(plan.Active);
                        else Settings.Follow[plan.Active]=new(plan.Follow);
                        Settings.Store();
                    }
                }
                Record(record with{LastHash=Hash(desired),Pending="",Core=v.Core});
                Log.Add(EventKind.写入配置);
            }catch{
                if(edit!=null){
                    if(priorFollow==null)Settings.Follow.Remove(plan.Active);else Settings.Follow[plan.Active]=priorFollow;
                    try{Settings.Store();}catch{}
                }
                if(Hash(File.ReadAllBytes(path))==Hash(desired))Write(path,before);
                if(needed)try{
                    var fallback=edit==null?cfg:new Plan(v.Root,Settings).Merge(cfg,rt);
                    await api.Apply(fallback);
                    if(edit!=null){
                        var restored=await api.Groups();
                        foreach(var (name,group) in previousGroups){
                            if(name=="GLOBAL"||restored[name]==null)continue;
                            var choice=group.Text("type")=="Selector"?group.Text("now"):group.Text("fixed");
                            if(choice!=""&&restored[name].Strings("all").Contains(choice))await api.Choose(name,choice);
                        }
                    }
                    Log.Add(EventKind.配置回滚);
                }catch(Exception ex){Log.Add(EventKind.配置回滚,ex);}
                throw;
            }
        }
        v.Stage=EventKind.核对状态;
        if(!needed&&edit is {Retry:true}){
            var live=await api.Groups();
            var check=new RouteMap(main,plan.Active,live,await api.Call("/rules"),plan.Follow);
            Ensure(SameEdit(edit,check.Change(edit.Group,true))&&
                Yaml(Path.Combine(v.Root,"profiles.yaml")).Text("current")==plan.Active&&
                (await api.Call("/configs")).Text("mode")=="rule","分组已变化，请重新确认。");
            await api.Choose(edit.Group,Menu);
            groups=await api.Groups();
            Ensure(groups[edit.Group].Text("now")==Menu,"恢复未生效，请刷新分流管理。");
        }
        if(plan.Devices.Length>0){
            var live=await api.Call("/rules");
            try{
                var current=PeerRule.Build(Settings,Clients,plan,main);
                Ensure(plan.Devices.All(d=>d.Valid(groups)&&current.Contains(d)&&d.Matches(live)),
                    "热点设备或规则已变化，等待重新核对。");
                foreach(var device in plan.Devices){
                    if(groups[device.Group].Text("now")!=device.Target)await api.Choose(device.Group,device.Target);
                }
                groups=await api.Groups();
                current=PeerRule.Build(Settings,Clients,plan,main);
                Ensure(plan.Devices.All(d=>current.Contains(d)&&groups[d.Group].Text("now")==d.Target),"未能核对设备线路。");
            }catch{
                await PeerRule.Release(api,await api.Groups(),[],Settings.DeviceSalt);
                throw;
            }
        }
        if(record!.Pending!="")Record(record with{LastHash=Hash(desired),Pending=""});
        if(Settings.Disabled){Settings.Paused=Settings.Disabled=false;Settings.RestoredConfig="";Settings.Store();}
        v.Installed=true;v.Custom=false;v.Ready=true;
        var previous=groups[main].Text("now")==Menu?groups[groups[Menu].Text("now")].Text("now"):groups[main].Text("now");
        if(action is "region" or "pick"){
            var target=action=="pick"?Manual:value;
            Ensure(v.Mode=="rule"&&plan.Members.ContainsKey(target)&&groups[Menu].Strings("all").Contains(target),"请在规则模式选择有效地区。");
            if(action=="pick"){
                Ensure(plan.Nodes.ContainsKey(value),"节点已移除，请刷新。");
                await api.Choose(Manual,value);
            }
            await api.Choose(Menu,target);await api.Choose(main,Menu);groups=await api.Groups();
            Ensure(groups[main].Text("now")==Menu&&groups[Menu].Text("now")==target&&
                (action!="pick"||groups[Manual].Text("now")==value),"选择未生效，请刷新。");
            History.Log(target,previous,groups[target].Text("now"),action=="pick"?"手动选定节点":"手动切换范围");
        }
        bool profileChanged=History.Active!=plan.Active;
        if(profileChanged&&History.UsingMenu&&groups[main].Text("now")!=Menu){
            if(plan.Members.ContainsKey(History.Region))await api.Choose(Menu,History.Region);
            await api.Choose(main,Menu);groups=await api.Groups();
        }
        if(profileChanged||!Settings.Guard||needed)Guard.Reset();
        if(action is "accept" or "revert"){
            await ResolveChange(api,v,groups,action=="revert",value);
            rt=await api.Call("/configs");groups=await api.Groups();
            v.Mode=rt.Text("mode");v.Tun=rt["tun"].Flag("enable");v.Proxy=Gateways.ProxyOn();
        }
        if(action=="unpin"){
            string area=groups[Menu].Text("now");
            Ensure(v.Mode=="rule"&&groups[main].Text("now")==Menu&&area!=Manual&&groups[area].Text("fixed")!=""&&
                value==area+"\n"+groups[area].Text("fixed"),"固定已变化，请重新确认。");
            await api.Choose(area,null);History.Owned.Remove(area);
            groups=await api.Groups();Ensure(groups[area].Text("fixed")=="","未解除固定，请重试。");
            History.Log(area,previous,groups[area].Text("now"),"用户确认解除固定");
        }
        History.Clean(plan);History.Active=plan.Active;History.UsingMenu=groups[main].Text("now")==Menu;
        bool changed=false;
        foreach(var feed in plan.Feeds.Values.Where(f=>f.Issue==""&&f.Count>0)){
            if(Settings.Counts.GetValueOrDefault(feed.Id)==feed.Count)continue;
            Settings.Counts[feed.Id]=feed.Count;changed=true;
        }
        if(changed)Settings.Store();
        foreach(var key in History.ServiceOwned.Keys.Where(k=>!Settings.Platforms.Contains(k)).ToArray())History.ServiceOwned.Remove(key);
        foreach(var key in serviceCache.Keys.Where(k=>!Settings.Platforms.Contains(k)).ToArray())serviceCache.Remove(key);
        History.Region=groups[Menu].Text("now");History.Store();
        Describe(v,groups,providers);
        v.Map=new(main,plan.Active,groups,await api.Call("/rules"),plan.Follow);
        ReadFollow(v.Map,action,edit);
        if(Settings.Guard&&Guard.Observe(ControlState.Read(v,groups),action)){
            v.Pending=true;v.Warning=Guard.Warning;
            v.Status=v.Warning==""?"正在确认外部设置变化…":"网络设置有变化，请在运行总览确认";
            return;
        }
        if(plan.Routes.Services.Length>0){
            v.Stage=EventKind.专线测试;
            try{await RunServices(api,v,cfg,groups,action,value,ct);}
            catch(Exception e) when(!ct.IsCancellationRequested){
                Log.Add(EventKind.专线测试,e);
                if(v.Services.TryGetValue(value.Split('\n')[0],out var failed))failed.Message=Message(e);
                else {v.Status=Message(e);return;}
            }
        }
        if(edit!=null){
            v.Status=edit.Retry?"已恢复跟随。":edit.Enable?"已跟随优选。":edit.Current!=Menu?"已保留当前选择，停止跟随。":
                groups[edit.Group].Text("now")==edit.Previous?"已恢复原选择。":"已取消跟随，保留内核当前选择。";
            return;
        }
        if(action.StartsWith("route-",StringComparison.Ordinal)){
            v.Map=new(main,plan.Active,await api.Groups(),await api.Call("/rules"),plan.Follow);
            CheckLateChange(v,action);
            v.Status=v.Services.GetValueOrDefault(value.Split('\n')[0])?.Message??"应用规则已更新。";return;
        }
        if(v.Mode!="rule"||!History.UsingMenu){Log.Add(EventKind.选择待机);v.Status="当前为其他策略，综合优选待机。";}
        else if(v.Region!=""&&plan.Members.TryGetValue(v.Region,out var names)){
            v.Stage=EventKind.综合选线;
            await Optimize(api,v,cfg,names,ct);
        }
        v.Stage=EventKind.查询出口;
        if(v.Mode=="rule"){
            v.Map=new(main,plan.Active,await api.Groups(),await api.Call("/rules"),plan.Follow);
            CheckLateChange(v,action);
        }
        v.Info=await Lookup.Get(api,rt,action is "refresh" or "region" or "pick");
    }
    void ImportBudget(string root,JsonObject groups)
    {
        var path=Path.Combine(Local,"VergeQualityDesktop",LegacyDigest(root.ToLowerInvariant()),"state.json");
        if(!File.Exists(path))return;
        var s=JsonNode.Parse(File.ReadAllBytes(path));History.Day=s.Text("day");History.Used=s.Num("used");
        if(s?["owned"] is JsonObject owned)foreach(var (r,n) in owned)
            if(n!=null&&groups[r].Text("fixed")==n.ToString())History.Owned[r]=n.ToString();
        History.Store();
    }
    void Describe(View v,JsonObject groups,JsonObject providers)
    {
        var active=v.Mode=="global"?groups["GLOBAL"].Text("now"):v.Mode=="direct"?"DIRECT":groups[v.Main].Text("now");
        v.Region=active==Menu?groups[Menu].Text("now"):"";
        v.Node=v.Region==""?active:groups[v.Region].Text("now");v.Used=History.Used;
        v.Health=History.Health(providers,groups);
        if(v.Plan!.Members.TryGetValue(v.Region,out var members)){
            v.Pin=groups[v.Region].Text("fixed");
            v.ManualPin=v.Pin!=""&&v.Pin!=History.Owned.GetValueOrDefault(v.Region);
            var live=members.Where(v.Health.ContainsKey).Select(n=>v.Health[n]).ToList();
            v.Total=members.Length;v.Live=live.Count;v.Scores=History.Rank(live);
        }
    }
    public async Task Release(){
        try{
            if(Settings.DeviceSalt!=""&&Pipe is {} api&&Record()!=null&&ClashUp())
                await PeerRule.Release(api,await api.Groups(),[],Settings.DeviceSalt);
        }finally{await ReleasePicks(true);}
    }
    internal async Task ReleasePicks(bool includePlatforms)
    {
        Guard.Reset();
        if(History.Owned.Count==0&&History.ServiceOwned.Count==0||Record() is not Manifest record||!ClashUp())return;
        using var api=new Api(Yaml(Config(record.Root)));
        var groups=await api.Groups();
        if(includePlatforms){
            var main=Plan.Selector(Yaml(Config(record.Root)));
            foreach(var platform in Platform.Catalog){
                var service=groups[platform.Group];
                if(History.ServiceOwned.TryGetValue(platform.Name,out string? owned)&&service.Text("now")==owned&&
                    service.Text("type")=="Selector"&&service.Strings("all").FirstOrDefault()==main)
                    await api.Choose(platform.Group,main);
                History.ServiceOwned.Remove(platform.Name);
            }
            serviceCache.Clear();
        }
        foreach(var (r,n) in History.Owned.ToArray()){
            if(groups[r].Text("fixed")==n&&groups[r].Text("type")=="URLTest")await api.Choose(r,null);
            History.Owned.Remove(r);
        }
        History.Store();
        Log.Add(EventKind.交还内核);
    }
    public async Task Restore(bool uninstall)
    {
        var record=Record();
        if(record!=null){
            var path=Script(record.Root);var hash=File.Exists(path)?Hash(File.ReadAllBytes(path)):"";
            bool ours=hash!=""&&(hash==record.LastHash||hash==record.Pending);
            if(!ours&&hash!=""&&Decode(File.ReadAllBytes(path)).Contains("VQ4-"))
                throw new Notice("脚本被手动编辑，请先在 Clash 中移除优选代码，备份将保留。");
            if(!ours&&hash!=""&&hash!=record.OriginalHash&&File.Exists(FileAt("original.js"))&&!Blank(Decode(File.ReadAllBytes(FileAt("original.js")))))
                throw new Notice("Clash 和备份中均有自定义脚本。请在数据目录检查 original.js，手动合并并移出该备份后再卸载。");
            if(ours){
                var backup=File.ReadAllBytes(FileAt("original.js"));Ensure(Hash(backup)==record.OriginalHash,"原始脚本备份校验失败。");
                if(ClashUp()&&File.Exists(Config(record.Root))){
                    var cfg=Yaml(Config(record.Root));using var api=new Api(cfg);var groups=await api.Groups();
                    if(groups.ContainsKey(Menu)){
                        var clean=new Plan().Merge(cfg,await api.Call("/configs"));var main=Plan.Selector(clean);
                        await Speed.Verify(record.Core,record.Root,clean);
                        await Release();
                        var candidates=groups[main].Strings("all").Where(x=>x!=Menu).ToArray();
                        if(groups[main].Text("now")==Menu&&candidates.Length>0)
                            await api.Choose(main,candidates.Contains(record.Previous)?record.Previous:candidates[0]);
                        var profile=Yaml(Path.Combine(record.Root,"profiles.yaml")).Text("current");
                        var saved=Settings.Follow.GetValueOrDefault(profile);
                        await api.Apply(clean);
                        var restored=await api.Groups();
                        Ensure(!restored.ContainsKey(Menu),"内核还未完成还原，请重试。");
                        foreach(var (name,group) in groups){
                            if(!RouteMap.Eligible(name,main)||group.Text("type")!="Selector"||restored[name].Text("type")!="Selector")continue;
                            var prior=group.Text("now");
                            if(prior==Menu)prior=saved?.GetValueOrDefault(name)??"";
                            if(prior!=""&&restored[name].Strings("all").Contains(prior)&&restored[name].Text("now")!=prior)
                                await api.Choose(name,prior);
                        }
                        Settings.RestoredConfig=Hash(cfg.ToJsonString());
                    }
                }
                Ensure(Hash(File.ReadAllBytes(path))==hash,"还原期间脚本发生变化，已停止。");Write(path,backup);
            }
            File.Delete(FileAt("managed.json"));File.Delete(FileAt("original.js"));
        }
        Guard.Reset();Settings.Follow.Clear();Settings.Paused=false;Settings.Disabled=true;Settings.Store();
        if(uninstall){
            if(!TestMode)Options.Startup(0);
            if(Directory.Exists(Home))Directory.Delete(Home,true);
        }
    }
}
