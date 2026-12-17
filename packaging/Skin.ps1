param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$vc=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vc){throw "MSVC not found"}
Push-Location $Destination
try {
 $cmd="call ""$vc\VC\Auxiliary\Build\vcvars32.bat"" >nul && cl /nologo /utf-8 /std:c++20 /EHsc /O2 /MT /W4 /LD /guard:cf ""$PSScriptRoot\Feelven.cpp"" /link /GUARD:CF user32.lib gdi32.lib gdiplus.lib dwmapi.lib /OUT:Feelven.dll"
 & cmd.exe /d /c $cmd
 if($LASTEXITCODE){throw 'Setup UI build failed'}
}finally{Pop-Location}
