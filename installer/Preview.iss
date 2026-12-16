; Untagged CI builds install the exact tested bundle alongside the public release.
#define PreviewName "LIME Harness Preview"
#define AppExe "LIME Harness.exe"
[Setup]
AppId=LimeHarnessPreview
AppName={#PreviewName}
AppVersion={#Revision}
DefaultDirName={localappdata}\LimeHarness\Preview
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\LocalAIStarterPack\Assets\LimeHub.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\dist\preview
OutputBaseFilename=LIME-Harness-{#Revision}-Setup
Compression=zip/fast
WizardStyle=modern
DisableProgramGroupPage=yes

[Files]
Source: "..\dist\LIME-Harness-Unified-win-x64\*"; DestDir: "{app}"; Excludes: "LIME Harness.pdb,Microsoft.Web.WebView2*.xml"; Flags: recursesubdirs createallsubdirs ignoreversion

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"

[Icons]
Name: "{userprograms}\{#PreviewName}"; Filename: "{app}\{#AppExe}"
Name: "{userdesktop}\{#PreviewName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "--tab=setup"; Description: "Open {#PreviewName}"; Flags: postinstall nowait skipifsilent
