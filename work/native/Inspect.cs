using System;
using System.IO;
using System.Linq;
using Spine;
class Check : TextureLoader {
 public void Load(AtlasPage p,string s){if(!File.Exists(s))throw new IOException(s);}
 public void Unload(object obj){}
 static void Main(string[] args){
  foreach(var file in Directory.GetFiles(args[0],"*.atlas",SearchOption.AllDirectories).OrderBy(s=>s.Contains("princess.atlas")?0:1)){
   try{
    var a=new Atlas(file,new Check());var read=new SkeletonBinary(a);
    foreach(var side in new[]{"side","front","back"}){
    string fname=Path.ChangeExtension(file,null)+"_"+side+".bytes";
    var data=read.ReadSkeletonData(fname);
    var sk=new Skeleton(data);sk.SetSkin(data.Skins.Items[data.Skins.Count-1]);sk.SetToSetupPose();
    var state=new AnimationState(new AnimationStateData(data));
    foreach(string k in new[]{"idle_"+side,"[emo]idle_"+side,"[sub]idle_"+side}){
       var v=data.FindAnimation(k);if(v!=null)state.SetAnimation(k.StartsWith("[emo]")?1:k.StartsWith("[sub]")?2:0,v,true);
    }
    state.Update(.25f);state.Apply(sk);sk.UpdateWorldTransform();
    float[] tmp=null;float x,y,w,h;sk.GetBounds(out x,out y,out w,out h,ref tmp);
    Console.WriteLine("{0}\t{1}\t{2}\t{3}\t{4}\t{5:F2}\t{6:F2}\t{7:F2}\t{8:F2}\t{9}\t{10}",Path.GetFileNameWithoutExtension(file),side,data.Version,string.Join(",",data.Skins.Select(v=>v.Name)),data.Animations.Count,x,y,w,h,string.Join(",",sk.DrawOrder.Select(t=>t.Attachment==null?"":t.Attachment.GetType().Name).Distinct()),string.Join(" ",data.Animations.Select(v=>v.Name)));
    if(file.EndsWith(@"\princess.atlas")&&side=="side"){
     foreach(var slot in sk.DrawOrder)if(slot.Attachment!=null)Console.Error.WriteLine(slot.Data.Name+" "+slot.Attachment.Name+" "+slot.A+" "+slot.Bone.WorldX+" "+slot.Bone.WorldY);
    }
    }
   }catch(Exception e){Console.WriteLine("ERROR "+file+" "+e.GetBaseException().Message);}
  }
 }
}
