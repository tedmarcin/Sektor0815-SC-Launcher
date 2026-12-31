#define AppExe "SektorLauncher.exe"
#ifndef AppVersion
  #define AppVersion GetStringFileInfo(SourcePath + "\..\build\Release\" + AppExe, "ProductVersion")
#endif
[Setup]
AppId={{8E25F927-2C9B-4B5E-887A-C32799745333}
AppName=Sektor0815 SC Launcher
AppPublisher=Sektor 0815
AppPublisherURL=https://sc.server0815.com/
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=Sektor0815 SC Launcher Setup
DefaultDirName={autopf}\Sektor0815 SC Launcher
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
ShowLanguageDialog=yes
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\Assets\Sektor.ico
OutputDir=..\build\Setup
OutputBaseFilename=Sektor-Launcher-Setup-{#AppVersion}-x64
Compression=lzma2/fast
SolidCompression=yes
AppMutex=Local\Orbita0815Launcher.317E39AA
CloseApplications=yes
RestartApplications=no
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
[Files]
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\build\Release\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[InstallDelete]
Type: files; Name: "{userprograms}\Sektor Launcher.lnk"; Check: UpgradingSektor
Type: files; Name: "{userdesktop}\Sektor Launcher.lnk"; Check: UpgradingSektor
Type: files; Name: "{userprograms}\Orbita 0815 Launcher.lnk"; Check: UpgradingOrbita
Type: files; Name: "{userdesktop}\Orbita 0815 Launcher.lnk"; Check: UpgradingOrbita
Type: files; Name: "{app}\OrbitaLauncher.deps.json"; Check: UpgradingOrbita
Type: files; Name: "{app}\OrbitaLauncher.runtimeconfig.json"; Check: UpgradingOrbita
Type: files; Name: "{app}\OrbitaLauncher.dll"; Check: UpgradingOrbita
Type: files; Name: "{app}\OrbitaLauncher.exe"; Check: UpgradingOrbita
[Icons]
Name: "{autoprograms}\Sektor0815 SC Launcher"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\Sektor0815 SC Launcher"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,Sektor0815 SC Launcher}"; Flags: nowait postinstall skipifsilent runasoriginaluser
Filename: "{app}\{#AppExe}"; Flags: nowait skipifnotsilent runasoriginaluser; Check: IsSektorUpdate

[Code]
function UpgradingSektor: Boolean;
var
  PreviousName: String;
begin
  Result := RegQueryStringValue(HKCU,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8E25F927-2C9B-4B5E-887A-C32799745333}_is1',
    'DisplayName', PreviousName) and (Pos('Sektor Launcher', PreviousName) = 1);
end;

function UpgradingOrbita: Boolean;
var
  PreviousPath: String;
begin
  Result := RegQueryStringValue(HKCU,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8E25F927-2C9B-4B5E-887A-C32799745333}_is1',
    'InstallLocation', PreviousPath) and
    (CompareText(RemoveBackslashUnlessRoot(PreviousPath), ExpandConstant('{app}')) = 0) and
    FileExists(ExpandConstant('{app}\OrbitaLauncher.exe'));
end;

function IsSektorUpdate: Boolean;
begin
  Result := ExpandConstant('{param:SEKTORUPDATE|0}') = '1';
end;
