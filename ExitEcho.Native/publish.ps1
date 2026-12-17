param([Parameter(Mandatory)][string]$OutputDir,[ValidateSet('x64','x86')][string]$Arch='x64')
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$dest=(New-Item -ItemType Directory -Force $OutputDir).FullName
$stage="$PSScriptRoot/obj/managed-$Arch"
& dotnet publish "$root/ExitEcho.App" -r "win-$Arch" -c Release --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:PublishReadyToRunComposite=false -p:NuGetAudit=false -o $stage
if($LASTEXITCODE){throw 'UI publish failed'}
& "$PSScriptRoot/build.ps1" -OutputDir $dest -Arch $Arch
Copy-Item -LiteralPath "$stage/ExitEcho.exe" -Destination "$dest/ExitEcho.UI.exe" -Force
Copy-Item "$stage/*.dll" $dest -Force
if($Arch -eq 'x64' -and !(Test-Path "$stage/ExitEcho.Motion.dll")){throw 'Missing x64 motion library'}
Copy-Item "$root/README.md","$root/CHANGELOG.md","$root/THIRD_PARTY_NOTICES.md","$root/LICENSE" $dest -Force
