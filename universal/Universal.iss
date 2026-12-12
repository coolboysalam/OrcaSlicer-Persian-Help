[Setup]
AppId=OrcaSlicerPersianHelpUniversalMachine
AppName=OrcaSlicer Persian Help Universal
AppVersion=4.0.0-beta4
AppPublisher=Omid Taheri (coolboysalam)
DefaultDirName={autopf}\OrcaPersianHelpUniversal
PrivilegesRequired=admin
DisableDirPage=yes
UsePreviousAppDir=no
OutputDir=dist
OutputBaseFilename=OrcaSlicer-Persian-Help-Universal-V4-beta4-preview
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
Uninstallable=yes
[Files]
Source: "Detect-OrcaSlicer.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Install-Universal.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Update-Online.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Test-ManifestSignature.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Universal-GUI.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Launch-Preview.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "manifest-preview.json"; DestDir: "{app}"; DestName: "manifest.json"; Flags: ignoreversion
Source: "payloads\*"; DestDir: "{app}\payloads"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "Launch-Universal.exe"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{autoprograms}\OrcaSlicer Persian Help Universal Beta 4"; Filename: "{app}\Launch-Universal.exe"
[Run]
Filename: "{app}\Launch-Universal.exe"; Description: "Open Universal V4 preview"; Flags: postinstall nowait skipifsilent runasoriginaluser
