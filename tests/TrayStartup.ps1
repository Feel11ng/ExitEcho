param([Parameter(Mandatory)][string]$ExePath)
$ErrorActionPreference="Stop"
if(Get-Process ExitEcho,ExitEcho.UI -ErrorAction SilentlyContinue){throw 'running'}
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class TrayTest {
 [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr value);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetMenuString(IntPtr menu,uint pos,System.Text.StringBuilder text,int max,uint flags);
 public static string PauseLabel(IntPtr window){
 IntPtr menu;
 var text=new System.Text.StringBuilder(256);
 if(SendMessageTimeout(window,0x1e1,IntPtr.Zero,IntPtr.Zero,2,1000,out menu)==IntPtr.Zero ||
 GetMenuString(menu,1,text,256,0x400)==0)throw new Exception("menu label");
 return text.ToString();
 }
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,int id,IntPtr wp,IntPtr lp);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr a, IntPtr prev,string c,string name);
 [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
 public static IntPtr Find(int pid, string c,string text){
 IntPtr h=IntPtr.Zero;
 while((h=FindWindowEx(IntPtr.Zero,h,c,text))!=IntPtr.Zero){
 int owner; if(GetWindowThreadProcessId(h,out owner)!=0 && owner==pid)return h;}
 return IntPtr.Zero;
 }
}
'@
$exe=Get-Item -LiteralPath $ExePath
$native=Test-Path (Join-Path $exe.DirectoryName 'ExitEcho.UI.exe')
function Get-ExitEchoView {
 if(!$native){$p.Refresh();return $p}
 $view=Get-Process ExitEcho.UI -ErrorAction Stop
 if(@($view).Count -ne 1 -or $view.Path -ne (Join-Path $exe.DirectoryName 'ExitEcho.UI.exe')){throw 'unexpected worker'}
 return $view
}
$p=Start-Process -FilePath $exe.FullName -WindowStyle Hidden -PassThru
function Test-ExitEchoTrayMenu($index){
 [void][TrayTest]::PostMessage($tray,0x8001,1,0x205)
 Start-Sleep -Milliseconds 400
 $m=[TrayTest]::Find($p.Id,'#32768',$null)
 if($m -eq 0){throw 'no menu'}
 $script:label=[TrayTest]::PauseLabel($m)
 [void][TrayTest]::PostMessage($tray,0x100,0x28,0); Start-Sleep -Milliseconds 150
 for($i=0;$i -lt $index;$i++){[void][TrayTest]::PostMessage($tray,0x100,0x28,0); Start-Sleep -Milliseconds 150}
 [void][TrayTest]::PostMessage($tray,0x100,0x0d,0)
 Start-Sleep -Milliseconds 650
}
try{
 Start-Sleep -Seconds 3
 $tray=[TrayTest]::Find($p.Id,'Static','ExitEcho.Tray')
 if($tray -eq 0){throw 'no shell tray'}
 "Native tray OK"
 Test-ExitEchoTrayMenu 1
 $pause=$script:label
 Test-ExitEchoTrayMenu 1
 if($pause -eq $script:label){throw 'pause label unchanged'}
 $p.Refresh()
 if($p.MainWindowHandle -ne 0 -or ($p.Modules.ModuleName -match 'PresentationNative|wpfgfx')){throw 'premature UI'}
 if($native -and (($p.Modules.ModuleName -match 'coreclr|clrjit') -or (Get-Process ExitEcho.UI -ErrorAction SilentlyContinue))){throw 'runtime loaded in tray'}
 "PASS pause/resume without WPF"
 $second=Start-Process -FilePath $exe.FullName -WindowStyle Hidden -PassThru
 if(!$second.WaitForExit(5000) -or $second.ExitCode -ne 0){throw 'second instance'}
 Start-Sleep -Milliseconds 1500
 $ui=Get-ExitEchoView
 if($ui.MainWindowHandle -eq 0 -or !$ui.Responding){throw 'activation failed'}
 "PASS second launch activates original instance"
 [void][TrayTest]::PostMessage($ui.MainWindowHandle,16,0,0)
 if($native){
    if(!$ui.WaitForExit(5500)){throw "UI retained"}
    if($p.HasExited){throw "monitor stopped with UI"}
    "PASS UI unloaded, native monitor stayed active"
 }else{Start-Sleep -Milliseconds 500}
 foreach($msg in @(0x202,0x203)){
 [void][TrayTest]::PostMessage($tray,0x8001,1,$msg)
 Start-Sleep -Milliseconds 1900
 $ui=Get-ExitEchoView
 if($ui.MainWindowHandle -eq 0 -or !$ui.Responding){throw 'click failed'}
 "click $msg $($ui.MainWindowTitle)"
 [void][TrayTest]::PostMessage($ui.MainWindowHandle,16,0,0)
 Start-Sleep -Milliseconds 750
 $ui=Get-ExitEchoView
 if($ui.MainWindowHandle -ne 0){throw 'closing'}
 }
 Test-ExitEchoTrayMenu 2
 if($pause -ne $script:label){throw "resume failed"}
 Start-Sleep -Milliseconds 900
 $ui=Get-ExitEchoView
 if($ui.MainWindowHandle -eq 0 -or !$ui.Responding){throw "settings failed menu=$([TrayTest]::Find($p.Id, '#32768', $null)) exited=$($p.HasExited)"}
 "Menu opens window"
 [void][TrayTest]::PostMessage($ui.MainWindowHandle,16,0,0)
 Start-Sleep -Milliseconds 500
 Test-ExitEchoTrayMenu 3
 if(!$p.WaitForExit(5000) -or $p.ExitCode -ne 0){throw 'exit failed'}
 if($native -and (Get-Process ExitEcho.UI -ErrorAction SilentlyContinue)){throw 'UI left running'}
 'Menu exit OK'
}finally{if(!$p.HasExited){$p.Kill();$p.WaitForExit()}}



