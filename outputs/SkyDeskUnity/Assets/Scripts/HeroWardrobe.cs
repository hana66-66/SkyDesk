using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SkyDesk
{
    public sealed class TouchLine
    {
        public readonly string Text;
        public readonly IReadOnlyList<VoiceFile> Voices;
        internal TouchLine(string text,IReadOnlyList<VoiceFile> voices){Text=text;Voices=voices;}
    }

    public sealed class TouchScript
    {
        public readonly string Id;
        public readonly List<TouchLine> Good=new List<TouchLine>(), Bad=new List<TouchLine>();
        public int Count { get {return Good.Count+Bad.Count;} }
        internal TouchScript(string id){Id=id;}
        static readonly Regex Markup=new Regex(@"\[(?:/?c|\-|[A-Fa-f0-9]{6,8})\]");
        internal void Add(bool negative,string text,IReadOnlyList<VoiceFile> voices)
        {
            if(string.IsNullOrWhiteSpace(text))return;
            var clean=Markup.Replace(text,"").Trim().Replace("\r\n","\n");
            var target=negative?Bad:Good;
            if(clean.Length==0)return;
            // Some Chinese dialogue is present twice with different spacing and colour tags.
            foreach(var other in target)
                if(other.Text.Replace(" ","")==clean.Replace(" ",""))return;
            target.Add(new TouchLine(clean,voices));
        }
        public TouchLine ResponseAt(bool negative,int index)
        {
            var bank=negative?Bad:Good;
            if(bank.Count==0)bank=negative?Good:Bad;
            return bank.Count==0?null:bank[index%bank.Count];
        }
        public string At(bool negative,int index){return ResponseAt(negative,index)?.Text??"";}
    }

    public sealed class Outfit
    {
        public readonly string Code, Name;
        public readonly bool IsSuper;
        public readonly TouchScript Dialogue;
        public readonly Entry Model;
        public bool Available {get; private set;}
        internal Outfit(string code,string name,bool super,TouchScript dialogue,Entry model)
        {
            Code=code;Name=name;IsSuper=super;Dialogue=dialogue;Model=model;
            Refresh();
        }
        static bool Nonempty(string path)
        {
            if(string.IsNullOrEmpty(path))return false;
            var file=new FileInfo(path);
            return file.Exists&&file.Length>0;
        }
        public bool Refresh()
        {
            Available=false;
            if(Model==null)return false;
            try
            {
                if(!Nonempty(Model.Atlas))return false;
                if(!Nonempty(Model.SkeletonPath("side")))return false;
                // Spine atlas pages begin after a blank line. Use the exact name on each page.
                bool start=true;int count=0;
                var folder=Path.GetDirectoryName(Model.Atlas);
                foreach(var raw in File.ReadLines(Model.Atlas))
                {
                    var line=raw.Trim();
                    if(line.Length==0){start=true;continue;}
                    if(!start)continue;
                    if(line!=Path.GetFileName(line)||!line.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||
                       !Nonempty(Path.Combine(folder,line)))return false;
                    start=false;count++;
                }
                Available=count>0;
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            return Available;
        }
    }

    public sealed class HeroWardrobe
    {
        public readonly List<Outfit> Super=new List<Outfit>(), Regular=new List<Outfit>();
        public TouchScript BaseDialogue {get; private set;}
        internal HeroWardrobe(string id){BaseDialogue=new TouchScript(id);}

        // Audio references identify recordings only. They are never requested from a server.
#pragma warning disable CS0649
        [Serializable] sealed class Index {public Item[] items;}
        [Serializable] sealed class Item {public string id,file;public Variant[] variants;}
        [Serializable] sealed class Variant {public string assetName,dir;public bool isBase;}
        [Serializable] sealed class Guide {public string id;public Costume[] costumes;public Group[] voiceLines;}
        [Serializable] sealed class Costume {public string code,name,type;public Asset asset;}
        [Serializable] sealed class Asset {public string key;}
        [Serializable] sealed class Group {public string id,label;public Line[] lines;}
        [Serializable] sealed class Line {public string type,audioName;public Localized texts,audio;}
        [Serializable] sealed class Localized {public string[] zhCN,jaJP,enUS;}
#pragma warning restore CS0649

        static Dictionary<string,TouchScript> ReadLines(Guide guide,VoiceCatalog voices)
        {
            var scripts=new Dictionary<string,TouchScript>();
            if(guide.voiceLines==null)return scripts;
            foreach(var group in guide.voiceLines)
            {
                if(string.IsNullOrEmpty(group?.id)||group.lines==null)continue;
                var script=new TouchScript(group.id);
                foreach(var line in group.lines)
                {
                    if(string.IsNullOrEmpty(line?.type)||line.texts?.zhCN==null)continue;
                    bool negative=line.type.StartsWith("TouchReactionBad",StringComparison.Ordinal);
                    if(!negative&&!line.type.StartsWith("TouchReactionGood",StringComparison.Ordinal))continue;
                    var recordings=voices.Find(guide.id,line.audioName,line.audio?.zhCN,line.audio?.jaJP,line.audio?.enUS);
                    foreach(var text in line.texts.zhCN)script.Add(negative,text,recordings);
                }
                if(script.Count>0)scripts[group.id]=script;
            }
            return scripts;
        }
        static Entry Resolve(Entry actor,Item lookup,Costume costume,string root)
        {
            if(lookup?.variants==null)return null;
            var key=costume.asset?.key;
            string name=key!=null&&key.StartsWith("character:",StringComparison.Ordinal)?key.Substring(10):costume.code;
            if(string.IsNullOrEmpty(name)||name!=Path.GetFileName(name))return null;
            var variant=Array.Find(lookup.variants,v=>!v.isBase&&v.assetName==name);
            if(variant?.dir==null||!variant.dir.StartsWith("角色素材/造型与时装/",StringComparison.Ordinal))return null;
            var directory=Path.GetFullPath(Path.Combine(root,variant.dir.Substring("角色素材/".Length)));
            if(!directory.StartsWith(Path.Combine(root,"造型与时装")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return null;
            return actor.WithCostume(name,Path.Combine(directory,name+".atlas"));
        }
        static void LoadHero(string root,Entry actor,Item lookup,Guide guide,VoiceCatalog voices)
        {
            var wardrobe=actor.Wardrobe;
            var scripts=ReadLines(guide,voices);
            if(scripts.TryGetValue(actor.id,out var common))wardrobe.BaseDialogue=common;
            if(guide.costumes==null)return;
            foreach(var c in guide.costumes)
            {
                if(string.IsNullOrEmpty(c?.code)||string.IsNullOrEmpty(c.name))continue;
                bool special=c.type=="超级时装";
                if(!special&&c.type!="时装")continue;
                string voiceId=c.code;
                // 596.json spells the costume and its Chinese dialogue group differently.
                if(actor.id=="sunyeo"&&c.code=="sunyeo_fire_power"&&!scripts.ContainsKey(voiceId))voiceId="sunyeo_firepower";
                if(!scripts.TryGetValue(voiceId,out var speech))speech=wardrobe.BaseDialogue;
                var option=new Outfit(c.code,c.name,special,speech,Resolve(actor,lookup,c,root));
                (special?wardrobe.Super:wardrobe.Regular).Add(option);
                actor.Aliases+=" "+c.name+" "+c.code;
            }
        }
        internal static void Attach(string root,List<Entry> actors)
        {
            var voices=VoiceCatalog.Load(Path.GetFullPath(Path.Combine(root,"..","角色语音")));
            // The NPC has English recordings and translated subtitles outside the hero guide.
            var npc=actors.Find(hero=>hero.id=="princess")?.Wardrobe.BaseDialogue;
            if(npc!=null)
            {
                void Add(bool rapid,string number,string translation)
                {
                    npc.Add(rapid,translation,voices.Find(npc.Id,number,null,null,null));
                }
                Add(false,"200031","嘻嘻，哈哈！");
                Add(false,"200081","哈哈，好痒呀！");
                Add(false,"200032","先祖们，请见证吧！我会让大家都幸福的！");
                Add(true,"200033","走开啦！");
                Add(true,"200090","我现在没心情，别闹了。");
            }
            string folder=Path.GetFullPath(Path.Combine(root,"..","gtwiki","data"));
            if(!Directory.Exists(folder))return;
            string indexPath=Path.Combine(root,"造型与时装","skins-manifest.json");
            var lookups=new Dictionary<string,Item>();
            if(File.Exists(indexPath))
            {
                try
                {
                    var index=JsonUtility.FromJson<Index>("{\"items\":"+File.ReadAllText(indexPath)+"}");
                    if(index?.items!=null)
                        foreach(var row in index.items)
                            if(!string.IsNullOrEmpty(row?.id))lookups[row.id]=row;
                }
                catch(Exception e){Debug.LogWarning("时装索引暂不可用，保留基础角色。"+e.Message);}
            }
            var map=new Dictionary<string,Entry>();
            foreach(var actor in actors)if(actor.id!="princess")map[actor.id]=actor;
            foreach(string path in Directory.EnumerateFiles(folder,"*.json"))
            {
                if(!int.TryParse(Path.GetFileNameWithoutExtension(path),out _))continue;
                try
                {
                    var guide=JsonUtility.FromJson<Guide>(File.ReadAllText(path));
                    if(string.IsNullOrEmpty(guide?.id)||!map.TryGetValue(guide.id,out var actor))continue;
                    lookups.TryGetValue(actor.id,out var item);
                    if(item!=null&&item.file!=Path.GetFileName(path))continue;
                    LoadHero(root,actor,item,guide,voices);
                }
                catch(Exception e){Debug.LogWarning("无法读取本地图鉴 "+Path.GetFileName(path)+" "+e.Message);}
            }
        }
    }
}
