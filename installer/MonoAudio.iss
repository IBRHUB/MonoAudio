#define AppName "Mono Audio"
#define AppVersion "1.0.0"
#define AppPublisher "Mono Audio"
#define AppExeName "MonoAudio.App.exe"
#define AppSource "staging\app"
#define EqualizerApoInstaller "EqualizerAPO-x64-1.4.2.exe"
#define EqualizerApoUrl "https://github.com/IBRHUB/MonoAudio/releases/download/0.1/EqualizerAPO-x64-1.4.2.exe"
#define EqualizerApoSha256 "7403be7427bbe1936a40dded082829b6e217fc4f5990fee5cba501f0ae055afa"
#define WindowsAppRuntimeInstaller "WindowsAppRuntimeInstall-x64.exe"
#define WindowsAppRuntimeUrl "https://github.com/IBRHUB/MonoAudio/releases/download/0.1/WindowsAppRuntimeInstall-x64.exe"
#define WindowsAppRuntimeSha256 "1daf6a5537c0e4785df85964e42299404e9f7744491c3b84b24b65fb94e49acf"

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
MinVersion=10.0.19041
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExeName}
AppMutex=Local\MonoAudio.App
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch {#AppName}"; Flags: postinstall nowait skipifsilent; Check: CanLaunchApp

[UninstallRun]
Filename: "{app}\{#AppExeName}"; Parameters: "--uninstall-cleanup"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "MonoAudioCleanup"

[Code]
const
  EqualizerApoInstaller = '{#EqualizerApoInstaller}';
  EqualizerApoUrl = '{#EqualizerApoUrl}';
  EqualizerApoSha256 = '{#EqualizerApoSha256}';
  WindowsAppRuntimeInstaller = '{#WindowsAppRuntimeInstaller}';
  WindowsAppRuntimeUrl = '{#WindowsAppRuntimeUrl}';
  WindowsAppRuntimeSha256 = '{#WindowsAppRuntimeSha256}';
var
  RestartRequired: Boolean;

function DownloadPrerequisite(const Url, FileName, Sha256: String): String;
begin
  try
    DownloadTemporaryFile(Url, FileName, Sha256, nil);
    Result := ExpandConstant('{tmp}\' + FileName);
  except
    MsgBox(Format('Unable to download %s. Check your internet connection and try again.', [FileName]), mbError, MB_OK);
    RaiseException(GetExceptionMessage);
  end;
end;

procedure InstallWindowsAppRuntime;
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  WizardForm.StatusLabel.Caption := 'Downloading Windows App Runtime...';
  InstallerPath := DownloadPrerequisite(WindowsAppRuntimeUrl, WindowsAppRuntimeInstaller, WindowsAppRuntimeSha256);
  WizardForm.StatusLabel.Caption := 'Installing Windows App Runtime...';
  if not Exec(InstallerPath, '-s', ExtractFileDir(InstallerPath),
    SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    RaiseException('Failed to launch the Windows App Runtime installer.');

  if (ResultCode <> 0) and (ResultCode <> 3010) then
    RaiseException(Format('Windows App Runtime installation failed (exit code %d).', [ResultCode]));

  if ResultCode = 3010 then
    RestartRequired := True;
end;

function IsEqualizerApoInstalled: Boolean;
begin
  Result := FileExists(ExpandConstant('{pf64}\EqualizerAPO\EqualizerAPO.dll')) and
            FileExists(ExpandConstant('{pf64}\EqualizerAPO\DeviceSelector.exe'));
end;

procedure InstallEqualizerApoIfNeeded;
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  if IsEqualizerApoInstalled then
    Exit;

  WizardForm.StatusLabel.Caption := 'Downloading Equalizer APO...';
  InstallerPath := DownloadPrerequisite(EqualizerApoUrl, EqualizerApoInstaller, EqualizerApoSha256);
  WizardForm.StatusLabel.Caption := 'Complete the Equalizer APO setup wizard, then return here.';
  if not Exec(InstallerPath, '', ExtractFileDir(InstallerPath),
    SW_SHOW, ewWaitUntilTerminated, ResultCode) then
    RaiseException('Failed to launch the Equalizer APO installer.');

  if ResultCode = 3010 then
    RestartRequired := True;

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
  Exec(DeviceSelectorPath, '', ExtractFileDir(DeviceSelectorPath), SW_SHOW, ewNoWait, ResultCode);
end;

function NeedRestart: Boolean;
begin
  Result := RestartRequired;
end;

function CanLaunchApp: Boolean;
begin
  Result := not RestartRequired;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    try
      InstallWindowsAppRuntime;
      InstallEqualizerApoIfNeeded;
      OpenDeviceSelector;
    except
      MsgBox(GetExceptionMessage, mbError, MB_OK);
    end;
  end;
end;
