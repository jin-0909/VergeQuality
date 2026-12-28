using System.Globalization;
namespace VergeQuality4;

internal sealed partial class Dashboard
{
    ToggleSwitch Toggle(bool on,Action<bool> change){
        var sw=new ToggleSwitch{IsOn=on,OnContent="开启",OffContent="关闭",MinWidth=94,IsEnabled=!app.Busy};
        sw.Toggled+=(_,_)=>change(sw.IsOn);
        return sw;
    }
    void SubscriptionPage(View v){
        if(v.Plan is not {} plan||plan.Feeds.Count==0){Card(Note("等待 Clash 读取本地远程订阅。"));return;}
        var all=plan.Feeds.Values;
        Card(Row(H($"参与优选  {all.Count(f=>f.Included>0)} / {all.Count}"),Btn("重新读取",()=>app.Run("policy"))),
            Note("仅管理优选分组。原订阅和原始策略仍由 Clash 管理；用量来自本地缓存，更新订阅请在 Clash 内操作。"),
            Note(!v.Ready?"当前未接管或暂停中，设置在恢复管理后同步。":"停用会移除本订阅的优选线路，可能切换出口。停用全部时退回 Clash 原始策略。"));
        foreach(var f in all){
            var head=Row(Stack(Txt(f.Title,17,true,false,true),Note($"{f.State}   ·   {f.Included} / {f.Count} 条参与"+(f.Id==plan.Active?"   ·   Clash 当前订阅":""))),
                Toggle(!f.Policy.Off,on=>app.ToggleFeed(f,on)));
            var info=Stack();info.Spacing=8;
            if(f.Left.HasValue){
                info.Children.Add(Row(Txt(f.Usage,14,true),Note($"已用 {1-f.Left.Value:P1}")));
                info.Children.Add(new ProgressBar{Value=100*(1-f.Left.Value),Maximum=100,MinWidth=0});
            }else info.Children.Add(Note(f.Usage));
            string expiry=f.Expiry==0?"未知":DateTimeOffset.FromUnixTimeSeconds(f.Expiry).LocalDateTime.ToString("yyyy-MM-dd");
            string reset=f.Reset?.ToString("yyyy-MM-dd")??"未提供";
            string updated=f.Updated==0?"未知":Stamp(f.Updated);
            info.Children.Add(Note($"到期 {expiry}    ·    重置 {reset}    ·    更新 {updated}"+(f.Stale?"（缓存可能过期）":"")));
            if(f.Alert!="")info.Children.Add(Txt("⚠  "+f.Alert,13,true,false,true));
            var review=Line(Btn("管理",()=>EditSource(f),false,true),
                Btn("查看节点",()=>{scope=1;source=f.Label;query="";page=0;Open(3);},false,true));
            if(f.Issue!=""&&f.Count>0)review.Children.Add(Btn("接受变化",()=>AcceptCount(f),false,true));
            Card(head,info,review);
        }
    }
    async void AcceptCount(Subscription f){
        if(await Confirm("接受节点数量变化",$"{f.Title}：{f.Previous} → {f.Count} 条。确认更新正常后，将以当前数量重新计算。"))
            app.SavePolicy(o=>o.Counts[f.Id]=f.Count);
    }
    static TextBox Input(string label,object value)=>new(){Header=label,Text=Convert.ToString(value,CultureInfo.InvariantCulture)??"",MaxLength=40};
    static double Parse(TextBox t,double min,double max,bool whole=false){
        if(!double.TryParse(t.Text.Trim(),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out double n)||
            !double.IsFinite(n)||n<min||n>max||whole&&Math.Truncate(n)!=n)
            throw new Notice($"{t.Header}：请输入 {min} 至 {max} 之间的"+(whole?"整数":"数值")+"。");
        return n;
    }
    async Task Edit(string title,StackPanel fields,Func<Action<Options>> validate){
        var error=Txt("",13,true,false,true);fields.Spacing=10;fields.Children.Add(error);
        var dialog=new ContentDialog{Title=title,XamlRoot=Shell.XamlRoot,PrimaryButtonText="保存",CloseButtonText="取消",
            Content=new ScrollViewer{Content=fields,MaxHeight=Math.Min(480,Math.Max(140,Shell.ActualHeight-240))}};
        Action<Options>? apply=null;
        dialog.PrimaryButtonClick+=(_,e)=>{
            try{
                if(app.Busy)throw new Notice("正在同步，请稍后再保存。");
                apply=validate();
            }catch(Notice ex){e.Cancel=true;error.Text=ex.Message;dialog.Title="请检查输入";}
        };
        if(await dialog.ShowAsync()==ContentDialogResult.Primary&&apply!=null)app.SavePolicy(apply);
    }
    async void EditSource(Subscription f){
        var p=f.Policy;
        var alias=Input("显示别名（仅订阅页）",p.Alias);
        var role=Filter(["主力","备用"],p.Reserve?1:0,"优先级");
        var reset=Input("重置日（0 自动）",p.ResetDay);
        var protect=Input("停用阈值 %",p.ProtectAt);
        var warn=Input("提醒阈值 %",p.WarnAt);
        var cap=Input("入组倍率上限",p.MaxRate);
        var test=Input("测速倍率上限",p.ProbeRate);
        var skip=new CheckBox{Content="排除倍率未知的线路",IsChecked=p.SkipUnknown};
        var expiry=Input("到期日 YYYY-MM-DD",p.Expiry>0?DateTimeOffset.FromUnixTimeSeconds(p.Expiry).LocalDateTime.ToString("yyyy-MM-dd"):"");
        var total=Input("总量 GiB（0 自动）",p.TotalGiB);
        await Edit(f.Title,Stack(alias,Columns(Stack(Note("综合优选顺序"),role),reset),
            Note("有健康主力时优先主力。低延迟和手动组不区分主备。重置日填 1–31，只作提示。"),
            Columns(protect,warn),Note("当剩余比例达到停用阈值或订阅已过期，暂停加入优选。以 Clash 下次更新的数据恢复，不在重置日自行清零。"),
            Columns(cap,test),skip,Note("0 表示不限制。入组限制也适用于手动组；测速限制只影响下载和 UDP。"),
            Columns(expiry,total),Note("到期留空使用订阅值；手动日期在该日结束时到期。")),()=>{
            long until=0;
            if(expiry.Text.Trim()!=""){
                if(!DateTime.TryParseExact(expiry.Text.Trim(),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)||
                    date.Year<1971||date.Year>9998)throw new Notice("到期日请填有效日期，例如 2027-12-31。");
                until=new DateTimeOffset(date.AddDays(1).AddSeconds(-1)).ToUnixTimeSeconds();
            }
            var rule=p with{Alias=alias.Text.Trim(),Reserve=role.SelectedIndex==1,ResetDay=(int)Parse(reset,0,31,true),
                ProtectAt=(int)Parse(protect,0,100,true),WarnAt=(int)Parse(warn,0,100,true),SkipUnknown=skip.IsChecked==true,
                MaxRate=Parse(cap,0,100),ProbeRate=Parse(test,0,100),Expiry=until,TotalGiB=Parse(total,0,1000000)};
            return o=>o.Sources[f.Id]=rule;
        });
    }
    async void EditLine(LineInfo line){
        var p=line.Policy;
        var areas=new[]{"自动识别","其他"}.Concat(Plan.Regions.Select(r=>r[1]).Distinct()).ToArray();
        var area=Filter(areas,Math.Max(0,Array.IndexOf(areas,p.Area)),"指定地区");
        var cost=Input("手动倍率（-1 自动识别）",p.Rate);
        var block=new CheckBox{Content="屏蔽此节点，移出全部优选组",IsChecked=p.Block};
        await Edit("节点管理",Stack(Txt(line.Name,14,true,false,true),Note("指定地区"),area,cost,block,
            Note("以订阅和节点名保存。修改分组时可能切换出口，不改写原始订阅。")),()=>{
            var value=Parse(cost,-1,100);
            if(value<0&&value!=-1)throw new Notice("倍率应为非负值，或填 -1 自动识别。");
            var next=p with{Area=area.SelectedIndex>0?areas[area.SelectedIndex]:"",Rate=value,Block=block.IsChecked==true};
            return o=>o.Lines[line.Id]=next;
        });
    }
}
