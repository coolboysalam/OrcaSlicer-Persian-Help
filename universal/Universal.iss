[Setup]
AppId=OrcaSlicerPersianHelpUniversal
AppName=OrcaSlicer Persian Help Universal
AppVersion=4.0.0-beta3
AppPublisher=Omid Taheri (coolboysalam)
DefaultDirName={localappdata}\OrcaPersianHelpUniversal
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=OrcaSlicer-Persian-Help-Universal-V4-beta3-preview
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
Uninstallable=yes
[Files]
Source: "*.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "manifest-preview.json"; DestDir: "{app}"; DestName: "manifest.json"; Flags: ignoreversion
Source: "payloads\*"; DestDir: "{app}\payloads"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{autoprograms}\OrcaSlicer Persian Help Universal"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -STA -File ""{app}\Launch-Preview.ps1"""
[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -STA -File ""{app}\Launch-Preview.ps1"""; Description: "Open Universal V4 preview"; Flags: postinstall nowait skipifsilent
