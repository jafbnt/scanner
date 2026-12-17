; Instalador do Scanner (agente local em http://127.0.0.1:7227)
; Compilar com: scripts\build-installer.ps1

#define MyAppName "Scanner"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Scanner"
#define MyAppURL "http://127.0.0.1:7227"
#define MyAppExeName "Scanner.exe"
#define MyTaskName "ScannerAgent"

#ifndef DistDir
  #define DistDir "..\dist\app"
#endif

#ifndef OutDir
  #define OutDir "..\dist"
#endif

[Setup]
AppId={{A7C3E9F2-4B1D-4E8A-9F6C-2D5B8A1E0C73}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
DefaultDirName={localappdata}\Scanner
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutDir}
OutputBaseFilename=ScannerSetup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
CloseApplications=force
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Iniciar com o Windows (recomendado)"; Flags: checkedonce
Name: "desktopicon"; Description: "Criar atalho na Área de trabalho"; Flags: unchecked

[Files]
Source: "{#DistDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "register-autostart.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "unregister-autostart.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\Abrir interface do Scanner"; Filename: "{#MyAppURL}"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; Registra auto-start (tarefa + HKCU Run) quando a opção estiver marcada
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\register-autostart.ps1"" -ExePath ""{app}\{#MyAppExeName}"""; StatusMsg: "Configurando início automático..."; Flags: runhidden waituntilterminated; Tasks: autostart
Filename: "{app}\{#MyAppExeName}"; Description: "Iniciar o Scanner agora"; Flags: nowait postinstall skipifsilent; WorkingDir: "{app}"

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\unregister-autostart.ps1"""; RunOnceId: "UnregisterScanner"; Flags: runhidden waituntilterminated
