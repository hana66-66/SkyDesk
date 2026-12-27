using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using System.Text;

class HitProbe {
 [StructLayout(LayoutKind.Sequential)]struct Rect{public int L,T,R,B;}
 [StructLayout(LayoutKind.Sequential)]struct Point{public int X,Y;}
 [DllImport("user32.dll")]static extern IntPtr FindWindow(string cls,string title);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Rect b);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr hwnd,int flag);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr w,StringBuilder b,int max);
 [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc cb,IntPtr arg);
 delegate bool EnumProc(IntPtr h,IntPtr a);
 static IntPtr window;
 static uint owner;
 static bool Find(IntPtr h,IntPtr a){
   uint pid;GetWindowThreadProcessId(h,out pid);if(pid!=owner||!IsWindowVisible(h))return true;
   var b=new StringBuilder(256);GetWindowText(h,b,256);
   if(b.ToString()=="桌上浮游城 · 同行")window=h;
   return true;
 }
 static bool Hit(int x,int y){return WindowFromPoint(new Point{X=x,Y=y})==window;}
 static int Main(string[] args){
  owner=uint.Parse(args[0]);Rect task;
  for(int i=0;i<80&&window==IntPtr.Zero;i++){Thread.Sleep(100);EnumWindows(Find,IntPtr.Zero);}
  if(window==IntPtr.Zero){Console.WriteLine("window missing");return 1;}
  Thread.Sleep(700);Rect r;
  GetWindowRect(FindWindow("Shell_TrayWnd",null),out task);
  GetWindowRect(window,out r);int x=(r.L+r.R)/2,bot=-1,min=r.B,hits=0;
  for(int y=r.B-1;y>=r.T;y--)for(int dx=-56;dx<=56;dx+=2)if(Hit(x+dx,y)){hits++;bot=Math.Max(bot,y);min=Math.Min(min,y);}
  bool clear=!Hit(r.L+9,r.T+10)&&!Hit(r.R-12,r.T+19)&&!Hit(r.L+18,r.B-80);
  int ex=GetWindowLong(window,-20);
  Console.WriteLine("HWND={0} taskbar={1} window={2},{3},{4},{5} center={6} opaqueY={7}..{8} sampledHits={9} clearCorners={10} styles={11:X}",window,task.T,r.L,r.T,r.R,r.B,x,min,bot,hits,clear,ex);
  return clear&&hits>100&&(ex&0x80000)!=0?0:2;
 }
}
