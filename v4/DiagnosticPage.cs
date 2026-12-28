using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace VergeQuality4;

internal sealed partial class Dashboard
{
    static readonly int[] windows=[15,60,360,1440,4320,10080];
    int windowIndex=1,reportPage,revision;
    DiagnosticReport? report;
    bool exporting;
    string feedback="";
    void ForgetReport(){
        revision++;report=null;reportPage=0;feedback="";
    }
    void DiagnosticsCard(){
        var range=Filter(["最近 15 分钟","最近 1 小时","最近 6 小时","最近 24 小时","最近 3 天","最近 7 天"],windowIndex,"日志时间范围");
        var preview=Btn(report==null?"预览日志":"刷新预览",PreviewReport);
        var save=Btn("导出 TXT",ExportReport,true);
        var clear=Btn("清空日志",ClearJournal,false,true);
        var details=Stack();details.Spacing=8;
        var result=Note(feedback);
        result.Visibility=feedback==""?Visibility.Collapsed:Visibility.Visible;
        void Render(){
            save.IsEnabled=!exporting&&report?.Lines.Length>0;
            details.Children.Clear();
            details.Visibility=report==null?Visibility.Collapsed:Visibility.Visible;
            if(report is not {} snapshot)return;
            details.Children.Add(Note(snapshot.Header));
            if(snapshot.Lines.Length==0){
                details.Children.Add(Note("此时段没有日志。可选择更长的时间范围，或开启记录后重现问题。"));
                return;
            }
            const int size=20;
            int pages=(snapshot.Lines.Length+size-1)/size;
            var text=Txt(string.Join("\n\n",snapshot.Lines.Skip(reportPage*size).Take(size)),13,false,false,true);
            text.IsTextSelectionEnabled=true;
            details.Children.Add(new ScrollViewer{Content=text,MaxHeight=220,Padding=new Thickness(0,0,14,0)});
            var prior=Btn("上一页",()=>{reportPage--;Render();},false,true);
            var next=Btn("下一页",()=>{reportPage++;Render();},false,true);
            prior.IsEnabled=reportPage>0;next.IsEnabled=reportPage+1<pages;
            details.Children.Add(Row(Note($"第 {reportPage+1} / {pages} 页"),Line(prior,next,
                Btn("收起",()=>{ForgetReport();result.Text="";Render();},false,true))));
        }
        Render();
        range.SelectionChanged+=(_,_)=>{
            if(range.SelectedIndex<0||windowIndex==range.SelectedIndex)return;
            windowIndex=range.SelectedIndex;ForgetReport();result.Text="";Render();
        };
        var controls=Row(range,Line(preview,save));
        var extra=Stack(result,details);extra.Spacing=6;
        Card(Row(H("诊断日志"),Toggle(app.Options.Diagnostics,SetRecording)),
            Note("仅在本机记录运行状态、选线结果和错误码。保留最近 7 天，最多 2 MiB。关闭后停止新增。"),
            controls,Row(Note("先预览，再导出所有页。不含订阅链接、节点名、IP 或访问列表，不自动上传。"),clear),extra);
    }
    void SetRecording(bool on){
        if(Program.Preview)return;
        bool before=app.Options.Diagnostics;
        if(!app.Busy){
            try{
                app.Options.Diagnostics=on;app.Options.Store();
                app.Engine.Log.Enable(on);
                ForgetReport();
                feedback=on?"已开启。之后发生的事件将记录在本机。":"已停止记录。已有日志仍可导出或清空。";
            }catch{app.Options.Diagnostics=before;feedback="无法保存设置，请检查本地数据目录权限。";}
        }
        Paint();
    }
    async void ClearJournal(){
        if(Program.Preview||!await Confirm("清空诊断日志","将清除本机的诊断记录。已导出的文件、选线历史和设置将保留。"))return;
        ForgetReport();
        try{app.Engine.Log.Clear();feedback="已清空本机诊断日志。";}
        catch{feedback="清空失败，请检查文件权限或占用情况。";}
        if(index==5)Paint();
    }
    async void PreviewReport(){
        if(Program.Preview)return;
        ForgetReport();
        int id=revision,minutes=windows[windowIndex];
        string version=app.State.Version;
        feedback="正在读取本机日志…";Paint();
        try{
            var snapshot=await Task.Run(()=>app.Engine.Log.Report(minutes,version));
            if(revision!=id)return;
            report=snapshot;feedback="";
        }catch{if(revision==id)feedback="无法读取日志，请检查文件大小和权限。";}
        if(index==5&&revision==id)Paint();
    }
    static async Task SaveReport(StorageFile file,DiagnosticReport snapshot){
        if(!file.FileType.Equals(".txt",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        await FileIO.WriteTextAsync(file,snapshot.Text);
    }
    FileSavePicker ReportPicker(){
        var picker=new FileSavePicker{SuggestedFileName=$"VergeQuality-{DateTime.Now:yyyyMMdd-HHmmss}",
            SuggestedStartLocation=PickerLocationId.DocumentsLibrary};
        InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
        picker.FileTypeChoices.Add("文本日志",new List<string>{".txt"});
        return picker;
    }
    async void ExportReport(){
        if(Program.Preview||exporting||report is not {Lines.Length:>0} snapshot)return;
        exporting=true;
        int id=revision;
        try{
            var file=await ReportPicker().PickSaveFileAsync();
            if(file==null||revision!=id)return;
            await SaveReport(file,snapshot);
            if(id==revision)feedback=$"已导出 {snapshot.Lines.Length} 条。请检查文件后自行分享。";
        }catch{if(id==revision)feedback="保存失败，请选择可写位置并使用 .txt 扩展名。";}
        finally{exporting=false;if(index==5&&!app.Quitting)Paint();}
    }
    internal async Task DemoReport(){
        if(!Program.Preview)return;
        var log=app.Engine.Log;
        try{
            Ensure(ReportPicker().FileTypeChoices.Count==1,"diagnostic picker");
            log.Enable(true);
            log.Add(EventKind.启动);
            log.Add(EventKind.服务检查,http:403);
            log.Add(EventKind.自动同步,elapsed:324,summary:HealthSummary.From(app.State,app.Options));
            report=log.Report(60,app.State.Version);
            var file=await StorageFile.GetFileFromPathAsync(FileAt("diagnostics-v1.jsonl"));
            var folder=await file.GetParentAsync();
            var sample=await folder.CreateFileAsync("diagnostic-test.txt",CreationCollisionOption.GenerateUniqueName);
            try{
                await SaveReport(sample,report);
                Ensure(await FileIO.ReadTextAsync(sample)==report.Text&&report.Lines.Length==3,"diagnostic export");
            }finally{await sample.DeleteAsync(StorageDeleteOption.PermanentDelete);}
            Paint();
        }finally{
            log.Enable(false);log.Clear();
            try{Directory.Delete(Home);}catch(IOException){}
        }
    }
}
