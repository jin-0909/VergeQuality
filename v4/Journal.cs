using System.Globalization;
namespace VergeQuality4;

// Only closed sets and numbers cross the diagnostic boundary. Never serialize View,
// exceptions, raw history, URLs, or the text returned by a provider.
internal enum EventKind
{
    未知,启动,退出,界面,自动同步,手动刷新,部署,还原,暂停或恢复,系统代理,TUN,模式,
    手动范围,手动节点,解除固定,偏好设置,测速额度,防误触,接受变化,恢复设置,连接采样,
    读取配置,连接内核,解析订阅,检查脚本,校验配置,写入配置,撤回配置,配置回滚,核对状态,
    综合选线,测速,候选复测失败,自动固定,故障转移,验证回退,交还内核,保护暂缓,服务检查,
    查询出口,配置冲突,等待内核,订阅保护,监视设置,无健康线路,备选耗尽,原线路恢复,
    测速额度用尽,下载未完成,UDP无回包,选择待机,线路冷却,操作开始,网络不可用,专线测试,专线切换,专线设置,
    热点绑定,热点解除,热点异常,策略组设置,跟随判断,跟随回读
}

internal enum Fault
{
    无,条件未满足,超时或取消,文件缺失,权限不足,读写失败,网络请求,格式错误,其他
}

internal sealed record HealthSummary(int Mode,bool Proxy,bool Tun,int Management,int Scope,
    int Feeds,int Held,int Broken,int Nodes,int Live,int Total,int Ranked,int Used,int Budget,
    bool Guard,bool ChatGuard,bool Warning)
{
    public static HealthSummary From(View v,Options o){
        var feeds=v.Plan?.Feeds.Values;
        return new(v.Mode switch{"rule"=>1,"global"=>2,"direct"=>3,_=>0},v.Proxy,v.Tun,
            o.Disabled?1:o.Paused?2:!v.Online?0:!v.Ready?3:v.Pending?4:5,
            v.ManualPin||v.Region==Manual?1:v.Region==Fast?2:v.Region==All?3:v.Region.StartsWith(Prefix,StringComparison.Ordinal)?4:0,
            feeds?.Count??0,feeds?.Count(x=>x.Policy.Off||x.Hold!="")??0,feeds?.Count(x=>x.Issue!="")??0,
            v.Plan?.Nodes.Count??0,v.Live,v.Total,v.Scores.Count,v.Used,o.Budget,o.Guard,o.ChatGuard,v.Warning!="");
    }
    public override string ToString(){
        string mode=Mode switch{1=>"规则",2=>"全局",3=>"直连",_=>"未知"};
        string state=Management switch{1=>"已停用",2=>"暂停",3=>"未接管",4=>"待确认",5=>"已接管",_=>"离线"};
        string scope=Scope switch{1=>"手动",2=>"低延迟",3=>"全部综合",4=>"地区",_=>"其他"};
        static string On(bool b)=>b?"开":"关";
        var network=Mode==0?"":$" 代理{On(Proxy)} TUN{On(Tun)}";
        return $"{state} {mode}{network} {scope} | 订阅 {Feeds} 停用或保护 {Held} 异常 {Broken} 节点 {Nodes}"+
            $" | 健康 {Live}/{Total} 评分 {Ranked} 测速 {Used}/{Budget} MiB 防误触{On(Guard)} 连接保护{On(ChatGuard)}"+(Warning?" 有变更提醒":"");
    }
}

