; 灵感管理 - Inno Setup 安装向导脚本
; 用法：先用 build.ps1 发布到 publish\ 目录，再用 ISCC 编译本脚本。

#define AppName "灵感管理"
#define AppVersion "0.2.0"
#define AppPublisher "灵感管理"
#define AppExeName "InspirationManager.exe"

[Setup]
AppId={{7B2E8D4A-1C9F-4E3B-9A6D-2F5C8E1B7D3A}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=灵感管理-{#AppVersion}-安装版
SetupIconFile=..\InspirationManager\Assets\icon.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "立即启动 {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; 卸载不删除用户数据（%APPDATA%\灵感管理），保留 data.json 与备份
Type: dirifempty; Name: "{app}"
