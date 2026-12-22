; Inno Setup script. Built by installer\release.ps1, which passes /DAppVersion=x.y.z and /DSourceDir=<folder with the build>.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\build\bin\WtProgram\release_win-x64"
#endif

#define AppName "WindowTabs"
#define RuntimeUrl "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
AppId={{B3F2C1A0-5D4E-4C7B-9A21-7E6F0D3A8C15}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=boromyr (fork of the WindowTabs project by Maurice Flanagan)
AppPublisherURL=https://github.com/boromyr/WindowTabs
AppSupportURL=https://github.com/boromyr/WindowTabs/issues
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\build\dist
OutputBaseFilename=WindowTabs-{#AppVersion}-Setup
SetupIconFile=..\WtProgram\Resources\Bemo.ico
UninstallDisplayIcon={app}\WindowTabs.exe
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
UsedUserAreasWarning=no
CloseApplications=yes
; The mutex a running WindowTabs holds (Program.fs): Setup and Uninstall ask to close it first
AppMutex=BemoSoftware.WindowTabs
WizardStyle=modern

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
en.RuntimeMissing=The .NET 10 Desktop Runtime is required and was not found.%nSetup will install it now.
it.RuntimeMissing=Serve il .NET 10 Desktop Runtime e non è stato trovato.%nL'installazione lo installerà ora.
es.RuntimeMissing=Se necesita .NET 10 Desktop Runtime y no se ha encontrado.%nEl instalador lo instalará ahora.
fr.RuntimeMissing=Le .NET 10 Desktop Runtime est requis mais introuvable.%nL'installation va l'installer maintenant.
de.RuntimeMissing=Die .NET 10 Desktop Runtime ist erforderlich, wurde aber nicht gefunden.%nSie wird jetzt installiert.
ja.RuntimeMissing=.NET 10 Desktop Runtime が必要ですが見つかりません。%nセットアップが今インストールします。
en.RuntimeFailed=The .NET 10 Desktop Runtime could not be installed. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 and run Setup again.
it.RuntimeFailed=Impossibile installare il .NET 10 Desktop Runtime. Installalo da https://dotnet.microsoft.com/download/dotnet/10.0 e riesegui l'installazione.
es.RuntimeFailed=No se pudo instalar .NET 10 Desktop Runtime. Instálelo desde https://dotnet.microsoft.com/download/dotnet/10.0 y vuelva a ejecutar el instalador.
fr.RuntimeFailed=Impossible d'installer le .NET 10 Desktop Runtime. Installez-le depuis https://dotnet.microsoft.com/download/dotnet/10.0 puis relancez l'installation.
de.RuntimeFailed=Die .NET 10 Desktop Runtime konnte nicht installiert werden. Installieren Sie sie von https://dotnet.microsoft.com/download/dotnet/10.0 und starten Sie das Setup erneut.
ja.RuntimeFailed=.NET 10 Desktop Runtime をインストールできませんでした。https://dotnet.microsoft.com/download/dotnet/10.0 から入手して再度実行してください。
en.RuntimeDownload=Downloading the .NET 10 Desktop Runtime...
it.RuntimeDownload=Download del .NET 10 Desktop Runtime...
es.RuntimeDownload=Descargando .NET 10 Desktop Runtime...
fr.RuntimeDownload=Téléchargement du .NET 10 Desktop Runtime...
de.RuntimeDownload=.NET 10 Desktop Runtime wird heruntergeladen...
ja.RuntimeDownload=.NET 10 Desktop Runtime をダウンロードしています...
en.AutoStart=Start WindowTabs when Windows starts
it.AutoStart=Avvia WindowTabs all'avvio di Windows
es.AutoStart=Iniciar WindowTabs al iniciar Windows
fr.AutoStart=Lancer WindowTabs au démarrage de Windows
de.AutoStart=WindowTabs beim Windows-Start ausführen
ja.AutoStart=Windows の起動時に WindowTabs を開始する
en.RemoveSettings=Also delete your WindowTabs settings?
it.RemoveSettings=Eliminare anche le impostazioni di WindowTabs?
es.RemoveSettings=¿Eliminar también la configuración de WindowTabs?
fr.RemoveSettings=Supprimer aussi les paramètres de WindowTabs ?
de.RemoveSettings=Auch die WindowTabs-Einstellungen löschen?
ja.RemoveSettings=WindowTabs の設定も削除しますか?

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\treeviewadv\license.txt"; DestDir: "{app}\licenses"; DestName: "Aga.Controls-license.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\WindowTabs.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\WindowTabs.exe"; Tasks: desktopicon

[Registry]
; Same value the program itself writes when "run at startup" is on
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WindowTabs"; ValueData: """{app}\WindowTabs.exe"""; Tasks: autostart; Flags: uninsdeletevalue
; Also removed on uninstall when it was turned on in the program instead of in Setup
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "WindowTabs"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\WindowTabs.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// A 10.x WindowsDesktop shared framework folder under Program Files\dotnet (the registry key is not always written)
function IsRuntimeInstalled(): Boolean;
var
  Found: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), Found) then
  try
    repeat
      if (Found.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
      begin
        Result := True;
        Exit;
      end;
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

function InstallRuntimeWithWinget(): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'),
    '/C winget install --id Microsoft.DotNet.DesktopRuntime.10 --exact --silent --accept-package-agreements --accept-source-agreements',
    '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) and IsRuntimeInstalled();
end;

function InstallRuntimeFromMicrosoft(): Boolean;
var
  Page: TDownloadWizardPage;
  Code: Integer;
  Tmp: String;
begin
  Result := False;
  Tmp := ExpandConstant('{tmp}\windowsdesktop-runtime-win-x64.exe');
  Page := CreateDownloadPage(SetupMessage(msgWizardPreparing), CustomMessage('RuntimeDownload'), nil);
  Page.Clear;
  Page.Add('{#RuntimeUrl}', 'windowsdesktop-runtime-win-x64.exe', '');
  Page.Show;
  try
    try
      Page.Download;
      Result := Exec(Tmp, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, Code)
        and ((Code = 0) or (Code = 3010)) and IsRuntimeInstalled();
    except
      Result := False;
    end;
  finally
    Page.Hide;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if IsRuntimeInstalled() then Exit;
  MsgBox(CustomMessage('RuntimeMissing'), mbInformation, MB_OK);
  if not InstallRuntimeWithWinget() then
    if not InstallRuntimeFromMicrosoft() then
      Result := CustomMessage('RuntimeFailed');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and
     (MsgBox(CustomMessage('RemoveSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    DelTree(ExpandConstant('{userappdata}\WindowTabs'), True, True, True);
end;
