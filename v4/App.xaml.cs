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
    internal bool CanControl=>State.Online&&!State.Old&&!Busy;
    string notice="";
    internal string Message=>Quitting?"正在交还内核选线…":Busy?"正在同步…":notice!=""?notice:State.Status;
    Dashboard main=null!;
    Quick? panel;
    MonitorData meter=new();
    internal Snapshot Last=new([],0,0,0);
    DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    long nextSync,nextWatch,nextSample;
    bool sampling;
    public App(){
        InitializeComponent();
        UnhandledException+=(_,e)=>{
            if(Program.Preview)File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"preview-error.txt"),e.Exception.ToString());
        };
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args) {
        try{
            main=new Dashboard(this);
            Tray=new Native(main,id=>main.DispatcherQueue.TryEnqueue(()=>Action(id)));
            if(Program.Preview){Preview();return;}
            if(!Program.Silent)Open(0);
            timer.Tick+=(_,_)=>Tick();timer.Start();Tick();
        }catch(Exception ex){
            if(Program.Preview)File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"preview-error.txt"),ex.ToString());
            else if(!Program.Silent)Native.Alert("无法打开主界面："+ex.Message);
            Environment.ExitCode=1;Exit();
        }
    }
    void Tick(){
        if(Program.Stop!.WaitOne(0)){Quit();return;}
        if(Program.Wake!.WaitOne(0))Open(0);
        long t=Environment.TickCount64;
        if(t>nextWatch&&!Busy){
            nextWatch=t+8000;
            if(State.Online!=Engine.ClashUp()||State.Old!=Engine.OldUp())nextSync=0;
        }
        if(t>=nextSync&&!Busy)Run();
        if(t>=nextSample)Sample();
    }
    void Action(int id){
        if(Quitting)return;
        if(id==0){panel??=new Quick(this);panel.Toggle();}
        if(id==1)Open(0);if(id==2)Open(5);if(id==3)Quit();
    }
    internal void Open(int page){panel?.HidePanel();main.Open(page);}
    internal void Mask(){Options.Private=!Options.Private;if(!Program.Preview)Options.Store();Paint();}
    void Paint(){if(main.VisibleNow)main.Paint();if(panel?.VisibleNow==true)panel.Paint();}
    internal async void Run(string action="",string value=""){
        if(Quitting||Busy||Program.Preview)return;
        Busy=true;notice="";if(main.VisibleNow)main.Status();if(panel?.VisibleNow==true)panel.Paint();
        try{
            if(action=="pause"){
                if(!Options.Paused)await Task.Run(Engine.Release);
                Options.Paused=!Options.Paused;Options.Store();
            }else if(action=="restore")await Task.Run(()=>Engine.Restore(false));
            else if(action is "mode" or "proxy" or "tun"){
                if(Engine.Pipe==null||State.Old)return;
                await Task.Run(()=>Engine.Switches.Change(Engine.Pipe,action,value,State));
            }
            if(action==""&&Options.Startup()==2&&!Engine.ClashUp()&&!main.VisibleNow)State=new(){Status="跟随 Clash 待机中"};
            else State=await Task.Run(()=>Engine.Refresh(action,value));
        }catch(Exception ex){
            notice=Engine.Message(ex);
            if((action is "tun" or "proxy")&&!Quitting)State=await Task.Run(()=>Engine.Refresh());
        }
        finally{
            Busy=false;nextSync=Environment.TickCount64+(State.Online?60000:15000);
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
        }catch{nextSample=Environment.TickCount64+4000;}
        finally{sampling=false;}
    }
    internal async void Quit(){
        if(Quitting)return;Quitting=true;timer.Stop();panel?.HidePanel();main.Status();
        Engine.Lifetime.Cancel();
        while(Busy)await Task.Delay(60);
        try{if(!Program.Preview)await Task.Run(Engine.Release);}
        catch{if(!Program.Silent)Native.Alert("内核无法连接，未能解除固定。请在 Clash 中检查当前地区的节点。");}
        Tray.Dispose();panel?.Close();main.Close();Exit();
    }
    async void Preview(){
        try{
            var plan=new Plan();plan.Sources.Add("示例",2);plan.Members[Prefix+"日本"]=["东京 01","东京 02"];
            foreach(var n in plan.Members[Prefix+"日本"])plan.Nodes[n]=new();
            State=new(){Region=Prefix+"日本",Node="[示例机场] 日本高速 04 · BGP",Ready=true,Installed=true,Managed=true,Mode="rule",
                Online=true,Proxy=true,Tun=true,Version="v1.19.35",Status="运行正常",Plan=plan,Total=2,Live=2,
                Info=JsonNode.Parse("""{"ip":"203.0.113.18","time":"20:36:05","risk":{"risk_score":5,"is_datacenter":true},"location":{"country_code":"JP","city":"东京","timezone":"Asia/Tokyo"},"isp":{"isp":"Example","asn":"AS65535","org":"Example Networks"}}""")!.AsObject()};
            var score=new Score(State.Node,68,2,44,86.5,new Sample(DateTimeOffset.Now.ToUnixTimeSeconds(),32.8,0,""));
            State.Health[State.Node]=score;State.Scores.Add(score);
            var rows=new[]{"msedge.exe","chrome.exe","Telegram.exe","Steam.exe","Discord.exe","其他应用"}.Select((name,i)=>new Flow(name,"example.com","TCP",i%2==0?"东京":"DIRECT",200,10,524288/(i+1),51876/(i+1),i%2==0)).ToList();
            rows.Add(new("msedge.exe","example.org","TCP","DIRECT",200,10,0,0,false));
            Last=new(rows,20,1048576*8.62,333824);
            Open(0);await Task.Delay(500);await Capture(main.Surface,"overview");
            Action(0);await Task.Delay(500);
            for(int i=0;i<30;i++)panel!.Traffic(new(rows,20,1048576*(i==29?8.62:4+2*Math.Sin(i*.91)+2*Math.Cos(i*2.5)),333824));
            await Task.Delay(250);await Capture(panel!.Surface,"quick");
            panel.TestHover();await Task.Delay(250);await Capture(panel.Surface,"hover");
            panel.TestPage("apps",false);await Task.Delay(380);panel.Traffic(Last);await Capture(panel.Surface,"connections");
            panel.TestPage("modes");panel.TestPage("regions");panel.HidePanel();
            foreach(int index in new[]{1,2,3,4,5}){Open(index);await Task.Delay(120);}
            await Capture(main.Surface,"settings");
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
