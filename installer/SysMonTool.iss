; SysMonTool — инсталлятор (Inno Setup)
; Сборка: iscc installer\SysMonTool.iss (из publish/SysMonTool)

[Setup]
AppName=SysMonTool
AppVersion=1.0.0
AppVerName=SysMonTool 1.0.0
DefaultDirName={autopf}\SysMonTool
DefaultGroupName=SysMonTool
DisableProgramGroupPage=yes
OutputDir=installer\out
OutputBaseFilename=SysMonTool-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Пути относительно файла installer\SysMonTool.iss
Source: "..\publish\SysMonTool\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\SysMonTool.exe"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\SysMonTool.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\SysMonTool.exe"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, "&", "&&")}}"; Flags: nowait postinstall skipifsilent
