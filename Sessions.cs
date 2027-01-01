using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;
using System.Text;
using System.Globalization;

sealed class Choice {
 public string Instance, Endpoint, Device, ProcessName;
 public int Pid, State;
 public float Original;
 public bool Mute;
 public string Label { get { return ProcessName+"   ·   PID "+Pid+"   ·   "+(Mute?"已静音":(State==1?"使用中":"待播放"))+"   ·   "+Math.Round(Original*100)+"%"; } }
 public bool Ready {get{return State==1 && !Mute && Original>=0.001f && Original<=1;}}
}

sealed class Session : IDisposable {
 public Choice Info;
 public IDevice Device;
 public IControl Control;
 public IVolume Volume { get{return (IVolume)Control;} }
 public IMeter Meter { get{return (IMeter)Control;} }
 public void Dispose(){ Core.Release(Control); Control=null;Core.Release(Device); Device=null; }
}

static class Sessions {
 static readonly int self=Process.GetCurrentProcess().Id;
 static bool Protected(string name, string id) {
  string n=name.ToLowerInvariant();
  return n.Contains("asio") || n.Contains("cubase") || n.Contains("nuendo") || n.Contains("vstbridge") ||
     n=="audiodg" || n=="system" || n=="svchost" || n=="services" || n=="explorer" || n=="winlogon" ||
     n=="dwm" || n=="sihost" || n=="sndvol" || n=="轻响" || n=="qingxiang" ||
     id.IndexOf(@"\asiolink\",StringComparison.OrdinalIgnoreCase)>=0 ||
     id.IndexOf(@"\asio link pro\",StringComparison.OrdinalIgnoreCase)>=0;
 }
 // Re-open by instance identifier. Process IDs alone are reusable.
 public static List<Choice> Scan(){
  var list=new List<Choice>();Find(null,list,null);
  list.Sort(delegate(Choice a,Choice b){int c=b.Ready.CompareTo(a.Ready);return c!=0?c:string.Compare(a.Label,b.Label,StringComparison.OrdinalIgnoreCase);});
  return list;
 }
 public static Session Open(string instance){
  if(string.IsNullOrWhiteSpace(instance))throw new InvalidOperationException("请先选择应用。");
  var s=Find(instance,null,null);
  if(s==null)throw new InvalidOperationException("该音频会话已结束，请播放声音后刷新。");
  return s;
 }
 public static bool Conflict(Choice app){
  var pids=Family(app.Pid);if(pids.Contains(self))return true;
  var rows=new List<Choice>();Find(null,rows,pids);
  foreach(var row in rows)if(row.State==1 && row.Instance!=app.Instance)return true;
  return false;
 }
 static Session Find(string wanted,List<Choice> rows,HashSet<int> filter){
  IDevices ds=null;IDeviceList list=null;
  try{
   ds=(IDevices)new MMDeviceEnumerator();ds.EnumAudioEndpoints(0,1,out list);uint n;list.GetCount(out n);
   for(uint i=0;i<n;i++){
    IDevice d=null;IManager mgr=null;ISessions ss=null;
    try{
     list.Item(i,out d);string devId;d.GetId(out devId);
     mgr=(IManager)Core.Open(d,typeof(IManager));mgr.GetSessionEnumerator(out ss);
     int k;ss.GetCount(out k);
     for(int j=0;j<k;j++){
      object raw=null;
      try{
       ss.GetSession(j,out raw);var c=(IControl)raw;
       uint up;int hr=c.GetProcessId(out up);int pid=(int)up;
       if(hr<0||pid<=0||c.IsSystemSoundsSession()!=1)continue;
       int st;c.GetState(out st);if(st==2)continue;
       if(filter!=null && (!filter.Contains(pid)||st!=1))continue;
       if(filter==null && pid==self)continue;
       string inst;c.GetSessionInstanceIdentifier(out inst);
       if(wanted!=null && inst!=wanted)continue;
       if(filter!=null){rows.Add(new Choice{Instance=inst,State=st});continue;}
       string name;using(var p=Process.GetProcessById(pid)){name=p.ProcessName;}
       if(Protected(name,inst))continue;
       float v;bool muted;var vol=(IVolume)raw;vol.GetMasterVolume(out v);vol.GetMute(out muted);
       var row=new Choice{ProcessName=name,Pid=pid,Instance=inst,Device=Core.Name(d),Endpoint=devId,State=st,Original=v,Mute=muted};
       if(wanted!=null){var s=new Session{Device=d,Control=c,Info=row};d=null;raw=null;return s;}
       rows.Add(row);
      }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(COMException){}
      finally{Core.Release(raw);}
     }
    }catch(COMException){}finally{Core.Release(ss);Core.Release(mgr);Core.Release(d);}
   }
  }finally{Core.Release(list);Core.Release(ds);}
  return null;
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Entry {
  public uint size,usage,pid;public UIntPtr heap;public uint module,threads,parent;public int priority;public uint flags;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
 }
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool Process32FirstW(IntPtr h,ref Entry en);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool Process32NextW(IntPtr h,ref Entry en);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
 static HashSet<int> Family(int pid){
  var ids=new HashSet<int>();ids.Add(pid);
  IntPtr h=CreateToolhelp32Snapshot(2,0);if(h==new IntPtr(-1))throw new InvalidOperationException("无法核对应用的子进程。");
  try{
   Entry en=new Entry();en.size=(uint)Marshal.SizeOf(typeof(Entry));
   var entries=new Dictionary<int,int>();
   if(!Process32FirstW(h,ref en))throw new InvalidOperationException("无法核对应用进程。");
   do{entries[(int)en.pid]=(int)en.parent;}while(Process32NextW(h,ref en));
   bool again;do{again=false;foreach(var p in entries)if(ids.Contains(p.Value) && ids.Add(p.Key))again=true;}while(again);
   return ids;
  }finally{CloseHandle(h);}
 }
}

// Only ISimpleAudioVolume is writable. The application has no endpoint-volume, 
// policy configuration, driver, input, or ASIO interfaces.
sealed class TemporaryLevel {
 public const float Ratio=1f/4096;
 const int Steps=16;
 static Guid context=new Guid("F699B437-62D8-4DFC-A489-14112AE164C1");
 readonly Session s;readonly float original;
 float last;
 public bool Taken,Changed;
 public TemporaryLevel(Session session){s=session;original=last=s.Info.Original;}
 public static bool Same(float a,float b){return Math.Abs(a-b)<Math.Max(0.000000001f,Math.Abs(b)*0.00001f);}
 public float Current(){float now;s.Volume.GetMasterVolume(out now);return now;}
 public void Check(){
  if(!Same(Current(),last)){Changed=true;throw new InvalidOperationException("应用音量已在外部调整，保留了新的音量。");}
  bool mute;s.Volume.GetMute(out mute);if(mute)throw new InvalidOperationException("应用已静音，增音已停止。");
 }
 static float At(float orig,int index){
  if(index==Steps)return orig*Ratio;
  if(index==0)return orig;
  return (float)(orig*(Ratio+(1.0-Ratio)*(0.5+0.5*Math.Cos(index*Math.PI/Steps))));
 }
 public void Lower(){
  for(int i=1;i<=Steps;i++){
   Check();float next=At(original,i);s.Volume.SetMasterVolume(next,ref context);last=next;Taken=true;Thread.Sleep(8);
  }
  Check();
 }
 public void Restore(){
  if(!Taken || Changed)return;
  if(!Same(Current(),last)){Changed=true;return;}
  for(int i=Steps-1;i>=0;i--){
   if(!Same(Current(),last)){Changed=true;return;}
   float next=At(original,i);
   if(next<last)continue;
   s.Volume.SetMasterVolume(next,ref context);last=next;
   if(i!=0)Thread.Sleep(8);
  }
  Taken=false;
 }
 public static void Backup(Session session,float orig){
  if(!(orig>=.001f && orig<=1f))return;
  var stage=new TemporaryLevel(session);
  for(int i=1;i<=Steps;i++)if(Same(stage.last,At(orig,i))){
   session.Info.Original=orig;
   var safe=new TemporaryLevel(session);safe.Taken=true;safe.last=stage.last;safe.Restore();return;
  }
 }
}
sealed class Recovery : IDisposable {
 Process child;
 public void Arm(Choice target){
  var si=new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"--volume-watch");
  si.UseShellExecute=false;si.CreateNoWindow=true;si.RedirectStandardInput=si.RedirectStandardOutput=true;
  child=Process.Start(si);
  child.StandardInput.WriteLine(Convert.ToBase64String(Encoding.Unicode.GetBytes(target.Instance)));
  child.StandardInput.WriteLine(target.Original.ToString("R",CultureInfo.InvariantCulture));
  child.StandardInput.Flush();
  var ack=child.StandardOutput.ReadLineAsync();
  if(!ack.Wait(5000)||ack.Result!="READY")throw new InvalidOperationException("音量恢复保护未就绪，未开始增音。");
 }
 public void Dispose(){
  if(child==null)return;
  try{child.StandardInput.Close();child.WaitForExit(2200);}catch{}finally{child.Dispose();child=null;}
 }
 public static int Watch(){
  try{
   string instance=Encoding.Unicode.GetString(Convert.FromBase64String(Console.ReadLine()));
   float orig=float.Parse(Console.ReadLine(),CultureInfo.InvariantCulture);
   using(var s=Sessions.Open(instance)){
    if(!s.Info.Ready||!TemporaryLevel.Same(orig,s.Info.Original))return 2;
    Console.WriteLine("READY");Console.Out.Flush();
    string result=Console.ReadLine();
    if(result!="DONE"){
     float current;s.Volume.GetMasterVolume(out current);s.Info.Original=current;
     TemporaryLevel.Backup(s,orig);
    }
   }return 0;
  }catch{return 1;}
 }
 public void Disarm(){
  if(child!=null)try{child.StandardInput.WriteLine("DONE");child.StandardInput.Flush();}catch{}
 }
}


