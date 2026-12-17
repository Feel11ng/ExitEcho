# PowerShell 7. The private key never goes into the repository or release files.
param([switch]$Initialize,[string]$Setup,[ValidateSet('x64','x86')]$Arch='x64')
$ErrorActionPreference='Stop'
$keyDir=Join-Path $env:LOCALAPPDATA 'ExitEcho.ReleaseKeys'
$key=Join-Path $keyDir 'stable-v1.dpapi'
$public=Join-Path $PSScriptRoot '../ExitEcho.App/UpdateKey.txt'
$rsa=[Security.Cryptography.RSA]::Create(3072)
try {
 if($Initialize){
    if((Test-Path $key) -or (Test-Path $public)){throw 'Key already initialized'}
    New-Item -ItemType Directory -Force $keyDir | Out-Null
    $sealed=[Security.Cryptography.ProtectedData]::Protect($rsa.ExportPkcs8PrivateKey(),$null,'CurrentUser')
    [IO.File]::WriteAllBytes($key,$sealed)
    [Convert]::ToBase64String($rsa.ExportSubjectPublicKeyInfo()) | Set-Content $public -Encoding ascii
    return
 }
 $raw=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($key),$null,'CurrentUser')
 $used=0
 $rsa.ImportPkcs8PrivateKey($raw,[ref]$used)
 if([Convert]::ToBase64String($rsa.ExportSubjectPublicKeyInfo()) -cne (Get-Content $public -Raw).Trim()){throw 'Wrong key'}
 $file=Get-Item -LiteralPath $Setup
 $version=([xml](Get-Content "$PSScriptRoot/../Directory.Build.props" -Raw)).Project.PropertyGroup.Version
 if($file.Name -cne "ExitEcho-Setup-$Arch.exe" -or $file.VersionInfo.FileVersion.Trim() -ne "$version.0"){throw 'Check setup version and architecture'}
 $body="$version|$Arch|$((Get-FileHash $file.FullName).Hash)"
 $sig=$rsa.SignData([Text.Encoding]::ASCII.GetBytes($body),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pss)
 "$body|$([Convert]::ToBase64String($sig))" | Set-Content "$($file.DirectoryName)/ExitEcho-$Arch.feed" -Encoding ascii
 $zip=Get-Item "$($file.DirectoryName)/ExitEcho-$Arch.zip"
 $body="ExitEcho-bundle-v1|$version|$Arch|$((Get-FileHash $zip.FullName).Hash)"
 $sig=$rsa.SignData([Text.Encoding]::ASCII.GetBytes($body),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pss)
 "$body|$([Convert]::ToBase64String($sig))" | Set-Content "$($file.DirectoryName)/ExitEcho-$Arch.bundle" -Encoding ascii
}finally{$rsa.Dispose()}
