param([Parameter(Mandatory)][string]$ExePath)
$ErrorActionPreference='Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ResourceTest {
 [StructLayout(LayoutKind.Sequential)] struct Basic {
 public long processTime,jobTime;
 public uint flags;
 public UIntPtr minimum,maximum;
 public uint count;
 public UIntPtr affinity;
 public uint priority,scheduling;
 }
 [StructLayout(LayoutKind.Sequential)] struct Extended {
 public Basic basic;
 public ulong read,write,other,readBytes,writeBytes,otherBytes;
 public UIntPtr perProcess,total,peakProcess,peak;
 }
 [DllImport("kernel32",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr attr,string name);
 [DllImport("kernel32",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int type,ref Extended data,int size);
 [DllImport("kernel32",SetLastError=true)] static extern bool QueryInformationJobObject(IntPtr job,int type,out Extended data,int size,IntPtr len);
 [DllImport("kernel32",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
 public static IntPtr Limit(IntPtr process){
 var j=CreateJobObject(IntPtr.Zero,null);
 var info=new Extended();
 info.basic.flags=0x200|0x10;
 info.basic.affinity=new UIntPtr(1);
 info.total=new UIntPtr(192*1024*1024);
 if(j==IntPtr.Zero || !SetInformationJobObject(j,9,ref info,Marshal.SizeOf(info)) ||
    !AssignProcessToJobObject(j,process)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
 return j;
 }
 public static ulong Peak(IntPtr j){
 Extended data;
 if(!QueryInformationJobObject(j,9,out data,Marshal.SizeOf(typeof(Extended)),IntPtr.Zero))throw new Exception("query job");
 return data.peak.ToUInt64();
 }
}
'@
# Apply the test limits to the fixture and its future UI workers only.
$env:DOTNET_GCHeapHardLimit="6000000"
$body=Get-Content "$PSScriptRoot/TrayStartup.ps1" -Raw
$body=$body.Replace('function Test-ExitEchoTrayMenu($index){','$job=[ResourceTest]::Limit($p.Handle)' + [Environment]::NewLine + 'function Test-ExitEchoTrayMenu($index){')
$body=$body.Replace("'Menu exit OK'",'"PASS 1 logical CPU, 192 MiB job limit, 96 MiB GC limit. Peak job commit $([math]::Round([ResourceTest]::Peak($job)/1MB,2)) MiB";[void][ResourceTest]::CloseHandle($job)')
& ([scriptblock]::Create($body)) -ExePath $ExePath
