namespace VergeQuality4;

internal enum WifiState { Off, On, Busy, Unknown }
internal enum WifiSource { Unknown, Tunnel, Other }
internal record WifiReading(WifiState State,WifiSource Source,int Clients);
internal interface IWifiSession
{
    Guid Adapter {get;}
    WifiReading Read();
    Task Start();
    Task Stop();
}
internal interface IWifiDriver
{
    Task<Guid> Tunnel();
    IWifiSession Open(Guid adapter);
}

internal sealed record HotspotStatus(bool Enabled=false,bool Owned=false,bool Verified=false,
    int Clients=0,string Message="",bool Alert=false)
{
    internal string Detail=>Message!=""?Message:!Enabled?"使用 Windows 移动热点共享 Clash TUN":
        (Verified?"已核对 TUN 来源":"共享来源待核对")+$" · {Clients} 台设备"+(Owned?"":" · 系统已开启");
}

// Only a successful Start on a previously stopped hotspot grants stop ownership.
// Do not persist it: another Windows session can reuse the same adapter.
internal sealed class Hotspot(IWifiDriver driver)
{
    readonly SemaphoreSlim gate=new(1,1);
    IWifiSession? session;
    bool owned,stopPending;
    int misses;

    static string Reason(Exception error)=>error switch{
        Notice n=>n.Message,
        UnauthorizedAccessException=>"Windows 未允许共享，请检查移动热点权限。",
        TimeoutException or OperationCanceledException=>"热点操作超时，请在 Windows 设置中核对。",
        _=>"未能确认热点状态，请检查 Windows 移动热点。"
    };
    HotspotStatus Clear(string message="",bool alert=false){
        session=null;owned=stopPending=false;misses=0;
        return new(Message:message,Alert:alert);
    }
    HotspotStatus Connected(WifiReading state){
        misses=0;
        return new(true,owned,state.Source==WifiSource.Tunnel,state.Clients);
    }
    async Task<HotspotStatus> Close(string reason="",bool rollback=false){
        if(session==null||!owned)return Clear(reason,reason!="");
        try{
            var before=session.Read();
            if(before.State==WifiState.Off)return Clear(reason,reason!="");
            if(!rollback&&before.Source==WifiSource.Other)
                return Clear("共享来源已更改，已解除绑定。请核对系统热点。",true);
            await session.Stop();
            if(session.Read().State==WifiState.Off)return Clear(reason,reason!="");
        }catch{}
        stopPending=true;
        return StopWarning;
    }
    static readonly HotspotStatus StopWarning=new(true,true,Message:"未确认热点已关闭，请重试或在 Windows 中关闭。",Alert:true);
    async Task<HotspotStatus> Start(){
        try{
            var id=await driver.Tunnel();
            var candidate=driver.Open(id);
            var before=candidate.Read();
            if(before.State==WifiState.On){
                Ensure(before.Source==WifiSource.Tunnel,"已有热点，无法确认共用 TUN。请先在 Windows 中关闭热点。");
                session=candidate;owned=false;return Connected(before);
            }
            Ensure(before.State==WifiState.Off,"热点正在变化或不可用，请稍后重试。");
            Ensure(before.Source!=WifiSource.Other,"已有其他网络共享，请先在 Windows 中核对。");
            Ensure(id==await driver.Tunnel(),"TUN 网卡发生变化，请重试。");
            await candidate.Start();
            session=candidate;owned=true;
            var now=session.Read();
            if(now.State!=WifiState.On||now.Source==WifiSource.Other||id!=await driver.Tunnel())
                return await Close("未能绑定当前 TUN，已停止本次共享。",true);
            return Connected(now);
        }catch(Exception e){
            return owned?await Close(Reason(e),true):Clear(Reason(e),true);
        }
    }
    async Task<HotspotStatus> Check(){
        if(session==null)return new();
        try{
            var now=session.Read();
            if(now.State==WifiState.Off)return Clear("系统热点已关闭，绑定已结束。",true);
            if(now.Source==WifiSource.Other)return Clear("共享来源已更改，已解除绑定。请核对系统热点。",true);
            if(stopPending)return StopWarning;
            if(await driver.Tunnel()!=session.Adapter)return await Close("TUN 网卡已变化，绑定已结束。");
            if(now.State==WifiState.On)return Connected(now);
        }catch(Notice){return await Close("TUN 已不可用，绑定已结束。");}
        catch{}
        if(++misses>=2)return await Close("无法持续确认 TUN 或热点状态，绑定已结束。");
        return new(true,owned,Message:"正在重新核对共享状态…");
    }
    internal async Task<HotspotStatus> Update(bool? enable){
        await gate.WaitAsync();
        try{
            if(enable==false)return await Close();
            if(enable==true&&session==null)return await Start();
            return await Check();
        }finally{gate.Release();}
    }
}
