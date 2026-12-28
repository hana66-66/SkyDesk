using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SkyDesk {
 // Render a stable section of a live Spine canvas. The same WriteableBitmap feeds both windows.
 internal sealed class Live {
  internal readonly NativeRig Rig;
  internal readonly WriteableBitmap Image;
  internal readonly int Width,Height,Foot;
  internal string Facing="auto";
  internal int VisibleWidth,VisibleHeight,VisibleTop,VisibleLeft;
  public string LastMode="",LastDir="";
  readonly int[] pixels;
  double lastTime;
  int restBaseline;
  internal int Baseline {get;private set;}
  internal int SleepBaseline {get;private set;}
  internal int SleepCenter {get;private set;}
  public Live(NativeEntry p,string skin){
    Rig=new NativeRig(p,skin);
    Width=Math.Min(Raster.W,Math.Max(192,Math.Max(Rig.Standing.Width*2,Rig.Standing.Height*2)));
    Height=Math.Min(290,Math.Max(166,Rig.Standing.Height+114));
    if(p.assetName=="hana_beachball")Height=Math.Max(Height,202);
    if(p.assetName=="robot_tanker_raiden"||p.assetName=="plague_doctor_devilist"||p.assetName=="vampire_lord_santa")Height=Math.Max(Height,282);
    if(p.assetName=="future_knight_cyberpunk"||p.assetName=="plague_doctor_devilist"||p.assetName=="garam_airline")Width=Math.Max(Width,264);
    if(p.assetName=="sheep_girl_pingpong")Width=Math.Max(Width,368);
    if(p.assetName=="future_knight_bounty_hunter")Width=Math.Max(Width,224);
    Foot=Height-34;
    // Reserve space below the ledge for the orbiting crow and fire particles.
    if(p.id=="plague_doctor")Height+=48;
    if(p.id=="fire_bishop")Height+=12;
    pixels=new int[Width*Height];
    Image=new WriteableBitmap(Width,Height,96,96,PixelFormats.Pbgra32,null);
    Draw("idle",0);
  }
  public void Draw(string mode,double time){
    string dir=Facing!="auto"&&(mode=="idle"||mode=="walk"||mode=="run")?Facing:null;
    bool start=LastMode!=mode||time<lastTime||LastDir!=Facing;
    bool heldPose=NativeRig.HoldsLastPose(mode);
    bool reachedHold=heldPose&&lastTime<Rig.AnimationDuration&&time>=Rig.AnimationDuration;
    if(!start&&!reachedHold&&time-lastTime<1.0/36)return;
    Rig.Sample(mode,time,dir);
    LastMode=mode;lastTime=time;LastDir=Facing;
    var ink=Rig.Surface.Ink;
    if(ink.IsEmpty)return;
    // This back-facing run has an isolated speck more than a body height below the feet.
    if(Rig.Entry.assetName=="vampire_lord_santa"&&Rig.Direction=="back"&&ink.Y+ink.Height>Rig.Bottom+48){
      int blank=0;
      for(int y=ink.Y;y<ink.Y+ink.Height;y++){
        bool visible=false;
        for(int x=ink.X;x<ink.X+ink.Width;x++)if(((uint)Rig.Surface.Pixels[y*Raster.W+x]>>24)>=8){visible=true;break;}
        blank=visible?0:blank+1;
        if(blank>=25&&y>Rig.Bottom){ink.Height=y+1-blank-ink.Y;break;}
      }
    }
    // Separate body contact from the moving silhouette of accessories.
    int floor=ink.Y+ink.Height;
    int baseline=mode=="land"?floor:Math.Max(Rig.Bottom,floor);
    int center=Raster.X;
    if(mode=="sit"||mode=="eat"||heldPose){
      if(start||restBaseline==0){
        int support=Rig.Surface.Support(Raster.X-10,20,5,180);
        int drop=mode=="sit"?1:mode=="eat"?2:0;
        int limit=Raster.Y+(mode=="eat"?2:6);
        restBaseline=Math.Max(Raster.Y,Math.Min(limit,support-drop));
      }
      baseline=restBaseline;
    }else if(Rig.Entry.id=="hana"&&(mode=="idle"||mode=="walk"||mode=="run")){
      baseline=Rig.Bottom;
    }else if(mode=="sleep"){
      if(start||SleepBaseline==0){
        SleepCenter=ink.X+ink.Width/2;
        int support=Rig.Surface.Support(ink.X,ink.Width,36,192);
        SleepBaseline=Math.Max(floor-8,support);
        if((Rig.Entry.assetName=="sunyeo"&&Rig.Skin=="sunyeo_5")||Rig.Entry.assetName=="sunyeo_myth")SleepBaseline-=6;
        if(Rig.Entry.assetName=="twins_android_myth")SleepBaseline-=2;
      }
      center=SleepCenter;
      baseline=SleepBaseline;
    }
    Baseline=baseline=Math.Max(floor-(Height-Foot),Math.Min(baseline,ink.Y+Foot));
    center=Math.Min(ink.X+Width/2,Math.Max(center,ink.X+ink.Width-Width/2));
    int dx=Width/2-center, dy=Foot-baseline;
    int sx=Math.Max(-dx,ink.X),ex=Math.Min(ink.X+ink.Width,Width-dx);
    int sy=Math.Max(-dy,ink.Y),ey=Math.Min(ink.Y+ink.Height,Height-dy);
    if(ex<=sx||ey<=sy)return;
    Array.Clear(pixels,0,pixels.Length);
    int stride=(ex-sx)*4;
    for(int y=sy;y<ey;y++) Buffer.BlockCopy(Rig.Surface.Pixels,(y*Raster.W+sx)*4,pixels,((y+dy)*Width+sx+dx)*4,stride);
    VisibleWidth=ink.Width;VisibleHeight=ink.Height;VisibleTop=sy+dy;VisibleLeft=sx+dx;
    Image.WritePixels(new Int32Rect(0,0,Width,Height),pixels,Width*4,0);
  }
 }
}
