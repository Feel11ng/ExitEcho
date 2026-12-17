# ExitEcho 1.0 distribution

Build both portable folders with ExitEcho.Native/publish.ps1. From the repository root in PowerShell 7 with Inno Setup 6, run packaging/Build.ps1 -Arch x64 -Sign and repeat for x86. Use -Compiler for an alternate ISCC.exe path. The build publishes the installed-only maintenance tool separately. Start with clean trusted payloads. For Authenticode, sign binaries before packaging and sign installers before the final metadata signing step. Run Sign.ps1 again after any installer signature changes. These local 1.0.3 binaries have no Authenticode signature.

Sign.ps1 uses the RSA-PSS release key protected with DPAPI in %LOCALAPPDATA%/ExitEcho.ReleaseKeys/stable-v1.dpapi. Keep it private and backed up securely with its Windows account. The public key is ExitEcho.App/UpdateKey.txt. Initialize a new key only for a new channel with a new trusted client.

Run dotnet run --project tests/ReleaseChecks -c Release -- release/setup-1.0.3 and dotnet run --project tests/UpdateTests -c Release from the repository root. UpdateTests also needs the previous 1.0.2 portable builds under release. For hardware qualification use tests/Test-Windows.ps1 -ExePath <extracted ExitEcho.exe> in a clean interactive account on Windows 10 and 11. Check tray, startup, settings, game mode, both animation paths, upgrade and removal on low-memory hardware. Windows 10 and actual low-memory hardware are pending.

After release approval, attach all eight files in release/setup-1.0.3 unchanged to the stable GitHub release for Feel11ng/ExitEcho. For each of x64 and x86 include ExitEcho-Setup-ARCH.exe, ExitEcho-ARCH.feed, ExitEcho-ARCH.zip and ExitEcho-ARCH.bundle. Verify the public latest/download endpoints and test with an older opted-in installed client. No publication is performed by these scripts.

Install 1.0.3 manually once. The portable client supports manual updates. The installed client can opt in to background checks. The host calls the helper on enable, after startup and daily. A newer verified ZIP is staged until tray exit. On next launch check the application version in About. Setup maintains the separate helper. On launch the native host refreshes the matching per-user Windows app entry. Use Setup for helper changes, payload layout changes or manual repair. Keep the previous installer for recovery.

## Feelven setup

The native skin is a 32-bit C++ DLL for the Inno Setup 6 Windows wizard on both target architectures. Build with MSVC x86 tools and the Windows SDK. Mark.png and Type.png are rendered from assets/feelven/feelven.svg. Setup embeds them and the skin only in the installer. The installed tray and portable files do not load this library.

Use the secondary action to choose a folder and shortcuts in the standard wizard. /CLASSIC=1 starts that wizard directly. /LANG=russian or another supported language overrides automatic detection. High contrast and silent setup bypass the skin. With client area animations disabled the screen updates without motion. The existing update service continues to stage packages in the background.
