namespace VergeQuality4;

// The radio is the only control that can change the active group.
internal sealed class RegionList
{
    string query="",expanded="";
    int page;
    internal void Preview(string group){expanded=group;page=0;}
    internal StackPanel Build(App app,bool compact,Action<string> choose){
        var v=app.State;
        var search=new TextBox{PlaceholderText="搜索国家或地区",Text=query};
        var list=Stack();
        var hint=Txt(v.Ready&&v.Mode=="rule"?"圆圈切换，名称预览":"仅预览，切换需开启管理和规则模式",12,false,true,true);
        void Draw(){
            list.Children.Clear();
            foreach(string key in SortedRegions(v,query)){
                bool open=expanded==key;
                var radio=new RadioButton{GroupName=compact?"quickRegion":"mainRegion",MinWidth=32,Width=32,
                    VerticalAlignment=VerticalAlignment.Center,IsChecked=v.Region==key,IsEnabled=v.Ready&&v.Mode=="rule"&&!app.Busy};
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(radio,"切换到"+CountryName(key));
                ToolTipService.SetToolTip(radio,key==Manual?"选择手动节点":"切换到"+CountryName(key));
                radio.Click+=(_,_)=>{
                    if(app.Busy){Draw();return;}
                    if(v.Region!=key||key==Manual)choose(key);
                };
                var title=Txt(CountryName(key),14,key==v.Region);
                var count=Txt(RegionDetail(v,key),12,false,true);
                var entry=Disclosure(Flag(key),compact?Stack(title,count):Row(title,count),open,()=>{Preview(open?"":key);Draw();});
                ToolTipService.SetToolTip(entry,(open?"收起":"预览")+"节点 · 可用数 / 总数 · 最低延迟");
                var grid=new Grid{ColumnSpacing=4};
                grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});grid.ColumnDefinitions.Add(new());
                grid.Children.Add(radio);Grid.SetColumn(entry,1);grid.Children.Add(entry);
                list.Children.Add(grid);
                if(open)list.Children.Add(Nodes(v,key,compact,Draw));
            }
            if(list.Children.Count==0)list.Children.Add(Txt("没有匹配的地区。",13,false,true));
        }
        search.TextChanged+=(_,_)=>{query=search.Text;Draw();};Draw();
        var body=compact?Stack(search,hint):Stack(Row(search,hint));
        if(v.Mode=="rule"&&v.Map is {} map){
            var summary=Txt(map.Impact(),12,false,true,true);
            summary.MaxLines=compact?2:3;ToolTipService.SetToolTip(summary,map.Impact());
            body.Children.Add(summary);
        }
        body.Children.Add(list);body.Spacing=9;return body;
    }
    StackPanel Nodes(View v,string key,bool compact,Action redraw){
        var p=v.Plan!;
        var nodes=p.Members[key].OrderBy(n=>v.Health.GetValueOrDefault(n)?.Delay??double.MaxValue).ToArray();
        var scores=v.Ranked.ToDictionary(s=>s.Node);
        var rows=Stack();rows.Spacing=9;rows.Margin=new Thickness(compact?6:81,3,compact?4:30,12);
        int size=compact?5:10;
        int pages=Math.Max(1,(nodes.Length+size-1)/size);page=Math.Clamp(page,0,pages-1);
        if(pages>1){
            var prev=Btn("上一页",()=>{page--;redraw();},false,true);
            var next=Btn("下一页",()=>{page++;redraw();},false,true);
            prev.IsEnabled=page>0;next.IsEnabled=page+1<pages;
            rows.Children.Add(Row(Txt($"{page+1} / {pages}",12,false,true),Line(prev,next)));
        }
        foreach(var n in nodes.Skip(page*size).Take(size)){
            var info=p.Inventory.GetValueOrDefault(n);
            string delay=v.Health.TryGetValue(n,out var h)?$"{h.Delay:F0} ms":"待测速";
            var data=new List<string>();
            if(!IsArea(key)&&info!=null)data.Add(info.Area);
            if(info?.Rate is double x)data.Add($"{x:0.###}×");
            if(scores.TryGetValue(n,out var s))data.Add($"{s.Points:F1} 分");
            if(v.Samples.TryGetValue(n,out var t)&&t.Mbps>0)data.Add($"{t.Mbps:F1} Mbps");
            string label=(n==v.Node?"✓ ":"")+(info?.Policy.Favorite==true?"★ ":"")+n;
            var name=Txt(label,13,n==v.Node);
            var details=Txt(string.Join("  ·  ",data),12,false,true);
            var latency=Txt(delay,13,true);latency.MinWidth=68;latency.TextAlignment=TextAlignment.Right;
            var row=compact?Row(data.Count==0?name:Stack(name,details),latency):Row(name,Line(details,latency));
            ToolTipService.SetToolTip(row,n+(t==null?"":"\n测速 "+DateTimeOffset.FromUnixTimeSeconds(t.At).LocalDateTime.ToString("MM-dd HH:mm")));
            rows.Children.Add(row);
        }
        return rows;
    }
}
