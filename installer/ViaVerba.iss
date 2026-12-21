; Via.Verba - instalator pre Inno Setup 7.1 (64-bit). Kompiluje build-installer.ps1.
; Verzia sa berie z ViaVerba.exe (Directory.Build.props).

#define AppName "Via.Verba"
#define AppExe "ViaVerba.exe"
#define SrcDir "..\publish\ViaVerba"
#define AppVersion GetStringFileInfo(SrcDir + "\" + AppExe, "ProductVersion")
#define AppFileVersion GetStringFileInfo(SrcDir + "\" + AppExe, "FileVersion")

[Setup]
AppId={{6B1E2C4D-8F3A-4E5B-9C7D-2A1B3C4D5E6F}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=VIAIMAGIA.COM
AppPublisherURL=https://viaimagia.com
AppSupportURL=https://viaimagia.com
AppCopyright=© 2026 VIAIMAGIA.COM, Claude & Gemini
VersionInfoVersion={#AppFileVersion}
SetupArchitecture=x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Instalator sa na zaciatku opyta: len pre mna (bez spravcu) alebo pre vsetkych (Program Files, spravca).
; Hromadna instalacia IT: ViaVerba-<verzia>-setup.exe /VERYSILENT /ALLUSERS
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
SetupIconFile=..\assets\ViaVerba.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName} {#AppVersion}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\publish
OutputBaseFilename=ViaVerba-{#AppVersion}-setup
LicenseFile=..\licenses\README.txt
CloseApplications=yes

[Languages]
#if FileExists(AddBackslash(CompilerPath) + "Languages\Slovak.isl")
Name: "sk"; MessagesFile: "compiler:Languages\Slovak.isl"
#endif
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SrcDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Licencie"; Filename: "{app}\licenses"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; Automaticka aktualizacia z programu (/SILENT /VVRESTART=1): po tichej instalacii sa program sam spusti znova ako povodny pouzivatel.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: RestartAfterSilent

; Nastavenia, diktaty a priecinky pouzivatela sa pri odinstalovani NEMAZU (su v Dokumentoch a AppData).

[Code]
function RestartAfterSilent: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:VVRESTART|0}') = '1');
end;
