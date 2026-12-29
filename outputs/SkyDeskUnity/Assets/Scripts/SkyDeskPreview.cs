using System.Collections.Generic;
using UnityEngine;

namespace SkyDesk
{
    [DisallowMultipleComponent]
    public sealed class SkyDeskPreview : MonoBehaviour
    {
        const float CanvasWidth = 992, CanvasHeight = 706;
        const int RowsPerPage = 9;
        static readonly string[] Filters = { "全部", "2★", "3★", "其他", "超装" };
        static readonly Color Background = Color32(23, 30, 54);
        static readonly Color Panel = Color32(32, 43, 73);
        static readonly Color Stage = Color32(39, 54, 86);
        static readonly Color Selected = Color32(55, 76, 112);
        static readonly Color Ink = Color32(245, 246, 253);
        static readonly Color Muted = Color32(177, 197, 222);
        static readonly Color Gold = Color32(255, 209, 120);
        static readonly Color Mint = Color32(118, 227, 201);

        readonly Motion motion = new Motion();
        readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
        List<Entry> all, results;
        Entry selected;
        Font font;
        string query = "";
        int filter, page, held;
        GUIStyle input;
        SpinePortrait portrait;
        Outfit outfit;
        string outfitStatus="";
        int goodCursor,badCursor;
        float previousTap=-10;
        const float QuestionHoldSeconds=1.5f;
        bool lastNegative;
        public string LatestLine {get; private set;}
        AudioSource speaker;
        const string MutedKey="SkyDesk.VoiceMuted";
        public bool VoiceMuted {get;private set;}
        public VoiceFile LatestVoice {get;private set;}
        public TouchScript Dialogue {get {return outfit?.Dialogue??selected?.Wardrobe.BaseDialogue;}}
        string problem = "";
        float cycle,scale=1f,poke;
        Vector2 pressAt;
        bool lifted;
        static readonly string[] Actions={"idle","walk","run","seat","sleep","eat","dance","clap","jump"};
        static readonly string[] ActionLabels={"待机","散步","跑步","坐下","睡觉","进食","跳舞","鼓掌","跳跃"};

        static Color Color32(byte r, byte g, byte b) { return new UnityEngine.Color32(r, g, b, 255); }
        static Rect R(float x, float y, float w, float h) { return new Rect(x,y,w,h); }

        void Awake()
        {
            var camera2D = GetComponent<Camera>();
            if (camera2D == null) camera2D = gameObject.AddComponent<Camera>();
            camera2D.orthographic = true;
            camera2D.clearFlags = CameraClearFlags.SolidColor;
            camera2D.backgroundColor = Background;
            if(FindAnyObjectByType<AudioListener>()==null)gameObject.AddComponent<AudioListener>();
            speaker=gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake=false;
            speaker.spatialBlend=0;
            speaker.pitch=1;
            SetMuted(!Application.isBatchMode&&PlayerPrefs.GetInt(MutedKey,0)!=0);
            try
            {
                all=Entry.Load();
                Select(all.Find(e=>e.Id=="princess")??all[0]);
            }
            catch(System.Exception ex){problem=ex.Message;all=new List<Entry>();}
            Refresh();
            font = Font.CreateDynamicFontFromOSFont(new[] {
                "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "SimSun",
                "PingFang SC", "Noto Sans CJK SC", "Arial"
            }, 16);
        }

