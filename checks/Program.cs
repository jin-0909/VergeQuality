using VergeQuality4;
using static VergeQuality4.Data;
Console.OutputEncoding=Encoding.UTF8;
var pref=Yaml(Path.Combine(DefaultRoot,"verge.yaml"));
var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Clash Verge","verge-mihomo.exe");
var real=Yaml(Path.Combine(DefaultRoot,"clash-verge.yaml"));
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
    Console.WriteLine($"READ ONLY: live groups {groups.Count}, {plan.Sources.Count} sources / {plan.Nodes.Count} nodes / {plan.Members.Count} regions, health {History.Health(providers,groups).Count}");
    var b=File.ReadAllBytes(Engine.Script(DefaultRoot));if(Encoding.UTF8.GetString(b).Contains("VergeQuality 2"))Console.WriteLine("3.0 backup: "+Engine.LegacyOriginal(DefaultRoot,b).Length);
    var mon=new MonitorData();var snap=await mon.Read(api,true);Console.WriteLine($"Flows {snap.Count}, recognized {snap.Flows.Count(f=>f.App!="未识别应用")}");
    var info=await new ExitLookup().Get(api,rt,false);Console.WriteLine("IP lookup: "+(info.Text("ip")!=""));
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
    var e=new Engine();e.Settings.Config=root;
    async Task<View> Test(string a="",string val=""){
        var v=await e.Refresh(a,val);Console.WriteLine($"{a}: {v.Status} {v.Ready} {v.Plan?.Nodes.Count}");
        Ensure(v.Ready,"not ready");return v;
    }
    await Test();var api=e.Pipe!;Populate(3);await Test();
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
