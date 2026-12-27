[Setup]
AppId={{5E8E9B3C-E12A-4837-AC77-00CCFCB8294F}
AppName=Verge 优选
AppVersion=4.0.2
AppVerName=Verge 优选 4.0.2
AppPublisher=Verge 优选
DefaultDirName={localappdata}\Programs\VergeQuality4
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=app.ico
UninstallDisplayIcon={app}\VergeQuality4.exe
DisableProgramGroupPage=yes
DisableDirPage=yes
VersionInfoVersion=4.0.2.0
VersionInfoDescription=Verge 优选 4.0.2 Windows x64
WizardStyle=modern
OutputDir=out
OutputBaseFilename=VergeQuality-4.0-Setup
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UsePreviousAppDir=yes
ChangesAssociations=no
SetupLogging=no

[Languages]
Name: "zhCN"; MessagesFile: "ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "out\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "YamlDotNet-LICENSE.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "ChineseSimplified-LICENSE.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\DISCLAIMER.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Verge 优选"; Filename: "{app}\VergeQuality4.exe"
Name: "{userdesktop}\Verge 优选"; Filename: "{app}\VergeQuality4.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\VergeQuality4.exe"; Description: "{cm:LaunchProgram,Verge 优选}"; Flags: postinstall nowait skipifsilent

[Code]
function Control(Arg: String): Boolean;
var
  Code: Integer;
  FileName: String;
begin
  FileName := ExpandConstant('{app}\VergeQuality4.exe');
  if not FileExists(FileName) then begin
    Result := not FileExists(ExpandConstant('{localappdata}\VergeQuality4\managed.json'));
    exit;
  end;
  Result := Exec(FileName, Arg, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{5E8E9B3C-E12A-4837-AC77-00CCFCB8294F}_is1') then
    if not Control('--stop') then
      Result := '请先从托盘退出 Verge 优选 4.0，再重新安装。';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then begin
    if not Control('--cleanup') then
      RaiseException('无法安全恢复 Clash 配置。卸载已中止，脚本备份已保留。请检查 Clash 内核、目录权限和全局脚本后重试。');
  end;
end;
