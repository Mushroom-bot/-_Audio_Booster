using System;
using System.Reflection;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Diagnostics;

[assembly:AssemblyTitle("轻响 · 单应用增音")]
[assembly:AssemblyProduct("轻响")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]
sealed class PanelUI {
 public readonly Window Win;
 T Part<T>(string name) where T:class{return (T)Win.FindName(name);}
 TextBlock Text(string name){return Part<TextBlock>(name);}
 Button Btn(string name){return Part<Button>(name);}
 ComboBox apps;Slider slider;
 bool scanning,leaving,replacing;
 Engine engine;
 readonly DispatcherTimer tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(45)};
 readonly List<Button> presets=new List<Button>();
 static SolidColorBrush ColorOf(string html){var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(html));brush.Freeze();return brush;}
 static readonly Brush accent=ColorOf("#5AE5BD"),sub=ColorOf("#9DAFBF"),warn=ColorOf("#FFCB89"),fg=ColorOf("#DCE7EE");
 static readonly Brush pill=ColorOf("#273442"),activePill=ColorOf("#20443E"),border=ColorOf("#3C4B5A");
 static string F(double number){return number.ToString("0.0",CultureInfo.InvariantCulture);}
 public PanelUI(){
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))Win=(Window)XamlReader.Load(stream);
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("app.png")){
   var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();Win.Icon=bitmap;
  }
  Rect desktop=SystemParameters.WorkArea;double scale=Math.Min(1,Math.Min((desktop.Width-18)/560,(desktop.Height-16)/710));
  Win.Width=560*scale;Win.Height=710*scale;
  Win.SourceInitialized+=delegate{try{int corner=2;DwmSetWindowAttribute(new WindowInteropHelper(Win).Handle,33,ref corner,4);}catch{}};
  apps=Part<ComboBox>("Apps");slider=Part<Slider>("Gain");
  Btn("Exit").Click+=delegate{Win.Close();};
  Btn("Minimize").Click+=delegate{Win.WindowState=WindowState.Minimized;};
  Part<Grid>("DragArea").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs ev){
   if(ev.LeftButton==MouseButtonState.Pressed&&!Btn("Exit").IsMouseOver&&!Btn("Minimize").IsMouseOver)try{Win.DragMove();}catch(InvalidOperationException){}
  };
  Btn("Refresh").Click+=delegate{Refresh(false);};
  Btn("Action").Click+=delegate{Toggle();};
  Btn("Reset").Click+=delegate{slider.Value=125;};
  slider.ValueChanged+=delegate{ChangeGain();};
  apps.SelectionChanged+=delegate{if(!replacing)Selection(null);};
  Win.PreviewKeyDown+=delegate(object sender,KeyEventArgs k){
   if(k.Key==Key.F5 && engine==null){Refresh(false);k.Handled=true;}
   if(k.Key==Key.Escape && engine!=null){Stop();k.Handled=true;}
  };
  foreach(int v in new int[]{125,150,200,300,400}){
   int pct=v;
   var b=new Button{Content=v+"%",Tag=v,Margin=new Thickness(4,0,4,0),FontFamily=new FontFamily("Segoe UI Semibold"),FontSize=14,Padding=new Thickness(3,1,3,1)};
   b.Click+=delegate{slider.Value=pct;};
   presets.Add(b);Part<System.Windows.Controls.Primitives.UniformGrid>("Presets").Children.Add(b);
  }
  ChangeGain();Idle();
  Win.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs ev){
   if(engine!=null&&engine.Running){leaving=true;ev.Cancel=true;Stop();}
  };
  Win.Closed+=delegate{tick.Stop();if(engine!=null)engine.Stop();};
  Win.Loaded+=delegate{Refresh(false);tick.Start();};
  tick.Tick+=delegate{Poll();};
 }
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int bytes);
 public void Shutdown(){if(engine!=null){engine.Stop();engine.Wait(5000);}}
 void ChangeGain(){
  int value=(int)Math.Round(slider.Value);Text("Amount").Text=value.ToString();
  Text("Decibels").Text=(value>100?"+":"")+F(20*Math.Log10(value/100.0))+" dB";
  foreach(Button b in presets){
   bool on=(int)b.Tag==value;b.Foreground=on?accent:fg;b.Background=on?activePill:pill;b.BorderBrush=on?accent:border;
  }
  if(engine!=null)engine.Percent=value;
 }
 void Note(string s,bool warning){
  Text("Note").Text=s;Text("Note").ToolTip=s;Text("Note").Foreground=warning?warn:fg;
 }
 internal void Fill(List<Choice> list,string selected,string message){
  replacing=true;apps.ItemsSource=list;
  var keep=list.Find(x=>x.Instance==selected);
  if(keep==null&&list.FindAll(x=>x.Ready).Count==1)keep=list.Find(x=>x.Ready);
  if(keep==null&&list.Count==1)keep=list[0];
  apps.SelectedItem=keep;replacing=false;
  scanning=false;apps.IsEnabled=list.Count>0;Btn("Refresh").IsEnabled=true;Selection(message);
 }
 void Selection(string msg){
  Choice row=apps.SelectedItem as Choice;
  string device=row==null?"沿用应用当前的播放设备":"原输出  ·  "+row.Device;
  Text("Device").Text=device;Text("Device").ToolTip=device;
  Btn("Action").IsEnabled=row!=null&&row.Ready&&!scanning;
  if(msg!=null)Note(msg,!msg.StartsWith("已停止"));
  else if(row==null)Note(apps.Items.Count==0?"先让目标应用播放声音，再点击「刷新列表」。":"请选择要放大的应用，其他应用保持原音量。",false);
  else if(row.Mute)Note("所选应用已静音。请自行取消静音后刷新。",true);
  else if(!row.Ready)Note("请确认该应用正在播放、音量大于零，然后刷新列表。",true);
  else Note("建议从 125% 开始，边听边调。按 Esc 可随时停止。",false);
 }
 void Refresh(bool after,string info=null){
  if(scanning||engine!=null)return;scanning=true;
  var old=apps.SelectedItem as Choice;
  Btn("Action").IsEnabled=apps.IsEnabled=Btn("Refresh").IsEnabled=false;
  if(!after)Note("正在查找 Windows 播放会话…",false);
  ThreadPool.QueueUserWorkItem(delegate{
   List<Choice> rows;string msg=info;
   try{rows=Sessions.Scan();}catch{rows=new List<Choice>();msg="无法读取 Windows 音频会话，请稍后刷新。";}
   Win.Dispatcher.BeginInvoke(new Action(delegate{Fill(rows,old==null?null:old.Instance,msg);}));
  });
 }
 void Toggle(){
  if(engine!=null){Stop();return;}
  var app=apps.SelectedItem as Choice;
  if(app==null||!app.Ready||scanning)return;
  engine=new Engine(app,(int)Math.Round(slider.Value));engine.Start();
  Btn("Refresh").IsEnabled=apps.IsEnabled=false;
  Text("ActionLabel").Text="停止并恢复";Btn("Action").Background=ColorOf("#FFCA94");
  Part<System.Windows.Shapes.Path>("ActionIcon").Data=Geometry.Parse("M0,0 L12,0 12,12 0,12 Z");
  Poll();
 }
 void Stop(){
  if(engine==null)return;engine.Stop();Btn("Action").IsEnabled=false;
  Text("ActionLabel").Text="正在停止…";Note("正在渐变退出并恢复原音量…",false);
 }
 void Idle(){
  Text("State").Text="待机";Part<System.Windows.Shapes.Ellipse>("Lamp").Fill=sub;
  Text("ActionLabel").Text="开始增音";Btn("Action").Background=accent;Btn("Action").IsEnabled=false;
  Part<System.Windows.Shapes.Path>("ActionIcon").Data=Geometry.Parse("M0,0 L12,7 0,14 Z");
  SetMeter(0,0);
 }
 internal void SetMeter(double peak,double red){
  double db=peak>0?20*Math.Log10(peak):-200;
  Text("Peak").Text=db< -80?"— dBFS":F(db)+" dBFS";
  Part<Border>("Level").Width=Math.Min(1,Math.Max(0,1+db/60.0))*Part<Border>("Track").ActualWidth;
  double amount=-20*Math.Log10(Math.Max(1e-5,1-red));
  Text("Reduction").Text="限幅量  "+F(Math.Abs(amount))+" dB";Text("Reduction").Foreground=amount>0.05?warn:sub;
 }
 void Poll(){
  if(engine==null)return;
  if(!engine.Running){
   string result=engine.Result;engine=null;Idle();
   if(leaving){Win.Close();return;}
   Refresh(true,result);return;
  }
  bool active=engine.Playing;
  Text("State").Text=engine.Stopping?"恢复中":active?"增音中":"准备中";
  Part<System.Windows.Shapes.Ellipse>("Lamp").Fill=active?accent:warn;
  if(!engine.Stopping)Note(active?"正在增音   ·   "+(engine.Rate/1000.0).ToString("0.##",CultureInfo.InvariantCulture)+" kHz   ·   按 Esc 停止并恢复原音量":engine.Status,false);
  SetMeter(engine.Peak,engine.Reduction);
 }
}

static class Program {
 [MTAThread] public static int Main(string[] args){
  if(args.Length==1 && args[0]=="--volume-watch")return Recovery.Watch();
  bool owner;
  using(var gate=new Mutex(true,@"Local\QingXiang_1840569D_7813_4D9D_A5CC_8E9050A08942",out owner)){
   if(!owner){MessageBox.Show("轻响已在运行，请从任务栏打开。","轻响");return 0;}
   var ui=new Thread(delegate(){
    PanelUI panel=null;
    try{
     var application=new Application();panel=new PanelUI();
     application.SessionEnding+=delegate{panel.Shutdown();};
     application.Run(panel.Win);
    }catch(Exception e){
     if(panel!=null)panel.Shutdown();
     MessageBox.Show("无法继续运行。"+e.GetBaseException().Message,"轻响");
    }finally{if(panel!=null)panel.Shutdown();}
   });
   ui.SetApartmentState(ApartmentState.STA);ui.Start();ui.Join();gate.ReleaseMutex();
  }
  return 0;
 }
}

