using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SkyDesk {
 // Half width and distances from the fixed contact line, measured in source pixels.
 // The optional table is produced offline. Never rescale due to a single particle.
 internal sealed class PoseBounds {
  internal readonly int Radius,Above,Below;
  readonly System.Collections.Generic.Dictionary<string,int> corrections=new System.Collections.Generic.Dictionary<string,int>();
  internal int Offset(string mode,string direction){
    if(corrections.Count==0)return 0;
    int v;return corrections.TryGetValue(mode+"."+direction,out v)?v:0;
  }
  PoseBounds(int radius,int above,int below){Radius=radius;Above=above;Below=below;}
  static readonly System.Collections.Generic.Dictionary<string,PoseBounds> data=Read();
  static System.Collections.Generic.Dictionary<string,PoseBounds> Read(){
    var result=new System.Collections.Generic.Dictionary<string,PoseBounds>(StringComparer.Ordinal);
    using(var stream=typeof(PoseBounds).Assembly.GetManifestResourceStream("placement")){
      if(stream==null)return result;
      using(var reader=new System.IO.StreamReader(stream)){
        string line;
        while((line=reader.ReadLine())!=null){
          string[] a=line.Split('\t');
          int r,t,b;
          if(a.Length>=5&&int.TryParse(a[2],out r)&&int.TryParse(a[3],out t)&&int.TryParse(a[4],out b)&&
            r>0&&r<=Raster.W&&t>0&&t<=Raster.H&&b>=0&&b<=Raster.H){
            var entry=new PoseBounds(r,t,b);
            for(int i=5;i<a.Length;i++){
              var pair=a[i].Split('=');int v;
              if(pair.Length==2&&int.TryParse(pair[1],out v)&&v>=-32&&v<=32)entry.corrections[pair[0]]=v;
            }
            result[a[0]+"|"+a[1]]=entry;
          }
        }
      }
    }
    return result;
  }
  internal static PoseBounds Get(NativeRig rig){
    PoseBounds value;
    if(data.TryGetValue(rig.Entry.assetName+"|"+rig.Skin,out value))return value;
    // A new skin without measurements still gets a fixed, uncut raster.
    return new PoseBounds(Raster.W/2,Raster.Y,Raster.H-Raster.Y);
  }
 }

 // Render a stable section of a live Spine canvas. The same WriteableBitmap feeds both windows.
 internal sealed class Live {
  internal readonly NativeRig Rig;
  internal readonly PoseBounds Bounds;
  readonly int upright;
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
    Bounds=PoseBounds.Get(Rig);
    Width=2*Math.Max(96,Bounds.Radius+4);
    Foot=Math.Max(132,Bounds.Above+5);
    Height=Foot+Math.Max(34,Bounds.Below+5);
    // The skeleton origin is the floor. Only a few hovering skins have a
    // resting outline above it. A cape, plume or moving FX never defines it.
    int support=Rig.Surface.Support(Raster.X-14,28,6,190);
    upright=Math.Min(Raster.Y+2,Math.Min(Rig.Bottom,Math.Max(Raster.Y,support)));
    if(p.id=="hana")upright=Rig.Bottom;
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
    // Keep the root in place for the entire action, including mirrored runs.
    int floor=ink.Y+ink.Height;
    int baseline=upright;
    int center=Raster.X;
    if(mode=="sit"||mode=="eat"||heldPose){
      if(start||restBaseline==0){
        int support=Rig.Surface.Support(Raster.X-10,20,5,180);
        int drop=mode=="sit"?1:mode=="eat"?2:0;
        int limit=Raster.Y+(mode=="eat"?2:6);
        restBaseline=Math.Max(Raster.Y,Math.Min(limit,support-drop));
      }
      baseline=restBaseline;
    }else if(mode=="sleep"){
      if(start||SleepBaseline==0){
        SleepCenter=ink.X+ink.Width/2;
        int support=Rig.Surface.Support(ink.X,ink.Width,36,192);
        SleepBaseline=Math.Max(floor-8,support);
        if((Rig.Entry.assetName=="sunyeo"&&Rig.Skin=="sunyeo_5")||Rig.Entry.assetName=="sunyeo_myth")SleepBaseline-=6;
        // Some outfits have a dangling cord, wing, flame or tassel lower
        // than the body. Use the body's observed contact in these poses.
        switch(Rig.Entry.assetName){
          case "twins_android_myth":SleepBaseline-=7;break;
          case "steam_knight_5":SleepBaseline-=20;break;
          case "librarian_3":SleepBaseline-=16;break;
          case "necromancer_space_owner":SleepBaseline-=14;break;
          case "shura":SleepBaseline-=12;break;
          case "legendary_hero":if(Rig.Skin=="legendary_hero_5")SleepBaseline-=10;break;
          case "legendary_hero_myth":SleepBaseline-=9;break;
          case "fire_bishop_dark_flame_dragon":SleepBaseline-=16;break;
          case "fire_bishop_police":SleepBaseline-=4;break;
          case "knife_succubus":SleepBaseline-=4;break;
          case "fairy_plitvice":SleepBaseline-=6;break;
          case "swindler_2":SleepBaseline-=4;break;
          case "hand_princess":SleepBaseline-=4;break;
          case "bakeneko_boots":case "librarian_fireworks":case "future_knight":
          case "adela_noble_saiyan":case "fire_harpy_mecha":SleepBaseline-=7;break;
        }
      }
      center=SleepCenter;
      baseline=SleepBaseline;
    }
    baseline+=Bounds.Offset(mode,Rig.Direction);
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
