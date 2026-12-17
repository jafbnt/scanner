; Instalador Ged Web Scanner — 3 telas no estilo Assistente
; Compilar com: scripts\build-installer.ps1

#define MyAppName "Ged Web Scanner"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Célula Tech"
#define MyAppExeName "GedWebScanner.exe"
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
DefaultDirName={localappdata}\GedWebScanner
DefaultGroupName={#MyAppName}
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyMemo=yes
PrivilegesRequired=lowest
OutputDir={#OutDir}
OutputBaseFilename=GedWebScannerSetup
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
WelcomeLabel1=Bem-vindo ao Assistente de Instalação do [name]
WelcomeLabel2=Este assistente instala o Ged Web Scanner no seu computador.%n%nCom ele você digitaliza documentos neste PC e envia as páginas para o sistema web da sua empresa.%n%nTecnologia Célula Tech.%n%nFeche os outros programas e clique em Avançar para continuar.
WizardReady=Pronto para instalar
ReadyLabel1=Tudo certo para começar a instalação.
ReadyLabel2a=Clique em Instalar para continuar.%n%nSe quiser voltar, use Voltar. Para sair, use Cancelar.
FinishedHeadingLabel=Instalação concluída
FinishedLabel=O Ged Web Scanner foi instalado com sucesso.%n%nEle já está em execução e também abrirá automaticamente quando você entrar no Windows.%n%nClique em Concluir para sair.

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
Filename: "{app}\{#MyAppExeName}"; Parameters: "--autostart"; StatusMsg: "Iniciando o Ged Web Scanner..."; Flags: nowait runhidden skipifsilent; WorkingDir: "{app}"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\unregister-autostart.ps1"""; RunOnceId: "UnregisterScanner"; Flags: runhidden waituntilterminated
