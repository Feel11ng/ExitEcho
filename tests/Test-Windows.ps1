param([Parameter(Mandatory)][string]$ExePath)
$ErrorActionPreference='Stop'
$os=Get-CimInstance Win32_OperatingSystem
$cpu=Get-CimInstance Win32_Processor|Select-Object -First 1
"OS $($os.Caption) build $($os.BuildNumber) RAM $([Math]::Round($os.TotalVisibleMemorySize/1024)) MiB logical CPUs $($cpu.NumberOfLogicalProcessors)"
if([int]$os.BuildNumber -lt 17763){throw 'Windows 10 1809 or newer required'}
$exe=Get-Item -LiteralPath $ExePath
"Host version $($exe.VersionInfo.FileVersion)"
if(!(Test-Path -LiteralPath (Join-Path $exe.DirectoryName 'ExitEcho.UI.exe'))){throw 'Extract the full folder first'}
& "$PSScriptRoot/TrayStartup.ps1" -ExePath $exe.FullName
"PASS interactive Windows tray test"
