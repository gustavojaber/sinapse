; Instalador do Sinapse para Windows (Inno Setup 6). Instala só para o usuário, sem pedir administrador.
; Codificação: UTF-8 com BOM.

[Setup]
AppId={{7B0E3C1D-5A52-4F0C-9C1B-51A9A3D7E235}
AppName=Sinapse
AppVersion=3.5
AppPublisher=Sinapse
DefaultDirName={autopf}\Sinapse
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
AppMutex=Local\Sinapse.Aberto
SetupIconFile=Sinapse.ico
UninstallDisplayIcon={app}\Sinapse.exe
OutputDir=saida
OutputBaseFilename=Sinapse-Instalador
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktop"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "saida\Sinapse.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Sinapse"; Filename: "{app}\Sinapse.exe"
Name: "{autodesktop}\Sinapse"; Filename: "{app}\Sinapse.exe"; Tasks: desktop

[Run]
Filename: "{app}\Sinapse.exe"; Description: "{cm:LaunchProgram,Sinapse}"; Flags: nowait postinstall skipifsilent

; As tasks em %APPDATA%\Sinapse não são apagadas ao desinstalar
[UninstallRun]
Filename: "{app}\Sinapse.exe"; Parameters: "--desinstalar"; RunOnceId: "avisos"; Flags: runhidden
