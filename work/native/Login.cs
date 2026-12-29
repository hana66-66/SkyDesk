using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace SkyDesk {
 internal static partial class App {
  const string LoginPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
  const string LoginName="桌上浮游城";
  static CheckBox loginBox;
  static Forms.ToolStripMenuItem loginMenu;
  static string LoginCommand { get {return "\""+Assembly.GetExecutingAssembly().Location+"\" --tray";} }
  static bool LoginRegistered(){
    using(var key=Registry.CurrentUser.OpenSubKey(LoginPath)){
      return key!=null&&String.Equals(key.GetValue(LoginName) as string,LoginCommand,StringComparison.OrdinalIgnoreCase);
    }
  }
  static void SetLogin(bool on){
    using(var key=Registry.CurrentUser.CreateSubKey(LoginPath)){
      if(key==null)throw new IOException("当前用户的启动项无法写入。");
      string old=key.GetValue(LoginName) as string;
      if(on){
        if(old!=null&&!String.Equals(old,LoginCommand,StringComparison.OrdinalIgnoreCase)&&
          !old.EndsWith("\\桌上浮游城.exe\" --tray",StringComparison.OrdinalIgnoreCase))
          throw new IOException("登录启动项里有另一个同名程序，已保留原设置。");
        key.SetValue(LoginName,LoginCommand,RegistryValueKind.String);
      }else if(String.Equals(old,LoginCommand,StringComparison.OrdinalIgnoreCase)){
        key.DeleteValue(LoginName,false);
      }
    }
    if(LoginRegistered()!=on)throw new IOException("Windows 未保存这项设置。");
  }
  static void RefreshLogin(){
    if(loginBox==null)return;
    bool enabled=false,available=true;
    try{enabled=!Test&&LoginRegistered();}catch{available=false;}
    loginBox.IsEnabled=available;loginBox.IsChecked=enabled;
    loginBox.ToolTip=!available?"无法读取当前账户的 Windows 启动项":"登录 Windows 后只显示上次的桌宠，不打开旅馆。";
    if(loginMenu!=null){loginMenu.Checked=enabled;loginMenu.Enabled=available;}
  }
  static void ChangeLogin(bool on){
    if(Test)return;
    try{SetLogin(on);}
    catch(Exception ex){MessageBox.Show(ex.Message,"开机自启设置失败",MessageBoxButton.OK,MessageBoxImage.Warning);}
    finally{RefreshLogin();}
  }
  static void SetupLogin(){
    loginBox=Find<CheckBox>("AutoStart");
    loginBox.Click+=(s,e)=>ChangeLogin(loginBox.IsChecked==true);
    RefreshLogin();
  }
  static void AddLoginMenu(Forms.ContextMenuStrip m){
    loginMenu=new Forms.ToolStripMenuItem("开机自启"){Checked=loginBox.IsChecked==true};
    loginMenu.Click+=(s,e)=>ChangeLogin(!loginMenu.Checked);
    m.Items.Add(loginMenu);
    m.Opening+=(s,e)=>RefreshLogin();
  }
 }
}
