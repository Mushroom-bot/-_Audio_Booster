using System;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;

sealed class Engine {
 public volatile int Percent;
 public volatile bool Running,Playing,Stopping;
 public volatile string Status,Result;
 public volatile float Peak,Reduction,Input;
 public volatile int Rate;
 public volatile bool Restored;
 readonly Choice selected;
 volatile string problem;
 volatile bool checking;
 Thread worker;
 const string Multi="发现多个关联音频会话，为防止叠音，已取消增音。";
 public Engine(Choice app,int percent){selected=app;Percent=percent;}
 public void Start(){
  if(Running)throw new InvalidOperationException();
  Running=true;Status="正在核对应用…";
  worker=new Thread(Run){IsBackground=false,Name="Qingxiang audio"};
  worker.SetApartmentState(ApartmentState.MTA);worker.Start();
 }
 public void Stop(){Stopping=true;}
 public bool Wait(int ms){return worker==null||worker.Join(ms);}
 static string Describe(Exception e){
  if(e is InvalidOperationException||e is TimeoutException)return e.Message;
  if(e is COMException)return "音频会话或输出不可用 (0x"+e.HResult.ToString("X8")+")，请重新播放后刷新。";
  return "无法继续增音 (0x"+e.HResult.ToString("X8")+")，请重新选择应用。";
 }
 void Run(){
  try{
   using(var s=Sessions.Open(selected.Instance))
   using(var guard=new Recovery()){
    if(!s.Info.Ready || selected.Pid!=s.Info.Pid || selected.Endpoint!=s.Info.Endpoint || !TemporaryLevel.Same(selected.Original,s.Info.Original))
     throw new InvalidOperationException("应用状态已更改，请刷新后再试。");
    if(Sessions.Conflict(s.Info))throw new InvalidOperationException(Multi);
    if(Stopping)return;
    float value;s.Meter.GetPeakValue(out value);
    using(var flow=new Flow(s)){
     flow.Open();if(Stopping)return;
     Status="正在准备音量恢复保护…";
     guard.Arm(s.Info);
     var level=new TemporaryLevel(s);
     try{
      if(Stopping)return;
      if(Sessions.Conflict(s.Info))throw new InvalidOperationException(Multi);
      Status="正在渐变切换…";level.Lower();
      Thread.Sleep(90);level.Check();
      if(!Stopping)flow.Stream(this,level);
     }finally{
      Playing=false;Status="正在恢复应用音量…";
      flow.Halt();
      try{
       level.Restore();
       Restored=!level.Changed;
       guard.Disarm();
      }catch{
       Result="请检查混音器，将 "+s.Info.ProcessName+" 恢复到原来的 "+Math.Round(100*s.Info.Original)+"%。";
      }
     }
    }
   }
  }catch(Exception e){if(Result==null)Result=Describe(e);}
  finally{
   if(Result==null)Result=Restored?"已停止，应用音量已恢复。":"已停止，保留了当前应用音量。";
   Playing=false;Running=false;
  }
 }
 void Watch(){
  if(checking||Stopping)return;
  checking=true;
  ThreadPool.QueueUserWorkItem(delegate{
   try{if(Sessions.Conflict(selected))problem=Multi;}
   catch{problem="无法核对音频会话，已停止增音。";}
   finally{checking=false;}
  });
 }
 sealed class Flow:IDisposable {
  readonly Session session;
  IClient input,output;
  ICapture capture;IRender render;
  AutoResetEvent ready=new AutoResetEvent(false);
  int rate,capacity,preload;
  bool inStarted,outStarted;
  float[] raw,processed;
  Limiter dsp;
  double average;
  readonly Resampler converter=new Resampler();
  int underruns;
  public Flow(Session s){session=s;}
  public void Open(){
   output=(IClient)Core.Open(session.Device,typeof(IClient));
   IntPtr format;output.GetMixFormat(out format);
   try{rate=((Format)Marshal.PtrToStructure(format,typeof(Format))).rate;}finally{Marshal.FreeCoTaskMem(format);}
   if(rate<32000 || rate>192000)throw new InvalidOperationException("暂不支持这个采样率，未改变设备设置。");
   var fmt=Format.Stereo(rate);
   var instance=Guid.NewGuid();
   // Shared, non-persistent output session. Let Windows do mix-format conversion.
   output.Initialize(0,0x88080000,1000000,0,ref fmt,ref instance);
   output.GetBufferSize(out capacity);
   preload=Math.Min(capacity/2,rate*32/1000);average=preload;
   if(preload<rate/60)throw new InvalidOperationException("该输出的共享缓冲区太小，未开始增音。");
   render=Activation.Service<IRender>(output);
   input=Activation.ProcessAudio(session.Info.Pid);
   input.Initialize(0,0x00060000,1000000,0,ref fmt,ref instance);
   input.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
   capture=Activation.Service<ICapture>(input);
   raw=new float[rate*2];processed=new float[rate*2+16];
   dsp=new Limiter(rate);
   IntPtr ptr;render.GetBuffer(preload,out ptr);render.ReleaseBuffer(preload,2);
  }
  void Send(int frames){
   int pad;output.GetCurrentPadding(out pad);
   if(pad==0 && outStarted){
    if(++underruns>1)throw new InvalidOperationException("系统音频不稳定，为避免断续声，已停止增音。");
    IntPtr empty;render.GetBuffer(preload,out empty);render.ReleaseBuffer(preload,2);pad=preload;average=pad;
    converter.Reset();
   }
   average+=(pad-average)*.015;
   // Fractional drift correction keeps capture and playback clocks aligned.
   double err=(average-preload)/rate;
   double step=1+Math.Max(-.003,Math.Min(.003,err*.15));
   int n=converter.Convert(raw,frames,processed,step);
   if(n+pad>capacity)throw new InvalidOperationException("输出时钟不同步，为避免断续声，已停止增音。");
   if(n==0)return;
   IntPtr ptr;render.GetBuffer(n,out ptr);
   Marshal.Copy(processed,0,ptr,n*2);render.ReleaseBuffer(n,0);
   if(!outStarted){output.Start();outStarted=true;}
  }
  public void Stream(Engine e,TemporaryLevel level){
   e.Rate=rate;var clock=Stopwatch.StartNew();long last=0,nextScan=700,nextMeter=0,inactive=-1;
   double meter=0,decay=Math.Exp(-1.0/(rate*.07));double lastPeak=0,red=0;
   int framesFade=rate*65/1000,remaining=framesFade+dsp.Delay+36;
   bool fadeOut=false,gotAudio=false;
   double acoustic=1.0/TemporaryLevel.Ratio;
   int suspect=0;
   input.Start();inStarted=true;
   e.Status="等待所选应用的声音…";
   while(true){
    ready.WaitOne(6);
    long now=clock.ElapsedMilliseconds;
    if(e.problem!=null)throw new InvalidOperationException(e.problem);
    if(e.Stopping){fadeOut=true;if(now-last>100)break;}
    level.Check();int state;session.Control.GetState(out state);
    if(state==2)throw new InvalidOperationException("应用已结束播放，增音已停止。");
    if(state==0){if(inactive<0)inactive=now;if(now-inactive>1200){fadeOut=true;if(now-last>90)break;}}else inactive=-1;
    if(now>=nextScan){e.Watch();nextScan=now+950;}
    if(now-last>1500 || (!gotAudio && now>8500))
     throw new InvalidOperationException("没有收到可处理的声音，请确认应用正在以共享模式播放。");
    float peak;session.Meter.GetPeakValue(out peak);meter=Math.Max(meter,peak);
    int n;capture.GetNextPacketSize(out n);
    while(n>0){
     IntPtr ptr;uint flags;ulong frame,tick;
     capture.GetBuffer(out ptr,out n,out flags,out frame,out tick);
     try{
      if(n<=0||n>rate/5)throw new InvalidOperationException("收到异常音频缓冲，已停止。");
      if((flags&2)!=0)Array.Clear(raw,0,n*2);else Marshal.Copy(ptr,raw,0,n*2);
     }finally{capture.ReleaseBuffer(n);}
     last=now;
     double samplePeak=0;
     for(int j=0;j<n*2;j++)samplePeak=Math.Max(samplePeak,Math.Abs(raw[j])*acoustic);
     if(!(samplePeak<=1.75))throw new InvalidOperationException("检测到异常电平，已中止增音以保护输出。");
     level.Check();
     // A new, unattenuated stream inside the process tree must never be boosted.
     if(samplePeak>Math.Max(.004,meter*8.0)){
      if(++suspect>=3)throw new InvalidOperationException("应用的音频来源发生变化，已停止增音。");
      Array.Clear(raw,0,n*2);
     }else suspect=0;
     if(!gotAudio && samplePeak>1e-12 && suspect==0){gotAudio=true;e.Playing=true;e.Status="正在增音";}
     double g=Math.Max(1,Math.Min(4,e.Percent*.01));
     for(int i=0;i<n*2;i+=2){
      double f=1;
      if(fadeOut){
       f=Math.Max(0,(remaining-dsp.Delay-36)/(double)framesFade);
       f=f*f*(3-2*f);remaining--;
      }
      float l,r;dsp.Frame(raw[i]*acoustic,raw[i+1]*acoustic,g,f,out l,out r);
      raw[i]=l;raw[i+1]=r;
     }
     Send(n);
     meter*=Math.Pow(decay,n);
     if(now>=nextMeter){
      lastPeak=Math.Max(dsp.PeakOut,lastPeak*.80);red=Math.Max(red*.92,dsp.Reduction);
      e.Peak=(float)lastPeak;e.Input=(float)dsp.PeakIn;e.Reduction=(float)red;dsp.ResetMeters();nextMeter=now+35;
     }
     if(fadeOut && remaining<=0){
      int pad;output.GetCurrentPadding(out pad);Thread.Sleep(Math.Min(135,12+1000*pad/rate));return;
     }
     capture.GetNextPacketSize(out n);
    }
   }
  }
  public void Halt(){
   if(outStarted){try{output.Stop();}catch{}outStarted=false;}
   if(inStarted){try{input.Stop();}catch{}inStarted=false;}
  }
  public void Dispose(){
   Halt(); Core.Release(render);Core.Release(capture);Core.Release(output);Core.Release(input);ready.Dispose();
  }
 }
}

