using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using D=System.Drawing;
namespace SkyDesk {
 internal sealed class Walker:Window {
  const double PlaybackRate=.7;
  const double PoseHoldSeconds=1.5;
  [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr w,int id);
  [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr w,int id,int flags);
  [DllImport("user32.dll")]static extern IntPtr FindWindow(string cls,string title);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out Box b);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr w);
  [DllImport("user32.dll")]static extern uint GetDpiForSystem();
  [StructLayout(LayoutKind.Sequential)]struct Box{public int L,T,R,B;}
  public double X,Y;public int Zoom=3;
  internal Live LiveRig;
  internal LocalLines Script;
  double nextRemark=55;
  internal VoiceBank Voices;
  internal VoicePlayer Player;
  internal void PreviewLine(VoiceLine line){
    if(line==null||who==null||line.Hero!=who.Id)return;
    string text=line.Bubble;
    double seconds=paused?0:Player.Play(Voices.Find(line,Player.Language));
    double reading=Math.Max(2.6,Math.Min(9.5,1.3+.18*text.Length));
    // Keep long recordings subtitled through the last syllable.
    Say(text,Math.Max(reading,seconds+.25));
  }
  internal void Speak(string scene){
    var line=Script==null?null:Script.NextLine(scene);
    if(line==null){
      Player.Stop();
      if(scene=="gift")Say("♥",2.4);
      else if(scene=="happy"||scene=="question"||scene=="awake"||scene=="thanks")Say(scene=="question"?"？":"♪",1.4);
      else {fxTime=0;Paint();}
    }else PreviewLine(line);
    nextRemark=watch.Elapsed.TotalSeconds+55+random.Next(50);
  }
  public bool Fixed;
  int anchor,topPadding,captionOffset;
  double drawScale=1;
  public bool Perch=true,Quiet=true,Through;
  public bool HasPack {get{return pack!=null;}}
  public int ActionCount {get{return pack==null?0:pack.Frames.Count;}}
  public string Report;
  FramePack pack;
  Dictionary<D.Bitmap,BitmapSource> pictures=new Dictionary<D.Bitmap,BitmapSource>();
  Person who;
  double dpi=1;
  int sw,sh,foot,edgeRadius,topClearance;
  // A stationary character keeps the same anchor across all clips and both mirrors.
  // Keep sw and foot for grip, ledge contact, jump height and caption measurements.
  double SideMargin { get { return Math.Min(work.Width*.5,Math.Max(sw*.5,edgeRadius)); } }
  int UpperMargin { get { return Math.Min(work.Height,Math.Max(foot,topClearance)); } }
  D.Rectangle bounds,work;
  List<D.Rectangle> platforms=new List<D.Rectangle>();
  readonly Stopwatch watch=Stopwatch.StartNew();
  readonly DispatcherTimer tick=new DispatcherTimer(DispatcherPriority.Background);
  Random random=new Random();
  string action="idle",speech="";
  double elapsed,duration=2,lastUpdate,lastCheck=-10,vy,fxTime;
  int direction=-1,taps;
  double lastTap=-10;
  bool dragging,pressed,paused;
  D.Point down;
  double grabX,grabY;
  readonly Grid root=new Grid();
  readonly Image image=new Image();
  readonly Border bubble=new Border();
  readonly TextBlock words=new TextBlock();
  readonly ScaleTransform flip=new ScaleTransform();
  readonly TranslateTransform hop=new TranslateTransform();
  readonly TranslateTransform captionClamp=new TranslateTransform();
  readonly System.Windows.Shapes.Path present=new System.Windows.Shapes.Path{
    Width=20,Height=20,Stretch=Stretch.Uniform,Margin=new Thickness(9,0,0,0),Fill=Fill(214,80,61),
    Data=Geometry.Parse("M0,6H8V10H0Z M10,6H18V10H10Z M1,11H8V18H1Z M10,11H17V18H10Z M3,2H5V0H8V2H10V0H13V2H15V5H3Z")};
  public Walker(){
    WindowStyle=WindowStyle.None;ShowInTaskbar=false;Topmost=true;ShowActivated=false;
    AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;
    WindowStartupLocation=WindowStartupLocation.Manual;FontFamily=new FontFamily("Microsoft YaHei UI");
    Title="桌上浮游城 · 同行";Content=root; Cursor=Cursors.Hand;UseLayoutRounding=true;
    root.SnapsToDevicePixels=true;
    var body=new Grid{VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,RenderTransform=hop};
    image.Stretch=Stretch.Fill;image.RenderTransform=flip;image.RenderTransformOrigin=new Point(.5,.5);
    RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
    body.Children.Add(image);root.Children.Add(body);
    bubble.Background=Fill(255,250,227);bubble.CornerRadius=new CornerRadius(8);bubble.BorderBrush=Fill(42,46,70);bubble.BorderThickness=new Thickness(1.5);
    bubble.HorizontalAlignment=HorizontalAlignment.Center;bubble.VerticalAlignment=VerticalAlignment.Bottom;
    bubble.RenderTransform=captionClamp;
    bubble.SizeChanged+=(s,e)=>ClampCaption();
    words.MaxWidth=225;words.TextWrapping=TextWrapping.Wrap;words.TextAlignment=TextAlignment.Center;words.Foreground=Fill(42,46,70);words.FontSize=13;words.FontWeight=FontWeights.SemiBold;words.Padding=new Thickness(10,5,10,5);
    var panel=new StackPanel{Orientation=Orientation.Horizontal};
    panel.Children.Add(present);panel.Children.Add(words);
    bubble.Child=panel;bubble.Visibility=Visibility.Collapsed;bubble.IsHitTestVisible=false;
    root.Children.Add(bubble);
    MouseLeftButtonDown+=(s,e)=>{pressed=true;down=Forms.Cursor.Position;grabX=down.X-X;grabY=down.Y-Y;CaptureMouse();e.Handled=true;};
    MouseMove+=(s,e)=>{if(pressed){var now=Forms.Cursor.Position;if(!dragging&&(Math.Abs(now.X-down.X)+Math.Abs(now.Y-down.Y))>=5)Grab();if(dragging)Pull(now);}};
    MouseLeftButtonUp+=(s,e)=>{if(!pressed)return;pressed=false;ReleaseMouseCapture();if(dragging)ReleasePet();else Tap();};
    LostMouseCapture+=(s,e)=>{if(pressed){pressed=false;if(dragging)ReleasePet();}};
    MouseRightButtonUp+=(s,e)=>{if(!pressed)App.Open();};
    MouseWheel+=(s,e)=>{if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))App.ZoomBy(e.Delta>0?1:-1);};
    SourceInitialized+=(s,e)=>{SetThrough(Through);};
    tick.Tick+=(s,e)=>UpdateMotion();
  }
  static SolidColorBrush Fill(byte r,byte g,byte b){return new SolidColorBrush(Color.FromRgb(r,g,b));}
  public void SetThrough(bool enabled){
    Through=enabled;
    IntPtr hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
    int ex=GetWindowLong(hwnd,-20)|0x08000000|0x80;
    SetWindowLong(hwnd,-20,enabled?ex|32:ex&~32);
  }
  public void Begin(){
    try{dpi=Math.Max(1,GetDpiForSystem()/96.0);}catch{dpi=1;}
    Home(); Resize();
    if(!App.Test){Show();Check();lastUpdate=watch.Elapsed.TotalSeconds;tick.Start();}
  }
  static D.Rectangle Area(Forms.Screen monitor){
    var r=monitor.WorkingArea;
    if(monitor.Primary){
     var hwnd=FindWindow("Shell_TrayWnd",null);Box t;
     if(hwnd!=IntPtr.Zero&&IsWindowVisible(hwnd)&&GetWindowRect(hwnd,out t)){
       if(t.R-t.L>monitor.Bounds.Width*.7&&t.B-t.T>=12&&t.B-t.T<monitor.Bounds.Height*.3){
         if(t.T>monitor.Bounds.Top+monitor.Bounds.Height*.7 && t.T<r.Bottom)r.Height=t.T-r.Top;
         else if(t.B<monitor.Bounds.Top+monitor.Bounds.Height*.3 && t.B>r.Top)r=D.Rectangle.FromLTRB(r.Left,t.B,r.Right,r.Bottom);
       }
     }
    }
    return r;
  }
  public void Home(){
    var screen=Forms.Screen.PrimaryScreen;bounds=screen.Bounds;work=Area(screen);
    X=work.Right-Math.Max(170*dpi,SideMargin+20);Y=work.Bottom;direction=-1;Clamp();
    Player.Stop();Set("idle",3.4);vy=0;fxTime=0;Place();
  }
  public void Restore(int x,int y){
    var mon=Forms.Screen.FromPoint(new D.Point(x,y-1));var area=Area(mon);
    if(!mon.Bounds.Contains(x,y-1))return;
    bounds=mon.Bounds;work=area;X=x;Y=Math.Min(y,work.Bottom);
    Check();Clamp();if(Y<work.Bottom)Set("fall",100);Place();
  }
  public void Stop(){tick.Stop();Player.Dispose();Hide();if(pack!=null)pack.Dispose();pictures.Clear();}
  public void Change(Person p,FramePack art,Live live){
    if(art==null&&live==null)throw new ArgumentNullException("live");
    if(pack!=null)pack.Dispose();
    pack=art;LiveRig=live;pictures.Clear();image.Source=null;
    Player.Stop();who=p;fxTime=0;taps=0;lastTap=-10;vy=0;Set("idle",3.8);Resize();
  }
  public void RefreshVisual(){Paint();}
  public void Resize(){
    edgeRadius=topClearance=0;
    if(HasPack){
      drawScale=Math.Min(Zoom,Math.Min(360*dpi/pack.Width,320*dpi/pack.Height));
      sw=(int)Math.Round(pack.Width*drawScale);sh=(int)Math.Round(pack.Height*drawScale);
      foot=anchor=(int)Math.Round(pack.FootY*drawScale);
      image.Width=sw/dpi;image.Height=sh/dpi;
    }else if(LiveRig!=null){
      drawScale=(Zoom+1)*.5;
      var standing=LiveRig.Rig.Standing;
      sw=(int)Math.Ceiling((standing.Width+12)*drawScale);
      foot=(int)Math.Ceiling(standing.Height*drawScale);
      edgeRadius=(int)Math.Ceiling(LiveRig.Bounds.Radius*drawScale)+2;
      topClearance=(int)Math.Ceiling(LiveRig.Bounds.Above*drawScale)+2;
      anchor=(int)Math.Round(LiveRig.Foot*drawScale);
      sh=(int)Math.Round(LiveRig.Height*drawScale);
      image.Width=Math.Round(LiveRig.Width*drawScale)/dpi;
      image.Height=sh/dpi;
    }else{
      sw=foot=sh=anchor=1;image.Width=1;image.Height=1;
    }
    // Reserve a constant height once per costume and zoom. Bone motion, airborne
    // accessories and the sprite's hop never participate in subtitle layout.
    int headroom=Math.Max(foot,topClearance)+(int)Math.Ceiling(Math.Max(13*dpi,JumpHeight()*dpi));
    // The ball peaks at 141 raster pixels above the feet in standing/sitting poses.
    if(LiveRig!=null&&LiveRig.Rig.Entry.assetName=="hana_beachball")headroom=Math.Max(headroom,(int)Math.Ceiling(142*drawScale));
    captionOffset=headroom+(int)Math.Ceiling(10*dpi);
    topPadding=Math.Max((int)Math.Ceiling(66*dpi),captionOffset-anchor+(int)Math.Ceiling(96*dpi));
    bubble.Margin=new Thickness(0,0,0,(sh-anchor+captionOffset)/dpi);
    // At the screen edges the whole caption must still fit inside the layered window.
    Width=Math.Max(image.Width,Math.Max(268,536-sw/dpi));Height=(sh+topPadding)/dpi;
    Clamp();Place();Paint();
  }
  double JumpHeight(){return Math.Min(90,foot*.54/dpi);}
  void ClampCaption(){
    if(bubble.Visibility!=Visibility.Visible||bubble.ActualWidth<=0)return;
    double radius=Math.Ceiling(bubble.ActualWidth*dpi*.5)+6;
    double cx=Math.Round(X);
    double dx=Math.Min(work.Right-radius,Math.Max(work.Left+radius,cx))-cx;
    double dy=Math.Max(0,work.Top+6+Math.Ceiling(bubble.ActualHeight*dpi)+captionOffset-Math.Round(Y));
    if(captionClamp.X!=dx/dpi)captionClamp.X=dx/dpi;
    if(captionClamp.Y!=dy/dpi)captionClamp.Y=dy/dpi;
  }
  void Clamp(){
    X=Math.Max(work.Left+SideMargin,Math.Min(work.Right-SideMargin,X));
    Y=Math.Max(work.Top+UpperMargin,Math.Min(work.Bottom,Y));
  }
  void Place(){
   if(App.Test){ClampCaption();return;}
   Left=(Math.Round(X)-Math.Round(Width*dpi/2))/dpi;Top=(Math.Round(Y)-anchor-topPadding)/dpi;
   ClampCaption();
  }
  BitmapSource Picture(D.Bitmap bmp){
   BitmapSource p;if(pictures.TryGetValue(bmp,out p))return p;
   var b=bmp.LockBits(new D.Rectangle(0,0,bmp.Width,bmp.Height),D.Imaging.ImageLockMode.ReadOnly,D.Imaging.PixelFormat.Format32bppPArgb);
   try{p=BitmapSource.Create(bmp.Width,bmp.Height,96,96,PixelFormats.Pbgra32,null,b.Scan0,b.Stride*b.Height,b.Stride);p.Freeze();}
   finally{bmp.UnlockBits(b);}
   pictures[bmp]=p;return p;
  }
  internal void ShowTestSurface(){
   Say("右键打开旅馆",4);
   Left=-26000; Top=-26000;Show();UpdateLayout();
  }
  string MotionName(){
   switch(action){
     case "walk":return "散步";case "run":return "跑步";
     case "happy":return "开心";case "gift":return "送礼";
     case "eat":return "进食";case "sit":return "坐下";
     case "jump":return "跳跃";case "dance":return "跳舞";
     case "salute":return "敬礼";case "sleep":return "打盹";
     case "drag":return "被拎起";case "land":return "落地";
     case "fall":return "下落";case "question":return "疑惑";
     default:return "待机";
   }
  }
  void Paint(){
    if(HasPack){
      var src=pack.Get(action,(int)(elapsed*pack.Fps));var next=Picture(src);
      if(image.Source!=next)image.Source=next;
      flip.ScaleX=(direction>0)==pack.FacesRight?1:-1;
    }else if(LiveRig!=null){
      LiveRig.Draw(action,elapsed);
      if(image.Source!=LiveRig.Image)image.Source=LiveRig.Image;
      flip.ScaleX=LiveRig.Rig.Direction=="side"&&direction<0?-1:1;
      App.UpdateStage(LiveRig,MotionName(),flip.ScaleX);
    }
    double lift=0;
    if(action=="jump"||action=="happy"){
      double phase=Math.Min(1,elapsed/(action=="jump"?.76:.49));
      double available=Math.Max(0,Math.Round(Y)-work.Top-UpperMargin)/dpi;
      lift=-4*phase*(1-phase)*Math.Min(available,action=="jump"?JumpHeight():13);
    }
    if(hop.Y!=lift)hop.Y=lift;
    bubble.Visibility=fxTime>0?Visibility.Visible:Visibility.Collapsed;
    if(fxTime>0){
      if(words.Text!=speech)words.Text=speech;
      present.Visibility=action=="gift"?Visibility.Visible:Visibility.Collapsed;
      ClampCaption();
    }
  }
  public void Say(string content,double seconds){speech=content;fxTime=seconds;Paint();}
  void Set(string state,double until){
    action=state;duration=until;elapsed=0;
    tick.Interval=TimeSpan.FromMilliseconds(state=="walk"||state=="run"||state=="jump"||state=="fall"||state=="happy"||state=="drag"?17:HasPack?Math.Min(90,1000/pack.Fps):32);
  }
  public void Do(string which){
    if(dragging||pressed)return;
    switch(which){
    case "idle":Player.Stop();fxTime=0;Set("idle",5.0);break;
    case "run":direction=X>work.Left+work.Width/2?-1:1;Set(which,4.5);break;
    case "dance":Set(which,6.4);break;
    case "question":
    case "salute":
      double clip;
      if(HasPack){
        clip=pack.Frames.ContainsKey(which)?(pack.Frames[which].Length-1)/(double)pack.Fps:0;
      }else{
        LiveRig.Draw(which,0);
        clip=LiveRig.Rig.AnimationDuration;
      }
      Set(which,clip+PoseHoldSeconds*PlaybackRate);
      break;
    case "jump":Set(which,.76);break;
    case "walk":direction=X>work.Left+work.Width/2?-1:1;Set("walk",5.3);break;
    case "sit":Set(which,24);break;
    case "sleep":Set(which,55);break;
    case "gift":Set(which,4.6);break;
    case "eat":Set(which,3.4);break;
    default:Set("happy",1.35);break;
    }
    if(which!="idle")Speak(which);else Paint();
  }
  void Tap(){
    double t=watch.Elapsed.TotalSeconds;
    taps=t-lastTap<.75?taps+1:1;lastTap=t;
    if(taps>=3){Do("question");taps=0;}
    else if(action=="sleep"){Set("happy",1.6);Speak("awake");}
    else if(action=="gift"){Set("happy",1.5);Speak("thanks");}
    else Do("happy");
  }
  void Grab(){dragging=true;vy=0;fxTime=0;Set("drag",1000);Speak("drag");}
  void Pull(D.Point mouse){
    var monitor=Forms.Screen.FromPoint(mouse);if(bounds!=monitor.Bounds){bounds=monitor.Bounds;work=Area(monitor);}
    X=mouse.X-grabX;Y=mouse.Y-grabY;Clamp();Place();Paint();
  }
  void ReleasePet(){dragging=false;Check();vy=0;Set("fall",1000);}
  void Next(){
   if(action=="idle"){
     if(Fixed){Set("idle",6);return;}
     int n=random.Next(100);
     if(n<62){direction=random.Next(2)==0?-1:1;Set(n<12?"run":"walk",1.9+3*random.NextDouble());}
     else if(n<70)Set("dance",3.8);
     else if(n<88)Set("sit",7+random.Next(12));else Set("sleep",15+random.Next(25));
   }else Set("idle",2.5+random.NextDouble()*5);
  }
  public void Check(){
   var monitor=Forms.Screen.FromPoint(new D.Point((int)X,(int)Y-1));
   bounds=monitor.Bounds;work=Area(monitor);Clamp();
   platforms=Perch?Ledges.Find(work,UpperMargin):new List<D.Rectangle>();
   bool hide=Quiet&&!dragging&&!pressed&&Ledges.FullScreen(bounds);
   if(!App.Test&&hide!=paused){paused=hide;if(hide){Player.Stop();fxTime=0;Hide();}else Show();}
   if(!dragging && action!="fall" && !Supported()){vy=0;Set("fall",1000);}
   lastCheck=watch.Elapsed.TotalSeconds;
  }
  bool Supported(){return Y>=work.Bottom-0.5||Math.Abs(Floor()-Y)<.5;}
  double Floor(){
   double stop=work.Bottom;
   foreach(var edge in platforms)if(edge.Top>=Y-.5&&edge.Top<stop&&X>=edge.Left+sw*.1&&X<edge.Right-sw*.1)stop=edge.Top;
   return stop;
  }
  void UpdateMotion(){
   double now=watch.Elapsed.TotalSeconds;double dt=Math.Min(.1,now-lastUpdate);lastUpdate=now;
   if(now-lastCheck>.4&&!dragging)Check();
   if(paused)return;
   if(now>nextRemark&&action=="idle"&&!pressed&&!dragging&&fxTime<=0)Speak("idle");
   Step(dt);Place();Paint();
  }
  void Step(double dt){
   // Keep pose, stride and action completion on one clock. Captions and
   // gravity use real seconds so dragging and releasing stay responsive.
   double motionDt=dt*PlaybackRate;
   elapsed+=motionDt;fxTime-=dt;
   if(dragging||pressed)return;
   if(action=="fall"){
     double ground=Floor();vy=Math.Min(vy+dt*1850*dpi,1690*dpi);Y+=dt*vy;
     if(Y>=ground){Y=ground;vy=0;Set("land",.38);}
     return;
   }
   if(action=="walk"||action=="run"){
    X+=direction*motionDt*dpi*(39+Zoom*10)*(action=="run"?2.1:1);
    if(X+SideMargin>=work.Right){direction=-1;Clamp();}else if(X-SideMargin<=work.Left){direction=1;Clamp();}
   }
   if(!Supported()){vy=0;Set("fall",1000);return;}
   if(elapsed>=duration)Next();
  }
  float[] BodyPose(){
    var pose=new List<float>();
    foreach(string name in new[]{"body","head","armL","armR","elbowL","elbowR","legL","legR"}){
      var bone=LiveRig.Rig.FindBone("[base]"+name);
      if(bone!=null)pose.AddRange(new[]{bone.WorldX,bone.WorldY,bone.A,bone.B,bone.C,bone.D});
    }
    if(LiveRig.Rig.Entry.id=="saintess"){
      var hand=LiveRig.Rig.FindBone("S_handL");
      pose.AddRange(new[]{hand.WorldX,hand.WorldY,hand.A,hand.B});
    }
    if(pose.Count<24)throw new Exception("missing pose bones");
    return pose.ToArray();
  }
  internal void CheckHeldPoses(){
    CheckHeldPose("salute");
    CheckHeldPose("question");
  }
  void CheckHeldPose(string mode){
    Home();
    if(mode=="question"){
      lastTap=-10;Tap();Tap();Tap();
    }else Do(mode);
    var rig=LiveRig.Rig;
    double clip=rig.AnimationDuration;
    if(action!=mode||clip<=0||!rig.AnimationName.StartsWith(mode))throw new Exception(mode+" clip "+rig.AnimationName);
    var start=BodyPose();
    Step(clip/PlaybackRate);Paint();
    var end=BodyPose();
    if(rig.Surface.Ink.IsEmpty||System.Linq.Enumerable.SequenceEqual(start,end))
      throw new Exception(mode+" returned to first frame");
    int offsetX=LiveRig.VisibleLeft-rig.Surface.Ink.X,offsetY=LiveRig.VisibleTop-rig.Surface.Ink.Y;
    bool hana=rig.Entry.id=="hana";
    var prop=rig.FindBone(rig.Entry.assetName=="hana_beachball"?"ball":"firefly");
    if(hana&&prop==null)throw new Exception("missing Hana accessory");
    var frame=new int[LiveRig.Width*LiveRig.Height];
    LiveRig.Image.CopyPixels(frame,LiveRig.Width*4,0);
    var next=new int[frame.Length];
    int changed=0;
    for(int i=0;i<14;i++){
      float x=hana?prop.WorldX:0,y=hana?prop.WorldY:0;
      Step(.1);Paint();
      if(action!=mode||!System.Linq.Enumerable.SequenceEqual(end,BodyPose())||
         offsetX!=LiveRig.VisibleLeft-rig.Surface.Ink.X||offsetY!=LiveRig.VisibleTop-rig.Surface.Ink.Y)
        throw new Exception(mode+" did not hold "+i);
      if(hana){
        LiveRig.Image.CopyPixels(next,LiveRig.Width*4,0);
        if((x!=prop.WorldX||y!=prop.WorldY)&&!System.Linq.Enumerable.SequenceEqual(frame,next))changed++;
        var swap=next;next=frame;frame=swap;
      }
    }
    if(hana&&changed<10)throw new Exception("frozen accessory "+rig.Entry.assetName+" "+changed);
    Step(.099);Paint();if(action!=mode)throw new Exception(mode+" ended before 1.5s");
    Step(.002);Paint();if(action!="idle"||LiveRig.LastMode!="idle")throw new Exception(mode+" timeout");
    Do(mode);Step(clip/PlaybackRate+.1);Paint();Do("idle");
    if(action!="idle"||LiveRig.LastMode!="idle")throw new Exception(mode+" interruption");
    Report+=" | "+rig.Entry.assetName+" "+mode+" once + 1.5s hold + idle OK"+(hana?", moving accessory "+changed+"/14":"");
  }
  internal void CheckSeated(){
    Home();
    var rig=LiveRig.Rig;
    foreach(string mode in new[]{"sit","eat"}){
      Do(mode);
      int dx=LiveRig.VisibleLeft-rig.Surface.Ink.X,dy=LiveRig.VisibleTop-rig.Surface.Ink.Y;
      double floor=Y;
      int frames=mode=="sit"?241:102;
      for(int i=0;i<frames;i++){
        if(i>0)Step(1.0/21);
        Paint();
        int contact=rig.Surface.Support(Raster.X-10,20,5,180)+dy;
        if(Y!=floor||action!=mode||rig.Surface.Ink.IsEmpty||Math.Abs(contact-LiveRig.Foot)>5||
           dx!=LiveRig.VisibleLeft-rig.Surface.Ink.X||dy!=LiveRig.VisibleTop-rig.Surface.Ink.Y)
          throw new Exception("seated contact "+rig.Entry.assetName+" "+mode+" "+i+" "+contact);
      }
    }
    Do("idle");Report+=" | sit/eat 343 frames, fixed contact OK";
  }
  // Test the body contact, not the tip of Hana's flower or the bouncing ball.
  internal void CheckSleep(){
    int oldZoom=Zoom;
    int[] frame=new int[LiveRig.Width*LiveRig.Height];
    for(int level=1;level<=5;level++){
      Zoom=level;Home();Resize();
      double floor=Y;
      Do("sleep");
      int baseline=LiveRig.SleepBaseline,center=LiveRig.SleepCenter;
      for(int i=0;i<105;i++){
        Step(1.0/21);Paint();
        LiveRig.Image.CopyPixels(frame,LiveRig.Width*4,0);
        int bottom=-1;
        for(int y=LiveRig.Foot+6;y>=LiveRig.Foot-6&&bottom<0;y--)
          for(int x=LiveRig.Width/2+20;x<LiveRig.Width/2+40;x++)
            if(((uint)frame[y*LiveRig.Width+x]>>24)>=192){bottom=y+1;break;}
        if(Math.Abs(bottom-LiveRig.Foot)>3||action!="sleep"||Y!=floor||
           baseline!=LiveRig.SleepBaseline||center!=LiveRig.SleepCenter)
          throw new Exception("sleep contact "+level+" / "+i+" / "+bottom);
        if(level==3&&i==14)App.Snap(this,"hana-sleep");
      }
      lastTap=-10; // Step advances the pose clock, not the wall-clock triple-tap timer.
      Tap();if(action!="happy"||Y!=floor)throw new Exception("wake");
      Do("idle");if(Y!=floor||LiveRig.LastMode!="idle"||hop.Y!=0)throw new Exception("wake position");
    }
    Zoom=oldZoom;Home();Resize();
    Report+=" | Hana sleep contact + wake 525 frames / 5 zoom levels OK";
  }
  internal void CheckCaptions(){
    int frames=0;var originalZoom=Zoom;
    string line=Script.Next("happy");
    if(String.IsNullOrEmpty(line))throw new Exception("missing test line");
    foreach(int level in new[]{1,2,3,4,5}){
      Zoom=level;Home();X=work.Left+work.Width/2;Resize();
      double bottom=Double.NaN,center=Double.NaN;
      int minTop=Int32.MaxValue,maxTop=0;
      foreach(var mode in new[]{"idle","walk","run","happy","jump","sit","sleep","dance","gift"}){
        Set(mode,20);Say(line,20);
        int n=mode=="jump"?24:mode=="happy"?41:126;
        int step=mode=="jump"||mode=="happy"?4:9;
        for(int i=0;i<n;i+=step){
          if(mode=="idle"){
            // 30 source frames per second at 0.7x gives 21 poses per real second.
            // Subdivide each interval so every Step stays below the update cap.
            if(i!=0)for(int j=0;j<step;j++)Step(1.0/21);
            if(Math.Abs(elapsed-i/30.0)>1e-6||Math.Abs(fxTime-(20-i/21.0))>1e-6)
              throw new Exception("playback or subtitle clock");
          }else elapsed=i/30.0;
          Paint();
          if(mode=="idle"&&i==99&&Math.Abs(LiveRig.Foot-LiveRig.VisibleTop-138)>1)
            throw new Exception("Hana ball height at 99/21 s");
          if(!bubble.IsArrangeValid||!root.IsArrangeValid)UpdateLayout();
          var pt=bubble.TranslatePoint(new Point(bubble.ActualWidth/2,bubble.ActualHeight),root);
          if(Double.IsNaN(bottom)){bottom=pt.Y;center=pt.X;}
          if(Math.Abs(pt.Y-bottom)*dpi>.01||Math.Abs(pt.X-center)*dpi>1.01)
            throw new Exception("unstable caption "+mode+"/"+level+" "+pt);
          if(Math.Abs((Height-pt.Y)*dpi-(sh-anchor+captionOffset))>1.1)throw new Exception("caption anchor");
          if(pt.Y-bubble.ActualHeight<0)throw new Exception("caption clipped");
          minTop=Math.Min(minTop,LiveRig.VisibleTop);maxTop=Math.Max(maxTop,LiveRig.VisibleTop);
          if(level==3&&mode=="idle"&&(i==0||i==99))App.Snap(this,"hana-"+i);
          frames++;
        }
      }
      if(maxTop-minTop<20)throw new Exception("animation did not vary");
      foreach(string text in new[]{"嗯。",new string('测',46),line}){
        Say(text,20);UpdateLayout();
        var point=bubble.TranslatePoint(new Point(bubble.ActualWidth/2,bubble.ActualHeight),root);
        if(Math.Abs(point.Y-bottom)*dpi>.01||point.Y<bubble.ActualHeight)throw new Exception("reflow");
        foreach(double edge in new[]{work.Left+sw*.5,work.Right-sw*.5}){
          X=edge;ClampCaption();
          double l=bubble.TranslatePoint(new Point(),root).X*dpi;
          double r=l+bubble.ActualWidth*dpi;
          double wx=Math.Round(X)-Math.Round(Width*dpi/2);
          if(l<-.1||r>Width*dpi+1||wx+l<work.Left||wx+r>work.Right)throw new Exception("edge clip "+level);
        }
        X=work.Left+work.Width/2;Place();
      }
    }
    Zoom=originalZoom;Home();Resize();
    Report+=" | Hana 4.714s = pose 3.3s, subtitle clock 1x | fixed subtitle bottom 0 px drift, "+frames+" frames / 5 zoom levels, reflow + edges OK";
  }
  internal void Tests(){
    // Exercise layered-window creation without showing a visible overlay.
    var hwnd=new WindowInteropHelper(this).EnsureHandle();
    SetThrough(true);if((GetWindowLong(hwnd,-20)&32)==0)throw new Exception("pass-through");
    SetThrough(false);if((GetWindowLong(hwnd,-20)&32)!=0)throw new Exception("input");
    Home();double x;
    foreach(string mode in new[]{"walk","run"}){
      x=X;Do(mode);for(int i=0;i<60;i++)Step(1.0/60);
      double expected=.7*dpi*(39+Zoom*10)*(mode=="run"?2.1:1);
      if(Math.Abs(Math.Abs(X-x)-expected)>1e-6||Math.Abs(elapsed-.7)>1e-6)
        throw new Exception("playback speed "+mode);
    }
    Do("jump");for(int i=0;i<65;i++)Step(1.0/60);
    if(action!="jump")throw new Exception("jump ended early");
    Step(1.0/60);if(action!="idle")throw new Exception("jump did not finish");
    Tap();Tap();Tap();if(action!="question")throw new Exception("tap");
    foreach(string act in new[]{"sit","sleep","eat","gift","dance","jump","salute","run","idle"}){
      Do(act);Step(.09);Paint();if(action!=act||LiveRig.LastMode!=act)throw new Exception(act);
    }
    Fixed=true;x=X;for(int i=0;i<180;i++)Step(.09);
    if(x!=X||action!="idle")throw new Exception("fixed");Fixed=false;
    Grab();Pull(new D.Point(work.Left+work.Width/2,work.Top+work.Height/3));ReleasePet();
    int edge=work.Top+work.Height*2/3;
    platforms=new List<D.Rectangle>{new D.Rectangle(work.Left,edge,work.Width,1)};
    for(int i=0;i<85;i++)Step(.017);if(Y!=edge)throw new Exception("ledge");
    platforms.Clear();for(int i=0;i<90;i++)Step(.017);if(Y!=work.Bottom)throw new Exception("floor");
    string testPack=Path.Combine(App.TestPath,"frames.zip");
    if(File.Exists(testPack)){Change(who,FramePack.Load(testPack),null);Do("walk");Step(.23);Paint();if(image.Source==null)throw new Exception("pack");Change(who,null,new Live(who.Local,null));}
    Report="taskbar "+work.Bottom+" | playback 0.7x walk run jump | drag fall tap sit sleep gift eat dance salute fixed PNG transparency ledges OK";
  }
 }
}
