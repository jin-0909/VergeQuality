using VergeQuality4;
using static VergeQuality4.Data;

internal static class FollowTests
{
    const string ManualGroup="手动切换线路",Auto="自动切换线路",Node="节点 A";
    public static async Task Run(Engine e,Api api,string root,JsonObject doc){
        var cfg=doc.DeepClone().AsObject();
        var file=Path.Combine(root,"clash-verge.yaml");
        cfg["profile"]=new JsonObject{["store-selected"]=true};
        cfg["proxies"]=new JsonArray(new[]{"模拟美国",Node}.Select(name=>(JsonNode)new JsonObject{
            ["name"]=name,["server"]="127.0.0.1",["port"]=61000,["type"]="http"}).ToArray());
        void Add(string name,params string[] names)=>cfg.List("proxy-groups").Add(new JsonObject{
            ["name"]=name,["type"]="select",["proxies"]=ArrayOf(names)});
        Add(Auto,"模拟美国");Add(ManualGroup,Auto,Node,"DIRECT","REJECT");
        Add("Apple",ManualGroup,"模拟美国");Add("GlobalMedia",ManualGroup,"模拟美国");Add("独立组",Node,Auto);
        cfg["rules"]=ArrayOf(Enumerable.Range(1,574).Select(i=>$"DOMAIN,site{i}.test,{ManualGroup}")
            .Concat(["DOMAIN,apple.test,Apple","DOMAIN,media.test,GlobalMedia","DOMAIN,private.test,DIRECT","DOMAIN,ads.test,REJECT","MATCH,出口"]));
        async Task<View> Sync(string action="",string data=""){
            var view=await e.Refresh(action,data);
            Ensure(view.Ready&&view.Map!=null,"follow sync: "+view.Status);
            return view;
        }
        async Task<View> Set(View v,string name,bool enable)=>await Sync("group",JsonSerializer.Serialize(v.Map!.Change(name,enable)));
        try{
            File.WriteAllText(file,cfg.ToJsonString());await api.Apply(cfg);e.Guard.Reset();
            var view=await Sync("region",Prefix+"日本");
            await api.Choose(ManualGroup,Node);
            view=await Sync();
            foreach(var group in new[]{"Apple","GlobalMedia",ManualGroup})view=await Set(view,group,true);
            var disk=new Plan(root).Merge(cfg,doc); // global script only supplies the main selector
            File.WriteAllText(file,disk.ToJsonString());
            await api.Apply(disk);
            var lost=await api.Group(ManualGroup);
            Ensure(lost.Text("now")==Auto&&!lost.Strings("all").Contains(Menu),"fixture must reproduce first-item fallback");
            Ensure(await e.Changed(view),"monitor missed missing menu");
            view=await Sync("refresh");
            var after=await api.Group(ManualGroup);
            Console.WriteLine($"Reload: original=A, first=auto, menu restored={after.Strings("all").Contains(Menu)}, selected={after.Text("now")==Menu}");
            Ensure(after.Text("now")==Menu,"menu reattached without selecting it");
            Ensure((await Sync()).Map!.Now[ManualGroup]==Menu,"next sync lost selection");
            Ensure(view.Map!.Saved.All(p=>view.Map.Attached(p.Key))&&view.Map.Saved.Count==3,"other approved groups");
            Ensure(view.Map.RuleCount(ManualGroup)==574&&view.Map.Now["独立组"]==Node&&
                view.Map.Lookup("private.test").Exit=="DIRECT"&&view.Map.Lookup("ads.test").Exit=="REJECT","rules or unrelated selections changed");
            await api.Choose(ManualGroup,Auto);
            var guard=e.Settings.Guard;e.Settings.Guard=false;
            Ensure(await e.Changed(view),"monitor depends on guard");
            e.Settings.Guard=guard;
            view=await Sync("watch");
            Ensure(view.Map!.Interrupted.SequenceEqual([ManualGroup])&&view.Map.Now[ManualGroup]==Auto&&
                !await e.Changed(view),"manual first item reset or watch loop");
            var stale=view.Map.Change(ManualGroup,true);
            await api.Choose(ManualGroup,Node);
            Ensure(!(await e.Refresh("group",JsonSerializer.Serialize(stale))).Ready&&
                (await api.Group(ManualGroup)).Text("now")==Node,"stale resume");
            view=await Sync();
            Ensure(view.Map!.Now[ManualGroup]==Node&&view.Map.Interrupted.Length==1,"manual choice equal to original");
            view=await Set(view,ManualGroup,true);
            Ensure(view.Map!.Attached(ManualGroup)&&view.Map.Saved[ManualGroup]==Node,"resume");
            await api.Choose(ManualGroup,Auto);
            view=await Set(await Sync(),ManualGroup,true);
            view=await Set(view,ManualGroup,false);
            Ensure(view.Map!.Now[ManualGroup]==Node,"lost original on undo");
            await api.Choose(ManualGroup,Auto);
            view=await Set(await Sync(),ManualGroup,true);
            await api.Apply(disk);view=await Sync("watch");
            Ensure(view.Map!.Attached(ManualGroup)&&view.Map.Saved[ManualGroup]==Auto,"original first item");
            var restart=disk.DeepClone().AsObject();
            restart["external-controller-pipe"]=@"\\.\pipe\verge-mihomo-test-"+Guid.NewGuid().ToString("N");
            restart["mixed-port"]=Speed.Free(false);
            var other=Path.Combine(root,"restarted");Directory.CreateDirectory(other);
            using(var process=await Speed.Start(Engine.TestCore,other,restart)){
                try{
                    File.WriteAllText(file,restart.ToJsonString());
                    using var restarted=new Api(restart);
                    Ensure((await restarted.Group(ManualGroup)).Text("now")==Auto,"restart fallback");
                    view=await Sync();
                    Ensure(view.Map!.Saved.Keys.All(view.Map.Attached)&&(await restarted.Group(ManualGroup)).Text("now")==Menu,
                        "core replacement");
                }finally{
                    Speed.Stop(process);File.WriteAllText(file,disk.ToJsonString());
                }
            }
            await api.Choose(ManualGroup,Node);view=await Sync();
            Ensure(view.Map!.Interrupted.Contains(ManualGroup)&&view.Map.Now[ManualGroup]==Node,"manual after restart");
            await api.Apply(disk);
            var retained=(await api.Group(ManualGroup)).Text("now");
            Ensure(retained==Auto||retained==Node,"unexpected reload result");
            view=await Sync("watch");
            Ensure(view.Map!.Interrupted.Contains(ManualGroup)&&view.Map.Now[ManualGroup]==retained,"ambiguous loss after interruption");
            await api.Apply(disk);await api.Choose(ManualGroup,Auto);view=await Sync("watch");
            Ensure(view.Map!.Interrupted.Contains(ManualGroup)&&view.Map.Now[ManualGroup]==Auto,"first item after interruption");
            view=await Set(view,ManualGroup,true);
            await api.Apply(disk);
            await api.Choose(ManualGroup,"DIRECT");
            view=await Sync();
            Ensure(view.Map!.Now[ManualGroup]=="DIRECT"&&!view.Map.Restorable(ManualGroup),"protected fallback");
            await api.Choose(ManualGroup,Auto);view=await Sync();
            view=await Set(view,ManualGroup,true);
            await api.Apply(disk);
            var cold=new Engine{Settings=e.Settings};
            var coldView=await cold.Refresh();
            Ensure(coldView.Ready&&coldView.Map!.Interrupted.Contains(ManualGroup)&&coldView.Map.Now[ManualGroup]==Auto,
                "cold start inferred ownership");
            var retry=coldView.Map!.Change(ManualGroup,true);
            Ensure(retry.Retry&&!retry.HasMenu,"missing entry resume");
            var recovered=await cold.Refresh("group",JsonSerializer.Serialize(retry));
            Ensure(recovered.Ready&&recovered.Map!.Attached(ManualGroup),"failed missing entry resume");
            cold.Pipe?.Dispose();
            await api.Choose(ManualGroup,"REJECT");view=await Sync();
            Ensure(!view.Map!.Restorable(ManualGroup),"reject protection");
            await api.Choose(ManualGroup,Node);view=await Sync();
            view=await Set(view,ManualGroup,false);
            Ensure(!view.Map!.Saved.ContainsKey(ManualGroup)&&view.Map.Now[ManualGroup]==Node&&!view.Map.HasMenu(ManualGroup),"keep current");
            foreach(var name in new[]{"Apple","GlobalMedia"})view=await Set(view,name,false);
            var report=e.Log.Report(60,"").Text;
            Ensure(report.Contains("重载后首项回退")&&report.Contains("恢复跟随")&&report.Contains("跟随中断")&&
                report.Contains("574 条规则")&&!report.Contains(ManualGroup)&&!report.Contains(Node)&&!report.Contains(Auto),"diagnostic metadata");
            Console.WriteLine("4.4.2 PASS: manual/watch reload, both originals, replacement kernel, 574 rules, guard off, stale approval, protected choices, retry, keep, privacy");
        }finally{
            e.Settings.Follow.Clear();e.Settings.Store();e.Guard.Reset();
            File.WriteAllText(file,doc.ToJsonString());await api.Apply(doc);
        }
    }
}
