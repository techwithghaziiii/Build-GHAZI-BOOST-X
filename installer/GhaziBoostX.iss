; Inno Setup script. Expects the published exe at ..\publish\GHAZI BOOST X.exe
#define AppName "GHAZI BOOST X"
#define AppVersion "1.0.0"

[Setup]
AppId={{7B3F5C2E-4D1A-4C8E-9A57-7B5E1A3C9D20}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=GHAZI
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=..\dist
OutputBaseFilename=GHAZI BOOST X Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The app itself runs as the normal user, so a per-user install needs no admin rights.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayName={#AppName}

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\publish\GHAZI BOOST X.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\GHAZI BOOST X.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\GHAZI BOOST X.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\GHAZI BOOST X.exe"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
