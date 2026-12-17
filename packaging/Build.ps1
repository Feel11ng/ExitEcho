param([ValidateSet("x64","x86")]$Arch="x64",[string]$Compiler="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",[switch]$Sign)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$version=([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$payload="$root/release/ExitEcho-v$version-win-$Arch"
$dest=(New-Item -ItemType Directory -Force "$root/release/setup-$version").FullName
foreach($file in 'ExitEcho.exe','ExitEcho.UI.exe'){
 if((Get-Item "$payload/$file").VersionInfo.FileVersion -ne "$version.0"){throw 'Publish the matching version first'}
}
$helper="$root/ExitEcho.Update/obj/package-$Arch"
& dotnet publish "$root/ExitEcho.Update" -c Release -r "win-$Arch" --self-contained true -p:PublishSingleFile=true -p:NuGetAudit=false -o $helper
if($LASTEXITCODE){throw 'Maintenance build failed'}
& "$PSScriptRoot/Skin.ps1" -Destination $helper
& $Compiler "/DHelper=$helper" /Qp "/DVersion=$version" "/DArch=$Arch" "/DPayload=$payload" "/DDest=$dest" "$PSScriptRoot/ExitEcho.iss"
if($LASTEXITCODE){throw 'Installer compilation failed'}
Compress-Archive -Path "$payload/*" -DestinationPath "$dest/ExitEcho-$Arch.zip" -Force
if($Sign){ & "$PSScriptRoot/Sign.ps1" -Setup "$dest/ExitEcho-Setup-$Arch.exe" -Arch $Arch }
