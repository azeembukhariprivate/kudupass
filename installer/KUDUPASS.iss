; KUDUPASS installer (Inno Setup 6)
; Installs for the current Windows user only, so installing never asks for administrator rights.
; Password files are the user's own and are never touched by installing or uninstalling.

#ifndef MyAppVersion
  #define MyAppVersion "1.2.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\out\KUDUPASS"
#endif

#define MyAppName "KUDUPASS"
#define MyAppExe "KUDUPASS.exe"
#define MyAppUrl "https://github.com/azeembukhariprivate/kudupass"

[Setup]
AppId={{663D773C-E631-4847-99B5-6E1B32F843C8}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=Azeem Bukhari
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=KUDUPASS-{#MyAppVersion}-setup
SetupIconFile=..\src\KUDUPASS\Assets\KUDUPASS.ico
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
ChangesAssociations=yes
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany=Azeem Bukhari
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "self-test.log"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Open KUDUPASS now"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; The Windows Hello quick-unlock keys (only useful on this PC; the password files still open with the master password).
Type: filesandordirs; Name: "{localappdata}\KUDUPASS\Hello"
Type: dirifempty; Name: "{localappdata}\KUDUPASS"

[Registry]
; Remove saved settings when uninstalling.
Root: HKCU; Subkey: "Software\KUDUPASS"; Flags: uninsdeletekey dontcreatekey
; Password files (.kudupass) open in KUDUPASS.
Root: HKCU; Subkey: "Software\Classes\.kudupass"; ValueType: string; ValueName: ""; ValueData: "KUDUPASS.File"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\KUDUPASS.File"; ValueType: string; ValueName: ""; ValueData: "KUDUPASS password file"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\KUDUPASS.File\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKCU; Subkey: "Software\Classes\KUDUPASS.File\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""
