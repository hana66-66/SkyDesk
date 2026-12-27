using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;
namespace SkyDesk {
 internal static partial class App {
  static readonly string[] Languages={"auto","cn","ja","en"};
  static Forms.ToolStripMenuItem voiceMenu;
  static HashSet<string> voiceFilter;
  static void UpdateVoiceFilter(){
   if(Find<CheckBox>("OnlyVoiced").IsChecked==true){
    voiceFilter=new HashSet<string>(All.Where(p=>pet.Voices.ForHero(p.Id,pet.Player.Language).Any()).Select(p=>p.Id));
   }else voiceFilter=null;
   Filter(selectedTab);
  }
  static void VoiceStatus(string status){
   var label=Text("VoiceStatus");
   label.Text=!pet.Player.Enabled||pet.Player.Volume==0?"已静音":status;
   label.ToolTip=status=="仅字幕"?"未找到这句的本地录音。勾选「有语音」可查找已有录音的角色。":
    status=="播放失败"?"请检查录音完整性、SkyVoice.dll 和声音输出设备。":null;
  }
  static void SetupVoice(){
   pet.Voices=new VoiceBank(LocalRoot);
   pet.Player=new VoicePlayer(Test,VoiceStatus);
   var player=pet.Player;
   var enabled=Find<CheckBox>("VoiceEnabled");
   var only=Find<CheckBox>("OnlyVoiced");
   var select=Find<ComboBox>("VoiceLanguage");
   var slider=Find<Slider>("VoiceVolume");
   player.Enabled=Read("voice.enabled","1")!="0";
   enabled.IsChecked=player.Enabled;
   player.Language=Read("voice.language","auto");
   if(!Languages.Contains(player.Language))player.Language="auto";
   select.ItemsSource=Languages.Select(VoiceBank.Label).ToArray();
   select.SelectedIndex=Array.IndexOf(Languages,player.Language);
   int level;
   player.Volume=int.TryParse(Read("voice.volume"),out level)?level:60;
   slider.Value=player.Volume;
   Text("VolumeLabel").Text=player.Volume+"%";
   VoiceStatus("");
   RoutedEventHandler toggle=(s,e)=>{
     player.Enabled=enabled.IsChecked==true;
     if(voiceMenu!=null)voiceMenu.Checked=player.Enabled;
     player.Stop();
     opts["voice.enabled"]=player.Enabled?"1":"0";Save();
   };
   enabled.Checked+=toggle;enabled.Unchecked+=toggle;
   only.Checked+=(s,e)=>UpdateVoiceFilter();
   only.Unchecked+=(s,e)=>UpdateVoiceFilter();
   select.SelectionChanged+=(s,e)=>{
    if(select.SelectedIndex<0)return;
    player.Stop();player.Language=Languages[select.SelectedIndex];
    opts["voice.language"]=player.Language;Save();
    if(only.IsChecked==true)UpdateVoiceFilter();
    if(bookOpen)DrawBook();
   };
   slider.ValueChanged+=(s,e)=>{
    player.Volume=(int)Math.Round(slider.Value);
    Text("VolumeLabel").Text=player.Volume+"%";
    if(player.Selected==null)VoiceStatus("");
    opts["voice.volume"]=player.Volume.ToString();Save();
   };
  }

