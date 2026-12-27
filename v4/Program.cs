using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace VergeQuality4;
internal static class Program
{
    public static bool Preview,Silent;
    static string SessionName=>"Local\\VQ4-"+System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
    public static EventWaitHandle? Wake,Stop;
    [STAThread]
    public static int Main(string[] args)
    {
        Preview=args.Contains("--preview");
        Silent=args.Contains("--follow")||args.Contains("--login");
        if(Preview)Home=Path.Combine(Path.GetTempPath(),"VergeQuality4Preview-"+Environment.ProcessId);
        string name=SessionName+(Preview?"Preview":"");
        using var guard=new Mutex(false,name);
        bool Take(int timeout){try{return guard.WaitOne(timeout);}catch(AbandonedMutexException){return true;}}
        using var wake=Wake=new(false,EventResetMode.AutoReset,name+"Show");
        using var stop=Stop=new(false,EventResetMode.AutoReset,name+"Stop");
        bool cleanup=args.Contains("--cleanup"),close=cleanup||args.Contains("--stop");
        if(!Take(0)){
            if(close){stop.Set();if(!Take(45000))return 2;}
            else{if(!Silent)wake.Set();return 0;}
        }
        try{
            if(close){
                if(cleanup)Task.Run(()=>new Engine().Restore(true)).GetAwaiter().GetResult();
                return 0;
            }
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(init=>{
                var context=new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _=new App();
            });
            return Environment.ExitCode;
        }catch(Exception ex){
            if(!Silent&&!close)Native.Alert(Engine.Message(ex));
            return 1;
        }finally{guard.ReleaseMutex();}
    }
}
