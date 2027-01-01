using System;
using System.Runtime.InteropServices;
using System.Diagnostics;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class MMDeviceEnumerator {}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal interface IDevices {
 void EnumAudioEndpoints(int flow,uint mask,out IDeviceList list);
 void GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal interface IDeviceList {
 void GetCount(out uint count);
 void Item(uint i,out IDevice device);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal interface IDevice {
 void Activate(ref Guid iid,int clsctx,IntPtr param,[MarshalAs(UnmanagedType.IUnknown)] out object obj);
 void OpenPropertyStore(int mode,out IProperties props);
 void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
internal interface IProperties {
 void Unused0(); void Unused1();
 void GetValue(ref PropKey key, out PropVariant value);
}
[StructLayout(LayoutKind.Sequential)] internal struct PropKey { public Guid guid; public uint id; }
[StructLayout(LayoutKind.Explicit, Size=24)] internal struct PropVariant {
 [FieldOffset(0)]public ushort vt;
 [FieldOffset(8)] public IntPtr data;
 [DllImport("ole32.dll")] internal static extern int PropVariantClear(ref PropVariant value);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("77aa99a0-1bd6-484f-8bc7-2c654c9a9b6f")]
internal interface IManager {
 void Unused0(); void Unused1(); void GetSessionEnumerator(out ISessions sessions);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("e2f5bb11-0570-40ca-acdd-3aa01277dee8")]
internal interface ISessions {
 void GetCount(out int n);
 void GetSession(int i,[MarshalAs(UnmanagedType.IUnknown)]out object session);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
internal interface IControl {
 void GetState(out int state);
 void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)]out string name);
 void Unused2();void Unused3();void Unused4();void Unused5();void Unused6();void Unused7();void Unused8();
 void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
 void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
 [PreserveSig]int GetProcessId(out uint pid);
 [PreserveSig]int IsSystemSoundsSession();
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("87ce5498-68d6-44e5-9215-6da47ef883d8")]
internal interface IVolume {
 void SetMasterVolume(float v,ref Guid context);
 void GetMasterVolume(out float level);
 void Unused2(); void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
internal interface IMeter {
 void GetPeakValue(out float peak);
}
internal static class Core {
 public static void Release(object obj){if(obj!=null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);}
 public static string Read(IProperties p,string fmt,uint id){
  var key = new PropKey{guid=new Guid(fmt),id=id}; PropVariant value;
  p.GetValue(ref key,out value);
  try{return value.vt==31 ? Marshal.PtrToStringUni(value.data) : "";}
  finally { PropVariant.PropVariantClear(ref value); }
 }
 public static string Name(IDevice dev){
  IProperties props; dev.OpenPropertyStore(0,out props);
  try { return Read(props,"a45c254e-df1c-4efd-8020-67d146a850e0",14); } finally { Release(props); }
 }
 public static object Open(IDevice d,Type t){
  object o; Guid id=t.GUID; d.Activate(ref id,23,IntPtr.Zero,out o); return o;
 }
}