internal enum FollowReason { 保持跟随,重载后首项回退,保留当前选择,组不可用,保护原策略,启用跟随,取消跟随,恢复跟随,已跟随,跟随中断,已解除 }
internal sealed record FollowInfo(uint Group,FollowReason Reason,bool Offered,bool Selected,bool Original,bool First,int Rules){
    public override string ToString()=>$"组 #{Group:X8} · {Reason} · 入口{(Offered?"有":"无")} 选中{(Selected?"是":"否")} "+
        $"原选择{(Original?"是":"否")} 首项{(First?"是":"否")} · {Rules} 条规则";
}
internal sealed record JournalEntry(long At,EventKind Kind,EventKind Stage=default,Fault Error=default,
    int Code=0,int Http=0,int ElapsedMs=0,HealthSummary? Summary=null,FollowInfo? Follow=null)
{
    internal string Format(){
        var stamp=DateTimeOffset.FromUnixTimeMilliseconds(At).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz",CultureInfo.InvariantCulture);
        string text=$"{stamp}  {Kind}";
        if(Stage!=default&&Stage!=Kind)text+=" / "+Stage;
        if(Error!=Fault.无)text+=$"  失败：{Error} (0x{Code:X8})";
        if(Http is >=100 and <=599)text+="  HTTP "+Http;
        else if(Kind==EventKind.服务检查)text+="  无响应";
        if(ElapsedMs>0)text+=$"  {ElapsedMs} ms";
        if(Follow!=null)text+="  "+Follow;
        return Summary==null?text:text+"  "+Summary;
    }
}

internal sealed record DiagnosticReport(string Header,string[] Lines)
{
    internal string Text=>Header+Environment.NewLine+Environment.NewLine+string.Join(Environment.NewLine,Lines)+Environment.NewLine;
}

