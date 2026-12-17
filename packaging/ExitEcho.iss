[Setup]
AppId=ExitEcho-{#Arch}
AppName=ExitEcho
AppVersion={#Version}
AppVerName=ExitEcho {#Version} ({#Arch})
AppPublisher=Feelven (Feel11ng)
AppPublisherURL=https://github.com/Feel11ng/ExitEcho
AppSupportURL=https://github.com/Feel11ng/ExitEcho/issues
VersionInfoVersion={#Version}.0
VersionInfoProductVersion={#Version}
DefaultDirName={localappdata}\Programs\ExitEcho-{#Arch}
PrivilegesRequired=lowest
MinVersion=10.0.17763
#if Arch == "x64"
ArchitecturesAllowed=x64compatible
#endif
DisableProgramGroupPage=yes
DisableDirPage=no
WizardStyle=modern
ShowLanguageDialog=no
SetupIconFile=..\assets\ExitEcho.ico
UninstallDisplayIcon={app}\ExitEcho.exe
AppMutex=Local\ExitEcho.Gui
CloseApplications=no
RestartApplications=no
Compression=lzma2/fast
SolidCompression=yes
OutputDir={#Dest}
OutputBaseFilename=ExitEcho-Setup-{#Arch}
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
[Files]
Source: "Studio.png"; Flags: dontcopy
Source: "{#Helper}\Feelven.dll"; Flags: dontcopy
Source: "..\assets\icon-source.png"; Flags: dontcopy
Source: "{#Helper}\ExitEcho.Update.exe"; DestDir: "{app}\Maintenance"; Flags: ignoreversion
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion
[UninstallDelete]
Type: files; Name: "{app}\Maintenance\enabled"
Type: files; Name: "{app}\Maintenance\checked"
Type: files; Name: "{app}\Maintenance\ready.txt"
Type: files; Name: "{app}\Maintenance\ready.tmp"
Type: files; Name: "{app}\Maintenance\error.txt"
Type: files; Name: "{app}\Maintenance\package.zip"
Type: files; Name: "{app}\Maintenance\package.tmp"
Type: dirifempty; Name: "{app}\Maintenance"
[Icons]
Name: "{userprograms}\ExitEcho ({#Arch})"; Filename: "{app}\ExitEcho.exe"
Name: "{userdesktop}\ExitEcho ({#Arch})"; Filename: "{app}\ExitEcho.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\ExitEcho.exe"; Description: "{cm:LaunchProgram,ExitEcho}"; Flags: nowait postinstall skipifsilent
[Code]
#include "Skin.iss"
procedure CurUninstallStepChanged(Step: TUninstallStep);
var Value: String;
begin
  if (Step = usUninstall) and RegQueryStringValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','ExitEcho',Value)
    and (CompareText(Value, '"' + ExpandConstant('{app}\ExitEcho.exe') + '"') = 0) then
    RegDeleteValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','ExitEcho');
end;
