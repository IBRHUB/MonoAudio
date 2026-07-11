#define AppName "Mono Audio"
#define AppVersion "1.0.0"
#define AppPublisher "Mono Audio"
#define AppExeName "MonoAudio.App.exe"
#define AppSource "staging\app"
#define MinWinAppRuntimeVersion "8000.806.2252.0"
#define WinAppRuntimeInstaller "WindowsAppRuntimeInstall-x64.exe"
#define EqualizerApoInstaller "EqualizerAPO-x64-1.4.2.exe"

[Setup]
AppId={{8F4E2A1B-9C3D-4E5F-A6B7-8C9D0E1F2A3B}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=output
OutputBaseFilename=MonoAudio-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
MinVersion=10.0
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
Source: "staging\prerequisites\{#WinAppRuntimeInstaller}"; DestDir: "{tmp}"; DestName: "{#WinAppRuntimeInstaller}"; Flags: deleteafterinstall dontcopy
Source: "staging\prerequisites\{#EqualizerApoInstaller}"; DestDir: "{tmp}"; DestName: "{#EqualizerApoInstaller}"; Flags: deleteafterinstall dontcopy

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch {#AppName}"; Flags: postinstall nowait skipifsilent

[Code]
const
  MinWinAppRuntimeVersion = '{#MinWinAppRuntimeVersion}';
  WinAppRuntimeInstaller = '{#WinAppRuntimeInstaller}';
  EqualizerApoInstaller = '{#EqualizerApoInstaller}';

function IsWinAppRuntimeInstalled: Boolean;
var
  ResultCode: Integer;
  Params: String;
begin
  Params := '-NoProfile -ExecutionPolicy Bypass -Command "& { ' +
    '$min = [version]''' + MinWinAppRuntimeVersion + '''; ' +
    '$versions = Get-AppxPackage -Name Microsoft.WindowsAppRuntime.1.8 -AllUsers -ErrorAction SilentlyContinue | ' +
    'Select-Object -ExpandProperty Version -Unique; ' +
    'if (-not $versions) { exit 1 }; ' +
    'foreach ($v in @($versions)) { if ([version]$v -ge $min) { exit 0 } }; ' +
    'exit 1 }"';
  if Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := (ResultCode = 0)
  else
    Result := False;
end;

function IsEqualizerApoInstalled: Boolean;
begin
  Result := FileExists(ExpandConstant('{pf64}\EqualizerAPO\EqualizerAPO.dll')) and
            FileExists(ExpandConstant('{pf64}\EqualizerAPO\DeviceSelector.exe'));
end;

procedure InstallWinAppRuntimeIfNeeded;
var
  ResultCode: Integer;
begin
  if IsWinAppRuntimeInstalled then
    Exit;

  WizardForm.StatusLabel.Caption := 'Installing Windows App Runtime 1.8...';
  ExtractTemporaryFile(WinAppRuntimeInstaller);
  if not Exec(ExpandConstant('{tmp}\' + WinAppRuntimeInstaller), '/quiet /norestart', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    RaiseException('Failed to launch the Windows App Runtime installer.');

  if (ResultCode <> 0) and (ResultCode <> 3010) then
    RaiseException('Windows App Runtime installation failed with exit code ' + IntToStr(ResultCode) + '.');

  if not IsWinAppRuntimeInstalled then
    RaiseException('Windows App Runtime 1.8 (' + MinWinAppRuntimeVersion + ' or later) is still missing after installation.');
end;

procedure InstallEqualizerApoIfNeeded;
var
  ResultCode: Integer;
begin
  if IsEqualizerApoInstalled then
    Exit;

  WizardForm.StatusLabel.Caption := 'Complete the Equalizer APO setup wizard, then return here.';
  ExtractTemporaryFile(EqualizerApoInstaller);
  if not Exec(ExpandConstant('{tmp}\' + EqualizerApoInstaller), '', '',
    SW_SHOW, ewWaitUntilTerminated, ResultCode) then
    RaiseException('Failed to launch the Equalizer APO installer.');

  if not IsEqualizerApoInstalled then
    MsgBox('Equalizer APO does not appear to be installed yet. You can install it later and open Device Selector from Mono Audio settings.',
      mbInformation, MB_OK);
end;

procedure OpenDeviceSelector;
var
  DeviceSelectorPath: String;
  ResultCode: Integer;
begin
  DeviceSelectorPath := ExpandConstant('{pf64}\EqualizerAPO\DeviceSelector.exe');
  if not FileExists(DeviceSelectorPath) then
    Exit;

  WizardForm.StatusLabel.Caption := 'Opening Equalizer APO Device Selector...';
  Exec(DeviceSelectorPath, '', '', SW_SHOW, ewNoWait, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  try
    InstallWinAppRuntimeIfNeeded;
  except
    Result := GetExceptionMessage;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    try
      InstallEqualizerApoIfNeeded;
      OpenDeviceSelector;
    except
      MsgBox(GetExceptionMessage, mbError, MB_OK);
    end;
  end;
end;