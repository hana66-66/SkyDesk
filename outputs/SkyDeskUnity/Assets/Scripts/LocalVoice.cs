using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using UnityEngine;

namespace SkyDesk
{
    [DataContract]
    public sealed class VoiceFile
    {
        [DataMember(Name="name")] public string Name {get; private set;}
        [DataMember(Name="file")] string relative;
        [DataMember(Name="bytes")] int bytes;
        [DataMember(Name="sha256")] string digest;
        [DataMember(Name="sampleRate")] public int Rate {get; private set;}
        [DataMember(Name="channels")] public int Channels {get; private set;}
        public string Language {get; private set;}
        public string FilePath {get; private set;}

        internal bool Bind(string root,string hero,string language)
        {
            if(string.IsNullOrEmpty(Name)||string.IsNullOrEmpty(relative))return false;
            var parts=relative.Replace('\\','/').Split('/');
            if(hero=="princess")
            {
                if(language!="en"||parts.Length!=3||parts[0]!="其他_小公主"||
                   parts[1]!="little_princess"||parts[2]!=Name+".ogg")return false;
            }
            else if(parts.Length!=4||parts[0]!=language||parts[1]==".."||
               !parts[2].StartsWith(hero+"_",StringComparison.Ordinal)||parts[3]!=Name+".flac")return false;
            string full=Path.GetFullPath(Path.Combine(root,relative));
            if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
            Language=language;FilePath=full;
            return true;
        }

        [DllImport("SkyVoice", CallingConvention=CallingConvention.Cdecl)]
        private static extern int sky_decode(byte[] data, int size, [Out] short[] pcm, int maxSamples, out int sampleRate, out int channels);

        // Decode on demand on Unity's main thread. Keep a single reusable native output buffer.
        static short[] scratch;
        public AudioClip Decode(out bool verified)
        {
            verified=false;
            if(!File.Exists(FilePath))return null;
            try
            {
                if(bytes<=0||bytes>8*1024*1024||new FileInfo(FilePath).Length!=bytes)return null;
                byte[] data=File.ReadAllBytes(FilePath);
                if(data.Length!=bytes)return null;
                if(!string.IsNullOrEmpty(digest))
                {
                    using(var sha=SHA256.Create())
                        if(!string.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-",""),digest,
                                          StringComparison.OrdinalIgnoreCase))return null;
                }
                verified=true;
                if(scratch==null)scratch=new short[27*48000*2];
                int n=sky_decode(data,data.Length,scratch,scratch.Length,out int rate,out int channels);
                if(n<=0||n>scratch.Length||(channels!=1&&channels!=2)||n%channels!=0||
                   (rate!=44100&&rate!=48000)||rate!=Rate||channels!=Channels)return null;
                var samples=new float[n];
                for(int i=0;i<n;i++)samples[i]=scratch[i]/32768f;
                var clip=AudioClip.Create(Language+"/"+Name,n/channels,channels,rate,false);
                if(clip!=null&&clip.SetData(samples,0))return clip;
                if(clip!=null)UnityEngine.Object.Destroy(clip);
            }
            // The local collection may still be copying. Retry on the next touch.
            catch(IOException) when(!verified){}
            catch(Exception e){Debug.LogWarning("本地语音不可用 "+Name+" "+e.Message);}
            return null;
        }
    }

    internal sealed class VoiceCatalog
    {
        [DataContract] sealed class Speaker
        {
            [DataMember] public string id;
            [DataMember] public Dictionary<string,VoiceFile[]> languages;
        }
        readonly Dictionary<(string,string,string),VoiceFile> files=new Dictionary<(string,string,string),VoiceFile>();

        public static VoiceCatalog Load(string root)
        {
            var result=new VoiceCatalog();
            var path=Path.Combine(root,"voices-manifest.json");
            if(!File.Exists(path))return result;
            try
            {
                var json=new DataContractJsonSerializer(typeof(Dictionary<string,Speaker>),
                    new DataContractJsonSerializerSettings{UseSimpleDictionaryFormat=true});
                Dictionary<string,Speaker> actors;
                using(var stream=File.OpenRead(path))actors=(Dictionary<string,Speaker>)json.ReadObject(stream);
                foreach(var actor in actors)
                {
                    if(actor.Key!=actor.Value?.id||actor.Value.languages==null)continue;
                    foreach(var group in actor.Value.languages)
                    {
                        if(group.Value==null)continue;
                        foreach(var voice in group.Value)
                            if(voice!=null&&voice.Bind(root,actor.Key,group.Key))
                                result.files[(actor.Key,group.Key,voice.Name)]=voice;
                    }
                }
            }
            catch(Exception e){Debug.LogWarning("无法读取本地语音索引，保留字幕。"+e.Message);}
            return result;
        }

        public List<VoiceFile> Find(string hero,string name,string[] cn,string[] ja,string[] en)
        {
            var result=new List<VoiceFile>(3);
            // A localized path may point at a shared line. Never truncate the costume suffix.
            void Add(string language,string[] paths)
            {
                if(paths==null||paths.Length==0)paths=new[]{name};
                foreach(var path in paths)
                {
                    if(string.IsNullOrEmpty(path))continue;
                    string id=path.Substring(path.LastIndexOf('/')+1);
                    int hash=id.IndexOf('@');
                    if(hash>=0)id=id.Substring(0,hash);
                    if(files.TryGetValue((hero,language,id),out var voice)&&!result.Contains(voice))
                        result.Add(voice);
                }
            }
            Add("cn",cn);Add("ja",ja);Add("en",en);
            return result;
        }
    }
}
