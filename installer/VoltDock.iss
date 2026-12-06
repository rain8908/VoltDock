; VoltDock Windows Installer Script (Inno Setup 7, native x64)
; Usage:
;   Single-file layout (3 files in install dir, ~67.9 MB setup, ~76.6 MB on disk):
;     iscc /DInstallerLayout=singlefile /DMyAppVersion=2.3.3 /DMyAppTag=v2.3.3 /DSourceDir=..\dist\standalone installer\VoltDock.iss
;   App-subfolder layout (clean root + app\ runtime, ~51.7 MB setup, fastest cold start):
;     iscc /DInstallerLayout=appdir /DMyAppVersion=2.3.3 /DMyAppTag=v2.3.3 /DSourceDir=..\dist\installer-payload installer\VoltDock.iss

#ifndef InstallerLayout
  #define InstallerLayout "singlefile"
#endif

#ifndef MyAppVersion
  #define MyAppVersion "2.3.3"
#endif

#ifndef MyAppTag
  #define MyAppTag "v" + MyAppVersion
#endif

#if InstallerLayout == "appdir"
  #ifndef SourceDir
    #define SourceDir "..\dist\installer-payload"
  #endif
  #define OutputVariant "appdir"
  #define ExeRelPath "app\VoltDock.exe"
  #define SetupCompression "lzma2/max"
  #define SetupDescription "VoltDock Installer (app subfolder)"
#elif InstallerLayout == "singlefile"
  #ifndef SourceDir
    #define SourceDir "..\dist\standalone"
  #endif
  #define OutputVariant "singlefile"
  #define ExeRelPath "VoltDock.exe"
  #define SetupCompression "lzma2/normal"
  #define SetupDescription "VoltDock Installer (single-file)"
#else
  #error "Unsupported InstallerLayout; expected 'singlefile' or 'appdir'."
#endif

#define MyAppName "VoltDock"
#define MyAppPublisher "rain8908"
#define MyAppURL "https://github.com/rain8908/VoltDock"
#define MyAppExeName "VoltDock.exe"
#define MyAppIdReg "{8F4E2C1B-5A9D-4E73-9C12-6D3B8A4F1E02}}_is1"

