using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace SkyDesk {
 // The original manifest is just an index. Check the actual file for every
 // request so a partially copied library can be filled in while the pet runs.
 internal sealed class VoiceClip {
  public string name {get;set;}
  public string file {get;set;}
  public int bytes {get;set;}
  public double duration {get;set;}
  public string sha256 {get;set;}
  public int channels {get;set;}
  public int sampleRate {get;set;}
  internal string Language, FilePath, Hero;
  internal bool Ready {
   get {
    try {
     var f=new FileInfo(FilePath);
     return f.Exists && f.Length==bytes && (f.Attributes & FileAttributes.ReparsePoint)==0;
    }catch(Exception){return false;}
   }
  }
  [DllImport("SkyVoice.dll",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
  static extern int sky_decode(byte[] data,int size,[Out] short[] pcm,int maxSamples,out int rate,out int channels);

  internal short[] Decode(out int count){
   count=0;
   if(!Ready)return null;
   byte[] data=new byte[bytes];
   using(var f=File.OpenRead(FilePath)){
    if(f.Length!=bytes)return null;
    int offset=0;
    while(offset<bytes){
     int n=f.Read(data,offset,bytes-offset);
     if(n==0)return null;
     offset+=n;
    }
   }
   using(var sha=SHA256.Create()){
    string actual=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
    if(!String.Equals(actual,sha256,StringComparison.OrdinalIgnoreCase))return null;
   }
   int hz,ch;
   var pcm=new short[(int)Math.Ceiling((duration+.12)*sampleRate)*channels];
   int samples=sky_decode(data,data.Length,pcm,pcm.Length,out hz,out ch);
   if(samples<=0 || ch!=channels || hz!=sampleRate || Math.Abs((double)samples/ch/hz-duration)>.1)return null;
   count=samples;return pcm;
  }
 }

 internal sealed class VoiceBank {
  sealed class Actor {
   public string id {get;set;}
   public Dictionary<string,VoiceClip[]> languages {get;set;}
  }
  static readonly Regex Number=new Regex(@"\A[0-9][A-Za-z0-9_]{0,127}\z");
  static readonly string[] Languages={"cn","ja","en"};
  readonly Dictionary<string,Dictionary<string,VoiceClip>> index=new Dictionary<string,Dictionary<string,VoiceClip>>();
  internal static string Label(string lang){
   return lang=="cn"?"中文":lang=="ja"?"日语":lang=="en"?"英语":"自动";
  }
  internal VoiceBank(string root){
   string dir=Path.Combine(root,"角色语音");
   try{
    var manifest=new FileInfo(Path.Combine(dir,"voices-manifest.json"));
    if(!manifest.Exists||manifest.Length>16*1024*1024)return;
    var js=new JavaScriptSerializer{MaxJsonLength=16*1024*1024,RecursionLimit=30};
    var actors=js.Deserialize<Dictionary<string,Actor>>(File.ReadAllText(manifest.FullName,Encoding.UTF8));
    foreach(var pair in actors){
     var actor=pair.Value;
     if(actor==null||pair.Key!=actor.id||actor.languages==null)continue;
     var clips=new Dictionary<string,VoiceClip>();
     foreach(string lang in Languages){
      VoiceClip[] takes;
      if(!actor.languages.TryGetValue(lang,out takes)||takes==null)continue;
      foreach(var clip in takes){
       if(clip==null||String.IsNullOrEmpty(clip.name)||!Number.IsMatch(clip.name)||String.IsNullOrEmpty(clip.file)||
          clip.bytes<32||clip.bytes>8388608||clip.duration<=0||clip.duration>60||Double.IsNaN(clip.duration)||
          (clip.channels!=1&&clip.channels!=2)||clip.sampleRate<8000||clip.sampleRate>96000)continue;
       // Accept only the manifest's local language / star / hero / clip layout.
       string[] part=clip.file.Split('/');
       if(actor.id=="princess"){
        if(lang!="en"||clip.file!="其他_小公主/little_princess/"+clip.name+".ogg")continue;
       }else if(part.Length!=4||part[0]!=lang||(part[1]!="2星"&&part[1]!="3星")||
                !part[2].StartsWith(actor.id+"_",StringComparison.Ordinal)||
                part[2].IndexOfAny(Path.GetInvalidFileNameChars())>=0||part[3]!=clip.name+".flac")continue;
       clip.Language=lang;clip.Hero=actor.id;
       clip.FilePath=Path.Combine(dir,clip.file.Replace('/',Path.DirectorySeparatorChar));
       clips[lang+"/"+clip.name]=clip;
      }
     }
     index[actor.id]=clips;
    }
   }catch(Exception){index.Clear();}
  }
  internal IEnumerable<VoiceClip> ForHero(string hero,string language){
   Dictionary<string,VoiceClip> clips;
   if(String.IsNullOrEmpty(hero)||!index.TryGetValue(hero,out clips))yield break;
   foreach(var clip in clips.Values)
    if((language=="auto"||language==clip.Language)&&clip.Ready)yield return clip;
  }
  internal VoiceClip Find(VoiceLine line,string language){
   Dictionary<string,VoiceClip> clips;
   if(line==null||!index.TryGetValue(line.Hero,out clips))return null;
   foreach(string lang in Languages){
    if(language!="auto" && lang!=language)continue;
    string name=line.AudioName(lang);VoiceClip found;
    if(!String.IsNullOrEmpty(name)&&clips.TryGetValue(lang+"/"+name,out found)&&found.Ready)return found;
   }
   return null;
  }
 }

 // A single consumer owns the audio device. New input replaces queued work
 // and cancels any clip in progress, including a decode already in flight.
 internal sealed class VoicePlayer : IDisposable {
  readonly object gate=new object();
  readonly Action<string> report;
  readonly Dispatcher ui;
  readonly bool testing;
  volatile int serial;
  volatile int volume;
  volatile bool closing;
  Thread worker;
  VoiceClip pending;
  internal VoiceClip Selected {get;private set;}
  internal bool Enabled=true;
  internal string Language="auto";
  internal int Volume {
   get{return volume;}
   set{volume=Math.Max(0,Math.Min(100,value));if(volume==0)Stop();}
  }
  internal VoicePlayer(bool test,Action<string> status){
   testing=test;report=status;ui=Dispatcher.CurrentDispatcher;
  }
  internal void Stop(){
   lock(gate){serial++;pending=null;Selected=null;}
   report("");
  }
  internal double Play(VoiceClip clip){
   Stop();
   if(!Enabled||volume==0||closing)return 0;
   if(clip==null){report("仅字幕");return 0;}
   Selected=clip;report("▶ "+VoiceBank.Label(clip.Language));
   if(!testing){
    lock(gate){
     pending=clip;
     if(worker==null){
      worker=new Thread(Run){IsBackground=true,Name="SkyDesk.Voice"};
      worker.Start();
     }
     Monitor.Pulse(gate);
    }
   }
   return clip.duration;
  }
  void Run(){
   for(;;){
    int ticket;VoiceClip clip;
    lock(gate){
     while(!closing&&pending==null)Monitor.Wait(gate);
     if(closing)return;
     ticket=serial;clip=pending;pending=null;
    }
    bool ok=false;
    try{
     int count;
     var pcm=clip.Decode(out count);
     if(pcm!=null&&ticket==serial)
      ok=VoiceOutput.Play(pcm,count,clip.sampleRate,clip.channels,()=>ticket!=serial,()=>volume);
    }catch(Exception){ok=false;}
    if(ticket!=serial||closing)continue;
    ui.BeginInvoke(new Action(()=>{
     if(ticket!=serial||closing)return;
     Selected=null;report(ok?"":"播放失败");
    }));
   }
  }
  public void Dispose(){
   lock(gate){closing=true;serial++;pending=null;Monitor.Pulse(gate);}
   if(worker!=null)worker.Join(500);
  }
 }
}
