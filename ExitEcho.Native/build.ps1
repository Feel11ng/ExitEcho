param([Parameter(Mandatory)][string]$OutputDir,[ValidateSet('x64','x86')][string]$Arch='x64')
$ErrorActionPreference='Stop'
$vc=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vc){throw "MSVC not found"}
$vcbat=if($Arch -eq 'x64'){'vcvars64.bat'}else{'vcvars32.bat'}
$dest=(New-Item -ItemType Directory -Force $OutputDir).FullName
$temp=(New-Item -ItemType Directory -Force "$PSScriptRoot/obj/$Arch").FullName
$src="$PSScriptRoot/../ExitEcho.App"
$rows=foreach($f in Get-ChildItem "$src/Localization/strings.*.json"){
    $json=Get-Content $f.FullName -Raw -Encoding utf8 | ConvertFrom-Json
    $lang=$f.Name.Split('.')[1]
    $values=foreach($v in @($lang,$json.TrayOpen,$json.PauseMonitoring,$json.ResumeMonitoring,$json.TraySettings,$json.TrayExit)){
        if(!$v){throw $f.Name}
        'L"'+$v.Replace('\','\\').Replace('"','\"')+'"'
    }
    '{'+($values -join ',')+'},'
}
$rows | Set-Content "$temp/languages.h" -Encoding utf8
$source=Get-Content "$PSScriptRoot/../ExitEcho.Core/PassiveMonitor.cs" -Raw
$game=Get-Content "$PSScriptRoot/../ExitEcho.Core/GameMode.cs" -Raw
foreach($section in 'SystemNames','TestInfrastructureNames','Launchers'){
    $data=if($section -eq 'Launchers'){$game}else{$source}
    $list=[regex]::Match($data,"(?s) $section = [^{]+\{([^}]+)\}").Groups[1].Value
    if(!$list){throw $section}
    [regex]::Replace($list,'"([^"]+)"','L"$1"') | Set-Content "$temp/$section.h" -Encoding utf8
}
$version=([xml](Get-Content "$PSScriptRoot/../Directory.Build.props" -Raw)).Project.PropertyGroup.FileVersion
('static constexpr wchar_t appVersion[]=L"'+$version.Substring(0,$version.Length-2)+'";') | Set-Content "$temp/ExitEchoVersion.h" -Encoding ascii
$lines=@(
    ('1 ICON "'+($src+'/../assets/ExitEcho.ico').Replace('\','/')+'"'),
    '1 VERSIONINFO', ('FILEVERSION '+$version.Replace('.',',')), ('PRODUCTVERSION '+$version.Replace('.',',')),
    'BEGIN','BLOCK "StringFileInfo"','BEGIN','BLOCK "040904b0"','BEGIN',
    'VALUE "ProductName", "ExitEcho\0"', 'VALUE "FileDescription", "ExitEcho\0"',
    ('VALUE "FileVersion", "'+$version+'\0"'),('VALUE "ProductVersion", "'+$version.Substring(0,$version.Length-2)+'\0"'),
    'END','END','BLOCK "VarFileInfo"','BEGIN','VALUE "Translation", 0x409, 1200','END','END')
$lines | Set-Content "$temp/native.rc" -Encoding Unicode
Push-Location $temp
try {
    $cmd="call ""$vc\VC\Auxiliary\Build\$vcbat"" >nul && rc /nologo native.rc && cl /nologo /utf-8 /std:c++20 /EHsc /O2 /MT /W4 /guard:cf /I. ""$PSScriptRoot\Host.cpp"" native.res /link /SUBSYSTEM:WINDOWS /GUARD:CF user32.lib shell32.lib windowsapp.lib advapi32.lib /OUT:""$dest\ExitEcho.exe"""
    & cmd.exe /d /c $cmd
    if($LASTEXITCODE){throw 'Native build failed'}
}finally{Pop-Location}
