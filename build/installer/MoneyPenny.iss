; Installer für MoneyPenny (Inno Setup 6). Wird von build/publish.ps1 aufgerufen:
;   ISCC /DAppVersion=0.2.0 /DSourceDir=<publish-Ordner> /DOutputDir=<artifacts> MoneyPenny.iss
;
; Installiert ohne Administratorrechte für den aktuellen Benutzer. Die Finanzdaten liegen getrennt
; unter %LOCALAPPDATA%\MoneyPenny und werden weder bei Updates noch bei der Deinstallation angefasst.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\artifacts"
#endif

#define AppName "MoneyPenny"
#define AppExe "MoneyPenny.exe"

[Setup]
AppId={{6F3C2A1E-8B4D-4E7A-9C51-2D7E0B9F4A63}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=MoneyPenny-{#AppVersion}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\..\src\MoneyPenny.App\Assets\MoneyPenny.ico
CloseApplications=yes

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "Verknüpfung auf dem Desktop anlegen"; GroupDescription: "Zusätzliche Verknüpfungen:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
#if FileExists(SourceDir + "\Bedienungsanleitung.pdf")
Name: "{autoprograms}\{#AppName} Bedienungsanleitung"; Filename: "{app}\Bedienungsanleitung.pdf"
#endif
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; "Öffnen mit → MoneyPenny" für CSV-Dateien, ohne die Standard-App (z. B. Excel) zu ändern.
Root: HKA; Subkey: "Software\Classes\MoneyPenny.Csv"; ValueType: string; ValueData: "Kontoauszug (MoneyPenny-Import)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\MoneyPenny.Csv\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.csv\OpenWithProgids"; ValueType: string; ValueName: "MoneyPenny.Csv"; ValueData: ""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "MoneyPenny jetzt starten"; Flags: nowait postinstall skipifsilent
