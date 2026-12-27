using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SkyDesk {
 internal static class VoiceOutput {
  [StructLayout(LayoutKind.Sequential,Pack=2)]
  struct Format {
   public ushort Tag,Channels;
   public int Rate,BytesPerSecond;
   public ushort Align,Bits,Extra;
  }
  [StructLayout(LayoutKind.Sequential)]
  struct Header {
   public IntPtr Data;
   public int Length,Recorded;
   public IntPtr User;
   public int Flags,Loops;
   public IntPtr Next,Reserved;
  }
  const int Mapper=-1, CallbackEvent=0x50000, Done=1, StillPlaying=33;
  [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr device,int id,ref Format format,SafeWaitHandle signal,IntPtr context,int flags);
  [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr device,IntPtr header,int size);
  [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr device,IntPtr header,int size);
  [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr device);
  [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr device,IntPtr header,int size);
  [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr device);

  // Run on the voice worker. Only this stream is reset or attenuated.
  internal static bool Play(short[] pcm,int sampleCount,int sampleRate,int channels,Func<bool> cancelled,Func<int> volume){
   if(pcm==null||sampleCount<=0||sampleCount>pcm.Length||(channels!=1&&channels!=2)||
      sampleCount%channels!=0||(sampleRate!=44100&&sampleRate!=48000)||cancelled==null||volume==null)return false;
   try {
    if(cancelled())return false;
    var fmt=new Format{Tag=1,Channels=(ushort)channels,Rate=sampleRate,BytesPerSecond=sampleRate*channels*2,Align=(ushort)(channels*2),Bits=16};
    int size=Marshal.SizeOf(typeof(Header)),flags=Marshal.OffsetOf(typeof(Header),"Flags").ToInt32();
    // Three 15 ms blocks keep volume changes responsive without mutating the source.
    var samples=new short[(sampleRate*15/1000)*channels];
    var blocks=new IntPtr[3];
    int prepared=0,first=0,pending=0,pos=0;
    var timer=new Stopwatch();
    using(var signal=new AutoResetEvent(false)){
     IntPtr device;
     if(waveOutOpen(out device,Mapper,ref fmt,signal.SafeWaitHandle,IntPtr.Zero,CallbackEvent)!=0)return false;
     try {
      for(;prepared<blocks.Length;prepared++){
       var block=blocks[prepared]=Marshal.AllocHGlobal(size+samples.Length*2);
       Marshal.StructureToPtr(new Header{Data=block+size,Length=samples.Length*2},block,false);
       if(waveOutPrepareHeader(device,block,size)!=0)return false;
      }
      while(pos<sampleCount||pending>0){
       if(cancelled())return false;
       if(pending==blocks.Length||pos==sampleCount){
        timer.Restart();
        while((Marshal.ReadInt32(blocks[first],flags)&Done)==0){
         if(cancelled()||timer.ElapsedMilliseconds>2000)return false;
         signal.WaitOne(6);
        }
        first=(first+1)%blocks.Length;
        pending--;
        continue;
       }
       int count=Math.Min(sampleCount-pos,samples.Length);
       int gain=Math.Max(0,Math.Min(100,volume()));
       for(int i=0;i<count;i++)samples[i]=(short)(pcm[pos+i]*gain/100);
       IntPtr next=blocks[(first+pending)%blocks.Length];
       Marshal.Copy(samples,0,next+size,count);
       Marshal.WriteInt32(next,IntPtr.Size,count*2); // dwBufferLength, including a short final block
       if(waveOutWrite(device,next,size)!=0)return false;
       pending++;
       pos+=count;
      }
      return !cancelled();
     } finally {
      if(pending>0)waveOutReset(device);
      for(int i=0;i<blocks.Length;i++){
       if(i<prepared){
        int status=waveOutUnprepareHeader(device,blocks[i],size);
        for(int j=0;status==StillPlaying&&j<10;j++){
         signal.WaitOne(5);
         status=waveOutUnprepareHeader(device,blocks[i],size);
        }
        if(status==StillPlaying)continue; // Never free memory still owned by a failed driver.
       }
       if(blocks[i]!=IntPtr.Zero)Marshal.FreeHGlobal(blocks[i]);
      }
      waveOutClose(device);
     }
    }
   } catch(Exception){return false;}
  }
 }
}
