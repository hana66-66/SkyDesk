// Editor-only smoke test. Uses the project's current selection in a fresh scene.
// -batchmode -executeMethod SkyDesk.EditorTools.PlayTest.Run   (no -quit)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SkyDesk.EditorTools
{
    [InitializeOnLoad]
    public static class PlayTest
    {
        const string Prefix = "SkyDesk.BatchTest.";
        const string Phase = Prefix + "Phase", Deadline = Prefix + "Deadline";
        const string Error = Prefix + "Error", Result = Prefix + "Result";
        static long Now { get { return DateTime.UtcNow.Ticks; } }
        static bool armed;
        static int draws, updates;
        static EditorWindow gameView;
        static string detail = "waiting for play mode";

        static PlayTest()
        {
            // SessionState survives both EnterPlayMode and ExitPlayMode domain reloads.
            if (Application.isBatchMode && SessionState.GetInt(Phase, 0) != 0) Watch();
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use -batchmode for PlayTest.");
            SessionState.SetString(Error, "");
            SessionState.SetString(Result, "");
            SessionState.SetInt(Phase, 1);
            SetDeadline(100);
            Watch();
            try
            {
                OpenPreview.Verify();
                VerifyMotionSpeed();
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("Editor must start in edit mode.");
                Debug.Log("[SkyDeskTest] Entering play mode");
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error) { Fail(error.ToString()); }
        }

        static void VerifyMotionSpeed()
        {
            foreach(var state in new[]{"walk","run"})
            {
                var actor=new Motion();
                actor.Set(state);
                float start=actor.X;
                for(int frame=0;frame<60;frame++)actor.Tick(1f/60f);
                float distance=actor.X-start;
                if(Mathf.Abs(distance-(state=="walk"?51.8f:106.4f))>.01f)
                    throw new InvalidDataException("Unexpected one-second distance for "+state+": "+distance);
            }
            Debug.Log("[SkyDeskTest] 0.7x speed: walk 51.8, run 106.4 units per second.");
        }

        static void SetDeadline(int seconds)
        {
            SessionState.SetString(Deadline, (Now + TimeSpan.TicksPerSecond * seconds).ToString());
        }

        static void Watch()
        {
            if (armed) return;
            armed = true;
            Application.logMessageReceived += Log;
            EditorApplication.update += Step;
        }

        static void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Assert || type == LogType.Error)
                Fail(type + " " + message + "\n" + stack);
        }

        static void Fail(string message)
        {
            if (SessionState.GetString(Error, "").Length == 0)
                SessionState.SetString(Error, message);
        }

        static T Field<T>(SkyDeskPreview preview, string field)
        {
            var info = typeof(SkyDeskPreview).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            if (info == null) throw new MissingFieldException(field);
            return (T)info.GetValue(preview);
        }

        static void Step()
        {
            try
            {
                int phase = SessionState.GetInt(Phase, 0);
                if (phase == 0) return;
                long deadline;
                if (!long.TryParse(SessionState.GetString(Deadline, ""), out deadline) || Now >= deadline)
                {
                    Fail("Timeout, phase " + phase + ", " + detail);
                    Finish();
                    return;
                }
                if (phase == 2)
                {
                    if (!EditorApplication.isPlayingOrWillChangePlaymode) Finish();
                    return;
                }
                if (SessionState.GetString(Error, "").Length != 0) { Stop(); return; }
                if (!EditorApplication.isPlaying || !Application.isPlaying || EditorApplication.isCompiling) return;
                var preview = Object.FindAnyObjectByType<SkyDeskPreview>();
                if (preview == null || !preview.isActiveAndEnabled) { detail = "waiting for SkyDeskPreview"; return; }
                var entries = Field<List<Entry>>(preview,"all");
                var active = Field<Entry>(preview,"selected");
                if (entries == null || active == null) { detail = "waiting for Awake"; return; }
                if (entries.Count == 0 || active.Id != "princess" || preview.GetComponent<Camera>() == null ||
                    !preview.GetComponent<Camera>().orthographic || Field<List<Entry>>(preview,"results").Count != entries.Count)
                    throw new InvalidOperationException("Catalog, selection or camera initialization failed.");
                if (updates++ == 0)
                {
                    Debug.Log("[SkyDeskTest] Runtime entries=" + entries.Count + ", selected=" + active.Id +
                              ", screen=" + Screen.width + "x" + Screen.height);
                    SetDeadline(35);
                }
                // The preview populates both fields exclusively within OnGUI.
                var styles = Field<IDictionary>(preview,"styles");
                var input = Field<GUIStyle>(preview,"input");
                if (input == null || styles.Count < 4)
                {
                    detail = "Awake OK; waiting for OnGUI, style count=" + styles.Count;
                    if (updates == 8)
                    {
                        Type type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
                        if (type != null) gameView = EditorWindow.GetWindow(type, false, "Game", false);
                    }
                    if (gameView != null) gameView.Repaint();
                    EditorApplication.QueuePlayerLoopUpdate();
                    return;
                }
                if (++draws < 12 || Time.frameCount < 6 || Time.realtimeSinceStartup < 0.3f)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    return;
                }
                var font = Field<Font>(preview,"font");
                if (font == null || !font.HasCharacter('公')) throw new Exception("Missing CJK font.");
                SetDeadline(145);
                VerifyOutput(preview,entries);
                string summary = "scene=" + SceneManager.GetActiveScene().name + ", entries=" + entries.Count +
                    ", selected=" + active.Id + ", GUI styles=" + styles.Count + ", frames=" + Time.frameCount;
                SessionState.SetString(Result, summary);
                Stop();
            }
            catch (Exception error)
            {
                Fail(error.ToString());
                Finish();
            }
        }

        static void VerifyOutput(SkyDeskPreview preview,List<Entry> entries)
        {
            VerifyVoices(preview,entries);
            var live=Field<SpinePortrait>(preview,"portrait");
            if(live==null||live.PixelCount<100||!string.IsNullOrEmpty(Field<string>(preview,"problem")))
                throw new InvalidDataException("The active actor did not draw.");
            string output=Environment.GetEnvironmentVariable("SKYDESK_TEST_DIR");
            if(string.IsNullOrEmpty(output))return;
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output,"live.png"),live.Surface.EncodeToPNG());
            // The game view exists in batch mode only on some Unity versions.
            int renderIndex = 0;
            foreach(var rt in Resources.FindObjectsOfTypeAll<RenderTexture>())
            {
                if(!rt.IsCreated()||rt.width!=Screen.width||rt.height!=Screen.height||rt.dimension!=UnityEngine.Rendering.TextureDimension.Tex2D)continue;
                var current=RenderTexture.active;
                var image=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
                try
                {
                    RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    if(SystemInfo.graphicsUVStartsAtTop)
                    {
                        var colors=image.GetPixels32();
                        for(int y=0;y<image.height/2;y++)for(int x=0;x<image.width;x++)
                        {
                            int a=y*image.width+x,b=(image.height-y-1)*image.width+x;var swap=colors[a];colors[a]=colors[b];colors[b]=swap;
                        }
                        image.SetPixels32(colors);
                    }
                    image.Apply();
                    File.WriteAllBytes(Path.Combine(output,"preview"+(renderIndex++)+".png"),image.EncodeToPNG());
                }
                finally{RenderTexture.active=current;Object.Destroy(image);}
            }
            int poses=0,animated=0;
            var report=new List<string>{"id\tname\tfacing\tpose\tactual\tskin\tpixels\tbounds"};
            string[] states={"idle","walk","run","eat","seat","sleep","dance","clap","jump","drag"};
            foreach(var entry in entries)
            {
                using(var portrait=new SpinePortrait(entry))
                {
                    foreach(var facing in new[]{"front","back","side"})
                    foreach(var state in facing=="side"?states:new[]{"idle"})
                    {
                        bool save=entry.id=="princess"||entry.id=="future_princess"||entry.id=="pet"||entry.id=="knight_captain"||entry.id=="panda_girl";
                        portrait.Render(state,facing,.135f,save);poses++;
                        if(portrait.PixelCount<120||string.IsNullOrEmpty(portrait.ActionName))
                            throw new InvalidDataException("Missing pixels: "+entry.Id+" "+state+" "+facing);
                        if((entry.id=="pet"&&portrait.SkinName!="default")||
                           (entry.id=="panda_girl"&&portrait.SkinName!="panda_girl_3")||
                           (entry.id=="princess"&&portrait.SkinName!="normal")||
                           portrait.SkinName=="transform"||portrait.SkinName=="metamorph")
                            throw new InvalidDataException("Wrong initial skin: "+entry.Id+" "+facing+" "+portrait.SkinName);
                        if(entry.id=="pet"&&state=="sleep"&&portrait.ActionName!="GuildEnter_bg/sleep_donut_loop_side")
                            throw new InvalidDataException("Missing White Beast sleep pose: "+portrait.ActionName);
                        report.Add(string.Join("\t",entry.Id,entry.Name,facing,state,portrait.ActionName,portrait.SkinName,portrait.PixelCount.ToString(),portrait.Bounds.ToString()));
                        if(save)File.WriteAllBytes(Path.Combine(output,entry.id+"_"+facing+"_"+state+".png"),portrait.Surface.EncodeToPNG());
                        if(state=="walk")
                        {
                            int before=portrait.PoseHash();
                            portrait.Render(state,facing,.231f,false);
                            if(portrait.PoseHash()==before)portrait.Render(state,facing,.127f,false);
                            if(portrait.PoseHash()!=before)animated++;
                            else Debug.LogWarning("Walk unchanged on probe "+entry.Id);
                        }
                    }
                }
            }
            File.WriteAllLines(Path.Combine(output,"poses.tsv"),report);
            if(animated!=entries.Count)throw new InvalidDataException("Missing walk animation for "+(entries.Count-animated)+" actors");
            Debug.Log("[SkyDeskTest] Pose output: "+poses+" nonempty poses, "+animated+" different walk poses across "+entries.Count+" actors.");
            VerifyWardrobe(preview,entries,output,states);
        }

        static bool CheckClip(VoiceFile voice)
        {
            var clip=voice.Decode(out bool verified);
            if(!verified)return false;
            if(clip==null||clip.samples==0||clip.frequency!=voice.Rate||clip.channels!=voice.Channels)
                throw new InvalidDataException("Decode failed "+voice.FilePath);
            var samples=new float[clip.samples*clip.channels];
            if(!clip.GetData(samples,0)||!Array.Exists(samples,x=>Math.Abs(x)>.001f))
                throw new InvalidDataException("Empty audio "+voice.FilePath);
            Object.Destroy(clip);
            return true;
        }

        static void VerifyVoices(SkyDeskPreview preview,List<Entry> entries)
        {
            if(!File.Exists(Path.Combine(Entry.SourceRoot(),"..","角色语音","voices-manifest.json")))return;
            var source=preview.GetComponent<AudioSource>();
            if(source==null||!source.mute||source.pitch!=1||preview.GetComponents<AudioSource>().Length!=1)
                throw new InvalidDataException("Audio source must be unique, muted in batch and at 1x pitch.");
            int clips=0,spoken=0,silent=0;
            var languages=new[]{"cn","ja","en"};
            void VerifyBank(string id,string prefix,string suffix="")
            {
                var matched=new List<string>();
                for(int i=0;i<4;i++)
                {
                    var line=preview.Dialogue.ResponseAt(i>=2,i%2);
                    string number=prefix+"00"+(31+i)+suffix;
                    if(line.Voices.Count!=3)throw new InvalidDataException("Missing language mapping "+number);
                    int best=languages.Length;
                    for(int lang=0;lang<3;lang++)
                    {
                        var voice=line.Voices[lang];
                        if(voice.Name!=number||voice.Language!=languages[lang]||
                            !voice.FilePath.Contains(id+"_"))throw new InvalidDataException("Wrong audio mapping "+number);
                        if(!CheckClip(voice))continue;
                        best=Math.Min(best,lang);
                        clips++;
                    }
                    preview.Respond(i>=2);
                    // A higher-priority recording may finish copying between the probe and the click.
                    var current=preview.LatestVoice;
                    int chosen=current==null?languages.Length:Array.IndexOf(languages,current.Language);
                    if(preview.LatestLine!=line.Text||source.isPlaying||chosen<0||chosen>best||
                        (current==null?source.clip!=null:line.Voices[chosen]!=current||source.clip?.name!=current.Language+"/"+number))
                        throw new InvalidDataException("Mismatched subtitle or audio "+number);
                    matched.Add(current?.Language??"-");
                    if(current==null)silent++;else spoken++;
                }
                Debug.Log("[SkyDeskTest] Voice "+id+suffix+" 31-34: "+string.Join(",",matched));
            }
            var cases=new Dictionary<string,string>{{"akayuki","101"},{"doll_girl","102"},{"succubus","105"},
                {"hana","437"},{"future_princess","362"}};
            foreach(var entry in cases)
            {
                string id=entry.Key;
                var hero=entries.Find(e=>e.id==id);
                preview.Select(hero);
                if(source.clip!=null||preview.LatestVoice!=null)throw new InvalidDataException("Stale audio on selection.");
                VerifyBank(id,entry.Value);
                preview.SetMuted(true);
                preview.Respond(false);
                if(source.clip!=null||preview.LatestVoice!=null||preview.LatestLine!=preview.Dialogue.At(false,0))
                    throw new InvalidDataException("Mute must stop audio and preserve subtitles.");
                preview.SetMuted(false);
                preview.Respond(false);
                var outfit=id=="future_princess"?hero.Wardrobe.Super.Find(o=>o.Code=="future_princess_maestra"):
                    hero.Wardrobe.Regular.Find(o=>o.Refresh());
                if(outfit!=null&&outfit.Available)
                {
                    if(!preview.ChangeOutfit(outfit)||source.clip!=null||preview.LatestVoice!=null)
                        throw new InvalidDataException("Stale audio on outfit switch.");
                    if(id=="future_princess")VerifyBank(id,entry.Value,"_maestra");
                }
            }
            preview.Select(entries.Find(e=>e.id=="princess"));
            var ids=new[]{"200031","200081","200032","200033","200090"};
            int npcClips=0;
            for(int i=0;i<ids.Length;i++)
            {
                var line=preview.Dialogue.ResponseAt(i>=3,i>=3?i-3:i);
                if(line.Voices.Count!=1||line.Voices[0].Language!="en"||line.Voices[0].Name!=ids[i]||
                    !line.Voices[0].FilePath.EndsWith(".ogg",StringComparison.Ordinal))
                    throw new InvalidDataException("Wrong NPC recording "+ids[i]);
                var ready=CheckClip(line.Voices[0]);
                preview.Respond(i>=3);
                if(preview.LatestLine!=line.Text||source.isPlaying||
                    (preview.LatestVoice==null?ready||source.clip!=null:
                        preview.LatestVoice!=line.Voices[0]||source.clip?.name!="en/"+ids[i]))
                    throw new InvalidDataException("Wrong NPC translation or audio "+ids[i]);
                if(preview.LatestVoice!=null)npcClips++;
            }
            preview.Select(entries.Find(e=>e.id=="princess"));
            Debug.Log("[SkyDeskTest] NPC princess: "+npcClips+"/5 English OGG responses with separate translations.");
            Debug.Log("[SkyDeskTest] Voice: "+clips+" local clips decoded silently, "+spoken+" matched lines, "+silent+" subtitle-only; mute and switch passed.");
        }

        static void AssertSpeech(SkyDeskPreview preview,TouchScript script)
        {
            if(preview.Dialogue!=script||preview.LatestLine!="")throw new InvalidDataException("Stale dialogue on switch: "+script.Id);
            foreach(bool negative in new[]{false,true})
            {
                preview.Respond(negative);
                if(preview.LatestLine!=script.At(negative,0)||preview.LatestLine.Contains("[/c]")||
                   string.IsNullOrEmpty(preview.LatestLine)!=(script.Count==0))
                    throw new InvalidDataException("Wrong response: "+script.Id);
            }
        }
        static void VerifyHeldQuestion(SkyDeskPreview preview,string accessory)
        {
            // AssertSpeech just triggered the rapid-tap reaction at time zero.
            var rig=Field<SpinePortrait>(preview,"portrait");
            if(rig.ActionName!="question_front"||
               Mathf.Abs((Field<float>(preview,"poke")-rig.ActionDuration)/Motion.PlaybackRate-1.5f)>.001f)
                throw new InvalidDataException("Incorrect question clip or hold duration.");
            int start=rig.PoseHash();
            rig.Render("question","front",rig.ActionDuration,false);
            var skeleton=(Spine.Skeleton)typeof(SpinePortrait).GetField("active",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(rig);
            var head=skeleton.FindBone("[base]head");
            var prop=skeleton.FindBone(accessory);
            float angle=head.WorldRotationX,x=prop.WorldX,y=prop.WorldY;
            int end=rig.PoseHash(),changes=0;
            if(start==end)throw new InvalidDataException("Question looped back to the start.");
            for(int frame=0;frame<30;frame++)
            {
                rig.Render("question","front",.05f*Motion.PlaybackRate,false);
                if(Mathf.Abs(angle-head.WorldRotationX)>.001f)throw new InvalidDataException("Head moved during question hold.");
                if((prop.WorldX!=x||prop.WorldY!=y)&&rig.PoseHash()!=end)changes++;
            }
            if(changes<25)throw new InvalidDataException("Frozen "+accessory);
            preview.Respond(true);
            if(start!=rig.PoseHash())throw new InvalidDataException("Repeated rapid tap did not restart the pose.");
            Debug.Log("[SkyDeskTest] Question: held 1.5s, "+accessory+" animated "+changes+"/30 samples, restart OK.");
        }
        static void VerifyWardrobe(SkyDeskPreview preview,List<Entry> entries,string output,string[] states)
        {
            if(!Directory.Exists(Path.Combine(Entry.SourceRoot(),"..","gtwiki","data")))return;
            preview.SetMuted(true);
            var catalog=new List<string>{"id\tcode\tname\tcategory\tstatus\tvoice\tpositive\tnegative\tposes\tskin"};
            var poses=new List<string>{"id\tcode\tface\tpose\tactual\tskin\tpixels\tbounds"};
            int speaking=0,special=0,total=0,unique=0,spokenSuper=0,loaded=0,ordinary=0,regularLoaded=0,scriptCount=0;
            int checkedSuper=0;
            foreach(var entry in entries)
            {
                var wardrobe=entry.Wardrobe;
                var dialogue=wardrobe.BaseDialogue;
                bool npc=entry.id=="princess";
                if(dialogue.Id!=entry.id||(npc?dialogue.Good.Count!=3||dialogue.Bad.Count!=2:dialogue.Count==0))
                    throw new InvalidDataException("Mismatched base dialogue "+entry.id);
                preview.Select(entry);
                AssertSpeech(preview,dialogue);
                if(entry.id=="hana")VerifyHeldQuestion(preview,"firefly");
                if(!npc){speaking++;scriptCount+=dialogue.Count;}
                if(wardrobe.Super.Count>0)unique++;
                catalog.Add(string.Join("\t",entry.id,entry.assetName,entry.Name,npc?"NPC 英文原声译文":"初始","ok",dialogue.Id,dialogue.Good.Count,dialogue.Bad.Count,12,""));
                foreach(var group in new[]{wardrobe.Super,wardrobe.Regular})
                foreach(var look in group)
                {
                    bool super=look.IsSuper;
                    if(super)special++;else ordinary++;
                    if(super&&look.Dialogue!=dialogue)spokenSuper++;
                    string voice=look.Code=="sunyeo_fire_power"?"sunyeo_firepower":look.Code;
                    if(look.Dialogue.Id!=voice&&look.Dialogue!=dialogue)
                        throw new InvalidDataException("Dialogue leaked: "+look.Code);
                    if(look.Code=="future_princess_maestra"&&look.Dialogue.Id!=voice||
                       look.Code=="future_princess_seal_pajamas"&&look.Dialogue!=dialogue)
                        throw new InvalidDataException("Wrong future princess dialogue "+look.Code);
                    int count=0;string skin="",status="ok";
                    if(!look.Refresh())
                    {
                        status="missing";
                        if(super)
                        {
                            var old=Field<SpinePortrait>(preview,"portrait");var oldScript=preview.Dialogue;
                            if(preview.ChangeOutfit(look)||preview.Dialogue!=oldScript||Field<SpinePortrait>(preview,"portrait")!=old)
                                throw new InvalidDataException("Missing outfit replaced valid outfit "+look.Code);
                        }
                    }
                    else
                    {
                        SpinePortrait rig=null;
                        try
                        {
                            if(super)
                            {
                                if(!preview.ChangeOutfit(look))throw new InvalidDataException(Field<string>(preview,"outfitStatus"));
                                AssertSpeech(preview,look.Dialogue);
                                if(look.Code=="hana_beachball")VerifyHeldQuestion(preview,"ball");
                                rig=Field<SpinePortrait>(preview,"portrait");
                            }
                            else rig=new SpinePortrait(look.Model);
                            foreach(string face in new[]{"front","back","side"})
                            foreach(string state in face=="side"?(super?states:new[]{"idle","walk"}):
                                face=="front"&&super?new[]{"idle","nod","question"}:new[]{"idle"})
                            {
                                bool png=super&&face=="front"&&state=="idle";
                                rig.Render(state,face,.135f,png);
                                if(rig.PixelCount<40||string.IsNullOrEmpty(rig.ActionName))throw new InvalidDataException("Empty "+face+" "+state+" "+look.Code);
                                if(rig.SkinName=="transform"||rig.SkinName=="metamorph")throw new InvalidDataException("Wrong costume skin "+look.Code);
                                if(png)File.WriteAllBytes(Path.Combine(output,"look_"+look.Code+".png"),rig.Surface.EncodeToPNG());
                                skin=rig.SkinName;count++;
                                poses.Add(string.Join("\t",entry.id,look.Code,face,state,rig.ActionName,skin,rig.PixelCount,rig.Bounds.ToString()));
                            }
                            if(super){loaded++;checkedSuper+=count;}else regularLoaded++;
                        }
                        catch(Exception ex){status="error "+ex.Message.Replace("\n"," ").Replace("\r"," ");}
                        finally{if(!super)rig?.Dispose();}
                    }
                    catalog.Add(string.Join("\t",entry.id,look.Code,look.Name,super?"超级时装":"时装",status,look.Dialogue.Id,look.Dialogue.Good.Count,look.Dialogue.Bad.Count,count,skin));
                    total++;
                }
            }
            File.WriteAllLines(Path.Combine(output,"wardrobe.tsv"),catalog);
            File.WriteAllLines(Path.Combine(output,"costume-poses.tsv"),poses);
            Debug.Log("[SkyDeskTest] Wardrobe: "+speaking+" heroes with "+scriptCount+" touch texts, "+unique+" with super costumes, "+
                      loaded+"/"+special+" super ("+checkedSuper+" poses), "+spokenSuper+" unique scripts, "+regularLoaded+"/"+ordinary+" regular, "+total+" listed.");
            if(speaking!=149||unique!=30||special!=31||spokenSuper!=12||Entry.Search(entries,"超装","").Count!=unique||
                Entry.Search(entries,"全部","指挥家未来公主").Count!=1||catalog.Exists(l=>l.Contains("\terror ")))
                throw new InvalidDataException("See wardrobe.tsv for missing dialogue or invalid costumes.");
            preview.Select(entries.Find(e=>e.id=="princess"));
            AssertSpeech(preview,preview.Dialogue);
        }

        static void Stop()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) { Finish(); return; }
            SessionState.SetInt(Phase, 2);
            SetDeadline(30);
            EditorApplication.ExitPlaymode();
        }

        static void Finish()
        {
            EditorApplication.update -= Step;
            Application.logMessageReceived -= Log;
            armed = false;
            var errors = SessionState.GetString(Error, "");
            var summary = SessionState.GetString(Result, "");
            SessionState.EraseInt(Phase);
            SessionState.EraseString(Deadline);
            SessionState.EraseString(Error);
            SessionState.EraseString(Result);
            bool ok = errors.Length == 0 && summary.Length > 0;
            if (ok) Debug.Log("[SkyDeskTest] PASS " + summary);
            else Debug.LogError("[SkyDeskTest] FAIL " + errors);
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
