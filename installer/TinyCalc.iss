; TinyCalc installer script for Inno Setup 6
; Build on Windows: open this file in Inno Setup and press Compile (Ctrl+F9),
; or run:  ISCC.exe TinyCalc.iss
; Input files are taken from ..\publish (framework-dependent build).
; Output: installer\Output\TinyCalcSetup-0.0.6.exe

#define MyAppName "TinyCalc"
#define MyAppVersion "0.0.11"
#define MyAppPublisher "wellvil"
#define MyAppExeName "TinyCalc.exe"

[Setup]
AppId={{CAD2FD8F-D049-4700-90BA-9C6EC26D7E84}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=Output
OutputBaseFilename=TinyCalcSetup-{#MyAppVersion}
SetupIconFile=..\app\icon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成する"; GroupDescription: "追加のアイコン:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\README"; Filename: "{app}\README.txt"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Only cleanup on uninstall: the app itself writes this value when the user
; enables "start with Windows", so the installer must not create it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "TinyCalc"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "TinyCalc を起動する"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    { Ask whether to remove settings & history (%APPDATA%\TinyCalc). }
    if MsgBox('設定とヒストリー (%APPDATA%\TinyCalc) も削除しますか?',
              mbConfirmation, MB_YESNO) = IDYES then
      DelTree(ExpandConstant('{userappdata}\TinyCalc'), True, True, True);
  end;
end;