  // Exercise the real selectors and book buttons. Test mode never opens the speaker.
  static void CheckVoiceUI(){
   var only=Find<CheckBox>("OnlyVoiced");
   var enabled=Find<CheckBox>("VoiceEnabled");
   var language=Find<ComboBox>("VoiceLanguage");
   var volume=Find<Slider>("VoiceVolume");
   var player=pet.Player;
   only.IsChecked=true;
   int n=rows.Items.Count;
   var subject=All.Single(p=>p.Id=="akayuki");
   if(!rows.Items.Contains(subject)){
    only.IsChecked=false;
    pet.Report+=" | voice fixture absent";return;
   }
   foreach(var p in rows.Items.Cast<Person>().Take(10).Where(p=>p.Portrait==null)){
    var rig=new NativeRig(p.Local);
    rig.Sample("idle",.13,"front");p.Portrait=rig.Surface.Copy(true);
   }
   rows.SelectedItem=subject;
   if(current!=subject)throw new Exception("voice selection");
   pet.Do("happy");
   if(player.Selected==null||player.Selected.name!="1010031"||player.Selected.Language!="cn")throw new Exception("touch voice");
   pet.Do("happy");
   if(player.Selected==null||player.Selected.name!="1010032")throw new Exception("successive touch");
   OpenDrawer(false);Snap(hub,"voices");
   foreach(int index in new[]{1,2,3,0}){
    language.SelectedIndex=index;
    var button=Find<StackPanel>("Lines").Children.OfType<Button>().First(b=>((VoiceLine)b.Tag).AudioName("cn")=="1010031");
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var take=player.Selected;int samples;
    if(take==null||take.Language!=(index==0?"cn":Languages[index])||take.name!="1010031"||take.Hero!="akayuki"||
       take.Decode(out samples)==null||samples<1000)throw new Exception("voice binding / decoder "+index);
    enabled.IsChecked=false;
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(player.Selected!=null)throw new Exception("mute");
    enabled.IsChecked=true;
   }
   volume.Value=0;pet.Do("happy");
   if(player.Selected!=null)throw new Exception("zero volume");
   volume.Value=60;
   CloseDrawers();only.IsChecked=false;
   Select(All.Single(p=>p.Id=="doll_girl"));
   pet.Do("happy");
   if(player.Selected==null||player.Selected.name!="1020031")throw new Exception("stale voice");
   rows.SelectedItem=All.Single(p=>p.Id=="princess");
   rows.ScrollIntoView(current);
   if(pet.Script.Group=="英配译文"){
    if(pet.Script.Count!=34)throw new Exception("NPC translations");
    pet.Do("happy");
    var first=pet.Voices.ForHero("princess","auto").FirstOrDefault(c=>c.name=="200031");
    if(first!=null){
     int samples;
     if(player.Selected!=first||first.Decode(out samples)==null)throw new Exception("NPC voice");
     pet.Report+=" | NPC OGG + CN translation OK";
    }
    OpenDrawer(false);Snap(hub,"princess-voice");CloseDrawers();
   }
   Select(All.Single(p=>p.Id=="future_princess"));
   Wear(current.Dresses.Single(d=>d.code=="future_princess_maestra"));
   CheckTouch("3620031_maestra");
   rows.SelectedItem=All.Single(p=>p.Id=="hana");
   int start=Math.Max(0,All.IndexOf(current)-10);
   foreach(var p in All.Skip(start).Take(21).Where(p=>p.Portrait==null)){
    var rig=new NativeRig(p.Local);
    rig.Sample("idle",.13,"front");p.Portrait=rig.Surface.Copy(true);
   }
   rows.ScrollIntoView(current);
   Wear(current.Dresses.Single(d=>d.code=="hana_beachball"));
   CheckTouch("4370031");
   OpenDrawer(false);Snap(hub,"hana-voice");CloseDrawers();
   Select(All.Single(p=>p.Id=="pet"));
   if(player.Selected!=null)throw new Exception("unvoiced role");
   pet.Report+=" | voice filter "+n+" heroes, CN JA EN auto, touch, book, mute, switch, decode OK";
  }
  static void CheckTouch(string expected){
   pet.Do("happy");
   var cn=pet.Voices.ForHero(current.Id,"cn").FirstOrDefault(c=>c.name==expected);
   var clip=pet.Player.Selected;int count;
   if(cn!=null && clip!=cn)throw new Exception("wrong CN take "+expected);
   if(clip!=null){
    if(clip.Hero!=current.Id||clip.name!=expected||clip.Decode(out count)==null)throw new Exception("wrong outfit voice "+expected);
    pet.Report+=" | "+clip.Language+"/"+expected+" OK";
   }
  }
 }
}