[Setup]
AppId={{8F4E2C1B-5A9D-4E73-9C12-6D3B8A4F1E02}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppTag}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={code:GetDefaultInstallDir}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
OutputDir=..\dist
OutputBaseFilename=VoltDock-{#MyAppTag}-win-x64-setup-{#OutputVariant}
SetupIconFile=..\Assets\VoltDock.ico
UninstallDisplayIcon={app}\{#ExeRelPath}
UninstallDisplayName={#MyAppName} {#MyAppTag}
Compression={#SetupCompression}
SolidCompression=yes
WizardStyle=modern dynamic
DisableWelcomePage=no
DisableReadyPage=yes
WizardImageFile=assets\wizard-light.png
WizardImageFileDynamicDark=assets\wizard-dark.png
WizardSmallImageFile=assets\small-light.png
WizardSmallImageFileDynamicDark=assets\small-dark.png
WizardImageStretch=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#SetupDescription}

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "chinesetraditional"; MessagesFile: "compiler:Languages\ChineseTraditional.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
chinesesimplified.TaskAutoStart=开机自动启动 VoltDock（推荐）
chinesetraditional.TaskAutoStart=開機自動啟動 VoltDock（推薦）
english.TaskAutoStart=Launch VoltDock automatically at Windows login (recommended)
japanese.TaskAutoStart=Windows ログイン時に VoltDock を自動起動する（推奨）
chinesesimplified.RemoveSettingsConfirm=是否同时清除已保存的 VoltDock 皮肤、置顶设备与历史设置？
chinesetraditional.RemoveSettingsConfirm=是否同時清除已儲存的 VoltDock 主題、釘選裝置與歷史設定？
english.RemoveSettingsConfirm=Would you also like to remove saved VoltDock theme, device preferences, and battery history?
japanese.RemoveSettingsConfirm=保存済みの VoltDock のテーマ・設定・バッテリー履歴も削除しますか？

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:TaskAutoStart}"; GroupDescription: "{cm:AutoStartProgramGroupDescription}"

[Files]
#if InstallerLayout == "appdir"
Source: "{#SourceDir}\*"; DestDir: "{app}\app"; Flags: ignoreversion recursesubdirs createallsubdirs
#else
Source: "{#SourceDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
#endif

[Icons]
#if InstallerLayout == "appdir"
Name: "{app}\{#MyAppName}"; Filename: "{app}\{#ExeRelPath}"
#endif
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#ExeRelPath}"
Name: "{autoprograms}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#ExeRelPath}"; Tasks: desktopicon

[Registry]
; Matches AppPreferences.cs LaunchAtLogin key exactly so toggling inside VoltDock stays in sync
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "VoltDock"; ValueData: """{app}\{#ExeRelPath}"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#ExeRelPath}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
function GetDefaultInstallDir(Param: String): String;
var
  S: String;
begin
  Result := '';
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\VoltDock', 'InstallLocation', S) and (S <> '') then
    Result := RemoveBackslashUnlessRoot(S)
  else if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppIdReg}', 'InstallLocation', S) and (S <> '') then
    Result := RemoveBackslashUnlessRoot(S)
  else if RegQueryStringValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppIdReg}', 'InstallLocation', S) and (S <> '') then
    Result := RemoveBackslashUnlessRoot(S)
  else if RegQueryStringValue(HKCU, 'Software\VoltDock\MsiInstaller', 'InstallFolder', S) and (S <> '') then
    Result := RemoveBackslashUnlessRoot(S);

  if Result = '' then
    Result := ExpandConstant('{autopf}\{#MyAppName}');
end;
procedure StopRunningVoltDock();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(250);
end;

function GetPreviousUninstaller(): String;
var
  KeyPath: String;
  S: String;
begin
  Result := '';
  KeyPath := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppIdReg}';
  if IsAdminInstallMode then
  begin
    if RegQueryStringValue(HKLM, KeyPath, 'UninstallString', S) then
      Result := RemoveQuotes(S);
  end
  else
  begin
    if RegQueryStringValue(HKCU, KeyPath, 'UninstallString', S) then
      Result := RemoveQuotes(S);
  end;
end;

procedure CleanupPreviousInstall();
var
  Uninstaller: String;
  DatFile: String;
  ResultCode: Integer;
  WaitTicks: Integer;
begin
  // Exact-manifest silent cleanup of previous install so switching layouts or major .NET upgrades
  // never leaves orphaned DLLs behind while keeping user files and HKCU\Software\VoltDock intact.
  Uninstaller := GetPreviousUninstaller();
  if (Uninstaller <> '') and FileExists(Uninstaller) then
  begin
    DatFile := ChangeFileExt(Uninstaller, '.dat');
    if Exec(Uninstaller, '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      WaitTicks := 0;
      while (WaitTicks < 50) and (FileExists(Uninstaller) or FileExists(DatFile)) do
      begin
        Sleep(100);
        WaitTicks := WaitTicks + 1;
      end;
      Sleep(200);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningVoltDock();
  CleanupPreviousInstall();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningVoltDock();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Always remove LaunchAtLogin entry even if enabled later inside VoltDock Settings
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'VoltDock');

    DataDir := ExpandConstant('{localappdata}\VoltDock');
    if (not UninstallSilent) and (DirExists(DataDir) or RegKeyExists(HKEY_CURRENT_USER, 'Software\VoltDock')) then
    begin
      if MsgBox(ExpandConstant('{cm:RemoveSettingsConfirm}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        if DirExists(DataDir) then
          DelTree(DataDir, True, True, True);
        if RegKeyExists(HKEY_CURRENT_USER, 'Software\VoltDock') then
          RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, 'Software\VoltDock');
      end;
    end;
  end;
end;
