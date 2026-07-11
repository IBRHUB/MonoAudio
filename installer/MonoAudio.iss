#define AppName "Mono Audio"
#define AppVersion "1.0.0"
#define AppPublisher "Mono Audio"
#define AppExeName "MonoAudio.App.exe"
#define AppSource "staging\app"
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
Source: "staging\prerequisites\{#EqualizerApoInstaller}"; DestDir: "{tmp}"; DestName: "{#EqualizerApoInstaller}"; Flags: deleteafterinstall dontcopy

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
var
  RestartRequired: Boolean;

function IsEqualizerApoInstalled: Boolean;
begin
  Result := FileExists(ExpandConstant('{pf64}\EqualizerAPO\EqualizerAPO.dll')) and
            FileExists(ExpandConstant('{pf64}\EqualizerAPO\DeviceSelector.exe'));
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
      InstallEqualizerApoIfNeeded;
      OpenDeviceSelector;
    except
      MsgBox(GetExceptionMessage, mbError, MB_OK);
    end;
  end;
end;
