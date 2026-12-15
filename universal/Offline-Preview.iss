[Setup]
AppId=OrcaSlicerPersianHelpUniversalOfflinePreview
AppName=OrcaSlicer Persian Help Universal Offline Preview
AppVersion=4.0.0-preview.2
VersionInfoVersion=4.0.0.8
VersionInfoCompany=Omid Taheri (coolboysalam)
VersionInfoDescription=OrcaSlicer Persian Help Universal Offline Preview
AppPublisher=Omid Taheri (coolboysalam)
DefaultDirName={localappdata}\OrcaPersianHelpOfflinePreview
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=OrcaSlicer-Persian-Help-Universal-V4-Offline-Preview
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
[Files]
Source: "Offline-Preview-Launcher.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Offline-Preview-GUI.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Detect-OrcaSlicer.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Install-Universal.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "manifest-preview.json"; DestDir: "{app}"; DestName: "manifest.json"; Flags: ignoreversion
Source: "payloads\*"; DestDir: "{app}\payloads"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{userprograms}\OrcaSlicer Persian Help Offline Preview"; Filename: "{app}\Offline-Preview-Launcher.exe"
[Run]
Filename: "{app}\Offline-Preview-Launcher.exe"; Description: "Open offline preview"; Flags: postinstall nowait skipifsilent runasoriginaluser
