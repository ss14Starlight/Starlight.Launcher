[Setup]
AppId={{7168EE69-1ED3-458C-AE24-A189E255112D}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Starlight Team
AppPublisherURL=https://github.com/ss14Starlight/Starlight.Launcher
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=Output
OutputBaseFilename={#AppName}-win-x64-{#AppVersion}-setup
Compression=lzma2/max
SolidCompression=yes

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern

UninstallDisplayIcon={app}\{#ExeName}
VersionInfoVersion={#AppVersion}

; AppMutex=Global\StarlightLauncher
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}";            Filename: "{app}\{#ExeName}"
Name: "{group}\Uninstall {#AppName}";  Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}";      Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Run]
Filename: "{win}\explorer.exe"; Parameters: """{app}\{#ExeName}"""; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM ""{#ExeName}"" /F"; \
  Flags: runhidden; RunOnceId: "KillOnUninstall"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
procedure CleanPreviousInstall(const Dir: String);
var
  FR: TFindRec;
  Path: String;
begin
  if FindFirst(Dir + '\*', FR) then
  try
    repeat
      if (FR.Name = '.') or (FR.Name = '..') then
        Continue;
      if Copy(Lowercase(FR.Name), 1, 5) = 'unins' then
        Continue;
      Path := Dir + '\' + FR.Name;
      if (FR.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        DelTree(Path, True, True, True)
      else
        DeleteFile(Path);
    until not FindNext(FR);
  finally
    FindClose(FR);
  end;
end;

function RemoveSchemeIfOurs(const Scheme, OurExe: String): Boolean;
var
  Command: String;
begin
  Result := False;
  if not RegQueryStringValue(HKCU, 'Software\Classes\' + Scheme + '\shell\open\command', '', Command) then
    Exit;
  if Pos(Lowercase(OurExe), Lowercase(Command)) = 0 then
    Exit;

  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\' + Scheme);
  Result := True;
end;

procedure RemoveProtocolRegistration;
var
  OurExe: String;
begin
  OurExe := ExpandConstant('{app}\{#ExeName}');
  // ss14/ss14s may belong to another launcher; only drop the ones pointing at us.
  RemoveSchemeIfOurs('ss14', OurExe);
  RemoveSchemeIfOurs('ss14s', OurExe);
  if not RemoveSchemeIfOurs('starlight', OurExe) then
    Exit;

  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Starlight.Launcher.Protocol');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Starlight.Launcher');
  RegDeleteValue(HKCU, 'Software\RegisteredApplications', 'Starlight.Launcher');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RemoveProtocolRegistration;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  AppDir: String;
begin
  if CurStep = ssInstall then
  begin
    AppDir := ExpandConstant('{app}');
    if FileExists(AppDir + '\{#ExeName}') then
      CleanPreviousInstall(AppDir);
  end;
end;
