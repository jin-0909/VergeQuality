#define ProductId "5E8E9B3C-E12A-4837-AC77-00CCFCB8294F"
#define RunValue "VergeQuality4"
#define LinkName "Verge 优选"
[Setup]
AppId={{{#ProductId}}
AppName=Verge 优选
AppVersion=4.3.1
AppVerName=Verge 优选 4.3.1
AppPublisher=Verge 优选
DefaultDirName={localappdata}\Programs\VergeQuality4
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=app.ico
UninstallDisplayIcon={app}\VergeQuality4.exe
DisableProgramGroupPage=yes
DisableDirPage=no
VersionInfoVersion=4.3.1.0
VersionInfoDescription=Verge 优选 4.3.1 Windows x64
WizardStyle=modern
OutputDir=out
OutputBaseFilename=VergeQuality-4.3.1-Setup
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UsePreviousAppDir=yes
ChangesAssociations=no
SetupLogging=no
SetupMutex=VergeQualitySetup-{#ProductId}
DisableWelcomePage=yes
UsePreviousTasks=yes

[Languages]
Name: "zhCN"; MessagesFile: "ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "out\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; AfterInstall: TrackFile
Source: "YamlDotNet-LICENSE.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "ChineseSimplified-LICENSE.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\DISCLAIMER.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
Type: files; Name: "{userdesktop}\{#LinkName}.lnk"; Check: RemoveDesktopLink

[Icons]
Name: "{userprograms}\{#LinkName}"; Filename: "{app}\VergeQuality4.exe"
Name: "{userdesktop}\{#LinkName}"; Filename: "{app}\VergeQuality4.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\VergeQuality4.exe"; Description: "{cm:LaunchProgram,Verge 优选}"; Flags: postinstall nowait skipifsilent

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#ProductId}}_is1';
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ExeName = 'VergeQuality4.exe';
var
  Maintenance: TInputOptionWizardPage;
  OldDir, OldVersion, OldUninstaller, RunArg: String;
  Moved: Boolean;
  Files: TStringList;

function SameDir(A, B: String): Boolean;
begin
  Result := CompareText(AddBackslash(ExpandFileName(A)), AddBackslash(ExpandFileName(B))) = 0;
end;

procedure InitializeWizard;
var
  Command: String;
begin
  Files := TStringList.Create;
  if not RegQueryStringValue(HKCU, UninstallKey, 'InstallLocation', OldDir) then exit;
  OldDir := RemoveBackslashUnlessRoot(OldDir);
  if OldDir = '' then exit;
  RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', OldVersion);
  RegQueryStringValue(HKCU, UninstallKey, 'UninstallString', Command);
  OldUninstaller := RemoveQuotes(Command);
  if not SameDir(ExtractFileDir(OldUninstaller), OldDir) or
     (CompareText(ExtractFileName(OldUninstaller), 'unins000.exe') <> 0) then
    OldUninstaller := '';
  Maintenance := CreateInputOptionPage(wpWelcome, '维护 Verge 优选',
    '已安装 ' + OldVersion + '    ·    当前安装包 4.3.1', OldDir, True, False);
  Maintenance.Add('更新  —  在原位置安装 4.3.1，保留设置和启动方式');
  Maintenance.Add('修改  —  选择安装位置、修复程序或调整桌面快捷方式');
  Maintenance.Add('卸载  —  还原 Clash 脚本并移除助手和本地设置');
  Maintenance.SelectedValueIndex := 0;
  if not SameDir(WizardDirValue, OldDir) then Maintenance.SelectedValueIndex := 1;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if OldDir <> '' then
    Result := (Maintenance.SelectedValueIndex = 0) and ((PageID = wpSelectDir) or (PageID = wpSelectTasks));
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Code: Integer;
begin
  Result := True;
  if OldDir = '' then exit;
  if CurPageID <> Maintenance.ID then exit;
  case Maintenance.SelectedValueIndex of
    0: WizardForm.DirEdit.Text := OldDir;
    2: begin
      Result := False;
      if (OldUninstaller = '') or not FileExists(OldUninstaller) then begin
        MsgBox('原卸载程序缺失，请先在原目录更新修复。', mbError, MB_OK);
        exit;
      end;
      if Exec(OldUninstaller, '', OldDir, SW_SHOW, ewNoWait, Code) then
        WizardForm.Close
      else MsgBox('未能启动卸载程序，请从 Windows 设置重试。', mbError, MB_OK);
    end;
  end;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  if OldDir <> '' then
    if (CurPageID = Maintenance.ID) and (Maintenance.SelectedValueIndex = 2) then Confirm := False;
end;

function RemoveDesktopLink: Boolean;
begin
  Result := (OldDir <> '') and not WizardIsTaskSelected('desktopicon');
end;

function Control(Dir, Arg: String): Boolean;
var
  Code: Integer;
  FileName: String;
begin
  FileName := AddBackslash(Dir) + ExeName;
  if not FileExists(FileName) then begin
    Result := not FileExists(ExpandConstant('{localappdata}\VergeQuality4\managed.json'));
    exit;
  end;
  Result := Exec(FileName, Arg, Dir, SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function InsideDir(Child, Parent: String): Boolean;
begin
  Result := Pos(Lowercase(AddBackslash(ExpandFileName(Parent))), Lowercase(AddBackslash(ExpandFileName(Child)))) = 1;
end;

function EmptyDir(Dir: String): Boolean;
var
  Item: TFindRec;
begin
  Result := True;
  if FindFirst(AddBackslash(Dir) + '*', Item) then try
    repeat
      if (Item.Name <> '.') and (Item.Name <> '..') then begin
        Result := False;
        exit;
      end;
    until not FindNext(Item);
  finally
    FindClose(Item);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Dir, Cmd, Prefix: String;
begin
  Result := '';
  Dir := WizardDirValue;
  Moved := (OldDir <> '') and not SameDir(Dir, OldDir);
  if (OldDir = '') or Moved then begin
    if InsideDir(Dir, ExpandConstant('{localappdata}\VergeQuality4')) or
       InsideDir(Dir, ExpandConstant('{userappdata}\io.github.clash-verge-rev.clash-verge-rev')) or
       not EmptyDir(Dir) then begin
      Result := '请选择单独的空文件夹，不能使用助手数据目录或 Clash 配置目录。';
      exit;
    end;
  end;
  if OldDir = '' then exit;
  if Moved then begin
    if (OldUninstaller = '') or not FileExists(OldUninstaller) or
       InsideDir(Dir, OldDir) or InsideDir(OldDir, Dir) then begin
      Result := '请先在原位置修复安装，或选择与原目录互不包含的新目录。';
      exit;
    end;
    Prefix := '"' + AddBackslash(OldDir) + ExeName + '" ';
    RunArg := '';
    if RegQueryStringValue(HKCU, RunKey, '{#RunValue}', Cmd) then begin
      if CompareText(Cmd, Prefix + '--follow') = 0 then RunArg := '--follow';
      if CompareText(Cmd, Prefix + '--login') = 0 then RunArg := '--login';
    end;
  end;
  if not Control(OldDir, '--stop') then
    Result := '请先从托盘退出 Verge 优选，再重新安装。';
end;

procedure TrackFile;
var
  Path, Base: String;
begin
  if not Moved then exit;
  Path := ExpandConstant(CurrentFileName);
  Base := AddBackslash(ExpandConstant('{app}'));
  if Copy(Path, 1, 4) = '\\?\' then Delete(Path, 1, 4);
  if CompareText(Copy(Path, 1, Length(Base)), Base) = 0 then
    Files.Add(Copy(Path, Length(Base) + 1, Length(Path)))
  else Log('Outside installation folder: ' + Path);
end;

function GetFileAttributes(Path: String): LongWord;
  external 'GetFileAttributesW@kernel32.dll stdcall';

procedure CleanOldFile(Relative: String);
var
  Path, Folder, NewPath: String;
begin
  Path := AddBackslash(OldDir) + Relative;
  NewPath := AddBackslash(WizardDirValue) + Relative;
  if not InsideDir(Path, OldDir) or not FileExists(Path) or not FileExists(NewPath) then exit;
  Folder := ExtractFileDir(Path);
  while InsideDir(Folder, OldDir) do begin
    if (GetFileAttributes(Folder) and $400) <> 0 then exit;
    if SameDir(Folder, OldDir) then break;
    Folder := ExtractFileDir(Folder);
  end;
  if (GetFileAttributes(Path) and $400) <> 0 then exit;
  if (Relative <> ExeName) and (Relative <> 'VergeQuality4.dll') and
     (Relative <> 'VergeQuality4.deps.json') and (Relative <> 'VergeQuality4.pri') and
     (Relative <> 'Dashboard.xbf') and (Relative <> 'Quick.xbf') and (Relative <> 'App.xbf') and
     (Relative <> 'unins000.exe') and (Relative <> 'unins000.dat') then
    if GetSHA256OfFile(Path) <> GetSHA256OfFile(NewPath) then exit;
  DeleteFile(Path);
  Folder := ExtractFileDir(Path);
  while InsideDir(Folder, OldDir) and not SameDir(Folder, OldDir) do begin
    if not RemoveDir(Folder) then break;
    Folder := ExtractFileDir(Folder);
  end;
end;

procedure CurStepChanged(Step: TSetupStep);
var
  I: Integer;
  Cmd: String;
begin
  if (Step <> ssPostInstall) or not Moved then exit;
  if RunArg <> '' then begin
    if RegQueryStringValue(HKCU, RunKey, '{#RunValue}', Cmd) and
       (CompareText(Cmd, '"' + AddBackslash(OldDir) + ExeName + '" ' + RunArg) = 0) then
      if not RegWriteStringValue(HKCU, RunKey, '{#RunValue}', '"' + ExpandConstant('{app}\VergeQuality4.exe') + '" ' + RunArg) then begin
        SuppressibleMsgBox('无法更新启动项。已保留旧目录，请在新版设置中重新选择启动方式。', mbError, MB_OK, IDOK);
        exit;
      end;
  end;
  Files.Add('licenses\YamlDotNet-LICENSE.txt');
  Files.Add('licenses\ChineseSimplified-LICENSE.txt');
  Files.Add('LICENSE');
  Files.Add('DISCLAIMER.md');
  Files.Add('THIRD_PARTY_NOTICES.md');
  Files.Add('PRIVACY.md');
  Files.Add('使用说明.txt');
  Files.Add('unins000.exe');
  Files.Add('unins000.dat');
  for I := 0 to Files.Count - 1 do
    try
      CleanOldFile(Files[I]);
    except
      Log('Old file retained');
    end;
  if not RemoveDir(OldDir) then
    SuppressibleMsgBox('迁移完成。原目录中的额外文件、变动的文档或占用中的文件已保留：' + OldDir, mbInformation, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then begin
    if not Control(ExpandConstant('{app}'), '--cleanup') then
      RaiseException('无法安全恢复 Clash 配置。卸载已中止，脚本备份已保留。请检查 Clash 内核、目录权限和全局脚本后重试。');
  end;
end;
