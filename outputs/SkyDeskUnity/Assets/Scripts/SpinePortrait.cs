using System;
using System.Collections.Generic;
using System.IO;
using Spine;
using UnityEngine;

namespace SkyDesk
{
    // Real-time Spine motion, evaluated with the official 3.8 runtime.
    // A small, point-sampled RGBA surface avoids camera or render pipeline dependencies.
    public sealed class SpinePortrait : TextureLoader, IDisposable
    {
        const int Dim=768, Centre=384, Baseline=300;
        const float Ppu=4f;
        static readonly int[] Quad={0,1,2,2,3,0};
        readonly Dictionary<string,Skeleton> rigs=new Dictionary<string,Skeleton>();
        readonly Color32[] pixels=new Color32[Dim*Dim];
        readonly SkeletonClipping clip=new SkeletonClipping();
        float[] xy=new float[24];
        readonly Entry entry;
        readonly Atlas atlas;
        Skeleton active;
        string lastPose,lastFace,selectedSkin;
        float clock, foot, sleepTilt, centreX;
        readonly float upright;
        struct Reach
        {
            public float left,right,above,below;
            public void Include(float x,float y)
            {
                left=Math.Max(left,-x);right=Math.Max(right,x);
                above=Math.Max(above,y);below=Math.Max(below,-y);
            }
        }
        readonly Dictionary<string,Reach> paths=new Dictionary<string,Reach>();
        Reach path;
        string pathKey;
        bool measured;
        Spine.Animation body,emotion,sub;
        public Texture2D Surface {get; private set;}
        public string ActionName { get {return body!=null?body.Name:"";} }
        public float ActionDuration { get {return body?.Duration??0f;} }
        public string SkinName { get {return active!=null && active.Skin!=null?active.Skin.Name:"default";} }
        public string CurrentFacing {get {return lastFace;}}
        public int NumSkins {get{return active==null?0:active.Data.Skins.Count;}}
        public int PixelCount {get; private set;}
        public Rect Bounds {get; private set;}
        public int PoseHash()
        {
            int h=17;
            for(int i=0;i<pixels.Length;i++) {var c=pixels[i];if(c.a!=0)h=unchecked(h*31+i+(c.r<<16)+(c.g<<8)+c.b);}
            return h;
        }

