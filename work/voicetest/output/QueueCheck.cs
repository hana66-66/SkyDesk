using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using SkyDesk;
// Replace only the device boundary with a controlled sink. Device I/O is
// tested independently with SilentCheck. No recorded voice is played aloud.
namespace SkyDesk {
 internal static class VoiceOutput {
   internal static int Started,Cancelled,Completed,Running;
   internal static bool Play(short[] pcm,int samples,int rate,int channels,Func<bool> cancel,Func<int> volume){
    if(Interlocked.Increment(ref Running)!=1)throw new Exception("overlap");
    try{
      if(samples<50 || volume()<1)throw new Exception("bad buffer");
      Interlocked.Increment(ref Started);
      var clock=Stopwatch.StartNew();
      while(clock.ElapsedMilliseconds<160){
       if(cancel()){Interlocked.Increment(ref Cancelled);return false;}
       Thread.Sleep(2);
      }
      Interlocked.Increment(ref Completed);return true;
    }finally{Interlocked.Decrement(ref Running);}
   }
 }
}
class QueueCheck {
 static void Until(Func<bool> complete,string name){
   var clock=Stopwatch.StartNew();
   while(!complete()){
    if(clock.ElapsedMilliseconds>3000)throw new Exception(name);
    var frame=new DispatcherFrame();
    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));
    Dispatcher.PushFrame(frame);
    Thread.Sleep(4);
   }
 }
 [STAThread] static int Main(string[] args){
  var bank=new VoiceBank(args[0]);
  var a=bank.Find(LocalLines.Load(args[0],null,"akayuki","101.json",null).NextLine("happy"),"cn");
  var b=bank.Find(LocalLines.Load(args[0],null,"doll_girl","102.json",null).NextLine("happy"),"cn");
  int errors=0;
  using(var player=new VoicePlayer(false,s=>{if(s=="播放失败")errors++;})){
   player.Volume=60;
   player.Play(a);
   Until(()=>VoiceOutput.Started==1,"first");
   for(int i=0;i<15;i++)player.Play((i%2==0)?b:a);
   Until(()=>player.Selected==null,"not finished");
   if(VoiceOutput.Completed!=1||VoiceOutput.Cancelled<1||errors!=0)throw new Exception("stale output or overlap");
   player.Play(a);
   Until(()=>VoiceOutput.Running==1,"after completed");
   player.Volume=0;
   Until(()=>VoiceOutput.Running==0,"mute");
   if(VoiceOutput.Completed!=1||player.Selected!=null)throw new Exception("mute");
   player.Volume=50;
   player.Play(b);
   Until(()=>VoiceOutput.Running==1,"before close");
  }
  if(VoiceOutput.Running!=0||errors!=0)throw new Exception("worker stayed open");
  Console.WriteLine("PASS queue: 15 replacements, final only, mute and shutdown");
  return 0;
 }
}
