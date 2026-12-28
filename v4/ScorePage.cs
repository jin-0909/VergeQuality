namespace VergeQuality4;

internal sealed partial class Dashboard
{
    int scope,sort,page;
    string query="",source="",budgetDraft="";
    internal void Picker(){
        scope=1;source=query="";page=0;
        Open(3);Scroll.ChangeView(null,0,null);
    }
    async void Unpin(View v){
        if(await Confirm("解除手动固定",v.Pin+"\n解除后将按当前组和测速设置自动选线。"))
            app.Run("unpin",v.Region+"\n"+v.Pin);
    }
    async void ChooseNode(string name){
        if(await Confirm("切换到全部节点 · 手动",name+"\n将切换主策略并停止当前组自动选线。重新选择地区或综合组即可恢复。"))
            app.Run("pick",name);
    }
    static string Decision(View v)=>string.Join("  ",new[]{v.Status,v.Reason,v.ProbeStatus}.Where(s=>s!=""));
    static string Stamp(long seconds)=>DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime.ToString("MM-dd HH:mm");
    static string Usage(View v,Options o)=>$"今日共享额度已用 {v.Used} / {o.Budget} MiB   ·   本月实际下载 {v.Downloaded/1048576d:F2} MiB";
    void Preferences(View v,Options o){
        var guard=new ToggleSwitch{IsOn=o.Guard,OnContent="开启",OffContent="关闭",MinWidth=88};
        guard.Toggled+=(_,_)=>app.Run("guard",guard.IsOn?"on":"off");
        Card(Row(H("Clash 防误触提醒"),guard),
            Note("管理期间检查系统代理、TUN、模式和规则主策略（含地区）。外部变化稳定后发出托盘提醒，可接受或恢复。不会锁定 Clash 按钮，也不会撤销手动固定。"));
        var field=new TextBox{Width=92,Text=budgetDraft==""?o.Budget.ToString():budgetDraft,MaxLength=4};
        field.TextChanged+=(_,_)=>budgetDraft=field.Text;
        var save=Btn("保存",()=>{
            if(!int.TryParse(field.Text,out int n)||n<0||n>1024){Bottom.Text="请输入 0 至 1024 之间的整数。";return;}
            if(app.Busy)return;
            budgetDraft="";app.Run("budget",n.ToString());
        },true);
        Card(H("每日下载测速上限"),Line(field,Note("MiB"),save,Btn("仅测延迟",()=>field.Text="0")),
            Note(Usage(v,o)),Note("所有订阅共享，范围 0–1024 MiB。设为 0 并保存后停止下载和 UDP 采样，交还内核低延迟优选。每次预扣 1 MiB，失败也占额度。实际下载仅统计测速样本，倍率、协议开销和健康检查另计。"));
    }
    static ComboBox Filter(string[] values,int index,string label){
        var box=new ComboBox{ItemsSource=values,SelectedIndex=index,HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,MinWidth=0};
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box,label);
        return box;
    }
    void Scores(View v){
        var plan=v.Plan;
        var scores=v.Ranked.ToDictionary(s=>s.Node);
        string StatusFor(string name){
            if(scores.TryGetValue(name,out var s))return $"{s.Points:F2} 分";
            if(!v.Health.ContainsKey(name))return "无有效健康记录";
            if(!v.Samples.TryGetValue(name,out var sample))return "待测速";
            return History.Now-sample.At>43200?"样本过期":"测速失败";
        }
        var heading=Txt(v.Node==""?"等待选择线路":v.Node,15,true,false,true);
        var tag=Txt(v.Node!=""&&plan?.Nodes.ContainsKey(v.Node)==true?StatusFor(v.Node):"其他策略",14,true);
        tag.Foreground=(Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
        var meta=$"本组 {v.Total} 条   ·   健康 {v.Live}   ·   初筛 {v.Candidates.Length}   ·   已评分 {v.Scores.Count}";
        var overview=Stack(Row(heading,tag),Note(meta),Note(Decision(v)));
        if(v.Backups.Length!=0)overview.Children.Add(Note("备用  "+string.Join("  /  ",v.Backups)));
        overview.Spacing=7;
        Card(Row(H("当前线路"),Btn("测速设置",()=>Open(5),false,true)),overview,Note(Usage(v,app.Options)));
        var filters=Filter(["当前组","全部线路","已评分","切换记录"],scope,"线路范围");
        var sources=new[]{"全部订阅"}.Concat(plan?.Sources.Keys.AsEnumerable()??[]).ToArray();
        if(!sources.Contains(source))source="";
        var from=Filter(sources,Math.Max(0,Array.IndexOf(sources,source)),"订阅来源");
        var order=Filter(["综合分优先","低延迟优先","下载优先","按名称"],sort,"排序");
        var search=new TextBox{PlaceholderText="搜索节点、地区或订阅",Text=query};
        var items=Stack();items.Spacing=8;
        var caption=Note("");
        var back=new Button{Content="上一页"};
        var more=new Button{Content="下一页"};
        var pager=Row(caption,Line(back,more));
        var hint=Note("分项上限：延迟 30、稳定性 25、下载 30、UDP 15。UDP 不可测按 50% 丢包处理；未评分线路不参与综合排名。");
        Card(Columns(filters,from,order),search,hint,pager,items);
        void Draw(){
            items.Children.Clear();
            bool logs=scope==3;
            order.IsEnabled=from.IsEnabled=!logs;
            search.Visibility=hint.Visibility=logs?Visibility.Collapsed:Visibility.Visible;
            IEnumerable<string> range=scope switch{
                0=>plan?.Members.GetValueOrDefault(v.Region)??[],
                1=>plan?.Nodes.Keys.AsEnumerable()??[],
                2=>scores.Keys,
                _=>[]
            };
            string Area(string n)=>plan?.AreaOf.GetValueOrDefault(n)??"";
            range=range.Where(n=>(source==""||plan?.SourceOf.GetValueOrDefault(n)==source)&&
                (n.Contains(query,StringComparison.OrdinalIgnoreCase)||Area(n).Contains(query,StringComparison.OrdinalIgnoreCase)));
            var sorted=sort switch{
                1=>range.OrderBy(n=>v.Health.GetValueOrDefault(n)?.Delay??double.MaxValue),
                2=>range.OrderByDescending(n=>scores.GetValueOrDefault(n)?.Test?.Mbps??-1),
                3=>range.OrderBy(n=>n),
                _=>range.OrderByDescending(n=>scores.GetValueOrDefault(n)?.Points??-1)
            };
            var names=sorted.ToArray();
            int count=logs?v.Changes.Length:names.Length;
            const int size=12;
            int pages=Math.Max(1,(count+size-1)/size);
            page=Math.Clamp(page,0,pages-1);
            caption.Text=$"共 {count} 条    {page+1} / {pages} 页";
            back.IsEnabled=page>0;more.IsEnabled=page+1<pages;
            if(count==0)items.Children.Add(Note(logs?"还没有切换记录。":scope==0&&v.Region==""?"请先在规则模式选择地区，或切换到「全部线路」。":"没有符合条件的线路。"));
            if(logs){
                foreach(var log in v.Changes.Skip(page*size).Take(size)){
                    items.Children.Add(Stack(Row(Txt(CountryName(log.Region),14,true),Note(Stamp(log.At))),
                        Txt(log.From+"  →  "+log.To,14,false,false,true),Note(log.Reason)));
                }
                return;
            }
            foreach(string n in names.Skip(page*size).Take(size)){
                var health=v.Health.GetValueOrDefault(n);var s=scores.GetValueOrDefault(n);
                string label=v.Node==n?"当前  ·  ":v.Backups.Contains(n)?"备用  ·  ":v.Candidates.Contains(n)?"候选  ·  ":"";
                var use=Btn("手动选择",()=>ChooseNode(n),false,true);
                use.IsEnabled=v.Ready&&v.Mode=="rule"&&!(v.Region==Manual&&v.Node==n);
                var details=Stack(Row(Txt(label+n,14,true,false,true),Txt(StatusFor(n),13,true)));
                var text=Area(n)+(health==null?"":$"   {health.Delay:F0} ms   ·   抖动 {health.Jitter:F1} ms");
                if(v.Samples.TryGetValue(n,out var t))
                    text+=$"   ·   {t.Mbps:F2} Mbps   ·   UDP 丢包 {(t.Loss.HasValue?t.Loss.Value.ToString("P0"):"不可测")}   ·   {Stamp(t.At)}";
                details.Children.Add(Note(text));
                var pts=s==null?"":$"延迟 {s.DelayPoints:F1}   稳定 {s.Stability:F1}   下载 {s.DownloadPoints:F1}   UDP {s.UdpPoints:F1}";
                details.Children.Add(Row(Note(pts),use));
                items.Children.Add(new Border{Child=details,Padding=new Thickness(12,10,12,6),CornerRadius=new CornerRadius(6),
                    Background=(Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"]});
            }
        }
        back.Click+=(_,_)=>{page--;Draw();};
        more.Click+=(_,_)=>{page++;Draw();};
        filters.SelectionChanged+=(_,_)=>{if(filters.SelectedIndex<0)return;scope=filters.SelectedIndex;page=0;Draw();};
        order.SelectionChanged+=(_,_)=>{if(order.SelectedIndex<0)return;sort=order.SelectedIndex;page=0;Draw();};
        from.SelectionChanged+=(_,_)=>{if(from.SelectedIndex<0)return;source=from.SelectedIndex==0?"":sources[from.SelectedIndex];page=0;Draw();};
        search.TextChanged+=(_,_)=>{query=search.Text;page=0;Draw();};Draw();
    }
}
