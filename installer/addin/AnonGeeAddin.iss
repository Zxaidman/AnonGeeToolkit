; =============================================================================
;  AnonGee Revit add-in (C#, 3.x) - per-user installer
; =============================================================================
;
;  Installs the AnonGee add-in for Revit 2025, 2026 and 2027 into the current
;  user's add-in folders:
;
;    %APPDATA%\Autodesk\Revit\Addins\<year>\AnonGee.addin   manifest Revit reads
;    %APPDATA%\Autodesk\Revit\Addins\<year>\AnonGee\        add-in DLLs
;
;  Per user on purpose: Revit 2027 no longer loads add-ins from the machine-wide
;  ProgramData folder, and a per-user install needs no administrator rights.
;
;  This is separate from installer\AnonGee.iss, the pyRevit extension (2.x)
;  installer, and has its own AppId, so both can be installed side by side
;  during the migration.
;
;  Compiled by .github/workflows/build-installer.yml. To build locally after
;  staging payload\R2025, payload\R2026 and payload\R2027 (each is the
;  bin\AnonGee.App\R<year>\Release\<tfm>\deploy\ folder):
;
;    iscc /DAppVersion=3.0.0-alpha.1 /DFileVersion=3.0.0.0 installer\addin\AnonGeeAddin.iss
;
;  Silent install for IT deployment (all switches are standard Inno Setup):
;
;    AnonGee-Addin-Setup-<v>.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
;        [/COMPONENTS="r2025,r2027"] [/ALLOWDOWNGRADE] [/LOG="setup.log"]
;
;  Requires Inno Setup 6.3 or later.
; =============================================================================

#ifndef AppVersion
  #error Pass the semantic version: iscc /DAppVersion=3.0.0-alpha.1 /DFileVersion=3.0.0.0 ...
#endif
#ifndef FileVersion
  #error Pass the four-part Windows file version: /DFileVersion=3.0.0.0
#endif
#ifndef PayloadDir
  #define PayloadDir "payload"
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif

; Colours generated from the AnonGee.UI tokens by make_wizard_images.py.
#include "theme.iss"

#define AppName      "AnonGee Revit Add-in"
#define Publisher    "Zxaidman"
; Never change AppGuid: Windows and Inno use it to recognise upgrades.
#define AppGuid      "94DCB499-997D-419C-A7F4-D1DDE5DD658B"
#define AddinsRoot   "{userappdata}\Autodesk\Revit\Addins"

[Setup]
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#Publisher}
AppPublisherURL=https://github.com/Zxaidman/AnonGeeToolkit
AppSupportURL=https://github.com/Zxaidman/AnonGeeToolkit/issues
AppUpdatesURL=https://github.com/Zxaidman/AnonGeeToolkit/releases

; Per user, no UAC prompt. {app} only holds the uninstaller and legal files;
; the add-in itself goes to the Revit add-in folders below.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\AnonGee\RevitAddin
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no

; Revit 2025+ is 64-bit only.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0

; Blockwork Soft look (AnonGee.UI tokens 1.1.1). Follows the Windows light/dark
; setting like the add-in follows Revit's. Images come from make_wizard_images.py.
; includetitlebar: the style draws the title bar and border too, so there is no
; white Windows title bar or frame around the dark wizard.
WizardStyle=modern dynamic windows11 includetitlebar
WizardBackColor={#ThemeBackLight}
WizardBackColorDynamicDark={#ThemeBackDark}
WizardImageFile=assets\welcome-light.png
WizardImageFileDynamicDark=assets\welcome-dark.png
WizardSmallImageFile=assets\small-light.png
WizardSmallImageFileDynamicDark=assets\small-dark.png
; The mark is transparent; fill its box with the header colour so no grey square shows.
WizardSmallImageBackColor={#ThemeBackLight}
WizardSmallImageBackColorDynamicDark={#ThemeBackDark}
; Show the Welcome page: it carries the Blockwork Soft side panel.
DisableWelcomePage=no
SetupIconFile=..\assets\anongee-setup.ico
LicenseFile=..\legal\EULA.txt

Compression=lzma2/max
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=AnonGee-Addin-Setup-{#AppVersion}

UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\anongee-setup.ico
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoCompany={#Publisher}
VersionInfoDescription={#AppName} {#AppVersion} setup

; Revit holds the add-in DLLs open; [Code] asks the user to close Revit
; instead of Restart Manager trying to close it for them.
CloseApplications=no
RestartApplications=no

[LangOptions]
; Same type as the add-in (AnonGee.UI Typography.xaml): Segoe UI for body text
; (13 DIP, about 10 pt), Space Grotesk for display headings. Space Grotesk is
; not installed on Windows, so [Code] loads the copy shipped with Setup
; privately (this process only) before the wizard is created; if that fails
; Windows substitutes a system font.
DialogFontName=Segoe UI
DialogFontSize=10
WelcomeFontName=Space Grotesk
WelcomeFontSize=15

[Types]
Name: "custom"; Description: "Choose Revit versions"; Flags: iscustom

[Components]
Name: "r2025"; Description: "Revit 2025"; Types: custom
Name: "r2026"; Description: "Revit 2026"; Types: custom
Name: "r2027"; Description: "Revit 2027"; Types: custom

[InstallDelete]
; Replace the add-in completely on every install so DLLs removed from a newer
; build never linger, and remove years the user deselected on an upgrade.
Type: filesandordirs; Name: "{#AddinsRoot}\2025\AnonGee"
Type: files;          Name: "{#AddinsRoot}\2025\AnonGee.addin"
Type: filesandordirs; Name: "{#AddinsRoot}\2026\AnonGee"
Type: files;          Name: "{#AddinsRoot}\2026\AnonGee.addin"
Type: filesandordirs; Name: "{#AddinsRoot}\2027\AnonGee"
Type: files;          Name: "{#AddinsRoot}\2027\AnonGee.addin"

[Files]
Source: "{#PayloadDir}\R2025\*"; DestDir: "{#AddinsRoot}\2025"; Components: r2025; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PayloadDir}\R2026\*"; DestDir: "{#AddinsRoot}\2026"; Components: r2026; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PayloadDir}\R2027\*"; DestDir: "{#AddinsRoot}\2027"; Components: r2027; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\assets\anongee-setup.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\legal\EULA.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD_PARTY_NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
; Wizard font (SIL OFL 1.1), kept in {app} so the uninstaller can use it too.
Source: "..\..\src\AnonGee.UI\Themes\Fonts\SpaceGrotesk-Regular.ttf"; DestDir: "{app}\fonts"; Flags: ignoreversion
Source: "..\..\src\AnonGee.UI\Themes\Fonts\SpaceGrotesk-SemiBold.ttf"; DestDir: "{app}\fonts"; Flags: ignoreversion
Source: "..\..\src\AnonGee.UI\Themes\Fonts\SpaceGrotesk-Bold.ttf"; DestDir: "{app}\fonts"; Flags: ignoreversion
Source: "..\..\src\AnonGee.UI\Themes\Fonts\OFL.txt"; DestDir: "{app}\fonts"; Flags: ignoreversion

[UninstallDelete]
; Files the add-in may create next to itself at run time. User settings and
; logs in %LOCALAPPDATA%\AnonGee are kept on purpose.
Type: filesandordirs; Name: "{#AddinsRoot}\2025\AnonGee"
Type: filesandordirs; Name: "{#AddinsRoot}\2026\AnonGee"
Type: filesandordirs; Name: "{#AddinsRoot}\2027\AnonGee"

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#AppGuid}}_is1';
  ThisVersion  = '{#AppVersion}';

{ ---------------------------------------------------------------------------
  Command line helpers
  --------------------------------------------------------------------------- }

function HasParam(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
    begin
      Result := True;
      Exit;
    end;
end;

function HasParamPrefix(const Prefix: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(Copy(ParamStr(I), 1, Length(Prefix)), Prefix) = 0 then
    begin
      Result := True;
      Exit;
    end;
end;

function IsSilent: Boolean;
begin
  Result := HasParam('/SILENT') or HasParam('/VERYSILENT');
end;

{ ---------------------------------------------------------------------------
  Semantic version comparison (semver 2.0.0 precedence, build metadata ignored)
  --------------------------------------------------------------------------- }

function IsNumeric(const S: String): Boolean;
var
  I: Integer;
begin
  Result := Length(S) > 0;
  for I := 1 to Length(S) do
    if (S[I] < '0') or (S[I] > '9') then
    begin
      Result := False;
      Exit;
    end;
end;

{ Returns the text before Sep and leaves the text after it in S. }
function TakeToken(var S: String; const Sep: String): String;
var
  P: Integer;
begin
  P := Pos(Sep, S);
  if P = 0 then
  begin
    Result := S;
    S := '';
  end
  else
  begin
    Result := Copy(S, 1, P - 1);
    S := Copy(S, P + 1, Length(S));
  end;
end;

function SignOf(const N: Integer): Integer;
begin
  if N < 0 then Result := -1
  else if N > 0 then Result := 1
  else Result := 0;
end;

function CompareIdentifier(const A, B: String): Integer;
begin
  if IsNumeric(A) and IsNumeric(B) then
    Result := SignOf(StrToIntDef(A, 0) - StrToIntDef(B, 0))
  else if IsNumeric(A) then
    Result := -1               { numeric identifiers sort below alphanumeric }
  else if IsNumeric(B) then
    Result := 1
  else
    Result := SignOf(CompareStr(A, B));
end;

function CompareSemVer(A, B: String): Integer;
var
  CoreA, CoreB: String;
  I: Integer;
begin
  A := TakeToken(A, '+');
  B := TakeToken(B, '+');
  CoreA := TakeToken(A, '-');   { A now holds the pre-release part }
  CoreB := TakeToken(B, '-');
  for I := 1 to 3 do
  begin
    Result := CompareIdentifier(TakeToken(CoreA, '.'), TakeToken(CoreB, '.'));
    if Result <> 0 then Exit;
  end;
  { A release ranks above any of its pre-releases. }
  if (A = '') and (B = '') then Result := 0
  else if A = '' then Result := 1
  else if B = '' then Result := -1
  else
  begin
    while (A <> '') or (B <> '') do
    begin
      if A = '' then begin Result := -1; Exit; end;
      if B = '' then begin Result := 1; Exit; end;
      Result := CompareIdentifier(TakeToken(A, '.'), TakeToken(B, '.'));
      if Result <> 0 then Exit;
    end;
    Result := 0;
  end;
end;

{ ---------------------------------------------------------------------------
  Brand font: loaded privately (FR_PRIVATE), never installed into Windows
  --------------------------------------------------------------------------- }

const
  FR_PRIVATE = $10;
  FontFiles  = 'SpaceGrotesk-Regular.ttf,SpaceGrotesk-SemiBold.ttf,SpaceGrotesk-Bold.ttf';

function AddFontResourceEx(FileName: String; Flags: Cardinal; Reserved: Cardinal): Integer;
  external 'AddFontResourceExW@gdi32.dll stdcall';
function RemoveFontResourceEx(FileName: String; Flags: Cardinal; Reserved: Cardinal): Integer;
  external 'RemoveFontResourceExW@gdi32.dll stdcall';

// Loads (or with Load = False unloads) every font file found in Dir. When
// Extract is True the files are first unpacked from Setup into Dir (the temp folder).
procedure UseBrandFonts(const Dir: String; const Load, Extract: Boolean);
var
  Names, Name: String;
begin
  Names := FontFiles;
  while Names <> '' do
  begin
    Name := TakeToken(Names, ',');
    try
      if Extract then
        ExtractTemporaryFile(Name);
      if not FileExists(Dir + '\' + Name) then
        Log('Font file missing: ' + Dir + '\' + Name)
      else if Load then
      begin
        if AddFontResourceEx(Dir + '\' + Name, FR_PRIVATE, 0) = 0 then
          Log('Could not load font ' + Name);
      end
      else
        RemoveFontResourceEx(Dir + '\' + Name, FR_PRIVATE, 0);
    except
      Log('Font ' + Name + ': ' + GetExceptionMessage);
    end;
  end;
end;

{ ---------------------------------------------------------------------------
  Environment checks
  --------------------------------------------------------------------------- }

function InstalledVersion: String;
begin
  if not RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', Result) then
    Result := '';
end;

function IsRevitInstalled(const Year: String): Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SOFTWARE\Autodesk\Revit\Autodesk Revit ' + Year) or
            FileExists(ExpandConstant('{commonpf64}\Autodesk\Revit ' + Year + '\Revit.exe'));
end;

function IsRevitRunning: Boolean;
var
  Locator, Service, Processes: Variant;
begin
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Service.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''Revit.exe''');
    Result := Processes.Count > 0;
  except
    Log('Could not check for a running Revit: ' + GetExceptionMessage);
  end;
end;

{ Waits for the user to close Revit. False = give up. }
function WaitForRevitToClose(const Action: String): Boolean;
begin
  Result := True;
  while IsRevitRunning do
  begin
    if IsSilent then
    begin
      Log('Revit is running; cannot ' + Action + ' silently.');
      Result := False;
      Exit;
    end;
    if SuppressibleMsgBox('Revit is running and holds the AnonGee add-in files open.' + #13#10#13#10 +
                          'Save your work, close every Revit window, then click Retry to ' + Action + '.',
                          mbError, MB_RETRYCANCEL, IDCANCEL) = IDCANCEL then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

{ ---------------------------------------------------------------------------
  Setup events
  --------------------------------------------------------------------------- }

function InitializeSetup: Boolean;
var
  Installed: String;
begin
  Result := True;
  UseBrandFonts(ExpandConstant('{tmp}'), True, True);
  Installed := InstalledVersion;
  Log('Installing ' + ThisVersion + '; installed version: ' + Installed);

  if (Installed <> '') and (CompareSemVer(Installed, ThisVersion) > 0) then
  begin
    if IsSilent then
      Result := HasParam('/ALLOWDOWNGRADE')
    else
      Result := MsgBox('A newer AnonGee add-in (' + Installed + ') is installed.' + #13#10#13#10 +
                       'Replace it with the older ' + ThisVersion + '?',
                       mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
    if not Result then
    begin
      Log('Downgrade refused (pass /ALLOWDOWNGRADE to force it).');
      Exit;
    end;
  end;

  Result := WaitForRevitToClose('install');
end;

procedure MarkYear(const Index: Integer; const Year: String; var Deselect: String);
begin
  if IsRevitInstalled(Year) then
    WizardForm.ComponentsList.ItemCaption[Index] := 'Revit ' + Year + '  (installed)'
  else
  begin
    WizardForm.ComponentsList.ItemCaption[Index] := 'Revit ' + Year + '  (not found on this PC)';
    Deselect := Deselect + ',!r' + Year;
  end;
end;

// The built-in style paints list and memo boxes near-black in dark mode; give
// them the theme's surface colour so they sit on the softer Revit-like canvas.
procedure ApplyDarkSurfaces;
begin
  if not IsDarkInstallMode then
    Exit;
  WizardForm.ComponentsList.StyleElements := [seFont, seBorder];
  WizardForm.ComponentsList.Color := {#ThemeSurfaceDarkTColor};
  WizardForm.LicenseMemo.StyleElements := [seFont, seBorder];
  WizardForm.LicenseMemo.Color := {#ThemeSurfaceDarkTColor};
end;

procedure InitializeWizard;
var
  Deselect: String;
begin
  ApplyDarkSurfaces;
  Deselect := '';
  MarkYear(0, '2025', Deselect);
  MarkYear(1, '2026', Deselect);
  MarkYear(2, '2027', Deselect);
  { Preselect only the Revit versions found, unless this is an upgrade (keep
    the user's earlier choice) or the command line chose components. }
  if (Deselect <> '') and (InstalledVersion = '') and not HasParamPrefix('/COMPONENTS=') then
    WizardSelectComponents(Copy(Deselect, 2, Length(Deselect)));
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectComponents) and (WizardSelectedComponents(False) = '') then
  begin
    MsgBox('Choose at least one Revit version.', mbError, MB_OK);
    Result := False;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if WizardSelectedComponents(False) = '' then
    Result := 'No Revit version was selected, so there is nothing to install.'
  else if not WaitForRevitToClose('install') then
    Result := 'Revit is running. Close Revit and run Setup again.';
end;

function InitializeUninstall: Boolean;
begin
  UseBrandFonts(ExpandConstant('{app}\fonts'), True, False);
  Result := WaitForRevitToClose('uninstall');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // Release the font files before Uninstall deletes the fonts folder.
  if CurUninstallStep = usUninstall then
    UseBrandFonts(ExpandConstant('{app}\fonts'), False, False);
end;
