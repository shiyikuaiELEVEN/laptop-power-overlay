#define MyAppName "整机功率浮窗"
#define MyAppVersion "3.0.0"
#define MyAppPublisher "Laptop Power Overlay"
#define MyAppExeName "LaptopPowerOverlay.exe"

[Setup]
AppId={{8C7D427E-654B-4FA2-B09D-38831C1CA091}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\LaptopPowerOverlay
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=LaptopPowerOverlay-Setup-{#MyAppVersion}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
AppMutex=Local\LaptopPowerOverlay.Instance
UsePreviousAppDir=yes
UsePreviousTasks=yes
VersionInfoVersion=3.0.0.0
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoDescription={#MyAppName}安装程序

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "附加选项："; Flags: unchecked
Name: "startup"; Description: "登录 Windows 后自动启动"; GroupDescription: "附加选项："; Flags: unchecked

[Files]
Source: "..\dist\LaptopPowerOverlay\*"; DestDir: "{app}"; Excludes: "*.lnk"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{commonstartup}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: startup

[Run]
Filename: "{app}\LaptopPowerOverlay.SensorService.exe"; Parameters: "--install"; StatusMsg: "正在安装只读传感器服务..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\LaptopPowerOverlay.SensorService.exe"; Parameters: "--uninstall"; RunOnceId: "UninstallSensorService"; Flags: runhidden waituntilterminated

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  ServiceExecutable: String;
begin
  Result := '';
  ServiceExecutable := ExpandConstant('{app}\LaptopPowerOverlay.SensorService.exe');
  if FileExists(ServiceExecutable) then
    Exec(ServiceExecutable, '--uninstall', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;