        void OnDisable(){StopVoice();}
        void OnDestroy() { portrait?.Dispose(); if (font != null) Destroy(font); }
        public void Select(Entry item)
        {
            portrait?.Dispose();portrait=null;selected=item;outfit=null;
            ClearSpeech();outfitStatus="";
            motion.Reset();cycle=0;poke=0;problem="";
            try{portrait=new SpinePortrait(item);UpdatePose(0);}
            catch(System.Exception ex){problem=ex.Message;}
        }
        public bool ChangeOutfit(Outfit choice)
        {
            if(choice==null){Select(selected);return portrait!=null&&problem.Length==0;}
            if(!selected.Wardrobe.Super.Contains(choice)&&!selected.Wardrobe.Regular.Contains(choice))return false;
            if(!choice.Refresh()){outfitStatus=choice.Name+" · 缺少本地素材，已保留当前造型";return false;}
            SpinePortrait candidate=null;
            try
            {
                candidate=new SpinePortrait(choice.Model);
                foreach(string facing in new[]{"side","back","front"})
                {
                    candidate.Render("idle",facing,0,facing=="front");
                    if(candidate.PixelCount<40)throw new System.IO.InvalidDataException("未渲染出"+facing+"待机姿势。");
                }
                portrait?.Dispose();portrait=candidate;candidate=null;
                outfit=choice;outfitStatus="";problem="";
                ClearSpeech();motion.Reset();cycle=0;poke=0;
                return true;
            }
            catch(System.Exception e)
            {
                outfitStatus=choice.Name+" · "+e.Message;
                return false;
            }
            finally{candidate?.Dispose();}
        }
        void ClearSpeech()
        {
            StopVoice();
            LatestLine="";previousTap=-10;goodCursor=badCursor=0;lastNegative=false;
        }
        void StopVoice()
        {
            LatestVoice=null;
            if(speaker==null||speaker.clip==null)return;
            var clip=speaker.clip;
            speaker.Stop();
            speaker.clip=null;
            Destroy(clip);
        }
        public void SetMuted(bool muted)
        {
            VoiceMuted=muted;
            speaker.mute=muted||Application.isBatchMode;
            if(muted)StopVoice();
            if(!Application.isBatchMode)PlayerPrefs.SetInt(MutedKey,muted?1:0);
        }
        public void Respond(bool rapid)
        {
            outfitStatus="";lastNegative=rapid;poke=.92f;
            if(rapid&&portrait!=null&&!motion.Dragging&&!motion.Airborne)
            {
                // A second rapid tap restarts the clip, even while the last pose is held.
                portrait.Render("question","front",0,restart:true);
                cycle=0;
                poke=portrait.ActionDuration+QuestionHoldSeconds*Motion.PlaybackRate;
            }
            StopVoice();
            var line=Dialogue?.ResponseAt(rapid,rapid?badCursor++:goodCursor++);
            LatestLine=line?.Text??"";
            previousTap=Time.unscaledTime;
            if(VoiceMuted||line==null)return;
            foreach(var voice in line.Voices)
            {
                var clip=voice.Decode(out _);
                if(clip==null)continue;
                LatestVoice=voice;
                speaker.clip=clip;
                if(!Application.isBatchMode)speaker.Play();
                break;
            }
        }
        void UpdatePose(float dt)
        {
            if(portrait==null)return;
            if (poke>0&&!motion.Dragging&&!motion.Airborne)portrait.Render(lastNegative?"question":"nod","front",dt);
            else portrait.Render(motion.State,motion.PoseFacing,dt);
        }
        void OnApplicationFocus(bool focus) { if (!focus)motion.Release(); }
        void Update()
        {
            var dt=Time.unscaledDeltaTime;
            if(poke>0)poke-=dt*Motion.PlaybackRate;else motion.Tick(dt);
            cycle+=dt;
            if(cycle>=1f/30f&&problem.Length==0)
            {
                try{UpdatePose(cycle*Motion.PlaybackRate);}catch(System.Exception ex){problem=ex.Message;}
                cycle=0;
            }
        }
        void Refresh() { results = Entry.Search(all, Filters[filter], query); page = 0; }

        GUIStyle Style(int size)
        {
            GUIStyle style;
            if (styles.TryGetValue(size, out style)) return style;
            style = new GUIStyle(GUI.skin.label);
            style.font = font;
            style.fontSize = size;
            style.clipping = TextClipping.Clip;
            style.wordWrap = false;
            style.richText = false;
            style.padding = new RectOffset(0, 0, 0, 0);
            styles.Add(size, style);
            return style;
        }
        static void Fill(Rect box, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var oldColor = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = oldColor;
        }
        void Text(Rect box, string text, int size, Color color, bool center = false)
        {
            var style = Style(size);
            style.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            style.normal.textColor = color;
            GUI.Label(box, text, style);
        }
        bool Button(Rect box, string text, bool strong = false)
        {
            var color = strong ? Gold : Selected;
            if (box.Contains(Event.current.mousePosition)) color = Color.Lerp(color, Color.white, 0.14f);
            Fill(box, color);
            Text(box, text, 15, strong ? Background : Ink, true);
            return GUI.Button(box, GUIContent.none, GUIStyle.none);
        }
        string Fit(string value, int size, float width)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var style = Style(size);
            if (style.CalcSize(new GUIContent(value)).x <= width) return value;
            int left = 0, right = value.Length;
            while (left + 1 < right)
            {
                int mid = (left + right) / 2;
                if (style.CalcSize(new GUIContent(value.Substring(0,mid) + "…")).x <= width) left = mid;
                else right = mid;
            }
            return value.Substring(0,left) + "…";
        }

