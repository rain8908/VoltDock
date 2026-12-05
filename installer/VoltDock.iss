; VoltDock Windows Installer Script (Inno Setup 6)
; Usage:
;   iscc /DMyAppVersion=2.2.0 /DMyAppTag=v2.2.0 /DSourceDir=..\dist\installer-payload installer\VoltDock.iss

#ifndef MyAppVersion
  #define MyAppVersion "2.2.0"
#endif

#ifndef MyAppTag
  #define MyAppTag "v" + MyAppVersion
#endif

#ifndef SourceDir
  #define SourceDir "..\dist\installer-payload"
#endif

#define MyAppName "VoltDock"
#define MyAppPublisher "rain8908"
#define MyAppURL "https://github.com/rain8908/VoltDock"
#define MyAppExeName "VoltDock.exe"

[Setup]
AppId={{8F4E2C1B-5A9D-4E73-9C12-6D3B8A4F1E02}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppTag}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
OutputDir=..\dist
OutputBaseFilename=VoltDock-{#MyAppTag}-win-x64-setup
SetupIconFile=..\Assets\VoltDock.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} {#MyAppTag}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription=VoltDock Peripheral Battery Monitor Installer

[Languages]
Name: "chinesesimplified"; MessagesFile: "Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
chinesesimplified.TaskAutoStart=开机自动启动 VoltDock（推荐）
english.TaskAutoStart=Launch VoltDock automatically at Windows login (recommended)
japanese.TaskAutoStart=Windows ログイン時に VoltDock を自動起動する（推奨）
chinesesimplified.RemoveSettingsConfirm=是否同时清除已保存的 VoltDock 皮肤、置顶设备与轮询设置？
english.RemoveSettingsConfirm=Would you also like to remove saved VoltDock theme, pinned devices, and polling preferences?
japanese.RemoveSettingsConfirm=保存済みの VoltDock のテーマ・ピン留め・設定も削除しますか？

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:TaskAutoStart}"; GroupDescription: "{cm:AutoStartProgramGroupDescription}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autoprograms}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Matches AppPreferences.cs LaunchAtLogin key exactly so toggling inside VoltDock stays in sync
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "VoltDock"; ValueData: """{app}\{#MyAppExeName}"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure StopRunningVoltDock();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(250);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningVoltDock();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningVoltDock();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Always remove LaunchAtLogin entry even if enabled later inside VoltDock Settings
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'VoltDock');

    if (not UninstallSilent) and RegKeyExists(HKEY_CURRENT_USER, 'Software\VoltDock') then
    begin
      if MsgBox(ExpandConstant('{cm:RemoveSettingsConfirm}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, 'Software\VoltDock');
      end;
    end;
  end;
end;
