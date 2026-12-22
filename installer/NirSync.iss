; NirSync Inno Setup Installer Script
; Run after publishing:
;   dotnet publish src/NirSync.App/NirSync.App.csproj -c Release -o publish/app
;   dotnet publish src/NirSync.Probe/NirSync.Probe.csproj -c Release -o publish/probe
;   iscc installer/NirSync.iss

[Setup]
AppName=NirSync
AppVersion=0.5.4
AppPublisher=Boddupally Nirlep
AppCopyright=Copyright (c) 2026 Boddupally Nirlep
DefaultDirName={autopf}\NirSync
DefaultGroupName=NirSync
OutputDir=output
OutputBaseFilename=NirSync-Setup-0.5.4
SetupIconFile=..\src\NirSync.App\Assets\nirsync.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\NirSync.exe

[Files]
Source: "..\publish\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\publish\probe\*"; DestDir: "{app}\probe"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\NirSync"; Filename: "{app}\NirSync.exe"
Name: "{group}\NirSync Hardware Probe"; Filename: "{app}\probe\NirSync.Probe.exe"
Name: "{autodesktop}\NirSync"; Filename: "{app}\NirSync.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Run]
Filename: "{app}\NirSync.exe"; Description: "Launch NirSync"; Flags: nowait postinstall skipifsilent