        void OnGUI()
        {
            var previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / CanvasWidth, Screen.height / CanvasHeight);
            if (scale <= 0) return;
            var offset = new Vector3((Screen.width - CanvasWidth * scale) / 2,
                                     (Screen.height - CanvasHeight * scale) / 2, 0);
            GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(scale,scale,1));
            try
            {
                Fill(R(0,0,CanvasWidth,CanvasHeight), Background);
                Text(R(28,12,370,42), "桌上浮游城", 26, Ink);
                Text(R(179,15,350,42), "本地角色预览   /   SPINE  3.8", 14, Muted);
                if(Button(R(687,16,112,36),VoiceMuted?"语音已关":"语音已开",!VoiceMuted))SetMuted(!VoiceMuted);
                if (Button(R(812,16,152,36), "访问坎公资源库")) Application.OpenURL(Entry.BaseUrl);
                DrawCatalog();
                DrawPreview();
            }
            finally { GUI.matrix = previous; }
        }

        void DrawCatalog()
        {
            Fill(R(28,70,316,614), Panel);
            Text(R(46,85,124,24), "选择角色", 18, Ink);
            Text(R(219,85,110,24), results.Count + " 条结果", 14, Mint, true);
            if (input == null)
            {
                input = new GUIStyle(GUI.skin.textField);
                input.font = font;
                input.fontSize = 15;
                input.alignment = TextAnchor.MiddleLeft;
                input.padding = new RectOffset(9, 8, 1, 1);
                input.richText = false;
            }
            GUI.SetNextControlName("filter");
            string changed = GUI.TextField(R(46,121,219,34), query, 60, input);
            if (query != changed) { query = changed; Refresh(); }
            if (Button(R(271,121,55,34), "清空"))
            {
                query = "";
                GUI.FocusControl(null);
                Refresh();
            }
            for (int i = 0; i < Filters.Length; i++)
                if (Button(R(46+i*57,165,52,31), Filters[i], filter == i))
                {
                    filter = i;
                    Refresh();
                }
            int last = Mathf.Max(0,(results.Count - 1) / RowsPerPage);
            var ev = Event.current;
            if (ev.type == EventType.ScrollWheel && R(46,205,280,RowsPerPage*44).Contains(ev.mousePosition))
            {
                page = Mathf.Clamp(page + (ev.delta.y > 0 ? 1 : -1), 0, last);
                ev.Use();
            }
            if (results.Count == 0)
                Text(R(46,244,280,64), all.Count == 0 ? "未加载本地清单" : "换个关键词或分类试试", 16, Muted, true);
            for (int row = 0; row < RowsPerPage; row++)
            {
                int index = page * RowsPerPage + row;
                if (index >= results.Count) break;
                var entry = results[index];
                int top = 204 + row * 44;
                Rect box = R(46,top,280,42);
                Fill(box, entry == selected ? Selected : box.Contains(ev.mousePosition) ? Stage : Panel);
                if (entry == selected) Fill(R(46,top,3,42), Mint);
                bool premium=entry.Wardrobe.Super.Count>0;
                Text(R(57,top,210,42), Fit(entry.Name,15,premium?175:206),15,entry == selected ? Mint : Ink);
                if(premium)Text(R(233,top,34,42),"超装",13,Gold,true);
                Text(R(269,top,48,42),entry.Category,13,Muted,true);
                if (GUI.Button(box, GUIContent.none, GUIStyle.none))
                {
                    Select(entry);
                    string term=query.Trim();
                    if(term.Length>0)
                    {
                        var match=entry.Wardrobe.Super.Find(o=>o.Name==term||o.Code==term)??entry.Wardrobe.Regular.Find(o=>o.Name==term||o.Code==term);
                        if(match!=null)ChangeOutfit(match);
                    }
                }
            }
            if (Button(R(46,616,72,34),"上一页")) page = Mathf.Max(0,page-1);
            Text(R(119,616,134,34),(page+1)+"  /  "+(last+1),14,Muted,true);
            if (Button(R(254,616,72,34),"下一页")) page = Mathf.Min(last,page+1);
            Text(R(46,652,280,24),"支持角色名、别名和时装名",13,Muted,true);
        }

        void DrawOutfits()
        {
            if(selected==null)return;
            var styles=selected.Wardrobe;
            if(Button(R(376,145,62,32),"初始",outfit==null))ChangeOutfit(null);
            int x=445;
            foreach(var group in new[]{styles.Super,styles.Regular})
            {
                if(group.Count==0)continue;
                bool isSuper=group==styles.Super;
                bool active=outfit!=null&&outfit.IsSuper==isSuper;
                string title=(isSuper?"超级时装 ":"时装 ")+group.Count;
                int width=isSuper?108:80;
                if(Button(R(x,145,width,32),title,active))Cycle(group,1);
                x+=width+7;
            }
            if(outfit!=null)
            {
                var group=outfit.IsSuper?styles.Super:styles.Regular;
                int i=group.IndexOf(outfit);
                if(group.Count>1&&Button(R(x,145,32,32),"‹"))Cycle(group,-1);
                int left=x+(group.Count>1?36:0);
                int width=947-left-(group.Count>1?37:0);
                string label=outfit.Name+(group.Count>1?"   "+(i+1)+"/"+group.Count:"");
                Text(R(left,145,width,32),Fit(label,15,width-4),15,Gold,true);
                if(group.Count>1&&Button(R(915,145,32,32),"›"))Cycle(group,1);
            }
            else Text(R(x+8,145,938-x,32),styles.Super.Count+styles.Regular.Count>0?"点选时装，使用左右箭头切换":"初始造型",14,Muted);
        }
        void Cycle(List<Outfit> group,int step)
        {
            int index=group.IndexOf(outfit);
            for(int i=0;i<group.Count;i++)
            {
                index=(index+group.Count+step)%group.Count;
                if(ChangeOutfit(group[index]))break;
            }
        }
        void DrawSpeech()
        {
            Fill(R(375,584,574,87),Stage);
            string text=LatestLine;
            if(outfitStatus.Length>0)text=outfitStatus;
            bool spoken=Dialogue!=null&&Dialogue.Count>0;
            if(string.IsNullOrEmpty(text))
                text=spoken?"轻点角色查看触碰台词，快速连点可查看另一组回应。":"暂无本地触碰台词，轻点角色查看动作回应。";
            string label=outfitStatus.Length>0?"提示":spoken?(outfit!=null&&Dialogue.Id!=selected.id?"专属台词":"触碰台词"):"动作回应";
            if(outfitStatus.Length==0&&selected?.id=="princess")label="NPC 译文";
            bool hasLine=outfitStatus.Length==0&&!string.IsNullOrEmpty(LatestLine);
            Text(R(384,587,77,hasLine?48:78),label,14,Gold,true);
            if(hasLine)
            {
                string lang=VoiceMuted?"静音":LatestVoice==null?"仅字幕":
                    LatestVoice.Language=="cn"?"中文":LatestVoice.Language=="ja"?"日语":"英语";
                Text(R(384,630,77,28),lang,13,LatestVoice!=null?Mint:Muted,true);
            }
            Fill(R(463,598,2,59),Selected);
            var style=Style(16);
            var content=new GUIContent(text);
            style.wordWrap=true;
            if(style.CalcHeight(content,461)>82){style.wordWrap=false;style=Style(14);style.wordWrap=true;}
            style.alignment=TextAnchor.MiddleLeft;style.normal.textColor=Ink;
            GUI.Label(R(478,586,461,83),content,style);
            style.wordWrap=false;
        }

        void DrawPreview()
        {
            Fill(R(360,70,604,614),Panel);
            Text(R(380,81,394,35),Fit(selected==null?"载入角色":selected.Name,22,392),22,Ink);
            var current=outfit?.Model??selected;
            Text(R(381,118,560,21),current==null?"":current.Category+"    /    "+current.element+" · "+current.role+"    /    "+current.assetName,13,Muted);
            if(current!=null&&Button(R(809,81,135,34),"原库预览  ↗")) Application.OpenURL(current.Url);
            DrawOutfits();
            GUI.BeginGroup(R(366,188,592,294));
            try
            {
                Fill(R(0,0,592,294),Stage);
                float fit=portrait?.Fit(scale)??scale;
                float floor=portrait?.PlatformY(fit)??Motion.Floor;
                Fill(R(0,floor,592,294-floor),Selected);
                Fill(R(0,floor,592,2),Mint);
                if(portrait==null||problem.Length>0)
                {
                    Text(R(14,105,565,32),Fit(problem,15,560),15,Gold,true);
                    Text(R(14,143,565,32),"检查角色素材目录和 manifest.json 后重新运行。",14,Ink,true);
                    return;
                }
                Text(R(15,8,300,25),portrait.ActionName,14,Mint);
                Text(R(15,34,325,20),"皮肤   "+portrait.SkinName,12,Muted);
                if(Button(R(475,12,31,27),"−"))scale=Mathf.Max(.5f,scale-.25f);
                Text(R(506,12,41,27),(fit*4).ToString("0.#")+"×",14,Ink,true);
                if(Button(R(547,12,31,27),"+"))scale=Mathf.Min(1.25f,scale+.25f);
                bool mirror=motion.Direction<0&&portrait.CurrentFacing=="side";
                portrait.Limits(fit,mirror,out float left,out float right);
                motion.SetLimits(left,right);
                Rect rect=portrait.HitArea(motion,fit);
                var ev=Event.current;
                int id=GUIUtility.GetControlID(FocusType.Passive);
                if(held==id&&!motion.Dragging&&lifted){if(GUIUtility.hotControl==id)GUIUtility.hotControl=0;held=0;}
                if(ev.type==EventType.MouseDown&&ev.button==0&&rect.Contains(ev.mousePosition))
                {
                    held=GUIUtility.hotControl=id;PointerStart(ev.mousePosition);ev.Use();
                }
                else if(held==id&&GUIUtility.hotControl==id)
                {
                    if(ev.type==EventType.MouseDrag)
                    {
                        if(!lifted&&(ev.mousePosition-pressAt).sqrMagnitude>9)
                        {
                            lifted=true;motion.Grab(pressAt.x,pressAt.y);
                        }
                        if(lifted)motion.Move(ev.mousePosition.x,ev.mousePosition.y);
                        ev.Use();
                    }
                    if(ev.rawType==EventType.MouseUp||ev.type==EventType.Ignore)
                    {
                        if(!lifted&&ev.rawType==EventType.MouseUp)Respond(Time.unscaledTime-previousTap<=.65f);
                        motion.Release();held=GUIUtility.hotControl=0;ev.Use();
                    }
                }
                Fill(R(motion.X-33*fit,floor-4,66*fit,4),new Color(.09f,.125f,.2f,.5f));
                if(Event.current.type==EventType.Repaint)
                {
                    var target=portrait.Placement(motion,fit);
                    GUI.DrawTextureWithTexCoords(target,portrait.Surface,mirror?R(1,0,-1,1):R(0,0,1,1),true);
                }
            }
            finally{GUI.EndGroup();}
            for(int i=0;i<Actions.Length;i++)
            {
                if(Button(R(375+64*i,495,60,34),ActionLabels[i],motion.State==Actions[i]))
                {
                    poke=0;
                    if(i==8)motion.Jump();
                    else motion.Set(Actions[i],i==0||i==7?"front":"side");
                }
            }
            string[] names={"正面","侧身","背面"};
            string[] directions={"front","side","back"};
            for(int i=0;i<3;i++)if(Button(R(375+i*74,540,69,31),names[i],motion.Facing==directions[i]))
            {
                poke=0;motion.Set("idle",directions[i]);
            }
            if(Button(R(603,540,84,31),"回到起点")){motion.Reset();poke=0;}
            Text(R(696,540,266,33),"轻点回应  ·  按住拖动  ·  松手下落",13,Muted,true);
            DrawSpeech();
        }
        void PointerStart(Vector2 at){pressAt=at;lifted=false;poke=0;}
    }
}
