param([string]$Arch='x64',[string[]]$Cases=@('timeout','cancel','invalid','recover'))
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$src=(Get-Content "$PSScriptRoot/TrayStartup.ps1" -Raw)
. ([scriptblock]::Create($src.Substring($src.IndexOf('Add-Type'),$src.IndexOf('$exe=Get-Item')-$src.IndexOf('Add-Type'))))
foreach($case in $Cases){
 if(Get-Process ExitEcho* -ErrorAction SilentlyContinue){throw 'test collision'}
 $dir="$root/work/retry-$([guid]::NewGuid().ToString('N'))"
 Copy-Item "$root/release/ExitEcho-v1.0.2-win-$Arch" $dir -Recurse
 $m="$dir/Maintenance"
 dotnet build "$PSScriptRoot/RetryProbe" -o $m -c Release -p:NuGetAudit=false |Out-Null
 if($LASTEXITCODE){throw 'probe'}
 Set-Content "$m/scenario" $case
 Set-Content "$m/enabled" '1'
 $p=Start-Process "$dir/ExitEcho.exe" -WindowStyle Hidden -PassThru
 try{
  Start-Sleep 2
  $tray=[TrayTest]::Find($p.Id,'Static','ExitEcho.Tray')
  if(!$tray){throw 'no tray'}
  [void][TrayTest]::PostMessage($tray,0x113,4,0)
  Start-Sleep 2
  if(!(Test-Path "$m/calls")){throw 'no initial check'}
  if($case -eq 'cancel'){Remove-Item -LiteralPath "$m/enabled"}
  Start-Sleep -Seconds $(if($case -eq 'timeout'){80}else{18})
  $calls=@(Get-Content "$m/calls")
  $expected=@{timeout=3;cancel=1;invalid=1;recover=2}[$case]
  if($calls.Count -ne $expected){throw "$case calls $($calls.Count)"}
  $delays=for($i=1;$i -lt $calls.Count;$i++){[long]$calls[$i]-[long]$calls[$i-1]}
  if($expected -ge 2 -and @($delays)[0] -lt 15000){throw 'early retry'}
  if($expected -eq 3 -and $delays[1] -lt 60000){throw 'early last retry'}
  "PASS $Arch $case count $expected delays(ms) $delays"
 }finally{
  if($tray -and !$p.HasExited){[void][TrayTest]::PostMessage($tray,16,0,0);if(!$p.WaitForExit(6000)){throw 'tray exit'}}
 }
}
