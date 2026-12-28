using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading;
using Forms=System.Windows.Forms;
using D=System.Drawing;

[assembly: AssemblyTitle("桌上浮游城")]
[assembly: AssemblyProduct("桌上浮游城 · 旅馆")]
[assembly: AssemblyVersion("0.4.5.0")]
namespace SkyDesk {
 public sealed class Person:System.ComponentModel.INotifyPropertyChanged {
  public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
  public NativeEntry Local; public string Meta {get;set;}
  BitmapSource thumb;
  public BitmapSource Portrait {get{return thumb;}set{thumb=value;var h=PropertyChanged;if(h!=null)h(this,new System.ComponentModel.PropertyChangedEventArgs("Portrait"));}}

  public string Id {get;set;} public string Name {get;set;} public string Kind {get;set;}
  public string Words,Url,WikiFile,DefaultSkin;
  public bool Extended;
  public List<Dress> Dresses=new List<Dress>();
  public bool HasEpic {get{return Dresses.Any(d=>d.IsEpic);}}
 }
 internal static partial class App {
  public static bool Test;
  static bool trayStart;
  public static string TestPath;
  public static string Root=AppDomain.CurrentDomain.BaseDirectory;
  public static readonly List<Person> All=new List<Person>();
  static Dictionary<string,string> opts=new Dictionary<string,string>();
  static string config;
  static Window hub;
  static Walker pet;
  static Forms.NotifyIcon tray;
  static ListBox rows;
  static TextBox query;
  static Person current;
  static string filter="全部";
  static string[] tabs={"All","Hero","Skin","Rest","Epic"};
  static int selectedTab=0;
  static EventWaitHandle wake;
  static bool busy,exiting,arranging;
  static ComboBox styles,faces;
  static Image preview;
  static readonly ScaleTransform stageFace=new ScaleTransform();
  static double stageScale;
  static string stagePose;
  static string marked;
  static void MarkAction(string name){
    if(marked==name)return;
    if(marked!=null){
      Button old=Btn(marked);
      if(old!=null){
        old.ClearValue(Button.ForegroundProperty);old.ClearValue(Button.BackgroundProperty);
        if(marked=="Gift"){old.Background=new SolidColorBrush(Color.FromRgb(255,230,173));old.Foreground=new SolidColorBrush(Color.FromRgb(112,63,37));}
      }
    }
    marked=name;
    if(name!=null){
      Button chosen=Btn(name);
      if(chosen!=null){chosen.Background=new SolidColorBrush(Color.FromRgb(58,83,143));chosen.Foreground=Brushes.White;}
    }
  }
  static readonly string[] orientations={"auto","front","side","back"};
  static string Folder;
  static bool Loved(Person p){return Read("fav."+p.Id)=="1";}
  static void SetFavorite(){
    if(Loved(current))opts.Remove("fav."+current.Id);else opts["fav."+current.Id]="1";
    Describe();Filter(selectedTab);Save();
  }
  static void Thumbs(){
    var dispatcher=Application.Current.Dispatcher;
    var t=new Thread(new ThreadStart(delegate{
      var buffer=new Raster();
      foreach(var p in All){
        if(exiting||dispatcher.HasShutdownStarted)return;
        try{
          var sample=new NativeRig(p.Local,null,buffer);
          sample.Sample("idle",.13,"front");
          var src=sample.Surface.Copy(true);var entry=p;
          dispatcher.BeginInvoke(new Action(delegate{entry.Portrait=src;}),DispatcherPriority.Background);
        }catch(Exception error){Debug.WriteLine(error.Message);}
      }
    }));
    t.SetApartmentState(ApartmentState.STA);t.IsBackground=true;t.Priority=ThreadPriority.BelowNormal;t.Start();
  }
  static void StillThumbs(){
    for(int i=0;i<Math.Min(12,All.Count);i++){var n=new NativeRig(All[i].Local);n.Sample("idle",.13,"front");All[i].Portrait=n.Surface.Copy(true);}
  }
  static Stream Data(string id){return Assembly.GetExecutingAssembly().GetManifestResourceStream(id);}
  static void ReadCatalog(){
    using(var reader=new StreamReader(Data("catalog"),Encoding.UTF8)){
      string s;
      while((s=reader.ReadLine())!=null){
       var a=s.Split('\t');
       if(a.Length!=5 || !a[4].StartsWith("https://crystal203.github.io/gtlibrary/#view=spine&",StringComparison.Ordinal) || a[4].Contains("\""))continue;
       All.Add(new Person{Id=a[0],Name=a[1],Kind=a[2],Words=a[3],Url=a[4]});
      }
    }
    var links=All.ToDictionary(p=>p.Id);All.Clear();
    Folder=Path.Combine(Root,"角色素材");
    if(Test&&Directory.Exists(Path.Combine(TestPath,"角色素材")))Folder=Path.Combine(TestPath,"角色素材");
    if(Test&&!Directory.Exists(Folder))Folder=Path.GetFullPath(Path.Combine(TestPath,@"..\..\outputs\桌上浮游城\角色素材"));
    if(!File.Exists(Path.Combine(Folder,"manifest.json")))throw new InvalidDataException("请把「角色素材」目录连同 manifest.json 放到桌宠程序旁边。");
    foreach(var a in NativeEntry.Read(Folder)){
      Person p;
      if(!links.TryGetValue(a.id,out p))p=new Person{Id=a.id,Url="https://crystal203.github.io/gtlibrary/#view=spine&resource="+Uri.EscapeDataString(a.id)};
      p.Local=a;p.Name=a.name;p.Kind=a.stars==0?"特别":a.stars+" ★";
      p.Words+=" "+a.shortName+" "+a.englishName+" "+a.assetName+" "+a.role+" "+a.element;
      p.Meta=a.stars==0?"浮游城  ·  NPC":a.element+"属性  ·  "+a.role;
      All.Add(p);
    }
    ReadDresses();
    if(All.Count==0)throw new InvalidDataException("没有可用的本地角色。");
  }
  static T Find<T>(string name) where T:class {return (T)hub.FindName(name);}
  static Button Btn(string name){return Find<Button>(name);}
  static void On(string name, Action f){Btn(name).Click+=(s,e)=>f();}
  static TextBlock Text(string name){return Find<TextBlock>(name);}
  static string Read(string key,string fallback=""){
   string s;return opts.TryGetValue(key,out s)?s:fallback;
  }
  static void Save(){
   if(Test||pet==null)return;
   opts["role"]=current.Id;opts["zoom"]=pet.Zoom.ToString();
   opts["perch"]=pet.Perch?"1":"0";opts["quiet"]=pet.Quiet?"1":"0";
   opts["fixed"]=pet.Fixed?"1":"0";opts["through"]=pet.Through?"1":"0";opts["x"]=((int)pet.X).ToString();opts["y"]=((int)pet.Y).ToString();
   try{Directory.CreateDirectory(Path.GetDirectoryName(config));File.WriteAllLines(config,opts.Select(p=>p.Key+"="+p.Value),Encoding.UTF8);}catch{}
  }
  static void Load(){
   config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkyDeskDemo","spine-v2.ini");
   if(!Test && File.Exists(config))try{
    foreach(string line in File.ReadAllLines(config,Encoding.UTF8)){
     int idx=line.IndexOf('=');
     if(idx>0)opts[line.Substring(0,idx)]=line.Substring(idx+1);
    }
   }catch{}
   current=All.FirstOrDefault(p=>p.Id==Read("role","princess"))??All[0];
  }
  static void Toggle(string key,bool initial,Action<bool> set){
    var box=Find<CheckBox>(key);box.IsChecked=initial;
    RoutedEventHandler changed=(s,e)=>{set(box.IsChecked==true);Describe();Save();};
    box.Checked+=changed;box.Unchecked+=changed;
  }
  static void Describe(){
    Text("Title").Text=current.Name; Text("Title").ToolTip=current.Name;
    Text("Code").Text=current.Meta;Text("Code").ToolTip=current.Id;
    if(pet.Script!=null){
      Btn("Book").Content=pet.Script.Count>0?"台词册  "+pet.Script.Count:"台词册";
      Btn("Book").ToolTip=pet.Script.Count>0?pet.Script.Origin+" · "+pet.Script.Group:"本地图鉴暂无该角色的台词";
      Text("Mode").Text=pet.HasPack?"PNG 动作包":worn==null?"默认造型":(worn.IsEpic?"★  超级时装   /   ":worn.Base?"形态   /   ":"时装   /   ")+worn.label;
      Text("Mode").ToolTip=Text("Mode").Text;
      Btn("Closet").Content=current.HasEpic?"★  衣柜":"衣柜";
      Btn("Closet").ToolTip="角色造型、普通时装和超级时装";
      Btn("Closet").IsEnabled=!pet.HasPack;
    }
    Btn("Favorite").Content=Loved(current)?"★  已收藏":"☆  收藏";
    Btn("Favorite").Foreground=Loved(current)?Brushes.Gold:Brushes.White;
    Text("Tips").Text=pet.Through?"已开启鼠标穿透。右键托盘皇冠，选择「恢复鼠标交互」。":pet.HasPack?"已启用自定义 PNG 动作包。在素材管理中可切回原生 Spine。":pet.Fixed?"小人会留在原地。仍可拖动、点击或选择动作。":"连续点三下看表情。拖到窗口上方松手，小人就能站上窗沿。";
    Text("Factor").Text=pet.Zoom+" 档";
    Btn("View").ToolTip=current.Url;
    if(tray!=null)tray.Text="桌上浮游城 · "+current.Name.Substring(0,Math.Min(28,current.Name.Length))+"  |  点击打开旅馆";
  }
  internal static void UpdateStage(Live live,string label,double mirror=1){
    if(preview==null)return;
    if(live==null){preview.Source=null;Text("PoseText").Text="PNG";MarkAction(null);return;}
    if(live.Rig.SideOnly)label+=" · 变身仅支持侧面";
    if(stageFace.ScaleX!=mirror)stageFace.ScaleX=mirror;
    double half=Math.Max(live.Width*.5-live.VisibleLeft,live.VisibleLeft+live.VisibleWidth-live.Width*.5);
    double above=Math.Max(1,live.Foot-live.VisibleTop), below=Math.Max(1,live.VisibleTop+live.VisibleHeight-live.Foot);
    // Allow for the full path of Hana's orb or volleyball up front. Otherwise
    // a new high point of the ball shrinks the preview during a held pose.
    if(live.Rig.Entry.assetName=="hana"||live.Rig.Entry.assetName=="hana_beachball"){
      if(NativeRig.HoldsLastPose(live.LastMode)){
        half=Math.Max(half,76);above=Math.Max(above,104);
      }else if(live.LastMode=="idle"||live.LastMode=="sit"||live.LastMode=="eat"||live.LastMode=="sleep"){
        bool sleeping=live.LastMode=="sleep";
        if(live.Rig.Entry.assetName=="hana_beachball")above=Math.Max(above,sleeping?160:142);
        else half=Math.Max(half,sleeping?90:84);
      }
    }
    double fit=Math.Min(91/Math.Max(1,half),Math.Min(144/above,23/below));
    if(preview.Source!=live.Image||stagePose!=label||stageScale>fit){
      bool restart=preview.Source!=live.Image||stagePose!=label;stagePose=label;
      preview.Source=live.Image;
      double ratio=Math.Min(1.75,Math.Min(135.0/live.Rig.Standing.Height,156.0/live.Rig.Standing.Width));
      stageScale=ratio=Math.Min(restart?ratio:stageScale,fit);
      preview.Width=live.Width*ratio;preview.Height=live.Height*ratio;
      Canvas.SetLeft(preview,97.5-preview.Width*.5);
      Canvas.SetTop(preview,151-ratio*live.Foot);
    }
    if(Text("PoseText").Text!=label)Text("PoseText").Text=label;
    if(live.LastMode.Length!=0&&(!String.Equals(marked,live.LastMode,StringComparison.OrdinalIgnoreCase)))
      MarkAction(Char.ToUpperInvariant(live.LastMode[0])+live.LastMode.Substring(1));
  }
  static void ConfigureView(){
    arranging=true;
    var live=pet.LiveRig;styles.IsEnabled=faces.IsEnabled=live!=null;
    if(live!=null){
      wearable=current.Dresses.Where(d=>d.OK).OrderBy(d=>d.Base?0:d.IsEpic?1:2).ToList();
      styles.ItemsSource=wearable;
      styles.SelectedItem=worn;
      styles.ToolTip=worn==null?"":worn.Display;
      styles.IsEnabled=wearable.Count>1;
      int ix=Math.Max(0,Array.IndexOf(orientations,Read("face","auto")));faces.SelectedIndex=ix;
      if(live.Rig.SideOnly){faces.IsEnabled=false;ix=2;faces.SelectedIndex=ix;}
      live.Facing=orientations[ix];pet.RefreshVisual();
    }else{styles.ItemsSource=null;UpdateStage(null,"");}
    arranging=false;Describe();
  }
  static void Select(Person p,Dress choice=null){
    if(p==null || busy)return;
    try{
      string path=Read("art."+p.Id);FramePack custom=null;
      if(path!="")try{custom=FramePack.Load(path);}catch{opts.Remove("art."+p.Id);}
      Dress d=choice??Initial(p);
      Live live=custom==null?new Live(d.Entry,d.skin):null;
      LocalLines script=Lines(p,custom==null?d:null);
      if(choice!=null)opts["dress."+p.Id]=d.Key;
      worn=d;pet.Script=script;
      pet.Change(p,custom,live);
      current=p;ConfigureView();Save();
      if(choice!=null)pet.Speak("outfit");else pet.Speak("select");
      if(bookOpen)DrawBook();
      if(wardrobeOpen&&choice==null){wardrobeTab=current.HasEpic?2:current.Dresses.Any(x=>!x.Base)?1:0;DrawClothes();}
    }catch(Exception ex){
      if(Test||pet.LiveRig==null)throw;
      arranging=true;styles.SelectedItem=worn;arranging=false;
      MessageBox.Show(hub,"无法显示 "+p.Name+"。"+ex.GetBaseException().Message,"素材加载失败");
      busy=true;rows.SelectedItem=current;busy=false;
    }
  }
  static void Filter(int tab){
    selectedTab=tab; filter=Btn(tabs[tab]).Content.ToString();
    for(int i=0;i<tabs.Length;i++){
      var b=Btn(tabs[i]);b.Background=i==tab?Brushes.MidnightBlue:new SolidColorBrush(Color.FromRgb(235,240,249));
      b.Foreground=i==tab?Brushes.White:new SolidColorBrush(Color.FromRgb(58,75,110));
    }
    string term=query.Text.Trim();var result=All.Where(p=>(tab==0||p.Kind==filter||(tab==3&&Loved(p))||(tab==4&&p.HasEpic))&&(term.Length==0||p.Words.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||p.Name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||p.Id.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
    if(voiceFilter!=null)result.RemoveAll(p=>!voiceFilter.Contains(p.Id));
    busy=true;rows.ItemsSource=result;rows.SelectedItem=current;
    if(result.Count>0)rows.ScrollIntoView(result.Contains(current)?current:result[0]);
    busy=false;
    Text("NoRows").Text=voiceFilter!=null?"当前筛选下没有本地语音":tab==3&&term==""?"选中角色后，点击「收藏」":"没有找到，换个关键词试试";
    Text("NoRows").Visibility=result.Count==0?Visibility.Visible:Visibility.Collapsed;
    Text("Count").Text=String.Format("{0:N0} 位可用    ·    双击在原库预览",result.Count);
    Text("Hint").Visibility=query.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
    Btn("Clear").Visibility=query.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
  }
  static void Library(bool detail){
   var app=Path.Combine(Root,"资源库","坎公资源库.exe");
   var url=detail?current.Url:"https://crystal203.github.io/gtlibrary/";
   if(detail&&worn!=null&&!worn.Base)url="https://crystal203.github.io/gtlibrary/#view=wiki&hero="+Uri.EscapeDataString(current.Id)+"&costume="+Uri.EscapeDataString(worn.code);
   try{
    if(File.Exists(app))Process.Start(new ProcessStartInfo(app,"\""+url+"\""){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(app)});
    else Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
   }catch(Exception e){MessageBox.Show(hub,e.Message,"无法打开资源库");}
  }
  static void Import(string file){
   try{
    var pack=FramePack.Load(file);
    CloseDrawers();pet.Script=Lines(current,null);pet.Change(current,pack,null);opts["art."+current.Id]=file;ConfigureView();Save();
    pet.Do("happy");pet.Player.Stop();pet.Say("已换上新动作",2);
   }catch(Exception e){MessageBox.Show(hub,e.Message,"没有导入动作包",MessageBoxButton.OK,MessageBoxImage.Information);}
  }
  static void Item(ContextMenu menu,string what,Action f){var item=new MenuItem{Header=what,Padding=new Thickness(12,7,12,7)};item.Click+=(s,e)=>f();menu.Items.Add(item);}
  static void Imports(){
   var m=new ContextMenu{FontFamily=hub.FontFamily,FontSize=13,PlacementTarget=Btn("Import"),Placement=PlacementMode.Bottom};
   Item(m,"选择 ZIP 动作包…",delegate{var f=new Microsoft.Win32.OpenFileDialog{Filter="PNG 序列帧压缩包|*.zip",Title="选择本地动作包"};if(f.ShowDialog(hub)==true)Import(f.FileName);});
   Item(m,"选择序列帧文件夹…",delegate{using(var f=new Forms.FolderBrowserDialog{Description="请选择含 idle 子文件夹的角色目录",ShowNewFolderButton=false}){if(f.ShowDialog(new DialogParent(hub))==Forms.DialogResult.OK)Import(f.SelectedPath);}});
   Item(m,"查看动作包格式",delegate{MessageBox.Show(hub,"选择包含 idle 文件夹的 ZIP 或目录。idle 放待机 PNG 序列帧，画布尺寸需一致、背景透明。\n\n可选动作文件夹\nwalk · sit · sleep · happy · question · eat · gift · drag · fall · land\n\n同一组帧按文件名自然排序。缺少动作时显示待机帧。程序只记录本地路径，移动文件后需重新导入。","本地动作包");});
   Item(m,"打开当前角色素材目录",delegate{Process.Start(new ProcessStartInfo((worn==null?current.Local:worn.Entry).Dir){UseShellExecute=true});});
   if(pet.HasPack)Item(m,"恢复原生 Spine，保留原文件",delegate{opts.Remove("art."+current.Id);Select(current);});
   m.IsOpen=true;
  }
  sealed class DialogParent:Forms.IWin32Window{
    public IntPtr Handle{get;private set;}
    public DialogParent(Window w){Handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;}
  }
  internal static void ZoomBy(int step){Find<Slider>("Zoom").Value=Math.Min(5,Math.Max(1,pet.Zoom+step));}
  internal static void Open(){
    if(voiceFilter!=null)UpdateVoiceFilter();
    if(bookOpen)DrawBook();
    if(!hub.IsVisible)hub.Show();
    if(hub.WindowState==WindowState.Minimized)hub.WindowState=WindowState.Normal;
    hub.Activate();hub.Topmost=true;hub.Topmost=false;hub.Focus();
  }
  static void Quit(){
    if(exiting)return;
    exiting=true;Save();if(tray!=null){tray.Visible=false;tray.Dispose();}
    if(pet!=null)pet.Stop();Application.Current.Shutdown();
  }
  static void Setup(){
   using(Stream src=Data("manager"))hub=(Window)XamlReader.Load(src);
   using(var icon=Data("icon"))hub.Icon=BitmapFrame.Create(icon,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
   var q=SystemParameters.WorkArea;
   if(q.Height<hub.Height || q.Width<hub.Width){
     double scale=Math.Min(q.Height/hub.Height,q.Width/hub.Width)*.98;
     Find<Border>("Outer").LayoutTransform=new ScaleTransform(scale,scale);hub.Width*=scale;hub.Height*=scale;
   }
   preview=Find<Image>("Preview");faces=Find<ComboBox>("Faces");styles=Find<ComboBox>("Styles");
   preview.RenderTransformOrigin=new Point(.5,.5);preview.RenderTransform=stageFace;
   faces.ToolTip="朝向适用于待机、散步和跑步。其他动作使用角色专属朝向。";
   faces.ItemsSource=new[]{"自动","正面","侧面","背面"};
   faces.SelectionChanged+=(s,e)=>{
    if(arranging||pet==null||pet.LiveRig==null||faces.SelectedIndex<0)return;
    string side=orientations[faces.SelectedIndex];opts["face"]=side;pet.LiveRig.Facing=side;pet.Do("idle");Save();
   };
   styles.SelectionChanged+=(s,e)=>{
    if(arranging||pet==null||pet.LiveRig==null||styles.SelectedIndex<0)return;
    Wear(styles.SelectedItem as Dress);
   };
   SetupWardrobe();pet=new Walker();SetupVoice();
   pet.Fixed=Read("fixed")=="1";
   int v;if(int.TryParse(Read("zoom"),out v))pet.Zoom=Math.Min(5,Math.Max(1,v));
   pet.Perch=Read("perch","1")=="1";pet.Quiet=Read("quiet","1")=="1";pet.Through=Read("through")=="1";
   pet.Begin();int x,y;
   if(int.TryParse(Read("x"),out x)&&int.TryParse(Read("y"),out y))pet.Restore(x,y);
   rows=Find<ListBox>("Rows");query=Find<TextBox>("Query");
   query.TextChanged+=(s,e)=>Filter(selectedTab);
   query.KeyDown+=(s,e)=>{if(e.Key==Key.Enter&&rows.Items.Count>0){rows.SelectedIndex=0;rows.Focus();}};
   rows.SelectionChanged+=(s,e)=>{
    if(busy||rows.SelectedItem==null)return;
    Select(rows.SelectedItem as Person);
    if(selectedTab==4&&!pet.HasPack&&!bookOpen)OpenDrawer(true);
   };
   rows.MouseDoubleClick+=(s,e)=>{if(rows.SelectedItem!=null)Library(true);};
   for(int i=0;i<tabs.Length;i++){int ix=i;On(tabs[i],()=>{
     Filter(ix);if(ix==4&&current.HasEpic&&!pet.HasPack)OpenDrawer(true);
   });}
   var zoom=Find<Slider>("Zoom");zoom.Value=pet.Zoom;
   zoom.ValueChanged+=(s,e)=>{pet.Zoom=(int)zoom.Value;pet.Resize();Describe();Save();};
   Toggle("Perch",pet.Perch,a=>{pet.Perch=a;pet.Check();});
   Toggle("Quiet",pet.Quiet,a=>{pet.Quiet=a;pet.Check();});
   Toggle("Through",pet.Through,a=>pet.SetThrough(a));
   Toggle("LockPos",pet.Fixed,a=>{pet.Fixed=a;if(a)pet.Do("idle");});On("Favorite",SetFavorite);On("Clear",()=>query.Clear());On("Import",Imports);
   On("Home",()=>{pet.Home();Save();});On("RestNow",()=>pet.Do("idle"));
   On("Library",()=>Library(false));On("View",()=>Library(true));
   foreach(string ac in new[]{"Walk","Sit","Sleep","Eat","Gift","Run","Dance","Happy","Jump","Salute"}){
     string action=ac.ToLowerInvariant();On(ac,()=>pet.Do(action));
   }
   On("Exit",Quit);On("Hide",hub.Hide);On("Deploy",hub.Hide);
   Find<Border>("Header").MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)hub.DragMove();};
   hub.Closing+=(s,e)=>{if(!exiting){e.Cancel=true;hub.Hide();}};
   hub.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){if(bookOpen||wardrobeOpen)CloseDrawers();else if(query.Text!="")query.Clear();else hub.Hide();}};
   hub.AllowDrop=true;hub.Drop+=(s,e)=>{string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null&&paths.Length==1)Import(paths[0]);};
   if(!Test){
     tray=new Forms.NotifyIcon{Icon=D.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Visible=true};
     var m=new Forms.ContextMenuStrip();
     m.Items.Add("打开旅馆",null,(s,e)=>Open());
     m.Items.Add("预览当前角色",null,(s,e)=>Library(true));
     m.Items.Add("移回任务栏",null,(s,e)=>pet.Home());
     voiceMenu=new Forms.ToolStripMenuItem("角色语音"){Checked=pet.Player.Enabled};
     voiceMenu.Click+=(s,e)=>Find<CheckBox>("VoiceEnabled").IsChecked=!pet.Player.Enabled;
     m.Items.Add(voiceMenu);
     m.Items.Add("恢复鼠标交互",null,(s,e)=>{pet.SetThrough(false);Find<CheckBox>("Through").IsChecked=false;Describe();Save();});
     m.Items.Add("退出桌上浮游城",null,(s,e)=>Quit());tray.ContextMenuStrip=m;
     tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Open();};
   }
   if(Test)StillThumbs();Filter(0);Select(current);if(!Test)Thumbs();
   if(pet.Script.Count==0)pet.Say("右键打开旅馆",4);
   if(!Test){if(!trayStart)Open();}else {hub.WindowStartupLocation=WindowStartupLocation.Manual;hub.Left=-28000;hub.Top=-28000;hub.ShowActivated=false;hub.ShowInTaskbar=false;hub.Show();}
  }
  internal static void Snap(FrameworkElement target,string name){
   target.UpdateLayout();
   var d=PresentationSource.FromVisual(target).CompositionTarget.TransformToDevice;
   var image=new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth*d.M11),(int)Math.Ceiling(target.ActualHeight*d.M22),96*d.M11,96*d.M22,PixelFormats.Pbgra32);
   image.Render(target);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));
   using(var f=File.Create(Path.Combine(TestPath,name+".png")))enc.Save(f);
  }
  static void RunTest(){
    try{
     hub.Measure(new Size(hub.Width,hub.Height));hub.Arrange(new Rect(0,0,hub.Width,hub.Height));hub.UpdateLayout();
     Snap(hub,"manager");
     pet.ShowTestSurface();Snap(pet,"pet");
     foreach(var ac in new[]{"Walk","Run","Sit","Sleep","Eat","Happy","Dance","Salute","Jump","Gift","RestNow"}){
       Btn(ac).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
       if(pet.LiveRig.LastMode!=(ac=="RestNow"?"idle":ac.ToLowerInvariant()))throw new Exception("button "+ac);
       if(ac=="Gift"){Snap(pet,"gift");Snap(hub,"gift-panel");}
     }
     foreach(int z in new[]{1,5,3}){Find<Slider>("Zoom").Value=z;if(pet.Zoom!=z)throw new Exception("zoom");}
     foreach(bool enabled in new[]{true,false}){
       Find<CheckBox>("Through").IsChecked=enabled;Find<CheckBox>("LockPos").IsChecked=enabled;
       if(pet.Through!=enabled||pet.Fixed!=enabled)throw new Exception("toggle");
     }
     if(pet.LiveRig==null||current.Id!="princess"||All.Count!=150||rows.Items.Count!=All.Count)throw new Exception("catalog");
     foreach(var box in new[]{faces,styles}){
       box.IsDropDownOpen=true;box.UpdateLayout();
       var popup=(Popup)box.Template.FindName("PART_Popup",box);
       if(!popup.IsOpen||popup.Child==null||box.Items.Count<4)throw new Exception("dropdown");
       box.IsDropDownOpen=false;
     }
     query.Text="未来公主";if(rows.Items.Count<1)throw new Exception("search");
     rows.SelectedIndex=0;if(current.Id!="future_princess")throw new Exception("select");
     if(pet.Script.Count==0)throw new Exception("missing lines");
     Filter(4);query.Clear();if(rows.Items.Count!=30)throw new Exception("epic filter");
     query.Text="指挥家未来公主";if(rows.Items.Count!=1)throw new Exception("outfit search");
     All.Where(p=>p.HasEpic).ToList().ForEach(p=>{if(p.Portrait==null){var rig=new NativeRig(p.Local);rig.Sample("idle",.1,"front");p.Portrait=rig.Surface.Copy(true);}});
     query.Clear();OpenDrawer(true);Snap(hub,"closet");
     Wear(current.Dresses.First(d=>d.code=="future_princess_maestra"));CloseDrawers();
     if(pet.Script.Group!="指挥家未来公主"||pet.LiveRig.Rig.Entry.assetName!="future_princess_maestra")throw new Exception("outfit");
     pet.Do("happy");Snap(hub,"epic");Snap(pet,"talk");OpenDrawer(false);Snap(hub,"lines");CloseDrawers();
     Wear(current.Dresses.First(d=>d.code=="future_princess_seal_pajamas"));
     if(pet.Script.Group!="普通")throw new Exception("fallback");
     Wear(current.Dresses.First(d=>d.Base));
     query.Clear();Filter(1);if(rows.Items.Count!=29)throw new Exception("hero");
     Filter(2);if(rows.Items.Count!=120)throw new Exception("skin");
     Filter(0);rows.SelectedIndex=0;
     SetFavorite();Filter(3);if(rows.Items.Count!=1)throw new Exception("favorite");Filter(0);SetFavorite();
     foreach(int ix in new[]{1,2,3,0}){styles.SelectedIndex=ix;if(pet.LiveRig.Rig.Skin!=wearable[ix].skin)throw new Exception("skin");}
     foreach(int ix in new[]{1,2,3,0})faces.SelectedIndex=ix;
     pet.Tests();
     pet.CheckHeldPoses();
     CheckVoiceUI();
     Select(All.Single(p=>p.Id=="hana"));
     Wear(current.Dresses.First(d=>d.Entry==current.Local&&d.skin=="hana_5"));
     pet.CheckHeldPoses();
     pet.CheckSeated();
     Wear(current.Dresses.Single(d=>d.code=="hana_beachball"));
     pet.CheckHeldPoses();
     pet.CheckSeated();
     pet.CheckSleep();
     pet.CheckCaptions();
     Select(All.Single(p=>p.Id=="saintess"));
     pet.CheckHeldPoses();
     pet.Hide();
     Select(All.Single(p=>p.Id=="vampire_lord"));
     styles.SelectedIndex=wearable.FindIndex(d=>d.skin=="metamorph");pet.Do("gift");
     if(faces.IsEnabled||pet.LiveRig.Rig.Direction!="side"||pet.LiveRig.VisibleHeight<35)throw new Exception("special skin");
     Select(All[0]);if(!faces.IsEnabled||faces.SelectedIndex!=0)throw new Exception("restored direction");
     foreach(Person p in All){
       Select(p);if(pet.LiveRig==null||pet.LiveRig.Rig.Entry.id!=p.Id)throw new Exception(p.Name);
       if(p.Id!="princess"&&(pet.Script.Count==0||pet.Script.Next("happy")==null||pet.Script.Next("question")==null))throw new Exception("dialogue "+p.Name);
       pet.Do("happy");pet.Do("sleep");
     }
     int normal=All.Sum(p=>p.Dresses.Count(d=>d.kind=="时装"&&d.OK));
     if(normal<525)throw new Exception("costumes "+normal);
     Select(All.Single(p=>p.Id=="sunyeo"));
     var fire=current.Dresses.Single(d=>d.code=="sunyeo_fire_power");
     Wear(fire);OpenDrawer(false);Btn("Myth").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     if(!pet.Script.Group.Contains("开花"))throw new Exception("myth");
     Btn("Myth").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CloseDrawers();
     if(!pet.Script.Group.Contains("火力全开"))throw new Exception("alias");
     Select(All.Single(p=>p.Id=="ghost_buster"));Wear(current.Dresses.Single(d=>d.asset=="plasmapack"));
     pet.Do("happy");if(pet.LiveRig.Rig.Surface.Ink.IsEmpty)throw new Exception("fallback direction");
     int tested=0,special=0;
     foreach(Person p in All.Where(i=>i.HasEpic)){
       Select(p);
       foreach(var d in p.Dresses.Where(i=>i.IsEpic&&i.OK)){
         Wear(d);pet.Do("happy");tested++;
         if(pet.LiveRig.Rig.Entry.assetName!=d.asset||pet.Script.Next("happy")==null)throw new Exception("wear "+d.code);
         if(pet.Script.Group!="普通")special++;
       }
     }
     if(tested<30||special!=12)throw new Exception("super "+tested+" voice "+special);
     Select(All[0]);pet.Report+=" | super outfits "+tested+" / 31, dedicated groups "+special+" | regular "+normal+" / 534 | 149 dialogue sets, myth, alternate directions OK";
     File.WriteAllText(Path.Combine(TestPath,"result.txt"),"PASS rows "+All.Count+" | "+pet.Report);
    } catch(Exception ex){File.WriteAllText(Path.Combine(TestPath,"result.txt"),ex.ToString());Environment.ExitCode=1;}
    Quit();
  }
  [STAThread] public static int Main(string[] args){
    trayStart=args.Length==1&&args[0]=="--tray";
    Test=args.Length==2&&args[0]=="--test";if(Test)TestPath=Path.GetFullPath(args[1]);
    bool first;
    using(wake=new EventWaitHandle(false,EventResetMode.AutoReset,Test?null:@"Local\SkyDeskDemo_2_B50822",out first)){
     if(!first){wake.Set();return 0;}
     try{
      var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
      ReadCatalog();Load();Setup();
      if(Test)app.Dispatcher.BeginInvoke(new Action(RunTest),DispatcherPriority.ApplicationIdle);
      else{
       var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(430)};
       timer.Tick+=(s,e)=>{if(wake.WaitOne(0))Open();};timer.Start();
      }
      app.SessionEnding+=(s,e)=>{Save();exiting=true;};
      app.Run();
      return Environment.ExitCode;
     }catch(Exception ex){
       if(Test)File.WriteAllText(Path.Combine(TestPath,"result.txt"),ex.ToString());
       else MessageBox.Show(ex.GetBaseException().Message,"桌上浮游城");return 1;
     }
    }
  }
 }
}
