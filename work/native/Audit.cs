using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Text;
namespace SkyDesk {
 class Audit{
  static int cols=10,cell=124;
  static void Save(BitmapSource img,string file){
    var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
    using(var s=File.Create(file))enc.Save(s);
  }
  [STAThread]static int Main(string[] args){
    var list=NativeEntry.Read(args[0]);string output=args[1];Directory.CreateDirectory(output);
    var report=new List<string>{"ID\t名字\t方向/状态\t皮肤\t实际动作\t表情\tleft\ttop\twidth\theight\tbottom\t运动变化"};
    var sheet=new WriteableBitmap(cols*cell,cell*((list.Count+cols-1)/cols),96,96,System.Windows.Media.PixelFormats.Pbgra32,null);
    int failed=0,checks=0,skins=0;
    var surface=new Raster();
    string[] actions={"idle","walk","run","sit","sleep","drag","fall","land","happy","question","eat","gift","dance","salute","jump","front","back"};
    for(int i=0;i<list.Count;i++){
      var e=list[i];try{
        var rig=new NativeRig(e,null,surface);
        foreach(string a in actions){
          long old=0;bool diff=false;
          foreach(double seconds in new[]{0.0,.15,.4,.72}){
            bool directional=a=="front"||a=="back";
            rig.Sample(directional?"idle":a,seconds,directional?a:null);
            var ink=surface.Ink;
            if(ink.Width<6||ink.Height<6||ink.X==0||ink.Y==0||ink.X+ink.Width>=Raster.W||ink.Y+ink.Height>=Raster.H)Console.WriteLine("Review: "+e.id+" "+a+" "+ink);
            long hash=0;
            for(int j=0;j<ink.Height;j++){
               int start=(ink.Y+j)*Raster.W+ink.X;
               for(int k=0;k<ink.Width;k++)hash=unchecked(hash*31+surface.Pixels[start+k]);
            }
            if(seconds>0&&(hash!=old))diff=true;old=hash;
            if(seconds==.4&&i==0)Save(surface.Copy(true),Path.Combine(output,"p_"+a+".png"));
            if(seconds==.4&&a=="idle"){
              int w=Math.Min(ink.Width,cell),h=Math.Min(ink.Height,cell);
              sheet.WritePixels(new Int32Rect((i%cols)*cell+(cell-w)/2,(i/cols+1)*cell-h,w,h),surface.Pixels,Raster.W*4,ink.Y*Raster.W+ink.X);
            }
            if(seconds==.72)report.Add(string.Join("\t",e.id,e.name,a,rig.Skin,rig.AnimationName,rig.Expression,ink.X,ink.Y,ink.Width,ink.Height,ink.Y+ink.Height-Raster.Y,diff));
            checks++;
          }
        }
        foreach(string skin in rig.Skins){rig.SetSkin(skin);skins++;}
      }catch(Exception ex){Console.WriteLine("FAILED "+e.id+" "+ex.GetBaseException().Message);failed++;}
    }
    Save(sheet,Path.Combine(output,"all.png"));File.WriteAllLines(Path.Combine(output,"report.tsv"),report,Encoding.UTF8);
    Console.WriteLine("roles="+list.Count+" samples="+checks+" skins="+skins+" errors="+failed);return failed;
  }
 }
}
