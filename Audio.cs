using System;
using System.Runtime.InteropServices;
using System.Threading;

[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IClient {
 void Initialize(int share, uint flags,long duration,long period,ref Format fmt,ref Guid session);
 void GetBufferSize(out int size);
 void GetStreamLatency(out long latency);
 void GetCurrentPadding(out int padding);
 void Skip4();
 void GetMixFormat(out IntPtr fmt);
 void GetDevicePeriod(out long norm,out long min);
 void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr handle);
 void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object service);
}
[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICapture {
 void GetBuffer(out IntPtr ptr, out int n, out uint flags, out ulong frames,out ulong ticks);
 void ReleaseBuffer(int n);
 void GetNextPacketSize(out int n);
}
[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IRender {
 void GetBuffer(int n,out IntPtr ptr);
 void ReleaseBuffer(int n,uint flags);
}
[StructLayout(LayoutKind.Sequential,Pack=2)]
internal struct Format {
 public ushort format,channels;
 public int rate,byteRate;
 public ushort align,bits,extra;
 public static Format Stereo(int r){return new Format{ format=3,channels=2,rate=r,byteRate=r*8,align=8,bits=32,extra=0 };}
}
[ComImport,Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOperation {
 void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object result);
}
[ComVisible(true),Guid("41D949AB-9862-444A-80F6-C261334DA5EB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IComplete {
 [PreserveSig]int ActivateCompleted(IOperation operation);
}
[ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAgile {}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class Activation:IComplete,IAgile {
 [StructLayout(LayoutKind.Explicit,Size=24)] struct Blob{
  [FieldOffset(0)]public ushort vt;
  [FieldOffset(8)]public int len;
  [FieldOffset(16)]public IntPtr p;
 }
 [DllImport("Mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern int ActivateAudioInterfaceAsync(string path,ref Guid iid,ref Blob prop,IComplete handler,out IOperation op);
 ManualResetEvent done=new ManualResetEvent(false);
 object instance;
 Exception error;
 public int ActivateCompleted(IOperation op){
  try { int hr; op.GetActivateResult(out hr,out instance); Marshal.ThrowExceptionForHR(hr); }
  catch(Exception e){error=e;}finally{done.Set();}
  return 0;
 }
 internal static IClient ProcessAudio(int pid){
  var cb=new Activation();
  Guid id=typeof(IClient).GUID;
  var b=new Blob{vt=65,len=12,p=Marshal.AllocCoTaskMem(12)};
  IOperation op=null;
  try{
   Marshal.WriteInt32(b.p,0,1);Marshal.WriteInt32(b.p,4,pid);Marshal.WriteInt32(b.p,8,0);
   int hr=ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref id,ref b,cb,out op);
   Marshal.ThrowExceptionForHR(hr);
   if(!cb.done.WaitOne(4500))throw new TimeoutException("等待 Windows 音频服务超时。");
   if(cb.error!=null)throw cb.error;
   return (IClient)cb.instance;
  }finally{Marshal.FreeCoTaskMem(b.p);Core.Release(op);GC.KeepAlive(cb);}
 }
 internal static T Service<T>(IClient c) where T:class { Guid id=typeof(T).GUID;object o;c.GetService(ref id,out o);return (T)o; }
}
