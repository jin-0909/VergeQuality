namespace VergeQuality4;

internal sealed partial class Dashboard
{
    bool management;
    string draft="",lookup="";
    TextBlock? observed;
    internal void OpenPlatforms(){
        management=processes=false;Open(6);Scroll.ChangeView(null,0,null);
    }
    internal void OpenRoutes(){
        management=true;processes=false;Open(6);Scroll.ChangeView(null,0,null);
    }
    void OverviewRoutes(RouteMap map,Plan plan){
        var sites=Platform.Catalog.Where(s=>app.Options.Platforms.Contains(s.Name)||s.Name is "ChatGPT" or "YouTube" or "GitHub")
            .OrderByDescending(s=>map.Conflicts.ContainsKey(s.Name)).ThenByDescending(s=>app.Options.Platforms.Contains(s.Name)).Take(4);
        var entries=sites.Select(site=>{
            var button=Btn(Illustrated(Logo(site,20),Stack(Txt(site.Name,14,true),Note(map.Summary(site,plan)))),()=>{
                draft=lookup=site.Host;OpenRoutes();
            },false,true);
            button.HorizontalContentAlignment=button.HorizontalAlignment=HorizontalAlignment.Stretch;
            ToolTipService.SetToolTip(button,map.Conflicts.GetValueOrDefault(site.Name)??map.Lookup(site.Host).Path);
            return button;
        }).ToList();
        var rows=Stack();foreach(var row in entries.Chunk(2))rows.Children.Add(Columns(row));
        Card(Row(H("预计分流"),Btn("分流管理",OpenRoutes)),rows,Note("* 可能受进程、IP 或规则集影响，点平台查看实际连接。"));
    }
    void ObserveDomain(Snapshot snapshot){
        if(observed==null||lookup=="")return;
        var matches=snapshot.Flows.Where(f=>string.Equals(f.Host.TrimEnd('.'),lookup,StringComparison.OrdinalIgnoreCase))
            .Select(f=>$"{f.App} · {f.Rule} · {f.Path}").Distinct().ToArray();
        observed.Text=matches.Length==0?"实际连接 · 暂无该域名的活动连接":"实际连接\n"+string.Join("\n",matches);
    }
    void ManageRoutes(View v){
        if(v.Mode!="rule"||v.Map is not {} map){Card(Note("规则模式下连接内核后可查看分流。"));return;}
        var interrupted=map.Interrupted.ToHashSet();
        foreach(string name in interrupted){
            var path=map.Trace(name);
            var details=map.Now.ContainsKey(name)?"当前："+string.Join(" → ",path.Chain.Skip(1)):"当前组不可用";
            var retry=Btn("恢复跟随",()=>ChangeGroup(map,name,true),true);
            var keep=Btn("保留当前选择",()=>ChangeGroup(map,name,false));
            keep.IsEnabled=v.Ready&&!app.Busy&&!v.Pending&&RouteMap.Eligible(name,map.Main);
            retry.IsEnabled=keep.IsEnabled&&map.Restorable(name);
            if(!map.Restorable(name))details+=" · 已保护，无法自动接管";
            Card(Illustrated(Glyph("\uE7BA"),Txt(map.Interruption(name),15,true,false,true)),
                Note(details),Line(retry,keep));
        }
        var input=new TextBox{PlaceholderText="输入完整域名，如 gemini.google.com",Text=draft,MaxLength=253};
        input.TextChanged+=(_,_)=>draft=input.Text;
        var error=Note("");error.Visibility=Visibility.Collapsed;
        void Query(){
            var host=RouteMap.Domain(input.Text);
            if(host==""){error.Text="请输入域名，去掉协议、端口和路径。";error.Visibility=Visibility.Visible;return;}
            lookup=draft=host;Paint();app.Sample();
        }
        input.KeyDown+=(_,e)=>{if(e.Key==Windows.System.VirtualKey.Enter){e.Handled=true;Query();}};
        var result=Stack();
        if(lookup!=""){
            var p=map.Lookup(lookup);
            result.Children.Add(Txt("预计 · "+lookup,14,true,false,true));
            if(p.Rule is {} rule){
                result.Children.Add(Note($"第 {rule.Number} 条 · {rule.Type} {rule.Value}"+(rule.Guarded?" · 含保护条件":"")));
                result.Children.Add(Txt(p.Path,14,false,false,true));
            }
            if(p.Uncertain)result.Children.Add(Note("进程、IP 或规则集需结合实际连接确认。"));
            observed=Note("");result.Children.Add(observed);
        }
        Card(Row(H("分流查询"),Note("仅本机匹配 · 不访问网站")),Row(input,Btn("查询",Query,true)),error,result);
        foreach(var issue in map.Conflicts)Card(Txt("⚠ "+issue.Key+" 规则冲突",14,true),Note(issue.Value));
        var list=Stack();list.Spacing=14;
        foreach(var name in map.Groups){
            if(interrupted.Contains(name))continue;
            var path=map.Trace(name);
            bool saved=map.Saved.ContainsKey(name);
            var label=name==map.Main?"主策略":saved&&map.Now.GetValueOrDefault(name)!=Menu?"跟随已中断":map.Follows(name)?"跟随优选":
                map.Choices.ContainsKey(name)?"独立选择":"自动组";
            string route=map.Now.ContainsKey(name)?string.Join(" → ",path.Chain.Skip(1)):"当前不可用";
            FrameworkElement action=Note(label);
            if(name!=map.Main&&(saved||map.Choices.ContainsKey(name)&&!map.Follows(name))){
                var change=Btn(saved?"取消跟随":"跟随优选",()=>ChangeGroup(map,name,!saved));
                change.IsEnabled=v.Ready&&!app.Busy&&!v.Pending;
                if(!saved&&(path.Cycle||path.Exit is "DIRECT" or "REJECT" or "REJECT-DROP" or "PASS")){
                    action=Note("保留原策略");
                }else action=change;
            }
            var title=name+(saved?"  ·  "+label:"");
            list.Children.Add(Row(Stack(Txt(title,14,true,false,true),Note(route)),action));
        }
        Card(Row(H("策略组"),Note("仅当前订阅 · "+v.Updated.ToString("HH:mm:ss"))),list);
    }
    async void ChangeGroup(RouteMap map,string name,bool enable){
        try{
            var edit=map.Change(name,enable);
            bool keep=!enable&&edit.Current!=Menu;
            string hint=edit.Retry?$"{name} 将从「{edit.Current}」恢复到「{Menu}」。\n以后取消跟随时仍可恢复原选择：{edit.Previous}。":
                keep?$"{name} 将停止跟随并保留当前选择，不再自动恢复。":
                enable?$"{name} 将跟随「{Menu}」。\n原选择：{edit.Previous}":
                $"{name} 将取消跟随。原选择：{edit.Previous}。\n若已在 Clash 手动改选，将保留当前选择。";
            if(edit.Affected.Length>0)hint+="\n关联组："+string.Join("、",edit.Affected);
            if(await Confirm(edit.Retry?"恢复跟随":keep?"保留当前选择":enable?"跟随优选":"取消跟随",hint+"\n操作可能短暂影响连接。"))
                app.Run("group",JsonSerializer.Serialize(edit));
        }catch(Exception ex){Bottom.Text=Engine.Message(ex);}
    }
}
