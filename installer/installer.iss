; 灵感管理 - Inno Setup 安装向导脚本（先用 build.ps1 发布到 publish\，再用 ISCC 编译）

#define AppName "灵感管理"
#define AppVersion "0.2.0"
#define AppPublisher "灵感管理"
#define AppExeName "InspirationManager.exe"
#define DataDirName "灵感管理"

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
RestartApplications=no
AppMutex=InspirationManager_SingleInstance_Mutex

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
DeleteDataTitle=Also delete my data
DeleteDataIntro=The following user data folder will be deleted together with the application:
DeleteDataDesc=It contains all inspiration, plan, solution and project items, recycled items and automatic backups. The application's traces in Windows caches and the registry will also be removed.
DeleteDataWarning=This cannot be undone. Clear the checkbox below if you want to keep your data.
DeleteDataCheckbox=Also delete my data, backups and usage traces (unrecoverable)
ButtonUninstall=Uninstall
ButtonCancel=Cancel
chinesesimplified.DeleteDataTitle=同时删除用户数据
chinesesimplified.DeleteDataIntro=卸载程序将同时删除以下用户数据文件夹：
chinesesimplified.DeleteDataDesc=其中包含全部灵感、计划、方案、项目、回收站条目与自动备份，并会清理本应用在系统缓存与注册表中的使用痕迹。
chinesesimplified.DeleteDataWarning=此操作不可恢复。如希望保留数据，请取消勾选下面的选项。
chinesesimplified.DeleteDataCheckbox=同时删除我的数据、备份与使用痕迹（不可恢复）
chinesesimplified.ButtonUninstall=卸载
chinesesimplified.ButtonCancel=取消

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
Type: dirifempty; Name: "{app}"

[Code]
var
  DeleteUserData: Boolean;

function HasSwitch(const Switch: String): Boolean;
var
  I: Integer;
begin
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Switch) = 0 then
    begin
      Result := True;
      Exit;
    end;
  Result := False;
end;

procedure RemoveRegValueIn(const Key, Value: String);
begin
  if RegValueExists(HKEY_CURRENT_USER, Key, Value) then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, Key, Value);
    Log('Removed registry value: ' + Key + ' -> ' + Value);
  end;
end;

procedure RemoveRegistryTraces;
var
  ExePath, UninstPath, MuiKey: String;
  Names: TArrayOfString;
  I: Integer;
begin
  ExePath := ExpandConstant('{app}\{#AppExeName}');
  UninstPath := ExpandConstant('{app}\unins000.exe');
  MuiKey := 'Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache';
  if RegGetValueNames(HKEY_CURRENT_USER, MuiKey, Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if (Pos(LowerCase(ExePath), LowerCase(Names[I])) = 1) or
         (Pos(LowerCase(UninstPath), LowerCase(Names[I])) = 1) then
        RegDeleteValue(HKEY_CURRENT_USER, MuiKey, Names[I]);
  RemoveRegValueIn('Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\AppSwitched', ExePath);
  RemoveRegValueIn('Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\AppSwitched', UninstPath);
  RemoveRegValueIn('Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store', ExePath);
  RemoveRegValueIn('Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers', ExePath);
end;

procedure RemoveDirIfExists(const Path: String);
begin
  if DirExists(Path) then
    if not DelTree(Path, True, True, True) then
      Log('Failed to delete: ' + Path);
end;

procedure DeleteUserDataAndTraces;
begin
  RemoveDirIfExists(ExpandConstant('{userappdata}\{#DataDirName}'));
  RemoveDirIfExists(ExpandConstant('{localappdata}\{#DataDirName}'));
  if GetEnv('TEMP') <> '' then
    RemoveDirIfExists(AddBackslash(GetEnv('TEMP')) + '.net\InspirationManager');
  RemoveRegistryTraces;
end;

function ShowDeleteDataDialog: Boolean;
var
  Form: TSetupForm;
  Heading, Body: TNewStaticText;
  CheckBox: TNewCheckBox;
  ContinueButton, CancelButton: TNewButton;
  ButtonWidth: Integer;
begin
  Form := CreateCustomForm(ScaleX(480), ScaleY(300), False, False);
  try
    Form.Caption := CustomMessage('DeleteDataTitle');

    Heading := TNewStaticText.Create(Form);
    Heading.Parent := Form;
    Heading.SetBounds(ScaleX(18), ScaleY(16), ScaleX(444), ScaleY(24));
    Heading.AutoSize := False;
    Heading.WordWrap := True;
    Heading.Caption := CustomMessage('DeleteDataTitle');
    Heading.Font.Size := MulDiv(Heading.Font.Size, 12, 9);
    Heading.Font.Style := [fsBold];
    Heading.AdjustHeight;

    Body := TNewStaticText.Create(Form);
    Body.Parent := Form;
    Body.Left := ScaleX(18);
    Body.Top := Heading.Top + Heading.Height + ScaleY(12);
    Body.Width := ScaleX(444);
    Body.AutoSize := False;
    Body.WordWrap := True;
    Body.Caption := CustomMessage('DeleteDataIntro') + #13#10 +
      ExpandConstant('{userappdata}\{#DataDirName}') + #13#10#13#10 +
      CustomMessage('DeleteDataDesc') + #13#10#13#10 +
      CustomMessage('DeleteDataWarning');
    Body.AdjustHeight;

    CheckBox := TNewCheckBox.Create(Form);
    CheckBox.Parent := Form;
    CheckBox.SetBounds(ScaleX(18), Body.Top + Body.Height + ScaleY(14), ScaleX(444), ScaleY(24));
    CheckBox.Caption := CustomMessage('DeleteDataCheckbox');
    CheckBox.Checked := True;

    ButtonWidth := Form.CalculateButtonWidth([CustomMessage('ButtonUninstall'), CustomMessage('ButtonCancel')]);
    CancelButton := TNewButton.Create(Form);
    CancelButton.Parent := Form;
    CancelButton.Caption := CustomMessage('ButtonCancel');
    CancelButton.SetBounds(Form.ClientWidth - ScaleX(16) - ButtonWidth, Form.ClientHeight - ScaleY(23 + 14), ButtonWidth, ScaleY(23));
    CancelButton.ModalResult := mrCancel;
    CancelButton.Cancel := True;

    ContinueButton := TNewButton.Create(Form);
    ContinueButton.Parent := Form;
    ContinueButton.Caption := CustomMessage('ButtonUninstall');
    ContinueButton.SetBounds(CancelButton.Left - ScaleX(8) - ButtonWidth, CancelButton.Top, ButtonWidth, ScaleY(23));
    ContinueButton.ModalResult := mrOk;
    ContinueButton.Default := True;
    Form.ActiveControl := ContinueButton;

    Result := Form.ShowModal() = mrOk;
    DeleteUserData := Result and CheckBox.Checked;
  finally
    Form.Free;
  end;
end;

function InitializeUninstall(): Boolean;
begin
  DeleteUserData := False;
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  case CurUninstallStep of
    usAppMutexCheck:
      if UninstallSilent then
        DeleteUserData := HasSwitch('/DELETEDATA')
      else if not ShowDeleteDataDialog then
        Abort;
    usPostUninstall:
      if DeleteUserData then DeleteUserDataAndTraces;
  end;
end;
