using System.Globalization;
namespace VergeQuality4;

internal sealed record SourcePolicy(bool Off=false,bool Reserve=false,int ResetDay=0,int ProtectAt=0,int WarnAt=10,
    double MaxRate=0,double ProbeRate=0,bool SkipUnknown=false,string Alias="",long Expiry=0,double TotalGiB=0);
internal sealed record NodePolicy(bool Favorite=false,bool Block=false,string Area="",double Rate=-1);
internal sealed record LineInfo(string Name,string Id,string Source,string Area,double? Rate,NodePolicy Policy,string Reason);

internal sealed class Subscription
{
    public string Id="",Label="",Issue="",Hold="";
    public SourcePolicy Policy=new();
    public long? Used,Total;
    public long Updated,Expiry;
    public DateTime? Reset;
    public int Count,Included,Previous;
    public double? Left=>Used is long used&&Total is >0?Math.Max(0,1-used/(double)Total.Value):null;
    public string Title=>Policy.Alias==""?Label:Policy.Alias;
    public bool Stale=>Updated<=0||History.Now-Updated>86400;
    public int? Days=>Expiry>0?(DateTimeOffset.FromUnixTimeSeconds(Expiry).LocalDateTime.Date-DateTime.Today).Days:null;
    public string State=>Policy.Off?"已停用":Issue!=""?Issue:Hold!=""?Hold:Included==0?"无符合条件的节点":Policy.Reserve?"备用":"主力";
    public string Alert{
        get{
            if(Policy.Off)return "";
            var reasons=new List<string>();
            if(Issue!="")reasons.Add(Issue);
            if(Expiry>0&&Expiry<=History.Now)reasons.Add("已到期");
            else if(Days is <=14)reasons.Add($"{Days} 天后到期");
            if(Left is double remain&&remain*100<=Math.Max(Policy.WarnAt,Policy.ProtectAt)+1e-8)reasons.Add($"剩余 {remain:P1}");
            return string.Join(" · ",reasons);
        }
    }
    public static string Size(long? bytes)=>bytes is long n?$"{n/1073741824d:0.##} GiB":"未知";
    public string Usage=>Total is >0&&Used!=null?$"剩余 {Size(Math.Max(0,Total.Value-Used.Value))} / {Size(Total)}":"已用 "+Size(Used)+" · 余量未知";
    public static DateTime NextReset(int day,DateTime today){
        var month=new DateTime(today.Year,today.Month,1);
        DateTime At(DateTime m)=>m.AddDays(Math.Min(day,DateTime.DaysInMonth(m.Year,m.Month))-1);
        return At(month)>today.Date?At(month):At(month.AddMonths(1));
    }
    static long? Number(JsonNode? n,string field)=>long.TryParse(n.Text(field),out var x)&&x>=0?x:null;
    public Subscription(){}
    public Subscription(JsonNode item,string label,Options options){
        Id=item.Text("uid");Label=label;Policy=options.Sources.GetValueOrDefault(Id)??new();
        var extra=item["extra"];
        var up=Number(extra,"upload");var down=Number(extra,"download");
        if(up.HasValue&&down.HasValue&&up.Value<=long.MaxValue-down.Value)Used=up+down;
        Total=Policy.TotalGiB>0?(long)(Policy.TotalGiB*1073741824):Number(extra,"total");
        if(Total==0)Total=null;
        Expiry=Policy.Expiry>0?Policy.Expiry:Number(extra,"expire")??0;
        if(Expiry is <0 or >253402214400)Expiry=0;
        Updated=Number(item,"updated")??0;if(Updated>253402214400)Updated=0;
        if(Policy.ResetDay is >=1 and <=31)Reset=NextReset(Policy.ResetDay,DateTime.Today);
        if(Expiry>0&&Expiry<=History.Now)Hold="已到期";
        else if(Left is double left&&left*100<=Policy.ProtectAt+1e-8)Hold="余量保护";
    }
    public void Inspect(JsonArray proxies){
        if(Reset.HasValue||Updated<=0)return;
        foreach(var n in proxies){
            var match=Regex.Match(n.Text("name"),@"(?:重置|重設)[^\d]{0,12}(\d{1,3})\s*天");
            if(match.Success){
                Reset=DateTimeOffset.FromUnixTimeSeconds(Updated).LocalDateTime.Date.AddDays(int.Parse(match.Groups[1].Value));return;
            }
        }
    }
    static readonly Regex Cost=new(@"(?<![\d.])(\d{1,3}(?:\.\d{1,3})?)\s*(?:倍率|倍|[x×](?![a-z0-9]))|(?<![a-z0-9])(?:倍率\s*[:：]?|[x×])\s*(\d{1,3}(?:\.\d{1,3})?)(?![a-z0-9.])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static double? Rate(string name){
        var m=Cost.Match(name);
        if(!m.Success)return null;
        return double.TryParse(m.Groups[1].Value+m.Groups[2].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double x)&&x<=100?x:null;
    }
    public bool AcceptRate(double? rate,bool probe){
        if(!rate.HasValue)return !Policy.SkipUnknown;
        double cap=probe?Policy.ProbeRate:Policy.MaxRate;
        return cap<=0||rate<=cap;
    }
}
