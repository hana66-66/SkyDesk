using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;
using SkyDesk;
class VoiceCheck {
 public class Wiki{public string id {get;set;} public Group[] voiceLines {get;set;}}
 public class Group{public string id {get;set;}}
 static void Check(bool ok,string failure){if(!ok)throw new Exception(failure);}
 static int Main(string[] args){
  string root=Path.GetFullPath(args[0]);
  var bank=new VoiceBank(root);
  var actor=LocalLines.Load(root,null,"akayuki","101.json",null);
  var line=actor.NextLine("happy");
  var cn=bank.Find(line,"auto");
  Check(cn!=null && cn.name=="1010031" && cn.Language=="cn","missing Chinese fixture");
  var other=LocalLines.Load(root,null,"doll_girl","102.json",null);
  var shortTake=bank.Find(other.NextLine("happy"),"cn");
  Check(shortTake!=null && shortTake.name=="1020031","second actor");
  var counts=new Dictionary<string,int>();
  var ids=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=4194304};
  var actors=ids.Deserialize<Dictionary<string,object>[]>(File.ReadAllText(Path.Combine(root,"角色素材","manifest.json")));
  int total=0;
  var unused=new HashSet<string>();
  foreach(var role in actors){
   string id=(string)role["id"];
   foreach(var clip in bank.ForHero(id,"auto")){
    int n;
    var pcm=clip.Decode(out n);
    Check(pcm!=null&&n>0&&n%clip.channels==0,clip.file);
    unused.Add(clip.file);
    string key=id+"."+clip.Language;
    counts[key]=counts.ContainsKey(key)?counts[key]+1:1;total++;
   }
  }
  Console.WriteLine("Decoded and checked "+total+" recordings");
  foreach(var p in counts)Console.WriteLine(p.Key+" "+p.Value);
  int captions=0,spoken=0,groups=0;
  var speakers=new HashSet<string>();
  var names=actors.ToDictionary(a=>(string)a["id"],a=>(string)a["name"]);
  using(var coverage=new StreamWriter("voice-coverage.tsv",false,Encoding.UTF8)){
    coverage.WriteLine("角色\t台词组\t角色ID\t组ID\t台词数\t有声台词\t中文\t日语\t英语\t仅字幕");
    Action<LocalLines> inspect=script=>{
      if(script==null || script.Count==0)return;
      var first=script.Entries.First();
      var bound=new int[4];
      var codes=new[]{"auto","cn","ja","en"};
      foreach(var row in script.Entries){
       for(int k=0;k<codes.Length;k++){
        var take=bank.Find(row,codes[k]);if(take==null)continue;
        Check(take.Hero==first.Hero && take.name==row.AudioName(take.Language),"wrong hero or take");
        unused.Remove(take.file);bound[k]++;speakers.Add(take.Hero);
       }
      }
      groups++;captions+=script.Count;spoken+=bound[0];
      coverage.WriteLine(String.Join("\t",names[first.Hero],script.Group,first.Hero,first.GroupId,script.Count,bound[0],bound[1],bound[2],bound[3],script.Count-bound[0]));
    };
    inspect(LocalLines.Princess());
    foreach(string path in Directory.EnumerateFiles(Path.Combine(root,"gtwiki","data"),"*.json").OrderBy(p=>p)){
      int id;
      if(!int.TryParse(Path.GetFileNameWithoutExtension(path),out id))continue;
      var doc=ids.Deserialize<Wiki>(File.ReadAllText(path));
      foreach(var g in doc.voiceLines)inspect(LocalLines.Load(root,null,doc.id,Path.GetFileName(path),g.id));
    }
  }
  Console.WriteLine("Coverage: "+speakers.Count+" characters, "+groups+" groups, "+spoken+"/"+captions+" spoken subtitles; unmatched tracks: "+unused.Count);
  foreach(var clip in unused.Take(10))Console.WriteLine("Not associated: "+clip);
  // Simulate a late file arriving, without touching the real audio directory.
  string staging=Path.Combine(Path.GetTempPath(),"SkyVoice-"+Guid.NewGuid().ToString("N"));
  string target=Path.Combine(staging,cn.file);
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(target));
   string real=cn.FilePath;
   cn.FilePath=target;
   Check(bank.Find(line,"cn")==null&&bank.Find(line,"auto").Language=="ja","missing file fallback");
   File.WriteAllBytes(target,new byte[16]);
   Check(bank.Find(line,"cn")==null,"partial file");
   File.WriteAllBytes(target,new byte[cn.bytes]);int n;
   Check(cn.Decode(out n)==null,"bad digest");
   File.Copy(real,target,true);
   Check(bank.Find(line,"auto")==cn&&cn.Decode(out n)!=null,"late audio");
   cn.FilePath=real;
  }finally{
   if(File.Exists(target))File.Delete(target);
   for(var d=Directory.GetParent(target);d!=null&&d.FullName.StartsWith(staging,StringComparison.OrdinalIgnoreCase);d=d.Parent)
    if(d.Exists) d.Delete(false);
  }
  int len;
  var samples=shortTake.Decode(out len);
  Check(samples.Take(len).Any(s=>Math.Abs((int)s)>100),"empty samples");
  if(args.Contains("--device")){
   var timer=Stopwatch.StartNew();
   Check(VoiceOutput.Play(samples,len,shortTake.sampleRate,shortTake.channels,()=>false,()=>0),"device playback");
   Check(Math.Abs(timer.Elapsed.TotalSeconds-shortTake.duration)<.4,"duration");
   Console.WriteLine("Muted output: "+timer.ElapsedMilliseconds+" ms, expected "+shortTake.duration+" s");
  }
  Console.WriteLine("PASS checksum / decode / language fallback / new files / PCM");
  return 0;
 }
}
