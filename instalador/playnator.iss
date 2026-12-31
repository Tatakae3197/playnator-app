#ifndef Versao
  #define Versao "0.0.0"
#endif
[Setup]
AppId={{8C1B9C0E-5C6B-4E0F-9B57-7E0C6D1F2A41}
AppName=Playnator
AppVersion={#Versao}
AppPublisher=Playnator
DefaultDirName={localappdata}\Programs\Playnator
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\saida
OutputBaseFilename=Playnator-{#Versao}-instalador
SetupIconFile=..\src\Playnator\Assets\playnator.ico
UninstallDisplayIcon={app}\Playnator.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
ChangesAssociations=yes
CloseApplications=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "atalho"; Description: "Criar atalho na área de trabalho"

[InstallDelete]
Type: filesandordirs; Name: "{app}\*"

[Files]
Source: "..\saida\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Playnator"; Filename: "{app}\Playnator.exe"
Name: "{autodesktop}\Playnator"; Filename: "{app}\Playnator.exe"; Tasks: atalho

[Registry]
Root: HKCU; Subkey: "Software\Classes\Playnator.Filme"; ValueType: string; ValueData: "Filme"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Playnator.Filme\DefaultIcon"; ValueType: string; ValueData: "{app}\Playnator.exe,0"
Root: HKCU; Subkey: "Software\Classes\Playnator.Filme\shell\open\command"; ValueType: string; ValueData: """{app}\Playnator.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Applications\Playnator.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Playnator"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\Playnator.exe\shell\open\command"; ValueType: string; ValueData: """{app}\Playnator.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\.mkv\OpenWithProgids"; ValueType: none; ValueName: "Playnator.Filme"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.mp4\OpenWithProgids"; ValueType: none; ValueName: "Playnator.Filme"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.m2ts\OpenWithProgids"; ValueType: none; ValueName: "Playnator.Filme"; Flags: uninsdeletevalue

Root: HKCU; Subkey: "Software\Classes\playnator"; ValueType: string; ValueData: "URL:Playnator"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\playnator"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\playnator\shell\open\command"; ValueType: string; ValueData: """{app}\Playnator.exe"" ""%1"""

[Run]
Filename: "{app}\Playnator.exe"; Flags: nowait; Check: Reabrir
Filename: "{app}\Playnator.exe"; Description: "Abrir o Playnator"; Flags: nowait postinstall skipifsilent

[Code]
// A IA de tradução ocupa quase 6 GB e ficaria esquecida no disco de quem desinstala.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Dados: String;
begin
  Dados := ExpandConstant('{localappdata}\Playnator');
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) and DirExists(Dados) then
    if MsgBox('Apagar também os dados do Playnator neste computador?' + #13#10#13#10 + 'São as capas, o ponto em que você parou cada filme, as chaves e a IA de tradução. Os seus filmes não são apagados.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(Dados, True, True, True);
end;

// O botão Atualizar instala em silêncio e pede para abrir o app de novo.
function Reabrir: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:REABRIR|0}') = '1');
end;
