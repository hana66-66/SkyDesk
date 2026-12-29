using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SkyDesk
{
    // The user's manifest is authoritative. The optional catalog supplies search aliases only.
    [Serializable]
    public sealed class Entry
    {
        [Serializable] sealed class Wrapper { public Entry[] items = null; }
        public const string BaseUrl = "https://crystal203.github.io/gtlibrary/";
        public string id, name, shortName, englishName, element, role, assetName;
        public int stars;
        public string Id { get { return id; } }
        public string Name { get { return name; } }
        public string Category { get { return stars==0 ? "其他" : stars+"★"; } }
        public string Url { get { return BaseUrl+"#view=spine&resource="+Uri.EscapeDataString(id)+
            "&name="+Uri.EscapeDataString(assetName)+"&folder=character"; } }
        [NonSerialized] public string Atlas, Aliases;
        [NonSerialized] public HeroWardrobe Wardrobe;
        internal Entry WithCostume(string code,string atlas)
        {
            var item=(Entry)MemberwiseClone();
            item.Atlas=atlas;item.assetName=code;
            return item;
        }
        public string SkeletonPath(string facing)
        {
            return Path.Combine(Path.GetDirectoryName(Atlas),assetName+"_"+facing+".bytes");
        }
        public static string SourceRoot()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            string[] paths = {
                Path.Combine(project,"..","桌上浮游城","角色素材"),
                Path.Combine(project,"角色素材"),
                Path.Combine(Application.streamingAssetsPath,"角色素材")
            };
            foreach (string path in paths)
                if (File.Exists(Path.Combine(path,"manifest.json"))) return Path.GetFullPath(path);
            throw new FileNotFoundException("找不到角色素材，请把含 manifest.json 的「角色素材」放到工程根目录，或旁边的「桌上浮游城」目录。");
        }

        public static List<Entry> Load()
        {
            string root=SourceRoot();
            var items=JsonUtility.FromJson<Wrapper>("{\"items\":"+File.ReadAllText(Path.Combine(root,"manifest.json"))+"}").items;
            var byAtlas=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            string costumeRoot=Path.Combine(root,"造型与时装")+Path.DirectorySeparatorChar;
            foreach (var item in Directory.EnumerateFiles(root,"*.atlas",SearchOption.AllDirectories))
                if(!item.StartsWith(costumeRoot,StringComparison.OrdinalIgnoreCase))
                    byAtlas[Path.GetFileNameWithoutExtension(item)] = item;
            var aliases = new Dictionary<string,string>();
            TextAsset table = Resources.Load<TextAsset>("catalog");
            if (table!=null)
                using (StringReader reader=new StringReader(table.text))
                {
                    string line;
                    while ((line=reader.ReadLine())!=null)
                    {
                        string[] cells=line.Split('\t');
                        if (cells.Length>=4) aliases[cells[0]]=cells[3];
                    }
                }
            var rows=new List<Entry>();
            foreach(var entry in items)
            {
                if(string.IsNullOrEmpty(entry.id) || string.IsNullOrEmpty(entry.assetName) ||
                    entry.assetName!=Path.GetFileName(entry.assetName) || string.IsNullOrEmpty(entry.name)) continue;
                string other;
                aliases.TryGetValue(entry.id,out other);
                entry.Aliases = string.Join(" ", entry.name, entry.shortName, entry.englishName, entry.id, entry.assetName,
                    entry.element, entry.role, other);
                byAtlas.TryGetValue(entry.assetName,out entry.Atlas);
                entry.Wardrobe=new HeroWardrobe(entry.id);
                rows.Add(entry);
            }
            if(rows.Count==0)throw new InvalidDataException("角色清单没有有效条目。");
            HeroWardrobe.Attach(root,rows);
            return rows;
        }
        public static List<Entry> Search(List<Entry> all,string filter,string query)
        {
            var list = new List<Entry>();
            string term=(query??"").Trim();
            foreach(var p in all)
                if ((filter=="全部" || filter==p.Category || (filter=="超装"&&p.Wardrobe.Super.Count>0)) && p.Aliases.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)
                    list.Add(p);
            return list;
        }
    }

    // Stage coordinates refer to the actor's foot center. Positive y is down.
    public sealed class Motion
    {
        public const float PlaybackRate=.7f;
        public const float Left=88, Right=504, Top=106, Floor=266;
        public float X { get; private set; }
        public float Y { get; private set; }
        public int Direction { get; private set; }
        public bool Dragging { get; private set; }
        public bool Airborne { get { return !Dragging && (Y<Floor || vy<0); } }
        public string Mood { get; private set; }
        public string State { get { return Dragging ? "drag" : Airborne ? "jump" : Mood; } }
        public string Facing { get; private set; }
        public string PoseFacing { get { return Dragging || Airborne ? "side" : Facing; } }
        float vy, grabX, grabY;
        float left=Left,right=Right;
        public void SetLimits(float minX,float maxX)
        {
            left=minX;right=maxX;
            X=Mathf.Clamp(X,left,right);
        }
        public Motion() { Reset(); }
        public void Reset()
        {
            left=Left;right=Right;
            X=235; Y=Floor; Direction=1; Dragging=false; vy=0f; Set("idle","front");
        }
        public void Set(string mood, string facing="side") { Mood=mood; Facing=facing; }
        public void Jump() { if (!Airborne && !Dragging)vy=-437f; }
        public void Grab(float x,float y)
        {
            grabX=x-X;grabY=y-Y;Dragging=true;vy=0;
        }
        public void Move(float x,float y)
        {
            if(!Dragging)return;
            X=Mathf.Clamp(x-grabX,left,right);
            Y=Mathf.Clamp(y-grabY,Top,Floor);
        }
        public void Release(){Dragging=false;}
        public void Tick(float dt)
        {
            if(Dragging||dt<=0)return;
            dt=Math.Min(dt,.05f);
            if(Airborne)
            {
                vy+=1080*dt;
                Y+=vy*dt;
                if(Y>=Floor){Y=Floor;vy=0;}
                return;
            }
            if(Facing!="side"||(Mood!="walk"&&Mood!="run"))return;
            X+=Direction*(Mood=="walk"?74:152)*dt*PlaybackRate;
            if(X<=left||X>=right){X=Mathf.Clamp(X,left,right);Direction*=-1;}
        }
    }
}
