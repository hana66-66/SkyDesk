using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using JsonMap = System.Collections.Generic.Dictionary<string, object>;

namespace SkyDesk {
 // Keep the cue identity attached to its text. Identical subtitles in different
 // scenes, outfits or characters may refer to entirely different recordings.
 internal sealed class VoiceLine {
  static readonly Regex ClipId = new Regex(@"\A[0-9][A-Za-z0-9_]{0,127}\z");
  public readonly string Hero, GroupId, Label, Text, Bubble;
  readonly string cn, ja, en;

  internal VoiceLine(string hero,string groupId,string label,string text,string bubble,
                     JsonMap audio,string defaultName,int index,bool sameAsFirst) {
    Hero=hero; GroupId=groupId; Label=label; Text=text; Bubble=bubble;
    cn=Clip(audio,"zhCN",defaultName,index,sameAsFirst);
    ja=Clip(audio,"jaJP",defaultName,index,sameAsFirst);
    en=Clip(audio,"enUS",defaultName,index,sameAsFirst);
  }

  static string Clip(JsonMap audio,string locale,string defaultName,int index,bool sameAsFirst) {
    object raw;
    var paths = audio!=null && audio.TryGetValue(locale,out raw) ? raw as object[] : null;
    // A single audio reference can accompany plain and styled copies of one
    // line. Do not assign it to a different translation at the same event.
    if (sameAsFirst && (paths==null || paths.Length<2)) index=0;
    string name;
    if (paths!=null && paths.Length>0) {
      if (index>=paths.Length) return "";
      string path=paths[index] as string;
      if (String.IsNullOrWhiteSpace(path)) return "";
      // Shared myth/outfit takes have a different, explicit per-locale ID.
      // Only extract that ID. Never use the wiki path as a local path or URL.
      name=path.Substring(path.LastIndexOf('/')+1);
      int at=name.IndexOf('@');
      if (at>=0) name=name.Substring(0,at);
    } else name=index==0?defaultName:"";
    return !String.IsNullOrEmpty(name) && ClipId.IsMatch(name)?name:"";
  }

  public string AudioName(string language) {
    switch(language) {
      case "cn":return cn;
      case "ja":return ja;
      case "en":return en;
      default:return "";
    }
  }
 }

