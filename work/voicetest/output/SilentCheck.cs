using System;
using System.Diagnostics;
using System.Threading;
using SkyDesk;

class SilentCheck {
 static void Check(bool test,string label){if(!test)throw new Exception(label);}
 static void Main(){
  var clock=Stopwatch.StartNew();
  Func<bool> never=()=>false;
  Func<int> full=()=>100;
  short[] zero=new short[48000*2*3];
  Check(!VoiceOutput.Play(null,1,44100,1,never,full),"null");
  Check(!VoiceOutput.Play(zero,zero.Length+1,44100,1,never,full),"out of range");
  Check(!VoiceOutput.Play(zero,3,44100,2,never,full),"odd stereo");
  Check(!VoiceOutput.Play(zero,2,0,2,never,full),"invalid rate");
  Check(!VoiceOutput.Play(zero,2,44100,0,never,full),"invalid channels");
  Check(!VoiceOutput.Play(zero,2,44100,2,()=>true,full),"cancel before open");
  foreach(int rate in new[]{44100,48000})foreach(int channels in new[]{1,2}){
   int calls=0,samples=(rate/4+1)*channels;
   clock.Restart();
   bool ok=VoiceOutput.Play(zero,samples,rate,channels,never,()=>calls++%2==0?120:0);
   long ms=clock.ElapsedMilliseconds;
   Console.WriteLine("{0} Hz x {1}: {2}, {3} ms, {4} gain reads",rate,channels,ok,ms,calls);
   Check(ok&&ms>=205&&ms<=2000&&calls==17,"full completion");
  }
  for(int i=0;i<5;i++){
   int stop=0;long at=0;
   using(var ready=new ManualResetEvent(false)){
    Thread request=new Thread(()=>{
     if(!ready.WaitOne(2000))return;
     Thread.Sleep(90);at=clock.ElapsedMilliseconds;Interlocked.Exchange(ref stop,1);
    });
    request.Start();
    bool ok=VoiceOutput.Play(zero,zero.Length,48000,2,()=>Volatile.Read(ref stop)!=0,()=>{ready.Set();return 45;});
    long end=clock.ElapsedMilliseconds;
    request.Join();
    Console.WriteLine("Interrupt to return: {0} ms",end-at);
    Check(!ok&&at>0&&end-at<=50,"cancel");
   }
  }
  int changes=0;
  Check(!VoiceOutput.Play(zero,zero.Length,44100,1,never,()=>{if(++changes>4)throw new Exception("test");return 20;}),"callback exception");
  Check(VoiceOutput.Play(zero,2,44100,2,never,full),"reopen after exception");
  Check(Array.TrueForAll(zero,x=>x==0),"input changed");
  Console.WriteLine("PASS silent output");
 }
}
