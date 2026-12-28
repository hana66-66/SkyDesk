using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;
using Spine;
using System.Runtime.InteropServices;

namespace SkyDesk {
 public sealed class NativeEntry {
   public string id {get;set;} public string assetName{get;set;} public string name{get;set;}
   public string shortName{get;set;} public string englishName{get;set;} public string element{get;set;}
   public int stars{get;set;} public string role{get;set;}
   public string File,Dir;
   public static List<NativeEntry> Read(string root){
     var list=new JavaScriptSerializer().Deserialize<List<NativeEntry>>(System.IO.File.ReadAllText(Path.Combine(root,"manifest.json"),Encoding.UTF8));
     var extra=Path.GetFullPath(Path.Combine(root,"造型与时装"))+Path.DirectorySeparatorChar;
     var dir=Directory.GetFiles(root,"*.atlas",SearchOption.AllDirectories)
       .Where(s=>!Path.GetFullPath(s).StartsWith(extra,StringComparison.OrdinalIgnoreCase))
       .GroupBy(s=>Path.GetFileNameWithoutExtension(s),StringComparer.OrdinalIgnoreCase)
       .ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
     foreach(var item in list){
       if(!dir.TryGetValue(item.assetName,out item.File))throw new FileNotFoundException("找不到 "+item.assetName+".atlas");
       item.Dir=Path.GetDirectoryName(item.File);
     }
     return list;
   }
 }
 internal sealed class MapTexture:TextureLoader {
    public int[] Data;public int Width,Height;
    public void Load(AtlasPage p,string path){
       if(!File.Exists(path))throw new FileNotFoundException("缺少贴图 "+path);
       using(var f=File.OpenRead(path)){
         var img=new PngBitmapDecoder(f,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
         Width=p.width=img.PixelWidth;Height=p.height=img.PixelHeight;
         var src=new FormatConvertedBitmap(img,PixelFormats.Bgra32,null,0);
         Data=new int[Width*Height];src.CopyPixels(Data,Width*4,0);
         p.rendererObject=this;
       }
    }
    public void Unload(object marker){}
 }
 // One coordinate system for atlas UVs, Spine world poses, and Windows alpha hit-testing.
 internal sealed class Raster {
    internal const int S=2, W=384,H=384, X=192,Y=224;
    internal readonly int[] Pixels=new int[W*H];
    internal Int32Rect Ink;
    // Bottom edge of a substantial row of pixels in a vertical strip.
    internal int Support(int left,int width,int hits,int alpha){
      int right=Math.Min(W,left+width);
      left=Math.Max(0,left);
      for(int y=Ink.Y+Ink.Height-1;y>=Ink.Y;y--){
        int count=0;
        for(int x=left;x<right;x++)
          if(((uint)Pixels[y*W+x]>>24)>=alpha&&++count==hits)return y+1;
      }
      return -1;
    }
    readonly SkeletonClipping clip=new SkeletonClipping();
    float[] vertex=new float[128];
    static readonly int[] Quad={0,1,2,2,3,0};
    int l,r,t,b;
    internal void Draw(Skeleton rig){
      Array.Clear(Pixels,0,Pixels.Length);l=W;t=H;r=b=-1;
      var slots=rig.DrawOrder;
      for(int i=0;i<slots.Count;i++){
        var slot=slots.Items[i];var attachment=slot.Attachment;
        if(attachment==null||!slot.Bone.Active||slot.A<=0){clip.ClipEnd(slot);continue;}
        var mask=attachment as ClippingAttachment;
        if(mask!=null){clip.ClipStart(slot,mask);continue;}
        float cr,cg,cb,ca;float[] uv;int[] tr;int length;
        AtlasRegion region;
        var tex=attachment as RegionAttachment;
        if(tex!=null){
          tex.ComputeWorldVertices(slot.Bone,vertex,0);uv=tex.UVs;tr=Quad;length=8;
          cr=tex.R;cg=tex.G;cb=tex.B;ca=tex.A;region=(AtlasRegion)tex.RendererObject;
        }else{
          var mesh=attachment as MeshAttachment;
          if(mesh==null){clip.ClipEnd(slot);continue;}
          length=mesh.WorldVerticesLength;if(vertex.Length<length)vertex=new float[length];
          mesh.ComputeWorldVertices(slot,0,length,vertex,0);uv=mesh.UVs;tr=mesh.Triangles;
          cr=mesh.R;cg=mesh.G;cb=mesh.B;ca=mesh.A;region=(AtlasRegion)mesh.RendererObject;
        }
        int n=tr.Length;float[] v=vertex;
        if(clip.IsClipping){
          clip.ClipTriangles(vertex,length,tr,n,uv);
          tr=clip.ClippedTriangles.Items;uv=clip.ClippedUVs.Items;v=clip.ClippedVertices.Items;n=clip.ClippedTriangles.Count;
        }
        var map=(MapTexture)region.page.rendererObject;
        cr*=slot.R;cg*=slot.G;cb*=slot.B;ca*=slot.A;
        bool add=slot.Data.BlendMode==BlendMode.Additive;
        for(int j=0;j<n;j+=3)Triangle(map,region,v,uv,tr[j]*2,tr[j+1]*2,tr[j+2]*2,cr,cg,cb,ca,add);
        clip.ClipEnd(slot);
      }
      clip.ClipEnd();
      Ink=r<l||b<t?Int32Rect.Empty:new Int32Rect(l,t,r-l+1,b-t+1);
    }
    // Slightly offset the sample centre to avoid hits exactly on diagonal seams.
    void Triangle(MapTexture a,AtlasRegion reg,float[] v,float[] uv,int i,int j,int k,float cr,float cg,float cb,float ca,bool add){
      float x0=X+S*v[i],y0=Y-S*v[i+1],x1=X+S*v[j],y1=Y-S*v[j+1],x2=X+S*v[k],y2=Y-S*v[k+1];
      float ax=x1-x0,ay=y1-y0,bx=x2-x0,by=y2-y0,det=ax*by-ay*bx;
      if(Math.Abs(det)<0.00001f)return;
      int xlo=Math.Max(0,(int)Math.Floor(Math.Min(x0,Math.Min(x1,x2)))),xhi=Math.Min(W,(int)Math.Ceiling(Math.Max(x0,Math.Max(x1,x2))));
      int ylo=Math.Max(0,(int)Math.Floor(Math.Min(y0,Math.Min(y1,y2)))),yhi=Math.Min(H,(int)Math.Ceiling(Math.Max(y0,Math.Max(y1,y2))));
      int ux=reg.x,vy=reg.y,umax=ux+(reg.rotate?reg.height:reg.width)-1,vmax=vy+(reg.rotate?reg.width:reg.height)-1;
      umax=Math.Min(umax,a.Width-1);vmax=Math.Min(vmax,a.Height-1);
      float inv=1/det,du=(uv[j]-uv[i])*a.Width,dv=(uv[j+1]-uv[i+1])*a.Height;
      float eu=(uv[k]-uv[i])*a.Width,ev=(uv[k+1]-uv[i+1])*a.Height,u0=uv[i]*a.Width,v0=uv[i+1]*a.Height;
      for(int y=ylo;y<yhi;y++){
        float py=y+.50031f-y0;
        for(int x=xlo;x<xhi;x++){
           float px=x+.50013f-x0;
           float m=(px*by-py*bx)*inv;if(m<0||m>1)continue;
           float n=(py*ax-px*ay)*inv;if(n<0||m+n>1)continue;
           int u=(int)(u0+du*m+eu*n),q=(int)(v0+dv*m+ev*n);
           if(u<ux)u=ux;else if(u>umax)u=umax;if(q<vy)q=vy;else if(q>vmax)q=vmax;
           if((uint)u>=a.Width||(uint)q>=a.Height)continue;
           int value=a.Data[q*a.Width+u];int alpha=(int)((uint)value>>24);if(alpha==0)continue;
           alpha=(int)(ca*alpha+.5f);if(alpha<=0)continue;
           int ind=y*W+x;
           if(alpha==255&&cr==1&&cg==1&&cb==1&&!add)Pixels[ind]=value;
           else{
              int under=Pixels[ind],rem=add?255:255-alpha;
              int red=Math.Min(255,((int)(((value>>16)&255)*cr*alpha)+((under>>16)&255)*rem+127)/255);
              int green=Math.Min(255,((int)(((value>>8)&255)*cg*alpha)+((under>>8)&255)*rem+127)/255);
              int blue=Math.Min(255,((int)((value&255)*cb*alpha)+(under&255)*rem+127)/255);
              int aout=Math.Min(255,alpha+((int)((uint)under>>24)*(255-alpha)+127)/255);
              Pixels[ind]=(aout<<24)|(red<<16)|(green<<8)|blue;
           }
           if(alpha>=8){if(l>x)l=x;if(r<x)r=x;if(y<t)t=y;if(y>b)b=y;}
        }
      }
    }
    internal BitmapSource Copy(bool crop){
      if(Ink.IsEmpty)throw new InvalidDataException("动作未渲染出可见像素");
      BitmapSource image;
      if(crop){
        var thumb=new int[Ink.Width*Ink.Height];
        for(int j=0;j<Ink.Height;j++)Array.Copy(Pixels,(Ink.Y+j)*W+Ink.X,thumb,j*Ink.Width,Ink.Width);
        image=BitmapSource.Create(Ink.Width,Ink.Height,96,96,PixelFormats.Pbgra32,null,thumb,Ink.Width*4);
      }else image=BitmapSource.Create(W,H,96,96,PixelFormats.Pbgra32,null,Pixels,W*4);
      image.Freeze();return image;
    }
 }
 internal sealed class NativeRig {
   public readonly NativeEntry Entry;
   public readonly Raster Surface;
   readonly Atlas atlas;
   sealed class Pose{
     public SkeletonData data;public Skeleton skeleton;public AnimationState state;
     public Pose(SkeletonData d){data=d;skeleton=new Skeleton(d);state=new AnimationState(new AnimationStateData(d));}
   }
   readonly Dictionary<string,Pose> variants=new Dictionary<string,Pose>();
   Pose curr;
   string selected,mode,face;
   double prior;
   public string Skin {get{return selected;}}
   public string AnimationName {get;private set;}
   public double AnimationDuration {get;private set;}
   public string Expression {get;private set;}
   public string Direction {get{return face;}}
   // Claude's transformed skin has only facial fragments in front and is empty from behind.
   public bool SideOnly {get{return Entry.id=="vampire_lord"&&selected=="metamorph";}}
   public readonly bool FrontOK,BackOK;
   public int Count {get;private set;}
   public List<string> Skins {get;private set;}
   public Int32Rect Standing;
   public int Bottom;
   float sleepTilt;
   internal Bone FindBone(string name){return curr.skeleton.FindBone(name);}
   public NativeRig(NativeEntry entry,string skin=null,Raster surface=null){
     Entry=entry;Surface=surface??new Raster();
     FrontOK=File.Exists(Path.Combine(entry.Dir,entry.assetName+"_front.bytes"));
     BackOK=File.Exists(Path.Combine(entry.Dir,entry.assetName+"_back.bytes"));
     atlas=new Atlas(entry.File,new MapTexture());
     var s=Load("side").data;
     Skins=s.Skins.Select(z=>z.Name).Where(z=>z!="default"||s.Skins.Count==1||entry.id=="pet").ToList();
     if(Skins.Count==0)Skins.Add("default");
     Count=s.Animations.Count(a=>!a.Name.StartsWith("["));
     SetSkin(skin);
   }
   Pose Load(string dir){
     Pose p;
     if(!variants.TryGetValue(dir,out p)){
       string path=Path.Combine(Entry.Dir,Entry.assetName+"_"+dir+".bytes");
       var data=new SkeletonBinary(atlas).ReadSkeletonData(path);
       p=new Pose(data);variants.Add(dir,p);
     }
     return p;
   }
   public void SetSkin(string skin){
     string best=Entry.id=="princess"?"normal":Entry.id=="pet"?"default":Entry.id+"_"+Entry.stars;
     selected=Skins.Contains(skin)?skin:Skins.Contains(best)?best:Skins.Contains(Entry.assetName)?Entry.assetName:Skins.Contains(Entry.id+Entry.stars)?Entry.id+Entry.stars:Skins.Last();
     mode=null;Sample("idle",.1);Standing=Surface.Ink;Bottom=Standing.Y+Standing.Height;
     if(Standing.IsEmpty)throw new InvalidDataException("待机姿态为空 "+Entry.id);
   }
   static Animation First(SkeletonData s,string group,string candidates,string d){
     foreach(string name in candidates.Split(' ')){
       Animation a=s.FindAnimation(group+name+"_"+d)??s.FindAnimation(group+name);
       if(a!=null)return a;
     }
     return null;
   }
   internal static bool HoldsLastPose(string action){
     return action=="salute"||action=="question";
   }
   void Play(string action,string dir){
     curr=Load(dir);
     var d=curr.data;
     var sk=curr.skeleton;
     var active=d.FindSkin(selected)??d.Skins.Items[d.Skins.Count-1];
     sk.SetSkin(active);sk.SetToSetupPose();
     string moves=action,emo="idle";
     switch(action){
       case "sit":moves="seat squat meditation idle";break;
       case "sleep":moves="sleep GuildEnter_bg/sleep_donut_loop seat idle";emo="sleep sleep_deep tired idle";break;
       case "drag":moves="cliff hold_loop jump embarrassed idle";emo="suprise surprise scared damaged idle";break;
       case "fall":moves="jump cliff victory idle";emo="suprise surprise scared idle";break;
       case "land":moves="squat unique/squat nod idle";emo="tired idle";break;
       case "question":moves="question embarrassed nod idle";emo="suprise surprise embarrassed idle";break;
       case "happy":moves="clap nod dance victory idle";emo="smile idle";break;
       case "eat":moves="eat seat idle";emo="smile idle";break;
       case "gift":moves="get victory_get hold_loop idle";emo="smile idle";break;
       case "dance":moves="dance dance2 victory idle";emo="smile idle";break;
       case "salute":moves="salute nod clap happy victory idle";emo="smile idle";break;
       case "jump":moves="jump victory dance idle";emo="smile idle";break;
       case "run":moves="run walk idle";break;
       case "idle":moves="idle";break;
     }
     var main=First(d,"",moves,dir)??First(d,"","idle",dir);
     var expression=First(d,"[emo]",emo,dir);
     var sub=First(d,"[sub]","idle",dir);
     if(main==null)throw new InvalidDataException("缺少动作 "+moves);
     curr.state.ClearTracks();sk.SetToSetupPose();
     // Clara's idle layer also keys her body and the guardian's hands.
     // Keep it from overriding held poses without changing the original idle clip.
     if(HoldsLastPose(action)&&Entry.id=="saintess"&&sub!=null){
       var tracks=sub.Timelines.FindAll(t=>{
         var bone=t as IBoneTimeline;
         return bone==null||(!main.HasTimeline(t.PropertyId)&&
           !d.Bones.Items[bone.BoneIndex].Name.StartsWith("[base]",StringComparison.Ordinal));
       });
       if(tracks.Count!=sub.Timelines.Count)sub=new Animation(sub.Name,tracks,sub.Duration);
     }
     AnimationDuration=main.Duration;
     var track=curr.state.SetAnimation(0,main,action!="land"&&action!="fall"&&action!="jump"&&!HoldsLastPose(action));
     track.MixDuration=0;
     if(expression!=null)curr.state.SetAnimation(1,expression,true).MixDuration=0;
     if(sub!=null)curr.state.SetAnimation(2,sub,true).MixDuration=0;
     AnimationName=main.Name;Expression=expression==null?"":expression.Name;
     face=dir;mode=action;prior=0;
   }
   public void Sample(string action,double seconds,string direction=null){
     string dir=direction??((action=="happy"||action=="question"||action=="salute"||action=="gift")?"front":"side");
     if(SideOnly||(dir=="front"&&!FrontOK)||(dir=="back"&&!BackOK))dir="side";
     bool start=action!=mode||dir!=face||seconds<prior;
     if(start)Play(action,dir);
     float dt=(float)(seconds-prior);prior=seconds;
     curr.skeleton.Update(dt);curr.state.Update(dt);
     // Hold the body and expression, but let [sub]idle advance on its own clock.
     if(HoldsLastPose(action)&&seconds>=AnimationDuration){
       curr.state.GetCurrent(0).TrackTime=(float)AnimationDuration;
       var expression=curr.state.GetCurrent(1);
       if(expression!=null)expression.TrackTime=(float)AnimationDuration;
     }
     curr.state.Apply(curr.skeleton);
     var sk=curr.skeleton;
     if(action=="sleep"&&AnimationName=="sleep_side"){
       if(start){
         sk.UpdateWorldTransform();Surface.Draw(sk);
         // Side sleepers face up with their head on the left. Lower raised feet
         // just enough to share the ledge with the head, once per pose.
         int head=Surface.Support(Raster.X-32,24,5,192),legs=Surface.Support(Raster.X+12,24,5,192);
         sleepTilt=head<0||legs<0?0:(float)Math.Min(20,Math.Atan(Math.Max(0,head-legs-4)/44.0)*180/Math.PI);
         if(sleepTilt==0)return;
       }
       float original=sk.RootBone.Rotation;
       sk.RootBone.Rotation=original-sleepTilt;
       sk.UpdateWorldTransform();
       sk.RootBone.Rotation=original;
     }else sk.UpdateWorldTransform();
     Surface.Draw(sk);
   }
   public static string Label(string s){
     if(s=="transform"||s=="metamorph")return "变身";
     if (s.StartsWith("vampire_captain")&&Char.IsDigit(s.Last()))return s.Last()+" 星";
     switch(s){case "normal":return "日常";case "helm":return "骑士头盔";case "award":return "庆典";case "racer":return "赛车手";case "default":return "默认";}
     for(int i=1;i<=5;i++)if(s.EndsWith("_"+i)||s.Contains("_"+i+"_"))return i+" 星"+(s.EndsWith("_"+i)?"":" · 变身");
     return s;
   }
 }
}
