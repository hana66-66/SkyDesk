using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using Spine;
namespace SkyDesk {
 class LiveAudit {
  static readonly string[] modes = "idle walk run sit sleep drag fall land happy question eat gift dance salute jump front:idle front:walk front:run back:idle back:walk back:run".Split(' ');
  static readonly object gate=new object();
  static int roles,skins,frames,clipped,empty,raster,errors;
  static string outdir;
  static StreamWriter rows;
  static Dictionary<string,int> max=new Dictionary<string,int>();
  static Dictionary<string,string> mSample=new Dictionary<string,string>();
  static HashSet<string> clips=new HashSet<string>();
  static Dictionary<string,int> clipModes=new Dictionary<string,int>();
  static void Record(string key,int n, string sample){
   if(!max.ContainsKey(key)||max[key]<n){max[key]=n;mSample[key]=sample;}
  }
  static void Run(NativeEntry hero,int rate){
   try{
    var skinsHere=new NativeRig(hero).Skins;
    foreach(var skin in skinsHere){
     var live=new Live(hero,skin);var rig=live.Rig;var buf=new int[live.Width*live.Height];
     foreach(string input in modes){
      string[] a=input.Split(':');string m=a.Last();live.Facing=a.Length==1?"auto":a[0];
      live.Draw(m,0);
      var p=typeof(NativeRig).GetField("curr",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(rig);
      var st=(AnimationState)p.GetType().GetField("state").GetValue(p);
      var core=st.GetCurrent(0).Animation.Duration;
      var duration=NativeRig.HoldsLastPose(m)?core+1.5*.7:Math.Min(6,Math.Max(0.45,core));
      int anchor=live.Baseline;
      int lim=rate==0?7:(int)Math.Ceiling(duration*rate)+1;
      for(int i=0;i<lim;i++){
       double tm=rate==0?new[]{0,.13,.28,.43,.66,.9,1.48}[i]:(double)i/rate;
       live.Draw(m,tm);var k=rig.Surface.Ink;
       if(k.IsEmpty){lock(gate){empty++;rows.WriteLine("EMPTY\t"+hero.id+"\t"+skin+"\t"+input+"\t"+tm);}continue;}
       int floor=k.Y+k.Height;
       int baseline=live.Baseline;
       int center=m=="sleep"?live.SleepCenter:Raster.X;
       if((m=="sleep"||m=="sit"||m=="eat"||NativeRig.HoldsLastPose(m))&&baseline!=anchor){
        lock(gate){errors++;rows.WriteLine("DRIFT\t"+hero.id+"\t"+skin+"\t"+input+"\t"+tm);}
       }
       center=Math.Min(k.X+live.Width/2,Math.Max(center,k.X+k.Width-live.Width/2));
       int dx=live.Width/2-center, dy=live.Foot-baseline;
       int left=k.X+dx,right=live.Width-(k.X+k.Width+dx),top=k.Y+dy,bottom=live.Height-floor-dy;
       int least=Math.Min(Math.Min(left,right),Math.Min(top,bottom));
       bool cut=least<0;bool original=k.X==0||k.Y==0||k.X+k.Width==Raster.W||floor==Raster.H;
       string sample=string.Join("\t",hero.id,skin,input,tm.ToString("0.000"),rig.AnimationName,k.X,k.Y,k.Width,k.Height,live.Width,live.Height,rig.Standing.Width,rig.Standing.Height,left,right,top,bottom);
       {
        live.Image.CopyPixels(buf,live.Width*4,0);
        int n=0,o=0,strong=0;
        for(int j=0;j<k.Height;j++){int baseN=(k.Y+j)*Raster.W+k.X;for(int z=0;z<k.Width;z++)if(((uint)rig.Surface.Pixels[baseN+z]>>24)>=8)n++;}
        for(int j=0;j<buf.Length;j++){var aVal=(uint)buf[j]>>24;if(aVal>=8)o++;if(aVal>=210)strong++;}
        if(cut!=(n!=o)){lock(gate){errors++;rows.WriteLine("MISMATCH\t"+sample+"\t"+n+"\t"+o);}}
        lock(gate){
          Record("minStrong "+input,-strong,sample);
          if(strong<1000)rows.WriteLine("SPARSE\t"+sample+"\t"+strong);
          if(live.VisibleTop!=top||live.VisibleLeft!=left||live.VisibleHeight!=k.Height||live.VisibleWidth!=k.Width){errors++;rows.WriteLine("GEOMETRY\t"+sample);}
        }
       }
       lock(gate){
        if(cut){clipped++;clips.Add(hero.id+"/"+skin);if(!clipModes.ContainsKey(input))clipModes[input]=0;clipModes[input]++;rows.WriteLine("CLIPPED\t"+sample);}
        if(original){raster++;rows.WriteLine("RASTER\t"+sample);}
        Record("w",k.Width,sample);Record("h",k.Height,sample);
        Record("above",baseline-k.Y,sample);Record("below",floor-baseline,sample);
        Record("extra",baseline-k.Y-rig.Standing.Height,sample);
        Record("leftReach",Raster.X-k.X,sample);Record("rightReach",k.X+k.Width-Raster.X,sample);
        Record("cutL",-left,sample);Record("cutR",-right,sample);Record("cutT",-top,sample);Record("cutB",-bottom,sample);
        frames++;
       }
      }
     }
     lock(gate){skins++;}
    }
    lock(gate){if(++roles%25==0){rows.Flush();Console.WriteLine("roles={0} skins={1} samples={2} clipped={3} empty={4} raster={5}",roles,skins,frames,clipped,empty,raster);}}
   }catch(Exception ex){lock(gate){errors++;Console.WriteLine(hero.id+" "+ex);}}
  }
  static int Main(string[] args){
   int rate=int.Parse(args[1]);outdir=args[2];Directory.CreateDirectory(outdir);
   using(rows=new StreamWriter(Path.Combine(outdir,"issues.tsv"),false,Encoding.UTF8)){
    rows.WriteLine("problem\tid\tskin\tmode\tt\tanimation\tx\ty\tw\th\tcanvasW\tcanvasH\tstandW\tstandH\tleft\tright\ttop\tbottom");
    var list=NativeEntry.Read(args[0]);
    Parallel.ForEach(list,new ParallelOptions{MaxDegreeOfParallelism=4},hero=>Run(hero,rate));
   }
   Console.WriteLine("roles={0} skins={1} samples={2} clipped={3} empty={4} raster={5} errors={6} clippedSkins={7}",roles,skins,frames,clipped,empty,raster,errors,clips.Count);
   Console.WriteLine(string.Join(",",clipModes.Select(e=>e.Key+"="+e.Value)));
   foreach(var m in max)Console.WriteLine(m.Key+"="+m.Value+"\t"+mSample[m.Key]);
   return errors+clipped+empty;
  }
 }
}
