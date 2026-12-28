using VergeQuality4;
using static VergeQuality4.Data;

// Never call Windows tethering APIs from the automated switching tests.
internal static class HotspotTests
{
    sealed class Fake:IWifiDriver,IWifiSession
    {
        public Guid Adapter {get;}=Guid.NewGuid();
        public Guid? Next;
        public int Starts,Stops;
        public WifiReading Reading=new(WifiState.Off,WifiSource.Unknown,0);
        public WifiSource StartedSource=WifiSource.Tunnel;
        public bool RefuseStart,RefuseStop,Offline,Timeout;
        public Task<Guid> Tunnel(){
            Ensure(!Offline,"TUN 已关闭");
            if(Timeout)throw new TimeoutException();
            return Task.FromResult(Next??Adapter);
        }
        public IWifiSession Open(Guid id){
            Ensure(id==Adapter,"wrong adapter");
            return this;
        }
        public WifiReading Read()=>Reading;
        public async Task Start(){
            Starts++;
            await Task.Yield();
            if(RefuseStart)throw new UnauthorizedAccessException();
            Reading=new(WifiState.On,StartedSource,2);
        }
        public Task Stop(){
            Stops++;
            if(!RefuseStop)Reading=new(WifiState.Off,WifiSource.Unknown,0);
            return Task.CompletedTask;
        }
    }
    internal static async Task Run(){
        var fake=new Fake();
        var app=new Hotspot(fake);
        Ensure(!(await app.Update(null)).Enabled&&fake.Starts==0,"unexpected startup");
        var turns=await Task.WhenAll(app.Update(true),app.Update(true));
        Ensure(turns.All(x=>x is {Enabled:true,Owned:true,Verified:true,Clients:2})&&fake.Starts==1,"duplicate start");
        fake.Reading=fake.Reading with{Clients=3};
        Ensure((await app.Update(null)).Clients==3&&fake.Starts==1,"client count");
        fake.Timeout=true;
        Ensure((await app.Update(null)) is {Enabled:true,Verified:false}&&fake.Stops==0,"transient timeout");
        fake.Timeout=false;
        Ensure((await app.Update(null)).Verified,"did not recover");
        fake.Next=Guid.NewGuid();
        Ensure((await app.Update(null)) is {Enabled:false,Alert:true}&&fake.Stops==1,"lost TUN");
        fake.Next=null;
        fake.Reading=new(WifiState.On,WifiSource.Tunnel,2);
        Ensure((await app.Update(true)) is {Enabled:true,Owned:false,Verified:true},"existing system hotspot");
        await app.Update(false);
        Ensure(fake.Stops==1&&fake.Reading.State==WifiState.On,"stopped user's hotspot");
        foreach(var state in new[]{new WifiReading(WifiState.On,WifiSource.Other,1),new(WifiState.On,WifiSource.Unknown,1),
            new(WifiState.Off,WifiSource.Other,0),new(WifiState.Busy,WifiSource.Unknown,0)}){
            fake.Reading=state;
            Ensure(!(await app.Update(true)).Enabled&&fake.Stops==1&&fake.Starts==1,"overwrote existing sharing");
        }
        fake=new(){StartedSource=WifiSource.Other};app=new(fake);
        Ensure((await app.Update(true)) is {Enabled:false,Alert:true}&&fake.Stops==1,"wrong public adapter retained");
        fake.StartedSource=WifiSource.Unknown;
        Ensure((await app.Update(true)) is {Enabled:true,Verified:false},"reported unverified sharing as verified");
        fake.Reading=fake.Reading with{Source=WifiSource.Other};
        Ensure(!(await app.Update(null)).Enabled&&fake.Stops==1,"overrode a manual change");
        fake=new(){RefuseStart=true};app=new(fake);
        Ensure((await app.Update(true)).Alert&&fake.Stops==0,"start failure acquired ownership");
        fake.RefuseStart=false;fake.Offline=true;
        Ensure(!(await app.Update(true)).Enabled&&fake.Starts==1,"started without TUN");
        fake.Offline=false;await app.Update(true);
        fake.RefuseStop=true;
        Ensure((await app.Update(false)) is {Enabled:true,Owned:true,Alert:true},"lost rollback state");
        Ensure((await app.Update(null)).Alert&&fake.Stops==1,"stop failure silently cleared");
        fake.RefuseStop=false;
        Ensure(!(await app.Update(false)).Enabled&&fake.Stops==2,"failed retry");
        await app.Update(true);
        fake.Reading=fake.Reading with{State=WifiState.Off};
        Ensure(!(await app.Update(null)).Enabled&&fake.Stops==2,"manual off");
        await app.Update(null);
        Ensure(fake.Starts==3,"silently restarted radio");
        await app.Update(true);
        fake.Timeout=true;await app.Update(null);
        Ensure(!(await app.Update(null)).Enabled&&fake.Stops==3,"repeated failure");
        Console.WriteLine("4.4 PASS: simulated mobile hotspot, existing share, count, conflict, adapter change, timeout, retry, manual off and release");
    }
}
