using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
namespace VergeQuality4;
public partial class App : Application {
    internal readonly Engine Engine=new();
    internal Options Options=>Engine.Settings;
    internal View State=new();
    internal Native Tray=null!;
    internal bool Quitting,Busy;
    internal bool CanControl=>State.Online&&!State.Old&&!Busy&&!HotspotChanging;
    string notice="";
    string working="正在同步…";
    internal string Message=>Quitting?"正在交还内核选线…":Busy?working:notice!=""?notice:State.Status;
    Dashboard main=null!;
    Quick? panel;
    MonitorData meter=new();
    internal Snapshot Last=new([],0,0,0);
    DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    long nextSync,nextWatch,nextSample;
    bool sampling,watching;
    string alerted="",followAlert="";
    public App(){
        InitializeComponent();
        UnhandledException+=(_,e)=>{
            Engine.Log.Add(EventKind.界面,e.Exception);
            if(Program.Preview)File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"preview-error.txt"),e.Exception.ToString());
        };
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args) {
        try{
            if(!Program.Preview){
                Engine.Log.Enable(Options.Diagnostics);
                Engine.Log.Add(EventKind.启动);
                Engine.Lookup.Log=Engine.Log;
            }
            main=new Dashboard(this);
            Tray=new Native(main,id=>main.DispatcherQueue.TryEnqueue(()=>Action(id)));
            if(Program.Preview){Preview();return;}
            if(!Program.Silent)Open(0);
            timer.Tick+=(_,_)=>Tick();timer.Start();Tick();
        }catch(Exception ex){
            Engine.Log.Add(EventKind.启动,ex);
            if(Program.Preview)File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"preview-error.txt"),ex.ToString());
            else if(!Program.Silent)Native.Alert("无法打开主界面："+ex.Message);
            Environment.ExitCode=1;Exit();
        }
    }
    void Tick(){
        if(Program.Stop!.WaitOne(0)){Quit();return;}
        if(Program.Wake!.WaitOne(0))Open(0);
        long t=Environment.TickCount64;
        CheckHotspot(t);
        CheckPeers(t);
        if(t>nextWatch&&!Busy){
            nextWatch=t+8000;
            if(State.Online!=Engine.ClashUp()||State.Old!=Engine.OldUp())nextSync=0;
            else if(t<nextSync&&State.Ready&&(Options.Guard||State.Map?.Saved.Count>0)&&!watching)Watch();
        }
        if(t>=nextSync&&!Busy)Run();
        if(t>=nextSample)Sample();
    }
    async void Watch(){
        watching=true;
        var before=State;
        try{
            if(await Task.Run(()=>Engine.Changed(before))&&before==State&&!Busy&&!Quitting)Run("watch");
        }catch(Exception ex){Engine.Log.Add(EventKind.监视设置,ex);nextSync=0;}
        finally{watching=false;}
    }
    void Action(int id){
        if(Quitting)return;
        if(id==0){panel??=new Quick(this);panel.Toggle();}
        if(id==1)Open(0);if(id==2)Open(5);if(id==3)Quit();
        if(id==4)Open(4);
        if(id==5)Open(0);
        if(id==6)ManageRoutes();
    }
    internal void Open(int page){panel?.HidePanel();main.Open(page);}
    internal void Picker(){panel?.HidePanel();main.Picker();}
    internal void ManageRoutes(){panel?.HidePanel();main.OpenRoutes();}
    internal void Platforms(){panel?.HidePanel();main.OpenPlatforms();}
    internal void SavePolicy(Action<Options> update,string action="policy",string value=""){
        if(Quitting||Program.Preview)return;
        if(Busy){Paint();return;}
        try{
            var copy=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(Options))!;
            update(copy);copy.Store();Engine.Settings=copy;
            if(action=="devices"){
                if(!copy.DeviceRouting)Engine.Clients=PeerSnapshot.Empty;
                nextPeers=0;
            }
            Run(action,value);
        }catch(Exception e){Engine.Log.Add(EventKind.偏好设置,e);notice=Engine.Message(e);Paint();}
    }
    internal void ToggleFeed(Subscription feed,bool enabled){
        SavePolicy(o=>o.Sources[feed.Id]=feed.Policy with{Off=!enabled});
    }
    void Reminders(){
        if(!Options.Notify||State.Plan==null||Quitting)return;
        int due=0;
        foreach(var f in State.Plan.Feeds.Values){
            if(f.Alert=="")continue;
            var key=$"{DateTime.Today:yyyyMMdd}:{(f.Issue!=""?"issue":f.Hold!=""?"hold":"warn")}";
            if(Options.Notified.GetValueOrDefault(f.Id)==key)continue;
            Options.Notified[f.Id]=key;due++;
        }
        if(due>0){Tray.Warn(due);try{Options.Store();}catch{notice="订阅提醒记录未保存。";}}
    }
    internal void Mask(){if(Busy)return;Options.Private=!Options.Private;if(!Program.Preview)Options.Store();Paint();}
    void Paint(){if(main.VisibleNow)main.Paint();if(panel?.VisibleNow==true)panel.Paint();}
    internal async void Run(string action="",string value=""){
        if(Quitting||Busy||Program.Preview)return;
        if(HotspotChanging||Sharing.Enabled&&(action=="tun"&&value=="off"||action=="revert"&&Engine.Guard.Baseline?.Tun==false)){
            notice=HotspotChanging?"正在处理热点，请稍候。":"请先关闭热点绑定，再关闭 TUN。";
            nextSync=Environment.TickCount64+2000;Paint();return;
        }
        working=action is "route-test" or "route-on" or "route-auto"?"正在检测 "+value+"，请稍候…":"正在同步…";
        Busy=true;notice="";if(main.VisibleNow)main.Status();if(panel?.VisibleNow==true)panel.Paint();
        try{
            if(action!=""&&action!="watch")Engine.Log.Add(EventKind.操作开始,stage:Journal.Action(action));
            if(action=="budget"){
                int budget=int.Parse(value);
                Ensure(budget is >=0 and <=1024,"请输入 0 至 1024 之间的整数。");
                Options.Budget=budget;Options.Store();
                if(budget==0)await Task.Run(()=>Engine.ReleasePicks(false));
            }else if(action=="guard"){
                Options.Guard=value=="on";Options.Store();Engine.Guard.Reset();
            }else if(action=="pause"){
                if(!Options.Paused)await Task.Run(Engine.Release);
                Options.Paused=!Options.Paused;Options.Store();
            }else if(action=="restore")await Task.Run(()=>Engine.Restore(false));
            else if(action is "mode" or "proxy" or "tun"){
                if(Engine.Pipe==null||State.Old)return;
                await Task.Run(()=>Engine.Switches.Change(Engine.Pipe,action,value,State));
            }
            if(action==""&&Options.Startup()==2&&!Engine.ClashUp()&&!main.VisibleNow)State=new(){Status="跟随 Clash 待机中"};
            else{
                var next=await Task.Run(()=>Engine.Refresh(action,value));
                if((action=="group"||action.StartsWith("route-",StringComparison.Ordinal))&&next.Ready&&next.Node==State.Node&&next.Mode==State.Mode)
                    next.Info??=State.Info;
                State=next;
            }
        }catch(Exception ex){
            Engine.Log.Add(Journal.Action(action),ex);
            notice=Engine.Message(ex);
            if((action is "tun" or "proxy")&&!Quitting)State=await Task.Run(()=>Engine.Refresh());
        }
        finally{
            Busy=false;nextSync=peerSync?0:Environment.TickCount64+(State.RecheckFollow?1000:State.Pending&&State.Warning==""?3000:State.Ready?60000:15000);
            peerSync=false;
            if(State.Warning!=""&&State.Warning!=alerted&&!Quitting)Tray.Warn();
            else if(!Quitting&&!State.RecheckFollow&&State.Ready&&State.Mode=="rule"&&State.Map is {} map&&map.Interrupted.Length>0){
                var issue=Hash(JsonSerializer.Serialize(new{map.Profile,Groups=map.Interrupted}));
                if(followAlert!=issue)Tray.FollowWarning(map.Interrupted.Length);
                followAlert=issue;
                Reminders();
            }
            else if(State.Warning=="")Reminders();
            if(State.Ready&&State.Map?.Interrupted.Length==0)followAlert="";
            alerted=State.Warning;
            if(!Quitting)Paint();
        }
    }
    internal void ResetMeter(){
        if(!main.VisibleNow&&panel?.VisibleNow!=true){meter=new();Last=new([],0,0,0);}
    }
    internal async void Sample(){
        if(sampling||Quitting||Program.Preview||!State.Online||Engine.Pipe is not Api api||(!main.VisibleNow&&panel?.VisibleNow!=true))return;
        sampling=true;var source=meter;nextSample=Environment.TickCount64+950;
        try{
            bool showPanel=panel?.VisibleNow==true;
            bool detail=showPanel||main.Detail;
            bool filter=(!showPanel||panel!.OnlyProxy)&&(!main.VisibleNow||main.OnlyProxy);
            var (current,rt,proxy)=await Task.Run(async ()=>(await source.Read(api,detail,filter),await api.Call("/configs"),Gateways.ProxyOn()));
            if(Quitting||source!=meter)return;
            Last=current;if(main.VisibleNow)main.Traffic(current);panel?.Traffic(current);
            if(!Busy&&(State.Mode!=rt.Text("mode")||State.Proxy!=proxy||State.Tun!=rt["tun"].Flag("enable")))Run();
        }catch(Exception ex){Engine.Log.Add(EventKind.连接采样,ex);nextSample=Environment.TickCount64+4000;}
        finally{sampling=false;}
    }
    internal async void Quit(){
        if(Quitting)return;Quitting=true;timer.Stop();panel?.HidePanel();main.Status();
        Engine.Lifetime.Cancel();
        if(!Program.Preview)await ReleaseHotspot();
        while(Busy)await Task.Delay(60);
        try{if(!Program.Preview)await Task.Run(Engine.Release);Engine.Log.Add(EventKind.退出);}
        catch(Exception ex){Engine.Log.Add(EventKind.退出,ex,EventKind.交还内核);if(!Program.Silent)Native.Alert(Options.DeviceSalt==""?
            "内核无法连接，未能解除固定。请在 Clash 中检查当前地区的节点。":
            "未能确认设备线路和节点已释放。请在 Clash 中检查分组，必要时重新应用订阅。");}
        Tray.Dispose();panel?.Close();main.Close();Exit();
    }
    async void Preview(){
        try{
            var plan=new Plan();plan.Sources.Add("示例机场",24);plan.Sources.Add("示例订阅",24);
            int j=0;
            foreach(var label in plan.Sources.Keys){
                plan.Feeds[label]=new(){Id=label,Label=label,Updated=History.Now-2700,Count=24,Included=24,
                    Total=200L<<30,Used=(j==0?65L:186L)<<30,Expiry=History.Now+(j==0?75:9)*86400,
                    Reset=DateTime.Today.AddDays(4+j),Policy=new(Reserve:j==1)};
                j++;
            }
            plan.Active="示例机场";
            foreach(var area in new[]{"日本","新加坡","香港","美国","台湾","德国","英国","法国"}){
                var nodes=Enumerable.Range(1,6).Select(i=>$"[{(i%2==0?"示例机场":"示例订阅")}] {area}高速 {i:00} · BGP").ToArray();
                plan.Members[Prefix+area]=nodes;
                foreach(var n in nodes){
                    plan.Nodes[n]=new();plan.AreaOf[n]=area;plan.SourceOf[n]=n.Split(']')[0][1..];
                    plan.Inventory[n]=new(n,n,plan.SourceOf[n],area,1,new(Favorite:n.Contains("04")),"");
                }
            }
            foreach(string group in new[]{All,Fast,Manual})plan.Members[group]=plan.Nodes.Keys.ToArray();
            State=new(){Region=Prefix+"日本",Node="[示例机场] 日本高速 04 · BGP",Ready=true,Installed=true,Managed=true,Mode="rule",
                Online=true,Proxy=true,Tun=true,Version="v1.19.35",Status="综合优选中",Plan=plan,Total=6,Live=5,Used=8,Downloaded=8032233,
                Reason="当前节点综合分最高。",ProbeStatus="本轮采样 4 条",
                Info=JsonNode.Parse("""{"ip":"203.0.113.18","time":"20:36:05","risk":{"risk_score":5,"is_datacenter":true},"location":{"country_code":"JP","city":"东京","timezone":"Asia/Tokyo"},"isp":{"isp":"Example","asn":"AS65535","org":"Example Networks"}}""")!.AsObject()};
            State.Main="Final";
            var sampleGroups=new JsonObject();
            void Group(string group,string next)=>sampleGroups[group]=new JsonObject{["type"]="Selector",["now"]=next,["all"]=ArrayOf([next])};
            Group("Final",Menu);Group(Menu,State.Region);Group(State.Region,State.Node);
            Group("手动线路","[示例订阅] 美国高速 01");Group("GlobalMedia","手动线路");Group("Apple",Menu);
            Group("VQ4 · ChatGPT",State.Node);Group("VQ4 · GitHub",plan.Members[State.Region][0]);
            var sampleRules=new JsonArray();
            foreach(var site in Platform.Catalog.Where(s=>sampleGroups.ContainsKey(s.Group)))
                foreach(var domain in site.Domains)sampleRules.Add(new JsonObject{["type"]="DomainSuffix",["payload"]=domain,["proxy"]=site.Group});
            sampleRules.Add(new JsonObject{["type"]="DomainSuffix",["payload"]="youtube.com",["proxy"]="GlobalMedia"});
            sampleRules.Add(new JsonObject{["type"]="Match",["proxy"]="Final"});
            State.Map=new(State.Main,plan.Active,sampleGroups,new JsonObject{["rules"]=sampleRules},new(){{"Apple","手动线路"}});
            var demo=new History();int iNode=0;
            foreach(var n in plan.Members[State.Region].OrderBy(n=>n!=State.Node).Take(5)){
                State.Health[n]=new(n,68+iNode*11,2+iNode,44-iNode*2);
                if(iNode<4)demo.Tests[n]=new(History.Now-60,32.8-iNode*5,.1*iNode,"");
                iNode++;
            }
            State.Samples=demo.Tests;State.Ranked=State.Scores=demo.Rank(State.Health.Values);
            State.Candidates=State.Health.Keys.ToArray();State.Backups=State.Candidates.Skip(1).Take(2).ToArray();
            State.Changes=[new(History.Now,State.Region,State.Backups[0],State.Node,State.Reason)];
            var rows=new[]{"msedge.exe","chrome.exe","Telegram.exe","Steam.exe","Discord.exe","其他应用"}.Select((name,i)=>new Flow(name,"example.com","TCP",i%2==0?"东京":"DIRECT",200,10,524288/(i+1),51876/(i+1),i%2==0)).ToList();
            rows.Add(new("msedge.exe","example.org","TCP","DIRECT",200,10,0,0,false));
            Last=new(rows,20,1048576*8.62,333824);
            Sharing=new(true,true,true,2);
            Open(0);await Task.Delay(500);await Capture(main.Surface,"overview");
            Action(0);await Task.Delay(500);
            for(int i=0;i<30;i++)panel!.Traffic(new(rows,20,1048576*(i==29?8.62:4+2*Math.Sin(i*.91)+2*Math.Cos(i*2.5)),333824));
            await Task.Delay(250);await Capture(panel!.Surface,"quick");
            panel.TestHover();await Task.Delay(250);await Capture(panel.Surface,"hover");
            panel.TestPage("apps",false);await Task.Delay(380);panel.Traffic(Last);await Capture(panel.Surface,"connections");
            panel.TestPage("feeds");await Task.Delay(280);await Capture(panel.Surface,"feeds");
            panel.TestPage("hotspot");await Task.Delay(280);await Capture(panel.Surface,"hotspot");
            panel.TestPage("modes");panel.TestPage("regions");panel.HidePanel();
            Options.Platforms.UnionWith(["ChatGPT","GitHub"]);
            Options.Processes["Example.exe"]=false;Options.Processes["ExamplePlayer.exe"]=true;
            State.Services["ChatGPT"]=new(){Active=true,Node=State.Node,Message="当前线路检测通过。",At=History.Now-120,
                Tests=[new(State.Node,200,186),new(State.Backups[0],200,221),new(State.Backups[1],403,282)]};
            State.Services["GitHub"]=new(){Active=true,Node=State.Backups[0]};
            State.ServiceUsed=12;
            panel.Toggle();panel.TestPage("platforms");await Task.Delay(280);await Capture(panel.Surface,"routes");panel.HidePanel();
            foreach(int index in new[]{1,2,8,3,4,6,9,7,10,5}){
                main.DemoPage(index);await Task.Delay(300);
                if(index==10)await Capture(main.Surface,"management");
                if(index==8||index==9)await Capture(main.Surface,index==8?"nodes":"tests");
                if(index==2||index==3)await Capture(main.Surface,index==2?"regions":"scores");
                if(index==4)await Capture(main.Surface,"subscriptions");
                if(index==6||index==7)await Capture(main.Surface,index==6?"platforms":"processes");
            }
            await Capture(main.Surface,"settings");
            var normal=State.Map;
            sampleGroups["手动线路"]!["all"]=ArrayOf(["[示例订阅] 美国高速 01",Menu]);
            var example=sampleRules.DeepClone().AsArray();
            for(int i=0;i<574;i++)example.Insert(0,new JsonObject{["type"]="Domain",["payload"]=$"sample{i}.example",["proxy"]="手动线路"});
            State.Map=new(State.Main,plan.Active,sampleGroups,new JsonObject{["rules"]=example},new(){{"Apple","手动线路"},{"手动线路","示例原选择"}});
            main.OpenRoutes();await Task.Delay(350);await Capture(main.Surface,"follow");
            State.Map=normal;Open(5);
            Options.DeviceRouting=true;
            Options.Devices["feed01"]=new("示例手机","region",Prefix+"美国");
            Options.Devices["feed02"]=new("示例平板","direct");
            Engine.Clients=new([new("feed01","192.168.137.21","TUN",3),new("feed02","192.168.137.36")],"example","192.168.137.1");
            plan.Devices=PeerRule.Build(Options,Engine.Clients,plan,State.Main);
            main.ShowDevices();await Task.Delay(350);await Capture(main.Surface,"devices");
            main.ShowDevices(false);
            await main.DemoReport();await Task.Delay(260);await Capture(main.Surface,"diagnostics");
            State.Warning="系统代理：开启 → 关闭";State.Pending=true;State.Proxy=false;State.Managed=false;
            State.Status="网络设置有变化，请在运行总览确认";State.Reason=State.ProbeStatus="";
            Open(0);await Task.Delay(320);await Capture(main.Surface,"guard");
            State.Warning="";State.Pending=false;State.Status="综合优选中";
            Open(2);await main.CheckNarrow();await Capture(main.Surface,"narrow");
        }catch(Exception ex){File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"preview-error.txt"),ex.ToString());Environment.ExitCode=1;}
        Quit();
    }
    static async Task Capture(FrameworkElement root,string name){
        var target=new RenderTargetBitmap();await target.RenderAsync(root);
        var bytes=(await target.GetPixelsAsync()).ToArray();
        using var stream=new InMemoryRandomAccessStream();var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,(uint)target.PixelWidth,(uint)target.PixelHeight,96,96,bytes);
        await encoder.FlushAsync();stream.Seek(0);using var file=File.Create(Path.Combine(AppContext.BaseDirectory,name+".png"));
        await stream.AsStreamForRead().CopyToAsync(file);
    }
}
