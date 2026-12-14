#define AppName "DualDesk Server"
#define AppVersion "0.1.0"
#define AppPublisher "DualDesk"
#define AppExeName "DualDesk.Server.exe"

[Setup]
AppId={{A4F5F199-AEAD-4A92-A121-27D2A4D7B84F}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\DualDesk
DefaultGroupName=DualDesk
DisableProgramGroupPage=yes
OutputDir=output
OutputBaseFilename=DualDesk-Server-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#AppExeName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\DualDesk Server"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\DualDesk Server"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""DualDesk Control"""; Flags: runhidden waituntilterminated ignoreexitcode
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""DualDesk Control"" dir=in action=allow protocol=TCP localport=47821 remoteip=localsubnet profile=any"; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExeName}"; Description: "Launch DualDesk Server"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""DualDesk Control"""; Flags: runhidden waituntilterminated ignoreexitcode
