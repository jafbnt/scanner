; Instalador GED Connector (Scanner) — 3 telas no estilo Assistente
; Compilar com: scripts\build-installer.ps1

#define MyAppName "GED Connector"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "GED Connector"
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
DefaultDirName={localappdata}\Scanner
DefaultGroupName={#MyAppName}
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyMemo=yes
PrivilegesRequired=lowest
OutputDir={#OutDir}
OutputBaseFilename=GEDConnectorSetup
SetupIconFile=ged-connector.ico
WizardImageFile=wizard-image.bmp
WizardSmallImageFile=wizard-small.bmp
WizardStyle=classic
LicenseFile=License.txt
Compression=lzma2
SolidCompression=yes
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=force
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoVersion={#MyAppVersion}

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Messages]
WelcomeLabel1=Bem-vindo ao Assistente de Instalação do %1
WelcomeLabel2=O Assistente instalará o [name] no seu computador.%n%nO GED Connector é o agente local de digitalização usado pela aplicação web: o navegador pede a folha, este programa aciona o scanner da máquina e devolve PDF ou imagens.%n%nRecomenda-se fechar os demais aplicativos antes de continuar. Clique em Avançar para prosseguir.
WizardReady=Pronto para instalar o programa
ReadyLabel1=O Assistente está pronto para iniciar a instalação.
ReadyLabel2a=Clique em Instalar para começar.%n%nSe quiser revisar ou alterar alguma opção, clique em Voltar. Clique em Cancelar para sair do Assistente.
FinishedHeadingLabel=Assistente de Instalação concluído
FinishedLabel=O Assistente instalou o [name] com êxito neste computador. Clique em Concluir para sair do Assistente.%n%nO GED Connector já foi iniciado e também abrirá automaticamente com o Windows.

[Files]
Source: "{#DistDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "register-autostart.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "unregister-autostart.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "ged-connector.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "License.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\ged-connector.ico"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\ged-connector.ico"

[Run]
; Auto-start obrigatório + inicia já na instalação (sem checkbox na tela final)
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\register-autostart.ps1"" -ExePath ""{app}\{#MyAppExeName}"""; StatusMsg: "Configurando início automático..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; StatusMsg: "Iniciando o GED Connector..."; Flags: nowait runhidden skipifsilent; WorkingDir: "{app}"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\unregister-autostart.ps1"""; RunOnceId: "UnregisterScanner"; Flags: runhidden waituntilterminated
