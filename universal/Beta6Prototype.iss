[Setup]
AppId=OrcaSlicerPersianHelpDiagnosticBeta6Prototype
AppName=OrcaSlicer Persian Help Beta 6 Prototype
AppVersion=4.0.0-beta6
AppPublisher=Omid Taheri (coolboysalam)
DefaultDirName={localappdata}\OrcaPersianHelpBeta6Prototype
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=OrcaSlicer-Persian-Help-V4-beta6-prototype
Compression=lzma2
WizardStyle=modern
[Files]
Source: "Diagnostic-GUI.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Detect-OrcaSlicer.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "manifest-preview.json"; DestDir: "{app}"; DestName: "manifest.json"; Flags: ignoreversion
Source: "HelperCommunication.ps1"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{userprograms}\OrcaSlicer Persian Help Beta 6 Prototype"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -WindowStyle Hidden -STA -ExecutionPolicy Bypass -File ""{app}\Diagnostic-GUI.ps1"" -Beta6Prototype"
[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -WindowStyle Hidden -STA -ExecutionPolicy Bypass -File ""{app}\Diagnostic-GUI.ps1"" -Beta6Prototype"; Description: "Open Beta 6 Prototype"; Flags: postinstall nowait skipifsilent runasoriginaluser
