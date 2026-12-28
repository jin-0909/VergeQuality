global using Microsoft.UI.Xaml;
global using Microsoft.UI.Xaml.Controls;
global using Microsoft.UI.Xaml.Media;
global using static VergeQuality4.UI;
using Microsoft.UI.Text;
using Windows.ApplicationModel.DataTransfer;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
namespace VergeQuality4;
internal static class UI
{
    public static Style StyleOf(string s)=>(Style)Application.Current.Resources[s];
    public static FontIcon Glyph(string glyph,double size=16)=>new(){Glyph=glyph,FontSize=size};
    public static TextBlock Txt(string text,double size=14,bool bold=false,bool muted=false,bool wrap=false)
    {
        var t=new TextBlock{Text=text,FontSize=size,VerticalAlignment=VerticalAlignment.Center,Opacity=muted?.72:1,TextTrimming=TextTrimming.CharacterEllipsis,
            TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap};
        if(bold)t.FontWeight=FontWeights.SemiBold;return t;
    }
    public static StackPanel Stack(params UIElement[] content){var stack=new StackPanel{Spacing=4,VerticalAlignment=VerticalAlignment.Center};foreach(var x in content)stack.Children.Add(x);return stack;}
    public static StackPanel Line(params UIElement[] content){var s=Stack(content);s.Orientation=Orientation.Horizontal;s.Spacing=8;return s;}
    public static Grid Row(FrameworkElement left,FrameworkElement right){
        var g=new Grid{ColumnSpacing=12};g.ColumnDefinitions.Add(new());g.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        g.Children.Add(left);Grid.SetColumn(right,1);g.Children.Add(right);return g;
    }
    public static Button Btn(object content,Action action,bool accent=false,bool quiet=false){
        var b=new Button{Content=content,VerticalAlignment=VerticalAlignment.Center};
        if(accent||quiet)b.Style=StyleOf(accent?"AccentButtonStyle":"SubtleButtonStyle");
        b.Click+=(_,_)=>action();return b;
    }
    public static Button Entry(string title,string detail,Action action,string glyph="\uE76C"){
        var b=Btn(Row(Stack(Txt(title,14,true),Txt(detail,12,false,true)),Glyph(glyph,12)),action,false,true);
        b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(10,8,10,8);return b;
    }
    static readonly Dictionary<string,BitmapImage> artwork=new();
    static BitmapImage Picture(string file){
        if(!artwork.TryGetValue(file,out var image))
            artwork[file]=image=new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory,"Artwork",file+".png")));
        return image;
    }
    public static FrameworkElement Flag(string key){
        var code=Plan.FlagCode(CountryName(key));
        if(code=="")return new Grid{Width=26,Children={Glyph(key switch{All=>"\uE9D9",Fast=>"\uE945",Manual=>"\uE8FB",_=>"\uE774"},17)}};
        return new Border{Width=26,Height=20,CornerRadius=new CornerRadius(3),BorderThickness=new Thickness(1),
            BorderBrush=(Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            Child=new Image{Width=24,Height=18,Source=Picture("Flags/"+code)}};
    }
    public static Image Logo(Platform site,int size=24){
        string key=site.Name.Split(' ')[0].ToLowerInvariant();
        var image=new Image{Height=size,Width=size};
        void Update()=>image.Source=Picture("Platforms/"+key+
            (image.ActualTheme==ElementTheme.Dark&&key is "grok" or "github" or "tiktok" or "x"?"-light":""));
        Update();image.ActualThemeChanged+=(_,_)=>Update();
        return image;
    }
    public static Grid Illustrated(FrameworkElement icon,FrameworkElement content){
        var grid=new Grid{ColumnSpacing=12};
        grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});grid.ColumnDefinitions.Add(new());
        grid.Children.Add(icon);Grid.SetColumn(content,1);grid.Children.Add(content);
        return grid;
    }
    public static Button Disclosure(FrameworkElement icon,FrameworkElement label,bool expanded,Action click){
        var b=Btn(Illustrated(icon,Row(label,Glyph(expanded?"\uE70E":"\uE70D",11))),click,false,true);
        b.HorizontalAlignment=b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.Padding=new Thickness(7,7,9,7);
        return b;
    }
    public static string ModeName(string key)=>key switch{"rule"=>"规则模式","global"=>"全局模式","direct"=>"直连模式",_=>"代理模式"};
    public static string CountryName(string region)=>region.StartsWith(Prefix)?region[Prefix.Length..]:region;
    public static string PlainIp(View v)=>v.Info.Text("ip");
    public static string VisibleIp(View v,bool hide)=>PlainIp(v)==""?"出口暂不可用":hide?"•••  •••  •••  •••":PlainIp(v);
    public static string Location(View v){
        var l=v.Info?["location"];var code=l.Text("country_code");
        string country=Plan.Regions.FirstOrDefault(r=>r[0]==code)?[1]??l.Text("country");
        return string.Join(" · ",new[]{country,l.Text("city")}.Where(x=>x!="").Distinct());
    }
    public static string TypeLabel(View v){
        var r=v.Info?["risk"];
        return r.Flag("is_datacenter")?"机房 IP":r.Flag("is_mobile")?"移动网络":"类型未定";
    }
    public static string Quality(View v){
        var r=v.Info?["risk"];
        return int.TryParse(r.Text("risk_score"),out int score)&&score is >=0 and <=100?$"风险参考分 {score}":"风险分暂无";
    }
    public static void CopyAddress(View v){if(PlainIp(v)=="")return;var p=new DataPackage();p.SetText(PlainIp(v));Clipboard.SetContent(p);}
    public static string[] SortedRegions(View v,string term="")=>v.Plan?.Members.Keys.Where(r=>CountryName(r).Contains(term,StringComparison.OrdinalIgnoreCase))
        .OrderBy(r=>IsArea(r)).ThenByDescending(r=>r==v.Region).ToArray()??[];
    public static string RegionDetail(View v,string region)
    {
        var nodes=v.Plan!.Members[region];var live=nodes.Where(v.Health.ContainsKey).Select(x=>v.Health[x].Delay).ToArray();
        return live.Length>0?$"{live.Length}/{nodes.Length} 可用   ·   {live.Min():F0} ms":$"{nodes.Length} 条   ·   待测速";
    }
    static readonly Dictionary<string,BitmapImage?> icons=new(StringComparer.OrdinalIgnoreCase);
    static async void LoadIcon(string app,Grid target)
    {
        try{
            if(!icons.TryGetValue(app,out var bitmap)){
                if(icons.Count>128)icons.Clear();icons[app]=null;
                var path=await Task.Run(()=>{
                    foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app)))
                        try{using(p){if(p.MainModule?.FileName is string full&&Path.IsPathFullyQualified(full)&&!full.StartsWith(@"\\")&&File.Exists(full))return full;}}catch{}
                    return null;
                });
                if(path==null)return;
                var file=await StorageFile.GetFileFromPathAsync(path);
                using var thumb=await file.GetThumbnailAsync(ThumbnailMode.SingleItem,40,ThumbnailOptions.UseCurrentScale);
                if(thumb==null)return;
                bitmap=new BitmapImage();await bitmap.SetSourceAsync(thumb);icons[app]=bitmap;
            }
            if(bitmap!=null){target.Children.Clear();target.Children.Add(new Image{Source=bitmap,Width=28,Height=28});}
        }catch{}
    }
    public static void RenderRows(StackPanel list,Snapshot snap,string app,bool onlyProxy,Action<string> select)
    {
        var sorted=snap.Flows.Where(f=>(!onlyProxy||f.IsProxy)&&(app==""||f.App==app)).GroupBy(f=>app==""?f.App:f.Host)
            .OrderByDescending(g=>g.Sum(x=>x.D+x.U)).ThenBy(g=>g.Key).Take(100).ToList();
        int i=0;
        foreach(var group in sorted){
            string detail=$"{group.Count()} 条    ↓ {MonitorData.Rate(group.Sum(x=>x.D))}    ↑ {MonitorData.Rate(group.Sum(x=>x.U))}";
            string route=string.Join(" / ",group.Select(f=>f.Network).Distinct())+"  ·  "+string.Join(" / ",group.Select(f=>f.Exit).Distinct());
            int proxied=app==""&&!onlyProxy?group.Count(f=>f.IsProxy):0;
            string marker=proxied==0?"":proxied==group.Count()?"代理":"含代理";
            // A cached row must also follow route changes when its name and rank stay the same.
            string id=app+"\n"+group.Key+"\n"+marker;
            if(i<list.Children.Count&&list.Children[i] is Button current&&current.Tag is ValueTuple<string,TextBlock,TextBlock> tag&&tag.Item1==id){
                tag.Item2.Text=detail;tag.Item3.Text=route;
            }else{
                var sub=Txt(detail,12,false,true);var meta=Txt(route,12,false,true);
                var title=Txt(group.Key,14,true);
                var label=Stack(title,sub);
                if(app!="")label.Children.Add(meta);
                FrameworkElement right=Glyph(app==""?"\uE76C":"\uE774",12);
                if(marker!=""){
                    title.Style=StyleOf("ProxyAppName");
                    var text=Txt(marker,11,true);text.Style=StyleOf("ProxyMarkerText");
                    right=Line(new Border{Style=StyleOf("ProxyMarker"),Child=text},right);
                }
                var body=Row(label,right);
                if(app==""){
                    var icon=new Grid{Width=28,Height=28,HorizontalAlignment=HorizontalAlignment.Left,Children={Glyph("\uECAA",18)}};
                    body.Children.Add(icon);label.Margin=new Thickness(38,0,0,0);LoadIcon(group.Key,icon);
                }
                var b=Btn(body,()=>select(group.Key),false,true);b.Tag=(id,sub,meta);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.HorizontalAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(7,9,7,9);
                if(app!=""){b.IsTabStop=false;b.IsHitTestVisible=false;}
                ToolTipService.SetToolTip(b,group.Key);
                if(i<list.Children.Count)list.Children.RemoveAt(i);
                list.Children.Insert(i,b);
            }
            i++;
        }
        while(list.Children.Count>i)list.Children.RemoveAt(list.Children.Count-1);
        if(i==0)list.Children.Add(Txt("暂无活动连接",14,false,true));
    }
}