        public SpinePortrait(Entry model)
        {
            entry=model;
            if(entry.Atlas==null)throw new FileNotFoundException("未找到图集 "+entry.assetName);
            using (var reader=File.OpenText(entry.Atlas))
                atlas=new Atlas(reader,Path.GetDirectoryName(entry.Atlas),this);
            // Derive a common standing contact from the same neutral pose and
            // central strip as the desktop. Exclude low, animated accessories.
            Bind("idle","side");
            ApplyPose(.1f);
            DrawSkeleton();
            int support=SupportRow(Centre-28,Centre+28,12,190);
            upright=entry.id=="hana"?minY:Math.Max(Baseline-4,Math.Max(minY,Math.Min(Baseline,support<0?Baseline:support)));
            lastPose=lastFace=null;
        }
        public void Dispose()
        {
            if(Surface!=null)UnityEngine.Object.Destroy(Surface);
            Surface=null;
            atlas.Dispose();
            rigs.Clear();
        }
        public void Load(AtlasPage page,string path)
        {
            string local=Path.Combine(Path.GetDirectoryName(entry.Atlas),Path.GetFileName(path));
            if(!local.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||!File.Exists(local))throw new FileNotFoundException("图集贴图缺失",local);
            var src=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                if(!ImageConversion.LoadImage(src,File.ReadAllBytes(local),false))throw new InvalidDataException("无法解码贴图");
                page.width=src.width;page.height=src.height;
                page.rendererObject=src.GetPixels32();
            }
            finally{UnityEngine.Object.Destroy(src);}
        }
        public void Unload(object texture){}
        Skeleton Rig(string facing)
        {
            if(rigs.TryGetValue(facing,out Skeleton sk))return sk;
            if(facing!="side"&&!File.Exists(entry.SkeletonPath(facing)))return Rig("side");
            SkeletonData data;
            using(var f=File.OpenRead(entry.SkeletonPath(facing))) data=new SkeletonBinary(atlas).ReadSkeletonData(f);
            sk=new Skeleton(data);
            if(selectedSkin==null)
            {
                var available=new List<string>();
                foreach(var variant in data.Skins)
                    if(variant.Name!="default"||data.Skins.Count==1||entry.id=="pet")available.Add(variant.Name);
                if(available.Count==0)available.Add("default");
                string best=entry.id=="princess"?"normal":entry.id=="pet"?"default":entry.id+"_"+entry.stars;
                selectedSkin=available.Contains(best)?best:
                    available.Contains(entry.assetName)?entry.assetName:
                    available.Contains(entry.id+entry.stars)?entry.id+entry.stars:available[available.Count-1];
            }
            Skin skin=data.FindSkin(selectedSkin) ?? data.Skins.Items[data.Skins.Count-1];
            sk.SetSkin(skin);
            sk.SetToSetupPose();
            rigs.Add(facing,sk);
            return sk;
        }
        static Spine.Animation Find(SkeletonData data,string facing,params string[] candidates)
        {
            foreach(var key in candidates){var a=data.FindAnimation(key+"_"+facing)??data.FindAnimation(key);if(a!=null)return a;}
            return null;
        }
        static bool HoldsPose(string pose) { return pose=="salute"||pose=="question"; }
        void Bind(string pose,string facing)
        {
            if(facing!="side"&&!File.Exists(entry.SkeletonPath(facing)))facing="side";
            active=Rig(facing);
            var d=active.Data;
            if(pose=="drag")body=Find(d,facing,"cliff","hold_loop","jump","embarrassed","idle");
            else if(pose=="sleep")body=Find(d,facing,"sleep","GuildEnter_bg/sleep_donut_loop","seat","idle");
            else if(pose=="seat")body=Find(d,facing,"seat","squat","meditation","idle");
            else if(pose=="clap")body=Find(d,facing,"clap","nod","dance","victory","idle");
            else if(pose=="question")body=Find(d,facing,"question","embarrassed","nod","idle");
            else if(pose=="eat")body=Find(d,facing,"eat","seat","idle");
            else if(pose=="dance")body=Find(d,facing,"dance","dance2","victory","idle");
            else if(pose=="salute")body=Find(d,facing,"salute","nod","clap","happy","victory","idle");
            else if(pose=="jump")body=Find(d,facing,"jump","victory","dance","idle");
            else if(pose=="run")body=Find(d,facing,"run","walk","idle");
            else body=Find(d,facing,pose,"idle");
            if(pose=="sleep")emotion=Find(d,facing,"[emo]sleep","[emo]sleep_deep","[emo]tired","[emo]idle");
            else if(pose=="drag")emotion=Find(d,facing,"[emo]suprise","[emo]surprise","[emo]scared","[emo]damaged","[emo]idle");
            else if(pose=="question")emotion=Find(d,facing,"[emo]suprise","[emo]surprise","[emo]embarrassed","[emo]idle");
            else if(pose=="clap"||pose=="dance"||pose=="eat"||pose=="nod"||pose=="jump"||pose=="salute")emotion=Find(d,facing,"[emo]smile","[emo]idle");
            else emotion=Find(d,facing,"[emo]idle");
            sub=Find(d,facing,"[sub]idle");
            // Clara's idle track also keys her body and the guardian's arm.
            // Filter the local layer only, retaining animated props and the original clip.
            if(HoldsPose(pose)&&entry.id=="saintess"&&body!=null&&sub!=null)
            {
                var tracks=sub.Timelines.FindAll(t=>{
                    var bone=t as IBoneTimeline;
                    return bone==null||(!body.HasTimeline(t.PropertyId)&&
                        !d.Bones.Items[bone.BoneIndex].Name.StartsWith("[base]",StringComparison.Ordinal));
                });
                if(tracks.Count!=sub.Timelines.Count)sub=new Spine.Animation(sub.Name,tracks,sub.Duration);
            }
            clock=0;lastPose=pose;lastFace=facing;sleepTilt=0;
            pathKey=pose+"/"+facing;
            measured=paths.TryGetValue(pathKey,out path);
        }
        // The Unity surface has twice the desktop resolution and grows upwards.
        // Count solid pixels across a strip to ignore stray hair tips and effects.
        int SupportRow(int left,int right,int required,int minAlpha=192)
        {
            for(int y=minY;y<=maxY;y++)
            {
                int count=0;
                for(int x=left;x<right;x++)
                    if(pixels[y*Dim+x].a>=minAlpha&&++count==required)return y;
            }
            return -1;
        }
        // Measured exceptions in Unity texture pixels (4 per Spine unit).
        // Correct the specific pose, never the whole character or other skins.
        int ContactOffset()
        {
            string key=entry.assetName;
            if(lastFace=="front")
            {
                if(key=="eugene_batrider")return -16;
                if(lastPose=="question")
                {
                    switch(key)
                    {
                        case "mecha_android_space":return 10;
                        case "mecha_android_strider":case "villain_redhood_death_angel":return 6;
                        case "mermaid_festival":return 4;
                        case "mermaid":case "mermaid_seahorse_doll":
                        case "mermaid_snowboard":case "mermaid_summer_beach":return 8;
                    }
                }
            }
            if(lastPose=="idle")
            {
                if((lastFace=="front"||lastFace=="back")&&
                   (key=="robot_tanker_mecha"||key=="robot_tanker_three_times"))return -6;
                if(lastFace=="front"&&(key=="robot_tanker"||key=="robot_tanker_raiden"||
                   key=="robot_tanker_night_voyager"||key=="robot_tanker_infinite"))return -6;
            }
            if(lastFace!="side")return 0;
            if(lastPose=="seat"||lastPose=="eat")
            {
                if(key=="cyborg_monk_darkness")return lastPose=="seat"?-18:-22;
                if(key=="cyborg_monk_swan")return lastPose=="seat"?-22:-30;
                if(key=="china_chef_mecha"&&lastPose=="eat")return -20;
            }
            if(lastPose=="walk"||lastPose=="run")
            {
                if(key=="invader_knight_mecha")return lastPose=="walk"?4:14;
                if(key=="mecha_android_overload"||key=="mecha_android_courier")return lastPose=="walk"?8:6;
                if(key=="china_chef_mecha"&&lastPose=="run")return 8;
                if(lastPose=="walk")
                {
                    if(key=="mecha_android")return 8;
                    if(key=="mecha_android_space")return 4;
                    if(key=="mecha_android_summer")return 6;
                }
            }
            if(lastPose!="sleep")return 0;
            // Long weapons, hair or particles may hang below the sleeping body.
            switch(entry.assetName)
            {
                case "librarian_3":return 32;
                case "necromancer_space_owner":return 28;
                case "shura":return 24;
                case "fire_bishop_dark_flame_dragon":return 32;
                case "fire_bishop_police":case "knife_succubus":
                case "swindler_2":case "hand_princess":return 8;
                case "fairy_plitvice":return 12;
                case "bakeneko_boots":case "librarian_fireworks":case "future_knight":
                case "adela_noble_saiyan":case "fire_harpy_mecha":return 14;
                default:return 0;
            }
        }
        void ApplyPose(float time)
        {
            active.SetToSetupPose();
            bool hold=HoldsPose(lastPose)&&body!=null;
            float poseTime=hold?Mathf.Min(time,body.Duration):time;
            body?.Apply(active,0,poseTime,!hold,null,1,MixBlend.Replace,MixDirection.In);
            emotion?.Apply(active,0,poseTime,true,null,1,MixBlend.Replace,MixDirection.In);
            sub?.Apply(active,0,time,true,null,1,MixBlend.Replace,MixDirection.In);
        }
        public void Render(string pose,string facing,float delta,bool upload=true,bool restart=false)
        {
            if(facing!="side"&&!rigs.ContainsKey(facing)&&!File.Exists(entry.SkeletonPath(facing)))facing="side";
            bool start=restart||lastPose!=pose||lastFace!=facing;
            if(start){Bind(pose,facing);centreX=Centre;}
            clock+=delta;
            ApplyPose(start?0:clock);
            DrawSkeleton();
            if(start&&(pose=="seat"||pose=="eat"||HoldsPose(pose)))
            {
                // Anchor the torso at time zero, independent of frame rate or swinging props.
                int support=SupportRow(Centre-20,Centre+20,10,180);
                int offset=pose=="seat"?2:pose=="eat"?4:0;
                int depth=pose=="eat"?4:12;
                foot=support<0?Baseline:Mathf.Clamp(support+offset,Baseline-depth,Baseline);
            }
            else if(start&&pose=="sleep"&&PixelCount>0)
            {
                // Measure once so breathing and moving accessories cannot shift the anchor.
                if(ActionName=="sleep_side")
                {
                    int head=SupportRow(Centre-64,Centre-16,10);
                    int legs=SupportRow(Centre+24,Centre+72,10);
                    if(head>=0&&legs>head+8)
                    {
                        sleepTilt=Mathf.Min(20,Mathf.Atan((legs-head-8)/88f)*Mathf.Rad2Deg);
                        DrawSkeleton();
                    }
                }
                int support=SupportRow(minX,maxX+1,72);
                foot=Math.Min(minY+16,support<0?maxY:support);
                centreX=Bounds.xMin+Bounds.width*.5f;
            }
            else if(start)foot=upright;
            if(start)foot+=ContactOffset();
            if(start&&clock!=0){ApplyPose(clock);DrawSkeleton();}
            if(upload)
            {
                if(Surface==null) Surface=new Texture2D(Dim,Dim,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                Surface.SetPixels32(pixels);Surface.Apply(false,false);
            }
        }
        void UpdateBones()
        {
            float rotation=active.RootBone.Rotation;
            active.RootBone.Rotation=rotation-sleepTilt;
            active.UpdateWorldTransform();
            active.RootBone.Rotation=rotation;
        }
        void DrawSkeleton(bool measure=false)
        {
            UpdateBones();
            if(!measure){
                Array.Clear(pixels,0,pixels.Length);
                PixelCount=0; minX=Dim;maxX=-1;minY=Dim;maxY=-1;
            }
            for(int i=0;i<active.DrawOrder.Count;i++)
            {
                var slot=active.DrawOrder.Items[i];
                if(slot.Attachment is ClippingAttachment mask&&slot.Bone.Active) {clip.ClipStart(slot,mask);continue;}
                if(slot.Bone.Active&&slot.A>0)DrawSlot(slot,measure);
                clip.ClipEnd(slot);
            }
            clip.ClipEnd();
            if(!measure)Bounds=PixelCount==0?Rect.zero:new Rect(minX,minY,maxX-minX+1,maxY-minY+1);
        }

        int minX,maxX,minY,maxY;
        void DrawSlot(Slot slot,bool measure)
        {
            float[] uv;int[] indices;int n; AtlasRegion texture;
            float a=slot.A,r=slot.R,g=slot.G,b=slot.B;
            if(slot.Attachment is RegionAttachment card)
            {
                card.ComputeWorldVertices(slot.Bone,xy,0);n=8;uv=card.UVs;indices=Quad;
                texture=(AtlasRegion)card.RendererObject;
                a*=card.A;r*=card.R;g*=card.G;b*=card.B;
            }
            else if(slot.Attachment is MeshAttachment mesh)
            {
                n=mesh.WorldVerticesLength;
                if(xy.Length<n)xy=new float[n];
                mesh.ComputeWorldVertices(slot,0,n,xy,0,2);
                uv=mesh.UVs;indices=mesh.Triangles;
                texture=(AtlasRegion)mesh.RendererObject;
                a*=mesh.A;r*=mesh.R;g*=mesh.G;b*=mesh.B;
            }
            else return;
            if(a<=0)return;
            // Atlas exports use a completely transparent one-pixel placeholder
            // for hidden attachments, sometimes stretched across the whole rig.
            if(texture.width==1&&texture.height==1)
            {
                var page=texture.page;
                int index=(page.height-1-texture.y)*page.width+texture.x;
                var source=(Color32[])page.rendererObject;
                if((uint)index<source.Length&&source[index].a==0)return;
            }
            var pos=xy;int length=indices.Length;
            if(clip.IsClipping)
            {
                clip.ClipTriangles(xy,n,indices,length,uv);
                pos=clip.ClippedVertices.Items;uv=clip.ClippedUVs.Items;length=clip.ClippedTriangles.Count;indices=clip.ClippedTriangles.Items;
                n=clip.ClippedVertices.Count;
            }
            if(measure)
            {
                for(int i=0;i<n;i+=2)path.Include(Centre+pos[i]*Ppu-centreX,Baseline+pos[i+1]*Ppu-foot);
                return;
            }
            bool additive=slot.Data.BlendMode==BlendMode.Additive;
            Color tint=new Color(r,g,b,a);
            for(int i=0;i<length;i+=3)
                Triangle(texture.page,pos,uv,indices[i]*2,indices[i+1]*2,indices[i+2]*2,tint,additive);
        }
        void Triangle(AtlasPage page,float[] pos,float[] uv,int i,int j,int k,Color tint,bool add)
        {
            float x=Centre+pos[i]*Ppu,y=Baseline+pos[i+1]*Ppu;
            float ax=(pos[j]-pos[i])*Ppu,ay=(pos[j+1]-pos[i+1])*Ppu;
            float bx=(pos[k]-pos[i])*Ppu,by=(pos[k+1]-pos[i+1])*Ppu;
            float det=ax*by-ay*bx;if(Mathf.Abs(det)<0.0001f)return;
            int l=Math.Max(0,(int)Math.Floor(x+Math.Min(0,Math.Min(ax,bx))));
            int u=Math.Min(Dim,(int)Math.Ceiling(x+Math.Max(0,Math.Max(ax,bx))));
            int bottom=Math.Max(0,(int)Math.Floor(y+Math.Min(0,Math.Min(ay,by))));
            int top=Math.Min(Dim,(int)Math.Ceiling(y+Math.Max(0,Math.Max(ay,by))));
            int w=page.width,h=page.height;
            float us=uv[i]*w,vs=uv[i+1]*h;
            float ux=uv[j]*w-us,uy=uv[j+1]*h-vs,vx=uv[k]*w-us,vy=uv[k+1]*h-vs;
            var tex=(Color32[])page.rendererObject;
            float inv=1f/det;
            for(int py=bottom;py<top;py++)
            {
                float ty=py+.50031f-y;
                for(int px=l;px<u;px++)
                {
                    float tx=px+.50013f-x;
                    float a=(tx*by-ty*bx)*inv, b=(ty*ax-tx*ay)*inv;
                    if(a<0||b<0||a+b>1)continue;
                    int sx=(int)(us+ux*a+vx*b),sy=(int)(vs+uy*a+vy*b);
                    if((uint)sx>=w||(uint)sy>=h)continue;
                    Color32 src=tex[(h-1-sy)*w+sx];
                    if(src.a==0)continue;
                    int dst=py*Dim+px;
                    var under=pixels[dst];float alpha=src.a*tint.a/255f;
                    float back=under.a/255f*(add?1f:1f-alpha);
                    float outAlpha=Math.Min(1,alpha+back);if(outAlpha<=.001f)continue;
                    float fg=alpha/outAlpha,bg=back/outAlpha;
                    pixels[dst]=new Color32(
                        (byte)Math.Min(255,src.r*tint.r*fg+under.r*bg+.5f),
                        (byte)Math.Min(255,src.g*tint.g*fg+under.g*bg+.5f),
                        (byte)Math.Min(255,src.b*tint.b*fg+under.b*bg+.5f),
                        (byte)(outAlpha*255+.5f));
                    if(under.a==0)PixelCount++;
                    minX=Math.Min(px,minX);minY=Math.Min(py,minY);
                    maxX=Math.Max(px,maxX);maxY=Math.Max(py,maxY);
                }
            }
        }
        // Measure the attachment paths once per pose, without drawing pixels or
        // uploading textures. A ball, familiar or cloak must not move the anchor.
        void MeasurePath()
        {
            if(measured||active==null)return;
            float duration=Math.Max(ActionDuration,Math.Max(emotion?.Duration??0,sub?.Duration??0));
            // The layers can loop at different rates. Include their relative
            // phases, even when the longest individual track lasts under 1 s.
            duration=Math.Max(duration,sub!=null?5:2);
            int steps=Math.Max(1,Math.Min(180,(int)Math.Ceiling(duration*30)));
            for(int i=0;i<=steps;i++)
            {
                ApplyPose(duration*i/steps);
                DrawSkeleton(true);
            }
            ApplyPose(clock);UpdateBones();
            path.left=Math.Min(centreX,path.left+6);
            path.right=Math.Min(Dim-centreX,path.right+6);
            path.above=Math.Min(Dim-foot,path.above+4);
            path.below=Math.Min(foot,path.below+4);
            paths[pathKey]=path;measured=true;
        }
        public float Fit(float scale)
        {
            MeasurePath();
            float height=Math.Min(222/Math.Max(1,path.above),284/Math.Max(1,path.above+path.below));
            float width=424/Math.Max(1,path.left+path.right);
            if(CurrentFacing=="side"&&(lastPose=="walk"||lastPose=="run"))
                width=Math.Min(width,242/Math.Max(1,Math.Max(path.left,path.right)));
            return Math.Min(scale,Math.Min(height,width));
        }
        public float PlatformY(float scale){return Math.Min(Motion.Floor,291-path.below*scale);}
        public void Limits(float scale,bool mirror,out float left,out float right)
        {
            float a=mirror?path.right:path.left,b=mirror?path.left:path.right;
            if(CurrentFacing=="side"&&(lastPose=="walk"||lastPose=="run"))a=b=Math.Max(a,b);
            left=Math.Max(Motion.Left,6+a*scale);
            right=Math.Min(Motion.Right,586-b*scale);
        }
        public Rect Placement(Motion m,float scale)
        {
            bool mirror=m.Direction<0&&CurrentFacing=="side";
            Limits(scale,mirror,out float left,out float right);
            float x=Mathf.Clamp(m.X,left,right);
            float y=Mathf.Max(5+path.above*scale,m.Y+PlatformY(scale)-Motion.Floor);
            float origin=mirror?Dim-centreX:centreX;
            return new Rect(Mathf.Round(x-origin*scale),Mathf.Round(y-(Dim-foot)*scale),Dim*scale,Dim*scale);
        }
        public Rect HitArea(Motion m,float scale)
        {
            var r=Placement(m,scale);
            var off=m.Direction<0&&CurrentFacing=="side"?Dim-Bounds.xMax:Bounds.xMin;
            return new Rect(r.x+off*scale-5,r.y+(Dim-Bounds.yMax)*scale-5,Bounds.width*scale+10,Bounds.height*scale+10);
        }
    }
}