 // A selection owns one character and one primary group. Never reuse the last
 // character's lines when a file, translation, or action is missing.
 internal sealed class LocalLines {
  const int MaxFileBytes = 4 * 1024 * 1024;
  const int BubbleLimit = 46;
  static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
  static readonly Regex Identifier = new Regex(@"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}\z");
  static readonly Regex Markup = new Regex(
    @"</?(?:color|size|b|i|u|s|alpha|font|sprite|link|mark|voffset|space|style)(?=[\s=>/])[^>]{0,128}>|<#[\da-f]{3,8}>|\[(?:-|\#?(?:[\da-f]{6}|[\da-f]{8})|/?(?:b|c|i|u|s|color)(?:=[^\]]{1,24})?)\]",
    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
  static readonly Regex Spaces = new Regex(@"(?:<br\s*/?>|\\r|\\n|[\s\p{Cc}\u200B\uFEFF])+", RegexOptions.IgnoreCase);
  static readonly Regex Suffix = new Regex(@"_?\d+\z");

  // Fields are the label, then candidate scenes in order of preference.
  // A plus joins equally suitable scenes. Numbered takes share a queue.
  // Unmapped scenes are still available for deliberate playback in the panel.
  static readonly Dictionary<string,string> Scenes = new Dictionary<string,string>(IgnoreCase) {
    {"select","出场 JoinParty CoopHi GetHero SummonSpeech TouchReactionGood"},
    {"happy","轻触 TouchReactionGood"},
    {"question","疑惑 TouchReactionBad"},
    {"walk","散步 JoinParty CoopBelieve"},
    {"run","奔跑 CoopHurryUp CoopRun"},
    {"sit","休息 Sit Rest CoopBelieve"},
    {"sleep","打盹 Sleep GoodNight"},
    {"dance","跳舞 Dance CoopWin Victory"},
    {"jump","跳跃 Jump LevelUp CoopWin"},
    {"salute","敬礼 Salute CoopHi"},
    {"eat","进食 Eat GetExp"},
    {"gift","礼物 ReceiveGift NoticeMail"},
    {"drag","拎起 Drag TouchReactionBad"},
    {"awake","醒来 Awake GoodMorning CoopHi"},
    {"thanks","致谢 CoopThanks CoopThankYou PlayerChooseBright"},
    {"idle","待机 Idle Standby PlayerChooseBright+CoopBelieve+TouchReactionGood"},
    {"outfit","换装 EquipCostume"}
  };

  public int Count { get { return AllLines.Count; } }
  public string Group { get; private set; }
  public string Origin { get; private set; }
  public List<string> AllLines { get; private set; }
  public List<VoiceLine> Entries { get; private set; }
  readonly Dictionary<string,List<VoiceLine>> choices = new Dictionary<string,List<VoiceLine>>(IgnoreCase);
  readonly Dictionary<string,List<VoiceLine>> byAction = new Dictionary<string,List<VoiceLine>>(IgnoreCase);
  readonly Dictionary<string,int> positions = new Dictionary<string,int>(IgnoreCase);
  readonly string heroId, groupId;
  LocalLines fallback;

  LocalLines(string hero="",string group="") {
    heroId=hero; groupId=group;
    Group = Origin = "";
    AllLines = new List<string>();
    Entries = new List<VoiceLine>();
  }

  // The NPC's local OGG set has no wiki document. These are translations
  // of the supplied English takes. Gallery-only lines have no action key.
  internal static LocalLines Princess(){
    var lines=new LocalLines("princess","princess"){Group="英配译文",Origin="本地英文原声 · 中文翻译"};
    Action<int,string,string,string> take=(id,action,label,text)=>{
      var row=new JsonMap{{"audioName",id.ToString(CultureInfo.InvariantCulture)}};
      lines.Add(action,label,text,row);
    };
    take(200045,"select","欢迎","欢迎回来！");
    take(200031,"happy","轻触","嘻嘻，哈哈！");
    take(200081,"happy","轻触","哈哈，好痒呀！");
    take(200032,"happy","轻触","先祖们，请见证吧！我会让大家都幸福的！");
    take(200033,"question","连续触碰","走开啦！");
    take(200090,"question","连续触碰","我现在没心情，别闹了。");
    take(200093,"drag","拎起","求求你，别丢下我！");
    take(200046,"salute","问候","我一直在等你呢！这次冒险怎么样？");
    take(200048,"dance","邀请","我们一起玩吧！");
    take(200049,"run","出发","我们一起去拯救大家吧！我相信我们能做到！");
    take(200073,"jump","鼓励","你做到了！我们又前进了一步！");
    take(200089,"eat","进食","唔……我吃不下了。");
    take(200079,"gift","礼物","嘿嘿，我用零花钱买的。一直以来，谢谢你啦！");
    take(200078,"gift","礼物","这是我为你捡来的。希望能帮上你的冒险！");
    take(200505,"gift","礼物","给你！我今天可特别努力哦！");
    take(200092,"thanks","致谢","嗯，我现在没事啦。谢谢你！");
    take(200080,"awake","回应","嗯？");
    take(200047,"idle","等你回来","你能不能……嗯，常来看看我呀？那样我会很开心的！");
    take(200050,"idle","关心","要我帮你按摩吗？我很拿手哦！");
    take(200051,"idle","担心","你这段时间去哪儿了？我好担心你呀！");
    take(200034,"","挑食","我讨厌青椒！");
    take(200035,"","邮件","有新邮件！会是姐姐寄来的吗？");
    take(200036,"","活动","有活动啦！我也想去！");
    take(200074,"","消息","有新消息！我们去看看吧！");
    take(200076,"","商店","卡马逊上新啦！我们去看看吧！");
    take(200077,"","新建筑","是新建筑！我能进去吗？");
    take(200087,"","辩解","窗户不是我打破的！");
    take(200088,"","呼唤","卡米？");
    take(200091,"","道歉","对不起……");
    take(200100,"","邮件","有新邮件啦！里面会是什么呢？我们打开看看吧！");
    take(200501,"","圣诞问候","（哼唱）哇，骑士！圣诞快乐！");
    take(200502,"","圣诞问候","（哼唱）哦，骑士！圣诞快乐！");
    take(200503,"","圣诞礼物","我今年没怎么哭，会有礼物等着我吗？");
    take(200504,"","圣诞礼物","圣诞快乐！这是小小圣诞老人送给你的礼物！");
    return lines;
  }

  static object Field(JsonMap obj,string key) {
    object value;
    return obj != null && obj.TryGetValue(key,out value) ? value : null;
  }
  static string Text(JsonMap obj,string key) { return Field(obj,key) as string ?? ""; }
  static string Clean(string text) {
    if (String.IsNullOrWhiteSpace(text)) return "";
    return Spaces.Replace(Markup.Replace(WebUtility.HtmlDecode(text),"")," ").Trim();
  }
  static string Shorten(string line,int limit) {
    if (line.Length <= limit) return line;
    var offsets = StringInfo.ParseCombiningCharacters(line);
    if (offsets.Length <= limit) return line;
    return line.Substring(0,offsets[limit-1]).TrimEnd() + "…";
  }

  static IEnumerable<string> Paths(string appRoot,string extraRoot,string hero,string file) {
    var seen = new HashSet<string>(IgnoreCase);
    foreach (string dir in new [] {appRoot,extraRoot}) {
      if (String.IsNullOrWhiteSpace(dir)) continue;
      foreach (string name in new [] {hero+".json",file}) {
        if (name == null) continue;
        string path = Path.Combine(dir,"台词",name);
        if (seen.Add(path)) yield return path;
      }
    }
    foreach (string dir in new [] {extraRoot,appRoot}) {
      if (String.IsNullOrWhiteSpace(dir)) continue;
      foreach (string baseDir in new [] {dir,Path.Combine(dir,"gtlibrary")}) {
        foreach (string name in new [] {file,hero+".json"}) {
          if (name == null) continue;
          string path = Path.Combine(baseDir,"gtwiki","data",name);
          if (seen.Add(path)) yield return path;
        }
      }
    }
  }

  static string LocalRoot(string dir) {
    if (String.IsNullOrWhiteSpace(dir)) return null;
    try {
      string root = Path.GetFullPath(dir);
      return root.StartsWith(@"\\",StringComparison.Ordinal) ? null : root;
    } catch (Exception) { return null; }
  }

  public static LocalLines Load(string appRoot,string extraRoot,string heroId,string fileName,string variant) {
    if (String.IsNullOrWhiteSpace(heroId) || !Identifier.IsMatch(heroId)) return new LocalLines();
    if (String.IsNullOrWhiteSpace(fileName) || !Identifier.IsMatch(fileName)) fileName = null;
    else if (!fileName.EndsWith(".json",StringComparison.OrdinalIgnoreCase)) fileName += ".json";
    if (String.IsNullOrWhiteSpace(variant) || IgnoreCase.Equals(heroId,variant)) variant = null;
    foreach (string path in Paths(LocalRoot(appRoot),LocalRoot(extraRoot),heroId,fileName)) {
      try {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length <= 0 || info.Length > MaxFileBytes ||
            (info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
        var js = new JavaScriptSerializer { MaxJsonLength=MaxFileBytes, RecursionLimit=48 };
        var doc = js.DeserializeObject(File.ReadAllText(path,Encoding.UTF8)) as JsonMap;
        if (!IgnoreCase.Equals(Text(doc,"id"),heroId)) continue;
        var custom = Field(doc,"lines") as JsonMap;
        if (custom != null) {
          var result = new LocalLines(heroId,heroId) { Origin="自定义台词", Group="自定义" };
          foreach (var entry in custom) {
            string scene;
            if (Scenes.TryGetValue(entry.Key,out scene))
              result.Add(entry.Key,scene.Split(' ')[0],entry.Value);
          }
          if (result.Count > 0) return result;
        }
        var groups = Field(doc,"voiceLines") as object[];
        if (groups == null) continue;
        var standard = FromGroup(groups,heroId,heroId,"普通");
        if (variant != null) {
          var special = FromGroup(groups,heroId,variant,variant);
          if (special != null) { special.fallback = standard; return special; }
        }
        if (standard != null) return standard;
      } catch (Exception) {
        // A broken, locked or half-written file must not interrupt selection.
        continue;
      }
    }
    return new LocalLines();
  }

  static LocalLines FromGroup(object[] groups,string hero,string wanted,string defaultLabel) {
    foreach (object item in groups) {
      var group = item as JsonMap;
      if (!IgnoreCase.Equals(Text(group,"id"),wanted)) continue;
      var rows = Field(group,"lines") as object[];
      if (rows == null) continue;
      string label = Clean(Text(group,"label"));
      var result = new LocalLines(hero,Text(group,"id")) { Origin="本地图鉴", Group=Shorten(label == "" ? defaultLabel : label,24) };
      foreach (object row in rows) {
        var line = row as JsonMap;
        string type = Text(line,"type").Trim();
        string scene = Clean(Text(line,"label"));
        if (scene == "") scene = type == "" ? "其他" : type;
        result.Add(Suffix.Replace(type,""),Shorten(scene,14),Field(Field(line,"texts") as JsonMap,"zhCN"),line);
      }
      if (result.Count > 0) return result;
    }
    return null;
  }

  void Add(string key,string scene,object value,JsonMap row=null) {
    var lines = value as object[];
    if (lines == null) lines = new object[] {value};
    string first="";
    for (int i=0;i<lines.Length;i++) {
      string text = Clean(lines[i] as string);
      if (i==0) first=text;
      if (text.Length == 0) continue;
      var entry=new VoiceLine(heroId,groupId,scene,text,Shorten(text,BubbleLimit),
                              Field(row,"audio") as JsonMap,Text(row,"audioName"),i,text==first);
      Entries.Add(entry);
      AllLines.Add(scene+"　"+text);
      if (key.Length == 0) continue;
      List<VoiceLine> pool;
      if (!choices.TryGetValue(key,out pool)) choices[key] = pool = new List<VoiceLine>();
      pool.Add(entry);
    }
  }

  List<VoiceLine> Resolve(string action,string scene) {
    string[] types = scene.Split(' ');
    // Custom actions never borrow other custom fields that happen to have
    // the same name as a wiki event.
    int end = Origin == "自定义台词" ? 1 : types.Length;
    for (int i=0; i<end; i++) {
      string key = i == 0 ? action : types[i];
      var pool = new List<VoiceLine>();
      var unique = new HashSet<string>();
      foreach(string type in key.Split('+')) {
        List<VoiceLine> takes;
        if (!choices.TryGetValue(type,out takes)) continue;
        foreach (var take in takes) if (unique.Add(take.Text)) pool.Add(take);
      }
      if (pool.Count == 0) continue;
      // Prefer unabridged takes in a small bubble. The gallery retains all.
      if (pool.Exists(t=>t.Text.Length<=BubbleLimit)) pool.RemoveAll(t=>t.Text.Length>BubbleLimit);
      return pool;
    }
    return null;
  }

  public VoiceLine NextLine(string action) {
    string scene;
    if (String.IsNullOrEmpty(action) || !Scenes.TryGetValue(action,out scene)) return null;
    List<VoiceLine> pool;
    if (!byAction.TryGetValue(action,out pool)) byAction[action] = pool = Resolve(action,scene);
    if (pool == null) return fallback == null ? null : fallback.NextLine(action);
    int index;
    positions.TryGetValue(action,out index);
    positions[action] = (index+1) % pool.Count;
    return pool[index];
  }

  public string Next(string action) {
    VoiceLine line=NextLine(action);
    return line==null ? null : line.Bubble;
  }
 }
}
