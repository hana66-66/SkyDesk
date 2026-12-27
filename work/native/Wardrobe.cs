using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;
namespace SkyDesk {
 public sealed class DressIndex {
   public string hero{get;set;} public string file{get;set;}
   public List<Dress> items{get;set;}
 }
 public sealed class Dress {
   public string label{get;set;} public string kind{get;set;} public string asset{get;set;}
   public string path{get;set;} public string code{get;set;} public string skin{get;set;}
   public string voice{get;set;} public string myth{get;set;}
   public string Key{get{return kind+"."+code+"."+label;}}
   public bool IsEpic{get{return kind=="超级时装";}}
   public bool Base{get{return kind=="形态";}}
   public string Display{get{return Base?label:(IsEpic?"★ ":"")+label;}}
   public string Missing;
   public NativeEntry Entry;
   public bool OK{get{return Entry!=null;}}
   public override string ToString(){return Display;}
   public void Resolve(string root,NativeEntry hero){
     if(String.IsNullOrEmpty(asset)){Missing="图鉴未提供骨骼";return;}
     if(asset==hero.assetName){Entry=hero;return;}
     string dir=Path.GetFullPath(Path.Combine(root,path));
     if(!dir.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return;
     string atlas=Path.Combine(dir,asset+".atlas");
     try{
      if(!File.Exists(atlas)){Missing="缺少图集";return;}
      string page=File.ReadLines(atlas).First(s=>s.Trim().Length>0).Trim();
      if(!File.Exists(Path.Combine(dir,page))){Missing="缺少贴图";return;}
      if(!File.Exists(Path.Combine(dir,asset+"_side.bytes"))){Missing="缺少骨骼";return;}
      Entry=new NativeEntry{id=hero.id,assetName=asset,stars=hero.stars,name=hero.name,Dir=dir,File=atlas};
     }catch(Exception){Missing="无法读取";}
   }
 }
 internal static partial class App {
  static Dress worn;
  static List<Dress> wearable;
  static string LocalRoot;
  static bool wardrobeOpen,bookOpen;
  static int wardrobeTab;
  static readonly Dictionary<string,BitmapSource> mini=new Dictionary<string,BitmapSource>();
  static readonly string[] wardrobeButtons={"ShowStage","ShowNormal","ShowEpic"};
  static void ReadDresses(){
    LocalRoot=Path.GetDirectoryName(Folder);
    Dictionary<string,DressIndex> books;
    using(var reader=new StreamReader(Data("dresses"),Encoding.UTF8))
     books=new JavaScriptSerializer().Deserialize<List<DressIndex>>(reader.ReadToEnd()).ToDictionary(i=>i.hero);
    foreach(var p in All){
      DressIndex group;
      if(!books.TryGetValue(p.Id,out group))continue;
      p.WikiFile=group.file;
      foreach(var d in group.items){
       d.Resolve(LocalRoot,p.Local);
       if(d.Base&&p.Dresses.Any(t=>t.asset==d.asset&&t.skin==d.skin&&t.voice==d.voice)){
         if(!String.IsNullOrEmpty(d.myth))p.Dresses.First(t=>t.asset==d.asset&&t.skin==d.skin&&t.voice==d.voice).myth=d.myth;
         continue;
       }
       p.Dresses.Add(d);if(!d.Base)p.Words+=" "+d.label+" "+d.code;
      }
      if(p.HasEpic)p.Meta+="  ·  超级时装";
    }
  }
  static void AddBaseSkins(Person p){
   if(p.Extended)return;
   var rig=new NativeRig(p.Local);
   var standard=rig.Skin;
   foreach(var d in p.Dresses.Where(x=>x.asset==p.Local.assetName&&String.IsNullOrEmpty(x.skin)))d.skin=standard;
   foreach(var s in rig.Skins){
     if(p.Dresses.Any(d=>d.Entry==p.Local&&d.skin==s))continue;
     p.Dresses.Add(new Dress{asset=p.Local.assetName,code=s,skin=s,Entry=p.Local,label=NativeRig.Label(s),kind="形态",voice="",myth=""});
   }
   p.DefaultSkin=standard;p.Extended=true;
  }
  static Dress Initial(Person p){
    AddBaseSkins(p);
    string key=Read("dress."+p.Id);
    string skin=Read("skin."+p.Id,p.DefaultSkin);
    return p.Dresses.FirstOrDefault(d=>d.OK&&d.Key==key)??p.Dresses.FirstOrDefault(d=>d.Entry==p.Local&&d.skin==skin)??p.Dresses.First(d=>d.Entry==p.Local);
  }
  static LocalLines Lines(Person p,Dress d){
    string group=d==null?"":d.voice;
    if(d!=null&&!String.IsNullOrEmpty(d.myth)&&Read("myth."+p.Id+"."+d.Key)=="1")group=d.myth;
    var lines=LocalLines.Load(LocalRoot,null,p.Id,p.WikiFile,group);
    return p.Id=="princess"&&lines.Count==0?LocalLines.Princess():lines;
  }
  static void Wear(Dress d){
    if(d==null||!d.OK||arranging)return;
    Select(current,d);
  }
  static void CloseDrawers(){
    wardrobeOpen=bookOpen=false;
    Find<Border>("Drawer").Visibility=Visibility.Collapsed;
  }
  static void OpenDrawer(bool outfits){
    wardrobeOpen=outfits;bookOpen=!outfits;
    Find<Border>("Drawer").Visibility=Visibility.Visible;
    Find<StackPanel>("DressTabs").Visibility=outfits?Visibility.Visible:Visibility.Collapsed;
    Find<Grid>("BookHead").Visibility=outfits?Visibility.Collapsed:Visibility.Visible;
    Find<ScrollViewer>("DressScroll").Visibility=outfits?Visibility.Visible:Visibility.Collapsed;
    Find<ScrollViewer>("LineScroll").Visibility=outfits?Visibility.Collapsed:Visibility.Visible;
    if(outfits){
      wardrobeTab=current.HasEpic?2:current.Dresses.Any(d=>!d.Base)?1:0;
      DrawClothes();
    }else DrawBook();
  }
  static SolidColorBrush ColorOf(byte r,byte g,byte b){return new SolidColorBrush(Color.FromRgb(r,g,b));}
  static void DrawClothes(){
   if(!wardrobeOpen)return;
   var dressPanel=Find<WrapPanel>("Dresses");dressPanel.Children.Clear();
   var groups=new[]{"形态","时装","超级时装"};
   bool epic=wardrobeTab==2;
   for(int i=0;i<groups.Length;i++){
    var b=Btn(wardrobeButtons[i]);int n=current.Dresses.Count(t=>t.kind==groups[i]);
    b.Content=groups[i]+"  "+n;b.IsEnabled=n>0;
    b.Background=i==wardrobeTab?ColorOf(49,71,136):ColorOf(238,242,252);
    b.Foreground=i==wardrobeTab?Brushes.White:ColorOf(52,70,112);
   }
   foreach(var d in current.Dresses.Where(z=>z.kind==groups[wardrobeTab])){
    var button=new Button{Width=epic?202:128,Height=epic?181:113,Margin=new Thickness(0,0,7,8),Padding=new Thickness(2),IsEnabled=d.OK};
    var content=new StackPanel{Width=epic?195:124};
    bool selected=worn==d;
    button.Background=selected?ColorOf(213,226,255):d.IsEpic?ColorOf(255,242,208):ColorOf(239,244,252);
    string tip=d.label;
    if(d.OK){
      BitmapSource src;
      string key=current.Id+"."+d.Key;
      if(!mini.TryGetValue(key,out src)){
        try{
         var rig=new NativeRig(d.Entry,d.skin);
         rig.Sample("idle",.13,"front");mini[key]=src=rig.Surface.Copy(true);
        }catch{button.IsEnabled=false;tip+=" · 素材读取失败";}
      }
      var img=new Image{Width=epic?163:88,Height=epic?112:64,Source=src,Stretch=Stretch.Uniform};
      RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.NearestNeighbor);
      content.Children.Add(img);
    }else{
      content.Children.Add(new TextBlock{Text=d.Missing,Height=64,Padding=new Thickness(0,22,0,0),TextAlignment=TextAlignment.Center});
      tip+=" · "+d.Missing;
    }
    content.Children.Add(new TextBlock{Text=d.label,FontSize=epic?14:12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,epic?10:5,2,epic?3:0),TextTrimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Center});
    bool unique=!String.IsNullOrEmpty(d.voice)&&d.voice!=current.Id;
    content.Children.Add(new TextBlock{Text=!d.OK?"暂不可用":(selected?"✓  使用中  ·  ":"")+(unique?"专属台词":epic?"沿用普通台词":d.Base?"角色形态":"普通时装"),FontSize=epic?12:10.5,Foreground=selected?ColorOf(46,80,170):ColorOf(117,93,65),TextAlignment=TextAlignment.Center});
    button.Content=content;button.ToolTip=tip;
    button.Click+=(s,e)=>{Wear(d);CloseDrawers();};
    dressPanel.Children.Add(button);
   }
   if(epic){
     dressPanel.Children.Add(new TextBlock{Text="点击时装即可穿戴。打开台词册，点选带播放标记的台词可试听原声。",Width=399,Margin=new Thickness(4,10,0,0),TextWrapping=TextWrapping.Wrap,Foreground=ColorOf(79,99,142),FontSize=12});
   }
   Find<ScrollViewer>("DressScroll").ScrollToTop();
  }
  static void DrawBook(){
    if(!bookOpen)return;
    var host=Find<StackPanel>("Lines");host.Children.Clear();
    var script=pet.Script;
    Text("LineCount").Text=(script.Group=="英配译文"?"英配译文":script.Group=="普通"?"普通台词":script.Group=="开花"?"开花台词":script.Count>0?"专属台词":"角色台词")+"   /   "+script.Count+" 条";
    var myth=Btn("Myth");
    bool available=worn!=null&&!String.IsNullOrEmpty(worn.myth);
    myth.Visibility=available?Visibility.Visible:Visibility.Collapsed;
    if(available)myth.Content=Read("myth."+current.Id+"."+worn.Key)=="1"?"使用原台词":"切换开花台词";
    var v=Find<ScrollViewer>("LineScroll");v.ScrollToTop();
    if(script.Count==0){
      host.Children.Add(new TextBlock{Text="本地图鉴没有收录"+current.Name+"的台词。\n可以在「台词」文件夹添加 "+current.Id+".json。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,28,10,0),Foreground=ColorOf(83,104,148)});
      return;
    }
    Text("LineCount").ToolTip=script.Origin+" · "+script.Group;
    int voiced=0;
    foreach(var entry in script.Entries){
      var clip=pet.Voices.Find(entry,pet.Player.Language);
      if(clip!=null)voiced++;
      var panel=new StackPanel{Width=369};
      var header=new Grid();
      header.Children.Add(new TextBlock{Text=entry.Label,FontSize=11,Foreground=ColorOf(91,114,164)});
      string badge=clip==null?"仅字幕":"▶  "+VoiceBank.Label(clip.Language)+"   "+clip.duration.ToString("0.0")+" 秒";
      header.Children.Add(new TextBlock{Text=badge,HorizontalAlignment=HorizontalAlignment.Right,FontSize=11,
        Foreground=clip==null?ColorOf(107,122,148):ColorOf(39,91,178),FontWeight=clip==null?FontWeights.Normal:FontWeights.SemiBold});
      panel.Children.Add(header);
      panel.Children.Add(new TextBlock{Text=entry.Text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0),FontSize=13});
      var btn=new Button{Content=panel,Tag=entry,Background=ColorOf(240,244,252),Height=double.NaN,Padding=new Thickness(9,7,9,7),Margin=new Thickness(0,0,7,5),ToolTip=clip==null?"显示字幕，当前语种缺少本地录音":"播放原声并显示字幕，静音时仅显示字幕"};
      btn.Click+=(s,e)=>pet.PreviewLine(entry);host.Children.Add(btn);
    }
    Text("LineCount").Text+="   ·   "+voiced+" 条有声";
    if(script.Group=="英配译文"){
     // Keep newly supplied takes accessible even before a translation exists.
     var listed=new HashSet<string>(script.Entries.Select(t=>t.AudioName("en")));
     foreach(var clip in pet.Voices.ForHero(current.Id,pet.Player.Language).Where(c=>!listed.Contains(c.name)).OrderBy(c=>c.name)){
      var item=new Button{Content="▶  英语原声   "+clip.name+"   ·   "+clip.duration.ToString("0.0")+" 秒",Margin=new Thickness(0,0,7,5)};
      item.Click+=(s,e)=>{pet.Do("idle");pet.Player.Play(clip);};
      host.Children.Add(item);
     }
    }
  }
  static void SetupWardrobe(){
    On("Closet",()=>{if(wardrobeOpen)CloseDrawers();else OpenDrawer(true);});
    On("Book",()=>{if(bookOpen)CloseDrawers();else OpenDrawer(false);});
    On("DrawerClose",CloseDrawers);
    for(int i=0;i<3;i++){int index=i;On(wardrobeButtons[i],()=>{wardrobeTab=index;DrawClothes();});}
    On("Myth",()=>{
     if(worn==null||String.IsNullOrEmpty(worn.myth))return;
     string key="myth."+current.Id+"."+worn.Key;
     opts[key]=Read(key)=="1"?"0":"1";pet.Script=Lines(current,worn);
     Describe();DrawBook();pet.Speak("happy");Save();
    });
  }
 }
}