internal sealed class Journal
{
    const long Week=7L*86400000;
    const int MaxBytes=2*1024*1024;
    readonly object gate=new();
    readonly string path=FileAt("diagnostics-v1.jsonl");
    readonly Dictionary<EventKind,JournalEntry> last=new();
    long nextTrim;
    bool enabled;
    internal bool Incomplete {get;private set;}
    internal Func<long> Clock=()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    internal static EventKind Action(string action)=>action switch{
        "group"=>EventKind.策略组设置,
        "route-on" or "route-off" or "route-auto" or "route-process"=>EventKind.专线设置,"route-test"=>EventKind.专线测试,"route-pick"=>EventKind.专线切换,
        "refresh"=>EventKind.手动刷新,"watch"=>EventKind.监视设置,"policy"=>EventKind.偏好设置,
        "pause"=>EventKind.暂停或恢复,"proxy"=>EventKind.系统代理,"tun"=>EventKind.TUN,"mode"=>EventKind.模式,
        "budget"=>EventKind.测速额度,"guard"=>EventKind.防误触,"revert"=>EventKind.恢复设置,
        "accept"=>EventKind.接受变化,"region"=>EventKind.手动范围,"pick"=>EventKind.手动节点,
        "unpin"=>EventKind.解除固定,"install"=>EventKind.部署,"restore"=>EventKind.还原,_=>EventKind.自动同步
    };
    internal void Enable(bool on){
        lock(gate){
            enabled=on;
            last.Clear();
            nextTrim=0;
            try{Trim(Clock());}catch{Incomplete=true;}
        }
    }
    internal void Clear(){
        lock(gate){
            if(Directory.Exists(Path.GetDirectoryName(path))){
                File.Delete(path);
                File.Delete(path+".vq4.tmp");
            }
            last.Clear();Incomplete=false;nextTrim=0;
        }
    }
    internal void Add(EventKind kind,Exception? error=null,EventKind stage=default,int http=0,
        long elapsed=0,HealthSummary? summary=null,FollowInfo? follow=null){
        lock(gate){
            if(!enabled)return;
            try{
                long now=Clock();
                var fault=error switch{
                    null=>Fault.无,Notice=>Fault.条件未满足,OperationCanceledException or TimeoutException=>Fault.超时或取消,
                    FileNotFoundException or DirectoryNotFoundException=>Fault.文件缺失,UnauthorizedAccessException=>Fault.权限不足,
                    HttpRequestException or System.Net.Sockets.SocketException=>Fault.网络请求,
                    JsonException or YamlDotNet.Core.YamlException or InvalidDataException or FormatException=>Fault.格式错误,
                    IOException=>Fault.读写失败,_=>Fault.其他
                };
                if(error is Notice n)http=n.Status;
                if(error is HttpRequestException h&&h.StatusCode.HasValue)http=(int)h.StatusCode;
                var entry=new JournalEntry(now,kind,stage,fault,error?.HResult??0,http is >=100 and <=599?http:0,
                    (int)Math.Clamp(elapsed,0,int.MaxValue),summary,follow);
                if(now>=nextTrim)Trim(now);
                if(last.TryGetValue(kind,out var prior)&&now>=prior.At&&
                    now-prior.At<(error==null?300000:60000)&&
                    prior==entry with{At=prior.At,ElapsedMs=prior.ElapsedMs})return;
                var file=new FileInfo(path);
                if(file.LinkTarget!=null){Incomplete=true;return;}
                if(file.Exists&&file.Length>MaxBytes-2048)Trim(now,true);
                Directory.CreateDirectory(file.DirectoryName!);
                File.AppendAllText(path,JsonSerializer.Serialize(entry)+"\n");
                if(error!=null||kind is EventKind.自动同步 or EventKind.保护暂缓 or EventKind.等待内核 or EventKind.订阅保护 or EventKind.配置冲突
                    or EventKind.无健康线路 or EventKind.测速额度用尽 or EventKind.选择待机 or EventKind.线路冷却 or EventKind.网络不可用)
                    last[kind]=entry;
                else last.Remove(kind);
            }catch{Incomplete=true;} // Diagnostics must never interrupt control or selection.
        }
    }
    List<JournalEntry> Read(long now){
        var file=new FileInfo(path);
        if(file.LinkTarget!=null)throw new IOException();
        var rows=new List<JournalEntry>();
        if(!file.Exists)return rows;
        if(file.Length>MaxBytes)throw new InvalidDataException();
        foreach(var line in File.ReadLines(path)){
            try{
                var row=JsonSerializer.Deserialize<JournalEntry>(line);
                if(row==null||row.Kind==default||!Enum.IsDefined(row.Kind)||!Enum.IsDefined(row.Stage)||!Enum.IsDefined(row.Error)){
                    Incomplete=true;continue;
                }
                if(row.At>=now-Week&&row.At<=now)rows.Add(row);
            }catch(JsonException){Incomplete=true;}
        }
        return rows;
    }
    void Trim(long now,bool full=false){
        nextTrim=now+3600000;
        if(!File.Exists(path))return;
        var rows=Read(now);
        if(full)rows.RemoveRange(0,(rows.Count+1)/2);
        var bytes=Encoding.UTF8.GetBytes(string.Concat(rows.Select(x=>JsonSerializer.Serialize(x)+"\n")));
        if(bytes.Length>MaxBytes)throw new InvalidDataException();
        Write(path,bytes);
    }
    internal DiagnosticReport Report(int minutes,string core){
        if(minutes is <1 or >10080)throw new ArgumentOutOfRangeException(nameof(minutes));
        lock(gate){
            long now=Clock(),start=now-minutes*60000L;
            var rows=Read(now).Where(x=>x.At>=start).Reverse().OrderByDescending(x=>x.At).ToArray();
            var version=typeof(Journal).Assembly.GetName().Version?.ToString(3);
            string kernel=Regex.IsMatch(core,@"\Av?[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,4}\z")?core:"未知";
            string Stamp(long t)=>DateTimeOffset.FromUnixTimeMilliseconds(t).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz",CultureInfo.InvariantCulture);
            string header=$"Verge 优选 {version} · Windows 内部版本 {Environment.OSVersion.Version.Build} · Mihomo {kernel}\r\n"+
                $"{Stamp(start)} 至 {Stamp(now)}\r\n共 {rows.Length} 条，最新在前。仅含本机已保留的诊断事件。"+
                (Incomplete?" 部分记录未写入或已损坏。":"");
            return new(header,rows.Select(x=>x.Format()).ToArray());
        }
    }
}
