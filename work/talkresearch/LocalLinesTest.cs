using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using SkyDesk;

class LocalLinesTest {
 const string Id = "sample_guide";
 const string Variant = "festival_guide";
 const string FileName = "901.json";
 static readonly string[] Actions = "select happy question walk run sit sleep dance jump salute eat gift drag awake thanks idle outfit".Split(' ');
 static int checks;
 static void Test(bool ok, string description) {
  if (!ok) throw new Exception("FAIL " + description);
  checks++;
 }
 static void Write(string name,object value) {
  Directory.CreateDirectory(Path.GetDirectoryName(name));
  File.WriteAllText(name,value as string ?? new JavaScriptSerializer().Serialize(value),Encoding.UTF8);
 }
 static object Cue(string type,params string[] value) {
  return new {type=type,label="场景"+type,texts=new {zhCN=value,enUS=new[]{"unavailable"}}};
 }
 static object Book(string id,object[] rows) {
  return new {id=id,voiceLines=new object[]{
   new {id="wrong_guide",label="其他人",lines=new[]{Cue("TouchReactionGood1","其他人台词")}},
   new {id=Variant,label="庆典",lines=new[]{Cue("TouchReactionGood1","庆典问候"),Cue("EquipCostume","庆典换装")}},
   new {id="empty_variant",label="无中文",lines=new[]{Cue("TouchReactionGood1"," ")}},
   new {id=Id,label="普通",lines=rows}
  }};
 }
 static LocalLines Read(string root,string variant=null,string name=FileName,string extra=null) {
  return LocalLines.Load(root,extra,Id,name,variant);
 }
 static void Main() {
  string fixtures=Path.GetFullPath("合成数据");
  string root=Path.Combine(fixtures,"桌上测试");
  string other=Path.Combine(fixtures,"图鉴测试");
  string path=Path.Combine(root,"gtlibrary","gtwiki","data",FileName);
  string named=Path.Combine(root,"台词",Id+".json");
  string plain=Path.Combine(root,"台词",FileName);
  string alternative=Path.Combine(other,"gtwiki","data",FileName);
  foreach(var p in new[]{path,named,plain,alternative}) if(File.Exists(p))File.Delete(p);
  var none=Read(root);
  Test(none.Count==0 && none.Next("happy")==null && none.Group=="" && none.Origin=="","empty");
  Test(LocalLines.Load(null,null,null,null,null).Count==0,"null");
  Test(Read("x\0").Count==0,"invalid path");
  var rows=new object[]{
   Cue("TouchReactionGood1","<color=#bbeeff>测试甲</color>","[c][ff4026]测试乙[-][/c]"),
   Cue("TouchReactionGood2","测试丙"),
   Cue("TouchReactionBad1","测试疑惑","测试疑惑"),
   Cue("TouchReactionBad2","下次疑惑"),Cue("JoinParty","组队测试"),
   Cue("CoopHi","招手测试"),Cue("CoopHurryUp","奔跑测试"),
   Cue("CoopBelieve","休息测试"),Cue("CoopWin","成功测试"),
   Cue("GetExp","点心测试"),Cue("LevelUp","跳跃测试"),Cue("EquipCostume","换装测试"),
   Cue("PlayerChooseBright","感谢测试"),Cue("NoticeMail","礼物测试"),
   Cue("UnknownType","额外场景<br>预览"), Cue("Sleep"," \n "),
   new {type="Sleep",texts=new {koKR=new[]{"한국어"}}},null
  };
  Write(path,Book(Id,rows));
  var cur=Read(root);
  Test(cur.Origin=="本地图鉴" && cur.Group=="普通" && cur.Count==17,"base group");
  Test(cur.Next("happy")=="测试甲" && cur.Next("happy")=="测试乙" && cur.Next("happy")=="测试丙" && cur.Next("happy")=="测试甲","rotate & colors");
  Test(cur.Next("drag")=="测试疑惑" && cur.Next("drag")=="下次疑惑" && cur.Next("question")=="测试疑惑","duplicates, independent actions");
  Test(cur.AllLines[16].Contains("额外场景 预览"),"ALL scenes");
  Test(cur.Next(null)==null && cur.Next("nothing")==null && cur.Next("sleep")==null,"no generic fallback");
  foreach(string action in Actions)
    if(action!="sleep")Test(cur.Next(action)!=null,"image action "+action);
  Test(cur.Next("select")=="组队测试" && cur.Next("eat")=="点心测试" && cur.Next("gift")=="礼物测试","priority");
  Test(Read(root,Variant).Next("happy")=="庆典问候","costume");
  Test(Read(root,Variant).Next("question")=="测试疑惑","same hero fallback for missing action");
  Test(Read(root,Variant).Count==2 && Read(root,Variant).Next("sleep")==null,"only selected group in preview");
  Test(Read(root,Variant).Next("outfit")=="庆典换装","outfit-specific action");
  var voiceBook=Read(root,Variant);
  var touch=voiceBook.NextLine("happy");
  var reaction=voiceBook.NextLine("question");
  Test(touch.Hero==Id && touch.GroupId==Variant && touch.Text=="庆典问候","costume cue identity");
  Test(reaction.Hero==Id && reaction.GroupId==Id && reaction.Text=="测试疑惑","fallback cue identity");
  Test(touch.AudioName("cn")=="" && reaction.AudioName("ja")=="" && touch.AudioName(null)=="","no audio inference");
  Test(cur.Next("idle")!=cur.Next("idle"),"idle variation");
  Test(Read(root,"unknown").Group=="普通" && Read(root,"empty_variant").Count==17,"base fallback");
  Test(Read(root,null,"901").Count==17,"optional extension");
  Test(Read(root,null,"../901.json").Count==0,"reject traversal");
  Test(LocalLines.Load(root,null,"other",FileName,null).Count==0,"wrong doc id");
  Write(plain,Book("wrong_guide",rows));
  Write(named,"{s");
  Test(Read(root).Count==17,"malformed & wrong id, continue");
  Write(plain,new {id=Id,lines=new {happy=new[]{"短句\n<b>测试</b>","[00bbccff]第二句[-]"},gift="送礼测试"}});
  var custom=Read(root);
  Test(custom.Group=="自定义" && custom.Origin=="自定义台词" && custom.Count==3,"numeric custom");
  Test(custom.Next("happy")=="短句 测试" && custom.Next("happy")=="第二句" && custom.Next("gift")=="送礼测试","newline + scalar");
  Test(custom.Next("eat")==null,"custom isolated");
  var lines=new Dictionary<string,string[]>();
  foreach(string action in Actions) lines[action]=new[]{action+" 测试"};
  Write(named,new {id=Id,lines=lines});
  custom=Read(root,null,null);
  foreach(string action in Actions)
    Test(custom.Next(action)==action+" 测试","custom "+action);
  string longText=new string('测',90);
  Write(named,new {id=Id,lines=new {happy=new[]{longText,"短句"},gift=new[]{longText}}});
  custom=Read(root);
  Test(custom.Next("happy")=="短句" && custom.Next("happy")=="短句","short first");
  Test(custom.Next("gift")==new string('测',45)+"…" && custom.AllLines[0].Contains(longText),"long preview and bubble");
  Test(custom.Entries[0].Text==longText && custom.Entries[0].Bubble.Length==46 && custom.Entries[0].AudioName("cn")=="","custom full text, silent");
  Write(named,new {id="other",lines=new {happy="隔离"}}); Write(plain,"[]");
  Write(alternative,Book(Id,new[]{Cue("TouchReactionGood1","外部图鉴测试")}));
  Test(Read(root,null,FileName,other).Next("happy")=="外部图鉴测试","external override");
  Test(Read(other).Next("happy")=="外部图鉴测试","gtwiki direct");
  Write(path,Book(Id,new object[]{
   new {type="TouchReactionGood1",label="轻触一",texts=new {zhCN=new[]{"测试一","测试二"}},audioName="9010031_myth",
        audio=new {zhCN=new[]{"voices_cn/901/9010031@-42","voices_cn/901/9010032@87"},
                   enUS=new[]{"voices_en/901/9010031_myth"},jaJP=new string[0]}},
   new {type="TouchReactionGood2",label="轻触二",texts=new {zhCN=new[]{"测试一","[c]测试一[/c]"}},
        audio=new {zhCN=new[]{"voices_cn/901/9010041@-255"}}},
   new {type="TouchReactionBad1",texts=new {zhCN=new[]{"","仅第二条"}},audioName="9010033",
        audio=new {zhCN=new[]{"9010033","9010034"}}},
   new {type="Sleep",texts=new {zhCN=new[]{"无效编号"}},audioName="../9010001",
        audio=new {zhCN=new[]{"9010001.exe"}}}
  }));
  var playback=Read(root);
  Test(playback.Entries.Count==6 && playback.Count==6,"retain gallery duplicates");
  var a=playback.NextLine("happy");
  var b=playback.NextLine("happy");
  Test(a.Label=="轻触一" && a.AudioName("cn")=="9010031" && a.AudioName("en")=="9010031_myth" && a.AudioName("ja")=="9010031_myth","language-specific references and audioName");
  Test(b.Text=="测试二" && b.AudioName("cn")=="9010032" && b.AudioName("ja")=="" && b.AudioName("en")=="","second take and missing locales");
  Test(playback.Entries[2].AudioName("cn")=="9010041" && playback.Entries[3].AudioName("cn")=="9010041","same text different event, styled duplicate");
  Test(playback.NextLine("happy")==a && playback.Next("happy")=="测试二","action pool shares cursor");
  Test(playback.NextLine("question").AudioName("cn")=="9010034","skip blank text while preserving index");
  Test(playback.NextLine("sleep").AudioName("cn")=="" && playback.NextLine("sleep").AudioName("ja")=="" && playback.NextLine("unknown")==null,"reject invalid audio ids");
  Write(path,new {id=Id,voiceLines=new[]{new {id="different",lines=rows}}});
  Test(Read(root).Count==0,"no other group as default");
  Write(named,new string('X',4194305));
  Test(Read(root).Count==0,"file size cap");
  File.Delete(named);
  // Leave a simple example ready for manual verification. All names and lines are synthetic.
  Write(named,new {id=Id,lines=new {happy=new[]{"测试第一句","测试第二句"},gift=new[]{"测试礼物"}}});
  foreach(var f in new[]{plain,path,alternative}) File.Delete(f);
  Console.WriteLine("LocalLines synthetic checks = "+checks+" OK");
 }
}
