namespace VergeQuality4;

internal sealed record ControlState(bool Proxy,bool Tun,string Mode,string Main,string Target,string Region)
{
    public static ControlState Read(View v,JsonObject groups){
        string target=groups[v.Main].Text("now");
        return new(v.Proxy,v.Tun,v.Mode,v.Main,target,target==Menu?groups[Menu].Text("now"):"");
    }
    public static async Task<ControlState> Current(Api api,string main){
        var rt=await api.Call("/configs");
        var target=(await api.Group(main)).Text("now");
        return new(Gateways.ProxyOn(),rt["tun"].Flag("enable"),rt.Text("mode"),main,target,
            target==Menu?(await api.Group(Menu)).Text("now"):"");
    }
    public string Difference(ControlState next){
        var parts=new List<string>();
        static string On(bool b)=>b?"开启":"关闭";
        static string ModeName(string s)=>s switch{"rule"=>"规则","global"=>"全局","direct"=>"直连",_=>s};
        if(Proxy!=next.Proxy)parts.Add($"系统代理：{On(Proxy)} → {On(next.Proxy)}");
        if(Tun!=next.Tun)parts.Add($"TUN：{On(Tun)} → {On(next.Tun)}");
        if(Mode!=next.Mode)parts.Add($"模式：{ModeName(Mode)} → {ModeName(next.Mode)}");
        if(Target!=next.Target||Region!=next.Region)
            parts.Add($"主策略：{(Target==Menu?Region:Target)} → {(next.Target==Menu?next.Region:next.Target)}");
        return string.Join("\n",parts);
    }
}

internal sealed class Protection
{
    public ControlState? Baseline,Observed;
    long since;
    public string Warning="";
    public void Reset(){Baseline=Observed=null;Warning="";}
    public bool Observe(ControlState current,string action,long? time=null){
        if(Baseline==null||Baseline.Main!=current.Main)Baseline=current;
        // An in-app action acknowledges only the field the user changed.
        Baseline=action switch{
            "tun"=>Baseline with{Tun=current.Tun},
            "proxy"=>Baseline with{Proxy=current.Proxy},
            "mode"=>Baseline with{Mode=current.Mode},
            "region" or "pick"=>Baseline with{Region=current.Region,Target=current.Target},
            _=>Baseline
        };
        long now=time??Environment.TickCount64;
        if(Observed!=current){since=now;Observed=current;}
        Warning=now-since>=2500?Baseline.Difference(current):"";
        return Baseline!=current;
    }
}

internal sealed partial class Engine
{
    public readonly Protection Guard=new();
    public async Task<bool> Changed(View v){
        if(Pipe is not {} api||!v.Ready)return false;
        if(v.Map is {Saved.Count:>0} map&&map.Changed(await api.Groups()))return true;
        return Settings.Guard&&Guard.Observed is {} prior&&await ControlState.Current(api,v.Main)!=prior;
    }
    async Task ResolveChange(Api api,View v,JsonObject groups,bool restore,string warning){
        var current=ControlState.Read(v,groups);
        if(Guard.Baseline is not {} target||Guard.Observed!=current||warning==""||Guard.Warning!=warning||
            target.Difference(current)!=warning||await ControlState.Current(api,v.Main)!=current)
            throw new Notice("网络设置已再次变化，请刷新后确认。");
        if(restore){
            Ensure(groups[v.Main].Strings("all").Contains(target.Target)&&
                (target.Target!=Menu||groups[Menu].Strings("all").Contains(target.Region)),"原策略已不可用，请接受变化后重新选择。");
            if(target.Proxy!=current.Proxy)await Switches.Change(api,"proxy",target.Proxy?"on":"off",v);
            if(target.Tun!=current.Tun)await Switches.Change(api,"tun",target.Tun?"on":"off",v);
            if(target.Mode!=current.Mode)await Switches.Change(api,"mode",target.Mode,v);
            if(target.Target==Menu&&target.Region!=current.Region)await api.Choose(Menu,target.Region);
            if(target.Target!=current.Target)await api.Choose(v.Main,target.Target);
            Ensure(await ControlState.Current(api,v.Main)==target,"未能完整恢复，请检查 Clash 设置。");
        }
        Guard.Reset();
    }
}
