#ifndef SourceDir
  #error "Pass /DSourceDir=<clean staged portable launcher directory>"
#endif
#ifndef OutputDir
  #error "Pass /DOutputDir=<output directory>"
#endif
[Setup]
AppId={{6F3E7C96-18F0-443A-BEC9-76AD1E1AE27D}
AppName=KebDee DevServer
AppVersion=0.5.0
AppPublisher=KebDee
AppPublisherURL=https://github.com/ronayuth/KebDeeDevServer
AppSupportURL=https://github.com/ronayuth/KebDeeDevServer/issues
DefaultDirName={localappdata}\KebDeeDevServer
DefaultGroupName=KebDee DevServer
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=KebDeeDevServer-Setup-0.5.0
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\KebDeeDevServer.exe
AppMutex=Local\KebDeeDevServer-SetupGuard
CloseApplications=no
RestartApplications=no
LicenseFile={#SourceDir}\LICENSE
VersionInfoVersion=0.5.0.0

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
; Explicit launcher files ONLY. Never package or delete www, data, etc, bin, tools, logs or backups.
Source: "{#SourceDir}\KebDeeDevServer.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\RECOVERY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\scripts\Prepare-Runtimes.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "{#SourceDir}\scripts\Install-Runtimes.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "{#SourceDir}\scripts\New-ReleaseZip.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion

[Icons]
Name: "{group}\KebDee DevServer"; Filename: "{app}\KebDeeDevServer.exe"
Name: "{userdesktop}\KebDee DevServer"; Filename: "{app}\KebDeeDevServer.exe"; Tasks: desktopicon

[Code]
function InitializeUninstall(): Boolean;
begin
  Result := SuppressibleMsgBox(
    'Stop all services, disable Windows Auto Start and sync disabled local domains before uninstalling. Your runtime, databases, projects and configuration folders will be retained. Continue?',
    mbConfirmation, MB_YESNO, IDNO) = IDYES;
end;
