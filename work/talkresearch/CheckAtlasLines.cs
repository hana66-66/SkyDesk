using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using SkyDesk;

class CheckAtlasLines {
 public class Hero {public string id;public Group[] voiceLines;}
 public class Catalog { public string hero,file;public Variant[] items; }
 public class Variant {public string label,code,voice,myth;}
 public class Group {public string id,label;public Line[] lines;}
 public class Line {public string type,label,audioName;public Dictionary<string,string[]> texts,audio;}
 static readonly string[] Actions = "select happy question walk run sit sleep dance jump salute eat gift drag awake thanks idle outfit".Split(' ');
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 static int Main(string[] args) {
  var js=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=48};
  string root=Path.GetFullPath(args[0]),catalog=Path.Combine(root,"gtwiki","data");
  var ids=js.Deserialize<Hero[]>(File.ReadAllText(Path.Combine(root,"角色素材","manifest.json"))).Select(h=>h.id).ToList();
  int heroes=0,groups=0,ordinary=0,special=0,lines=0,baseLines=0,missing=0,truncated=0,repeated=0;
  var events=new int[Actions.Length,2];
  int checkedIds=0,sharedIds=0;
  var languages=new Dictionary<string,string>{{"cn","zhCN"},{"ja","jaJP"},{"en","enUS"}};
  var missingRoles=new List<string>[Actions.Length];
  for(int i=0;i<Actions.Length;i++)missingRoles[i]=new List<string>();
  var noEmpty=new Regex(@"\[(?:-|\#?(?:[\da-f]{6}|[\da-f]{8})|/?c)\]|<color|</color|[\r\n]",RegexOptions.IgnoreCase);
  using(var tsv=new StreamWriter("coverage.tsv",false,Encoding.UTF8)){
   tsv.WriteLine("heroId\tgroupId\tlabel\tcount\t"+String.Join("\t",Actions));
   foreach(string path in Directory.GetFiles(catalog,"*.json").OrderBy(x=>x)){
    string filename=Path.GetFileName(path);
    if(!Regex.IsMatch(filename,@"^\d+\.json$"))continue;
    var hero=js.Deserialize<Hero>(File.ReadAllText(path));
    Check(ids.Remove(hero.id),"unlisted hero "+hero.id);
    heroes++;
    var primary=LocalLines.Load(root,null,hero.id,filename,null);
    var unknown=LocalLines.Load(root,null,hero.id,filename,"invalid_variant");
    Check(primary.Count>0&&primary.AllLines.SequenceEqual(unknown.AllLines),"missing fallback "+hero.id);
    Check(LocalLines.Load(root,null,"unrelated",filename,null).Count==0,"wrong character matched "+hero.id);
    foreach(var group in hero.voiceLines){
     int isBase=group.id==hero.id?0:1;
     var selected=LocalLines.Load(root,"",hero.id,filename,group.id);
     int cnCount=group.lines.Sum(r=>r.texts["zhCN"].Count(t=>!String.IsNullOrWhiteSpace(t)));
     Check(selected.Count==cnCount,group.id+" expected "+cnCount+" got "+selected.Count);
     Check(selected.Entries.Count==cnCount,group.id+" gallery size");
     int next=0;
     foreach(var row in group.lines){
       int start=next;
       var cn=row.texts["zhCN"];
       for(int k=0;k<cn.Length;k++){
         if(String.IsNullOrWhiteSpace(cn[k]))continue;
         var cue=selected.Entries[next];
         Check(cue.Hero==hero.id && cue.GroupId==group.id && cue.Label+"　"+cue.Text==selected.AllLines[next],group.id+" cue identity");
         foreach(var language in languages){
           var paths=row.audio[language.Value];
           int index=paths.Length<2 && cue.Text==selected.Entries[start].Text?0:k;
           string expected=paths.Length>index ? paths[index].Split('/').Last().Split('@').First() :
                           index==0 ? row.audioName : "";
           Check(cue.AudioName(language.Key)==expected,group.id+" "+row.type+" "+language.Key+" wrong cue");
           checkedIds++;
           if(index==0 && k==0 && expected!=row.audioName)sharedIds++;
         }
         next++;
       }
     }
     Check(selected.Origin=="本地图鉴"&&selected.Group==group.label,group.id+" group label");
     if(isBase==0){
       Check(primary.AllLines.SequenceEqual(selected.AllLines),group.id+" primary");
       ordinary++;baseLines+=cnCount;
     }else special++;
     groups++;lines+=cnCount;
     Check(selected.AllLines.All(s=>!noEmpty.IsMatch(s) && s.Contains("　")),group.id+" tags");
     repeated+=cnCount-selected.AllLines.Distinct().Count();
     var corpus=selected.AllLines.Concat(primary.AllLines).Select(x=>x.Split(new[]{"　"},2,StringSplitOptions.None)[1]).ToList();
     tsv.Write(String.Join("\t",hero.id,group.id,group.label,cnCount));
     for(int i=0;i<Actions.Length;i++){
       string action=Actions[i];
       var spoken=new HashSet<string>();
       for(int j=0;j<9;j++){
         string value=selected.Next(action);
         if(value==null)break;
         Check(value.Length<=46&&!noEmpty.IsMatch(value),group.id+" "+action+" tag or length");
         bool exact=corpus.Contains(value);
         if(!exact){
           Check(value.EndsWith("…") && corpus.Any(t=>t.StartsWith(value.TrimEnd('…'))),group.id+" "+action+" cross-talk");
           if(j==0)truncated++;
         }
         spoken.Add(value);
       }
       if(spoken.Count>0)events[i,isBase]++;
       else if(isBase==0)missingRoles[i].Add(hero.id);
       tsv.Write("\t"+spoken.Count);
     }
     tsv.WriteLine();
    }
   }
  }
  foreach(string id in ids){
   var x=LocalLines.Load(root,null,id,null,null);
   if(x.Count==0){missing++;Console.WriteLine("No matching numeric wiki document: "+id);}
  }
  Console.WriteLine("heroes={0} base={1} variant={2} total_groups={3} base_lines={4} cn_lines={5} no_document={6} escaped_duplicates={7} first_bubble_shortened={8}",heroes,ordinary,special,groups,baseLines,lines,missing,repeated,truncated);
  Console.WriteLine("audioBindingsChecked={0} explicitSharedTakes={1}",checkedIds,sharedIds);
  for(int i=0;i<Actions.Length;i++)Console.WriteLine("{0,-10} base={1,3}/{2} variant={3,2}/{4} missing={5}",Actions[i],events[i,0],ordinary,events[i,1],special,missingRoles[i].Count>5?"many":String.Join(",",missingRoles[i]));
  if(File.Exists(@"..\native\special.json")){
   var choices=js.Deserialize<Catalog[]>(File.ReadAllText(@"..\native\special.json"));
   int specialCount=0,defaultCount=0,mythCount=0;
   var used=new HashSet<string>();
   foreach(var who in choices){
    var hero=js.Deserialize<Hero>(File.ReadAllText(Path.Combine(catalog,who.file)));
    Check(hero.id==who.hero,"mismatch: "+who.hero);
    foreach(var item in who.items){
     var available=String.IsNullOrEmpty(item.myth)?new[]{item.voice}:new[]{item.voice,item.myth};
     foreach(string v in available){
      string id=String.IsNullOrEmpty(v)?who.hero:v;
      var selected=LocalLines.Load(root,null,who.hero,who.file,v);
      var group=hero.voiceLines.FirstOrDefault(g=>g.id==id);
      Check(group!=null,who.hero+" unknown "+id);
      Check(group.label==selected.Group && selected.Count==group.lines.Sum(l=>l.texts["zhCN"].Length),who.hero+" wrong selected variant "+id);
      Check(selected.Next("happy")!=null && selected.Next("idle")!=null && selected.Next("question")!=null && selected.Next("drag")!=null,"missing touch "+id);
      if(id==who.hero)defaultCount++;else{specialCount++;used.Add(id);}
      if(v==item.myth&&!string.IsNullOrEmpty(v))mythCount++;
     }
    }
   }
   Console.WriteLine("catalogHeroes={0} outfits={1} standardUses={2} specialUses={3} supplementalMyth={4} uniqueVariants={5}",choices.Length,choices.Sum(c=>c.items.Length),defaultCount,specialCount,mythCount,used.Count);
  }
  return 0;
 }
}
