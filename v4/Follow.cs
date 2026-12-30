namespace VergeQuality4;

internal sealed partial class Engine
{
    // Remember positive observations only for this running instance and profile.
    // A saved undo target says nothing about the choice immediately before reload.
    sealed record FollowSnapshot(string Profile,string Main,Dictionary<string,string> Attached){
        internal static FollowSnapshot? From(RouteMap map)=>map.Saved.Count==0?null:
            new(map.Profile,map.Main,map.Saved.Where(p=>map.Attached(p.Key)).ToDictionary());
    }
    FollowSnapshot? lastFollow;
    readonly string followSalt=Guid.NewGuid().ToString("N");
    readonly Dictionary<(uint,bool),FollowInfo> followLog=new();
    void FollowEvent(RouteMap map,string name,string original,FollowReason reason,string action,bool readback=false){
        var now=map.Now.GetValueOrDefault(name,"");
        var id=Convert.ToUInt32(Hash(followSalt+"\n"+map.Profile+"\n"+name)[..8],16);
        var info=new FollowInfo(id,reason,map.HasMenu(name),now==Menu,now==original,
            now==map.Choices.GetValueOrDefault(name)?.FirstOrDefault(),map.RuleCount(name));
        if(action==""&&followLog.GetValueOrDefault((id,readback))==info)return;
        if(!readback)followLog.Remove((id,true));
        followLog[(id,readback)]=info;
        Log.Add(readback?EventKind.跟随回读:EventKind.跟随判断,stage:Journal.Action(action),follow:info);
    }
    HashSet<string> DecideFollow(RouteMap map,Plan plan,FollowChange? edit,string action,string mode){
        var result=new HashSet<string>();
        foreach(var (name,original) in plan.Follow){
            FollowReason why;
            if(edit is {Enable:true}&&edit.Group==name)why=edit.Retry?FollowReason.恢复跟随:FollowReason.启用跟随;
            else if(map.Attached(name))why=FollowReason.保持跟随;
            else if(!map.Choices.TryGetValue(name,out var choices)||!map.Now.TryGetValue(name,out var now))why=FollowReason.组不可用;
            else if(!map.Restorable(name))why=FollowReason.保护原策略;
            else if(mode=="rule"&&!map.HasMenu(name)&&now==choices.FirstOrDefault()&&
                lastFollow is {} prior&&prior.Profile==map.Profile&&prior.Main==map.Main&&
                prior.Attached.GetValueOrDefault(name)==original)
                why=FollowReason.重载后首项回退;
            else why=FollowReason.保留当前选择;
            if(why is FollowReason.保持跟随 or FollowReason.重载后首项回退 or FollowReason.启用跟随 or FollowReason.恢复跟随)
                result.Add(name);
            FollowEvent(map,name,original,why,action);
        }
        if(edit is {Enable:false})FollowEvent(map,edit.Group,edit.Previous,FollowReason.取消跟随,action);
        // If the operation fails, an observed manual choice must still win on retry.
        lastFollow=FollowSnapshot.From(map);
        return result;
    }
    void ReadFollow(RouteMap map,string action,FollowChange? edit){
        lastFollow=FollowSnapshot.From(map);
        foreach(var (name,original) in map.Saved)
            FollowEvent(map,name,original,map.Attached(name)?FollowReason.已跟随:FollowReason.跟随中断,action,true);
        if(edit is {Enable:false})FollowEvent(map,edit.Group,edit.Previous,FollowReason.已解除,action,true);
    }
    void CheckLateChange(View view,string action){
        // A change in Clash during a long probe can be newer than the first
        // readback. Remember manual overrides; leave missing entries to the watcher.
        if(lastFollow is not {} before||view.Map is not {} map)return;
        foreach(var name in map.Saved.Keys){
            if(map.Attached(name)==before.Attached.ContainsKey(name))continue;
            if(!map.HasMenu(name)){view.RecheckFollow=true;continue;}
            if(map.Attached(name))before.Attached[name]=map.Saved[name];else before.Attached.Remove(name);
            FollowEvent(map,name,map.Saved[name],map.Attached(name)?FollowReason.已跟随:FollowReason.跟随中断,action,true);
        }
    }
    static bool SameEdit(FollowChange a,FollowChange b)=>a with{Affected=b.Affected}==b&&a.Affected.SequenceEqual(b.Affected);
}
