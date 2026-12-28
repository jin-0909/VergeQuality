using Windows.Storage.Pickers;
using WinRT.Interop;
namespace VergeQuality4;

internal sealed partial class Dashboard
{
    bool processes;
    string expandedPlatform="";
    int category;
    void RoutesPage(View v){
        void Tab(int id){processes=id==1;management=id==2;Paint();Scroll.ChangeView(null,0,null);if(id!=0)app.Sample();}
        Body.Children.Add(Line(Btn("平台优选",()=>Tab(0),!processes&&!management),Btn("应用与进程",()=>Tab(1),processes),Btn("分流管理",()=>Tab(2),management)));
        if(!v.Ready||v.Mode!="rule"){
            var tip=!v.Ready?"设置会保存，恢复管理后生效。":"请切换到规则模式。";
            Card(Row(Note(tip),v.Ready?Btn("切换规则模式",()=>app.Run("mode","rule")):Btn("打开设置",()=>Open(5))));
        }
        if(processes){
            if(v.Map?.ProcessBarrier==true)Card(Note("⚠ 原订阅含优先规则，部分连接可能先命中。请在分流管理核对。"));
            ProcessPage(v);return;
        }
        if(management){ManageRoutes(v);return;}
        var sections=new[]{"全部平台","已开启"}.Concat(Platform.Catalog.Select(s=>s.Section).Distinct()).ToArray();
        var filter=Filter(sections,category,"平台分类");filter.Width=132;
        filter.SelectionChanged+=(_,_)=>{if(filter.SelectedIndex>=0&&filter.SelectedIndex!=category){category=filter.SelectedIndex;Paint();}};
        var usage=Btn($"今日检测 {v.ServiceUsed} / {app.Options.ServiceLimit}",LimitDialog,false,true);
        ToolTipService.SetToolTip(usage,"调整每日检测上限");
        Body.Children.Add(Row(Line(filter,Note($"已开启 {app.Options.Platforms.Count} 项")),usage));
        var sites=Platform.Catalog.Where(s=>category==0||(category==1?app.Options.Platforms.Contains(s.Name):s.Section==sections[category]));
        if(!sites.Any())Card(Note("还没有开启的平台。"));
        foreach(var section in sites.GroupBy(s=>s.Section)){
            var sectionRows=Stack();sectionRows.Spacing=4;
            foreach(var site in section){
                var name=site.Name;
                bool enabled=app.Options.Platforms.Contains(name);
                var state=v.Services.GetValueOrDefault(name);
                var open=expandedPlatform==name;
                var toggle=Toggle(enabled,on=>{
                    if(on)expandedPlatform=name;
                    app.SavePolicy(o=>{if(on)o.Platforms.Add(name);else o.Platforms.Remove(name);},on?"route-on":"route-off",name);
                });
                toggle.MinWidth=44;toggle.OnContent=toggle.OffContent="";
                ToolTipService.SetToolTip(toggle,(enabled?"关闭":"开启")+name+" 独立优选");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle,name+" 独立优选");
                string detail=!enabled?"":state==null?"等待同步":!state.Active?"等待规则模式":
                    (state.Node==""?"暂随主策略":state.Node)+(state.Manual?" · 已固定":state.Connected?" · 使用中":"");
                if(enabled&&v.Map?.Conflicts.TryGetValue(name,out var issue)==true)detail="⚠ 规则冲突 · "+issue;
                var title=Txt(name,14,true);
                var entry=Disclosure(Logo(site),enabled?Stack(title,Txt(detail,12,false,true)):title,open,()=>{expandedPlatform=open?"":name;Paint();});
                ToolTipService.SetToolTip(entry,enabled?"查看检测结果":"跟随原规则，点此查看范围");
                sectionRows.Children.Add(Row(entry,toggle));
                if(!open)continue;
                var options=Btn("选择范围",()=>ServiceSettings(site));
                var tests=Btn("立即检测",()=>app.Run("route-test",name),true);
                tests.IsEnabled=enabled&&v.Ready&&v.Mode=="rule"&&!app.Busy&&!v.Pending;
                var commands=Line(tests,options);
                if(state?.Manual==true)commands.Children.Add(Btn("恢复自动",()=>app.Run("route-auto",name)));
                var info=Btn(Glyph("\uE946"),()=>{},false,true);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(info,"匹配域名与选线说明");
                ToolTipService.SetToolTip(info,"匹配域名与选线说明");
                var help=Stack(H("匹配域名"),Note(string.Join("、",site.Domains)),
                    Note("进程规则优先。原有拦截规则保留。"),
                    Note(site.Section is "影音" or "开发"?"参考响应、稳定性和下载速度。":"参考响应和稳定性。"),
                    Note("公开页面可达不代表可登录或播放。"));
                help.MaxWidth=305;help.Spacing=10;
                info.Flyout=new Flyout{Content=help};
                var body=Stack(Row(commands,info));
                body.Margin=new Thickness(44,0,8,10);body.Spacing=6;
                if(state!=null){
                    body.Children.Add(Note(state.Message+(state.At>0?"  "+Stamp(state.At):"")));
                    var backups=state.Backups;
                    foreach(var t in state.Tests){
                        string result=t.Passed?$"{t.Ms} ms":t.Status==0?"未连通":"HTTP "+t.Status;
                        var use=Btn("固定",()=>PinPlatform(site,t.Node),false,true);
                        use.IsEnabled=tests.IsEnabled&&t.Passed&&History.Now-state.At<1800;
                        var marker=state.Node==t.Node?"当前 · ":backups.Contains(t.Node)?"备用 · ":"";
                        body.Children.Add(Row(Txt(marker+t.Node,13,state.Node==t.Node,false,true),Line(Note(result),use)));
                    }
                }
                sectionRows.Children.Add(body);
            }
            Card(H(section.Key),sectionRows);
        }
    }
    async void LimitDialog(){
        int[] limits=[144,288,576,1152,2016,4032];
        var field=Filter(limits.Select(n=>$"{n} 次 / 天").ToArray(),Math.Max(0,Array.IndexOf(limits,app.Options.ServiceLimit)),"每日上限");
        await Edit("平台检测上限",Stack(field,Note("每测一个节点计一次，失败也计入。所有平台共享，每天重置。")),
            ()=>o=>o.ServiceLimit=limits[field.SelectedIndex],"route-process");
    }
    async void PinPlatform(Platform site,string node){
        if(await Confirm("固定 "+site.Name+" 线路",node+"\n新连接将使用此节点，自动换线暂停。"))
            app.Run("route-pick",site.Name+"\n"+node);
    }
    async void ServiceSettings(Platform site){
        var policy=app.Options.ServicePrefs.GetValueOrDefault(site.Name)??new();
        var plan=app.State.Plan;
        var ids=new[]{""}.Concat(plan?.Feeds.Keys.AsEnumerable()??[]).Append(policy.Source).Distinct().ToArray();
        var sources=ids.Select(id=>id==""?"全部订阅":plan?.Feeds.GetValueOrDefault(id)?.Title??"原订阅不可用").ToArray();
        var areas=new[]{""}.Concat(plan?.AreaOf.Values.AsEnumerable()??[]).Append(policy.Area).Distinct().ToArray();
        var feed=Filter(sources,Array.IndexOf(ids,policy.Source),"候选订阅");
        var area=Filter(areas.Select(a=>a==""?"全部地区":a).ToArray(),Array.IndexOf(areas,policy.Area),"候选地区");
        int[] times=[15,30,60,120];
        var interval=Filter(times.Select(m=>m+" 分钟").ToArray(),Math.Max(0,Array.IndexOf(times,policy.Interval)),"检测间隔");
        var rate=Input("倍率上限（0 不限）",policy.Rate);
        await Edit(site.Name+" · 自动选线",Stack(Note("候选订阅"),feed,Note("候选地区"),area,
            Columns(Stack(Note("检测间隔"),interval),rate),Note("限制倍率会排除未知倍率。没有合适节点时保留原出口。")),()=>{
                var next=new ServicePolicy(ids[feed.SelectedIndex],areas[area.SelectedIndex],Parse(rate,0,100),times[interval.SelectedIndex]);
                return o=>o.ServicePrefs[site.Name]=next;
            },"route-test",site.Name);
    }
    void ProcessPage(View v){
        Card(Row(H("应用分流"),Line(Btn("选择 EXE",PickExe),Btn("添加进程",()=>EditProcess(""),true))),
            Note(v.ProcessOff?"请先在 Clash 开启进程识别。":"同名进程共用规则，仅对新连接生效。"));
        var items=Stack();items.Spacing=8;
        foreach(var (name,proxy) in app.Options.Processes.OrderBy(e=>e.Key)){
            items.Children.Add(Row(Txt(name,14,true,false,true),Line(Note(proxy?"代理":"直连"),Btn("修改",()=>EditProcess(name)),
                Btn("移除",()=>RemoveProcess(name),false,true))));
        }
        if(items.Children.Count==0)items.Children.Add(Note("暂未添加。也可在「应用连接」中设置。"));
        Card(H("已设置"),items);
        activeApps=Stack();activeNames=[];
        Card(H("活动应用"),activeApps);
    }
    StackPanel? activeApps;
    string[] activeNames=[];
    void UpdateActiveApps(Snapshot snapshot){
        if(activeApps==null)return;
        var recent=snapshot.Flows.Select(f=>f.App).Where(Routing.ValidProcess).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(a=>!app.Options.Processes.Keys.Contains(a,StringComparer.OrdinalIgnoreCase)).Order().Take(20).ToArray();
        if(activeApps.Children.Count!=0&&activeNames.SequenceEqual(recent))return;
        activeNames=recent;activeApps.Children.Clear();
        if(recent.Length==0)activeApps.Children.Add(Note("暂无其他活动应用。"));
        foreach(string name in recent)activeApps.Children.Add(Row(Txt(name),Btn("设置分流",()=>EditProcess(name),false,true)));
    }
    async void PickExe(){
        if(Program.Preview)return;
        try{
            var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add(".exe");
            var file=await picker.PickSingleFileAsync();
            if(file!=null)EditProcess(file.Name);
        }catch{Bottom.Text="无法打开文件选择器。";}
    }
    async void EditProcess(string name){
        var o=app.Options;
        var original=o.Processes.Keys.FirstOrDefault(n=>n.Equals(name,StringComparison.OrdinalIgnoreCase));
        var input=Input("进程名",Routing.ValidProcess(name)?name:"");input.MaxLength=160;input.PlaceholderText="例如 msedge.exe";
        input.IsReadOnly=original!=null;
        var policy=Filter(["跟随原规则","代理","直连"],original==null?0:o.Processes[original]?1:2,"网络策略");
        var fields=Stack();
        if(name==""){
            var names=new List<string>();
            if(Program.Preview)names.AddRange(app.Last.Flows.Select(f=>f.App));
            else foreach(var process in Process.GetProcesses()){
                using(process)try{names.Add(process.ProcessName+".exe");}catch{}
            }
            var running=Filter(new[]{"从运行中的进程选择"}.Concat(names.Where(Routing.ValidProcess)
                .Distinct(StringComparer.OrdinalIgnoreCase).Order()).ToArray(),0,"运行中的进程");
            running.SelectionChanged+=(_,_)=>{if(running.SelectedIndex>0)input.Text=(string)running.SelectedItem;};
            fields.Children.Add(running);
        }
        fields.Children.Add(input);fields.Children.Add(Note("网络策略"));fields.Children.Add(policy);
        fields.Children.Add(Note("代理走当前优选组。进程规则优先于平台，影响所有标签页。"));
        await Edit("应用分流",fields,()=>{
            string key=input.Text.Trim();
            Ensure(Routing.ValidProcess(key),"请输入有效的 .exe 进程名。");
            var prior=o.Processes.Keys.FirstOrDefault(n=>n.Equals(key,StringComparison.OrdinalIgnoreCase));
            Ensure(prior==null||original!=null,"该进程已有规则，请在「已设置」中修改。");
            Ensure(prior!=null||policy.SelectedIndex!=0,"请选择代理或直连。");
            Ensure(prior!=null||o.Processes.Count<128,"最多添加 128 个进程。");
            int mode=policy.SelectedIndex;
            return options=>{if(prior!=null)options.Processes.Remove(prior);if(mode>0)options.Processes[key]=mode==1;};
        },"route-process");
    }
    async void RemoveProcess(string name){
        if(await Confirm("移除进程规则",name+" 将跟随原规则。"))app.SavePolicy(o=>o.Processes.Remove(name),"route-process");
    }
    internal void DemoPage(int page){
        if(!Program.Preview)return;
        if(page is 2 or 8)regions.Preview(page==8?Prefix+"日本":"");
        if(page is 6 or 9)expandedPlatform=page==9?"ChatGPT":"";
        processes=page==7;management=page==10;if(management)draft=lookup="youtube.com";
        Open(page switch{7 or 9 or 10=>6,8=>2,_=>page});
    }
}
