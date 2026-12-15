[Setup]
AppId=OrcaSlicerPersianHelpDiagnosticBeta5
AppName=OrcaSlicer Persian Help Diagnostic
AppVersion=4.0.0-beta5
AppPublisher=Omid Taheri (coolboysalam)
DefaultDirName={localappdata}\OrcaPersianHelpDiagnostic
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=OrcaSlicer-Persian-Help-V4-beta5-diagnostic
Compression=lzma2
WizardStyle=modern
[Files]
Source: "Diagnostic-GUI.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Detect-OrcaSlicer.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "manifest-preview.json"; DestDir: "{app}"; DestName: "manifest.json"; Flags: ignoreversion
[Icons]
Name: "{userprograms}\OrcaSlicer Persian Help Beta 5 Diagnostic"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -WindowStyle Hidden -STA -ExecutionPolicy Bypass -File ""{app}\Diagnostic-GUI.ps1"""
[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -WindowStyle Hidden -STA -ExecutionPolicy Bypass -File ""{app}\Diagnostic-GUI.ps1"""; Description: "Open Beta 5 Diagnostic"; Flags: postinstall nowait skipifsilent runasoriginaluser
