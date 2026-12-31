; Inno Setup Script for Plantoir
; Configured for zero-admin / per-user installation in school environments

#ifndef AppVersion
#define AppVersion "1.4.3"
#endif

; publish.ps1 passes a short subst-drive path here: compiled from the repo's
; own depth, 103 toolchain files exceed MAX_PATH and ISCC aborts mid-compress
; with "The system cannot find the path specified".
#ifndef PublishDir
#define PublishDir "Plantoir\bin\Release\net9.0-windows10.0.19041.0\win-x64\publish"
#endif

[Setup]
AppId={{A14C3E2D-5F6B-4820-9D7A-83B92A769CE1}}
AppName=Plantoir
AppVersion={#AppVersion}
AppPublisher=Russell Gordon
AppPublisherURL=https://plantoir.app/
AppSupportURL=https://plantoir.app/support/
AppUpdatesURL=https://plantoir.app/
DefaultDirName={localappdata}\Programs\Plantoir
DisableProgramGroupPage=yes
; Per-user ONLY (Russell, 2026-10-01): no "install for all users" choice, so
; every copy this makes is under %LOCALAPPDATA%\Programs and can update itself
; (AppUpdates.IsPerUserInstall). An all-users copy left by an older installer
; still says it needs an administrator rather than updating beside itself.
PrivilegesRequired=lowest
; File times are stored in UTC (#559). The app trusts the build's manifest of
; the bundled tools (Toolchain\.hashes, exact UTC times) when an installed
; file's time is the manifest's rounded DOWN by under 2 s, which is what Inno's
; default TimeStampRounding=2 does. Stored as LOCAL time instead, every file
; would shift by an hour for a teacher who installs on the other side of a
; clocks change (1 November) from the build, and no tolerance covers that:
; every file would be read in full again on the first launch after the update.
TimeStampsInUTC=yes
OutputDir=dist
OutputBaseFilename=PlantoirSetup
SetupIconFile=Plantoir\Assets\Plantoir.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=*Plantoir*,*plantoir-mcp*,*llama-server*
UninstallDisplayIcon={app}\Plantoir.exe
; The Licence Agreement page (#1010, Russell's rulings of 2026-11-19, option
; A): Plantoir's MIT text (the same words as the repository's LICENSE), the
; third-party notice, and the terms for Microsoft's vcruntime140.dll that the
; Visual Studio Community licence asks end users to agree to. Inno shows it
; first, before the folder, and lets Next work only while "I accept the
; agreement" is chosen. It is never shown under /SILENT or /VERYSILENT (Inno
; skips the page unless the install is a normal, visible one), so Plantoir's
; own update passes it by: a teacher already on 1.x is updated silently, and
; Plantoir's own Licence Agreement step asks them when they next open it
; (#1018; Russell, 2026-12-23, ruling 116, in place of ruling 5 of
; 2026-11-19). A newer installer run by hand is a visible install, so it
; shows the page again and asks again.
; The page's words are in [Messages]; InitializeWizard clears its default
; choice and gives the pair its Tab stop. documentation/12-windows-app.md,
; "The Licence Agreement page".
LicenseFile=installer-licence.txt

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

; Every message the Licence Agreement page shows, in the spelling the rest of
; Plantoir uses (Russell, 2026-11-19, ruling 4: "Licence"). Default.isl says
; "License" in the title and in the sentence above the text; the other three
; are Default.isl's own words, set here too so the whole page is written in
; one place and an Inno upgrade cannot change it unseen.
[Messages]
WizardLicense=Licence Agreement
LicenseLabel=Please read the following important information before continuing.
LicenseLabel3=Please read the following Licence Agreement. You must accept the terms of this agreement before continuing with the installation.
LicenseAccepted=I &accept the agreement
LicenseNotAccepted=I &do not accept the agreement

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

; Inno never removes a file a newer version no longer carries, and the TikZ
; engine's node_modules (#503) is installed from a lockfile: after a lockfile
; change, a package the new tree dropped would stay beside the new ones and
; Node could resolve it. So the folder is emptied before [Files] puts the
; current tree back. (runtime\quartz\node_modules has always had the same
; exposure; its tree has not changed since Quartz v4.5.0 was pinned, and was
; still identical on Node 22, #675.) The music engine's (#679) is the same.
; runtime\node is emptied for the same
; reason since #675: Node 20.18.1 -> 22.23.4 replaces node.exe and the npm it
; carries (10.9.9 now), and the files an older npm had that the new one does not
; would otherwise stay inside it, for Node to resolve. And
; runtime\vendor\geogebra (#687): scripts\geogebra_engine.py makes the folder
; whole, so the next GeoGebra version must not inherit this one's files; and
; runtime\vendor\three (#691, scripts\models_engine.py) is the same.
; runtime\vendor\circuitjs (#487): scripts\circuit_engine.py, the same.
; runtime\wrangler (#719): wrangler 4.80.0 -> 4.156.0 is an npm prefix
; install whose dependencies are hoisted into runtime\wrangler\node_modules,
; and the move changes most of them in place (89 -> 91 packages; sharp
; 0.34.5 -> 0.35.5, ws 8.18.0 -> 8.21.0, undici 7.24.4 -> 7.30.1, miniflare
; 4 -> 5), so every file an old version had and its new one does not would
; stay beside the new tree, for Node to resolve and for the audit to find.
; runtime\python (#764): Python 3.11.9 -> 3.14.10 renames the interpreter's
; own files (python311.dll, python311.zip, python311._pth -> python314.*), and
; 3.11's get-pip installed setuptools, wheel and packaging, which 3.14's does
; not; Pillow's and PyYAML's cp311 .pyd files and the old pip's dist-info
; would stay in Lib\site-packages too. Python 3.14 loads none of them (it
; reads python314._pth only, and a cp311 extension is not a cp314 one), but a
; tree holding two Pythons is what the next reader and the next audit find.
; A process running from one of these folders holds its files, so nothing may
; be deleted here while one runs: that work is waited for, and a preview's
; server ended, BEFORE this section runs (#700, installer-running-work.iss).
; Toolchain\scripts\__pycache__ (#700): bytecode some run of the bundled
; scripts wrote beside them, which no version ships; measured over 1.9.0, 12
; .pyc files for three Pythons (cpython-311, -312 and -314) were the only
; files an upgrade left that the new version does not carry.
; Help (#886): a page a later release drops would otherwise stay beside the
; new ones.
[InstallDelete]
Type: filesandordirs; Name: "{app}\runtime\vendor\tikz-engine\node_modules"
Type: filesandordirs; Name: "{app}\runtime\vendor\music-engine\node_modules"
Type: filesandordirs; Name: "{app}\runtime\node"
Type: filesandordirs; Name: "{app}\runtime\vendor\geogebra"
Type: filesandordirs; Name: "{app}\runtime\vendor\three"
Type: filesandordirs; Name: "{app}\runtime\vendor\circuitjs"
Type: filesandordirs; Name: "{app}\runtime\wrangler"
Type: filesandordirs; Name: "{app}\runtime\python"
Type: filesandordirs; Name: "{app}\Toolchain\scripts\__pycache__"
Type: filesandordirs; Name: "{app}\Help"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; The third-party notice the Licence Agreement page names (#1010), beside the
; files it describes. Renamed .txt so a double-click opens it in Notepad.
Source: "..\THIRD_PARTY_LICENSES.md"; DestDir: "{app}"; DestName: "THIRD_PARTY_LICENSES.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Plantoir"; Filename: "{app}\Plantoir.exe"
Name: "{autodesktop}\Plantoir"; Filename: "{app}\Plantoir.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Plantoir.exe"; Description: "{cm:LaunchProgram,Plantoir}"; Flags: nowait postinstall skipifsilent
; Plantoir's own update (#337, bundle-8 ruling 1): the in-app Install passes
; /RELAUNCH=1, so "Install and Reopen" is true of a /VERYSILENT install that
; skipifsilent above would otherwise never reopen. The at-quit install does not
; pass it, and nothing else does.
; This entry runs BEFORE ssPostInstall, so what the reopened Plantoir looks for
; as it starts is put right here, before it starts (BeforeReopeningPlantoir, #781).
Filename: "{app}\Plantoir.exe"; Flags: nowait; Check: WantsRelaunch; BeforeInstall: BeforeReopeningPlantoir

[Code]
// Terminate background helper processes before updating files. CloseApplications
// only catches processes the Restart Manager can see holding our files; these
// two are windowless console helpers, so kill them explicitly at ssInstall,
// the step that fires just before file copying begins.
//
// NOT on Plantoir's own update (/PLANTOIRUPDATE=1, #337 bundle-8 rulings 2 and
// 8): the app refuses to start that install while ANY plantoir-mcp runs (one
// may be publishing in a folder the app has never opened), and passes
// /NOCLOSEAPPLICATIONS so Restart Manager does not close plantoir-mcp or a
// scheduled run either -- CloseApplicationsFilter below still names them for a
// hand-run install. InitializeSetup also refuses an update while plantoir-mcp
// runs, for one started after the app's last check. A file still in use at
// copy time made the update fail part way (measured 2026-11-12, #700: a
// preview serving, exit 5, a broken install), so PrepareToInstall now waits
// for work running from {app}, or ends a preview's server, before any file is
// changed (installer-running-work.iss, below). A hand-run installer keeps the
// kill and the closing.
#include "installer-running-work.iss"

function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:PLANTOIRUPDATE|0}') = '1';
end;

function InitializeSetup: Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  if IsUpdate then
  begin
    // find.exe exits 0 when the name is in tasklist's output: a plantoir-mcp is running.
    if Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq plantoir-mcp.exe" | find /I "plantoir-mcp.exe"',
            '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0) then
    begin
      Result := False;
      // #700: the refusal leaves its marker, so the trail says so even when
      // nothing is reopened (and with the version that waited).
      RunningWorkWriteRefusalMarker('assistant');
      // Ruling 12: the app has already quit, so reopen it and let it say why.
      if ExpandConstant('{param:RETURNTO|}') <> '' then
        Exec(ExpandConstant('{param:RETURNTO|}'), '--update-not-installed', '', SW_SHOW, ewNoWait, ResultCode);
    end;
  end;
end;

// The Licence Agreement page opens with neither choice made (#1010). Inno
// checks "I do not accept the agreement" when the page is created; Microsoft's
// guidance for a setting with legal implications, such as a licence
// agreement, is that it "can't have default selections" (Windows desktop UX
// guide, "First Experience"). With neither checked, Inno keeps Next disabled
// (it enables Next only while LicenseAcceptedRadio is checked) until the
// teacher chooses "I accept the agreement".
//
// The pair keeps one Tab stop, on "I do not accept the agreement" (#1010
// review). Delphi's radio button sets its Tab stop to match Checked, so
// clearing both took the pair out of the Tab order: measured on the Windows
// VM, Tab went only between the text and Cancel, and Alt+A was the one way
// in. Windows chooses a radio button when the keyboard moves the focus onto
// it, so the stop is on the safe choice: Tab lands on "I do not accept" (Next
// stays disabled), the up arrow moves to "I accept the agreement" and
// chooses it, and Alt+A still chooses it directly. A Tab stop on "I accept"
// would accept the agreement by Tab alone. Microsoft: a group of radio
// buttons has a single Tab stop and the arrow keys move within it.
procedure InitializeWizard;
begin
  WizardForm.LicenseNotAcceptedRadio.Checked := False;
  WizardForm.LicenseAcceptedRadio.Checked := False;
  WizardForm.LicenseNotAcceptedRadio.TabStop := True;
end;

function WantsRelaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

// Before ANY file is changed (#700): runs before [InstallDelete] and [Files],
// and before Restart Manager's check on a hand-run install. A non-empty answer
// stops setup on the Preparing to Install page, which a silent install leaves
// with exit code 7, nothing deleted and nothing copied.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := RunningWorkBeforeChangingFiles(IsUpdate, WantsRelaunch, False);
end;

// The `app updated` trail line (#428 item 1): Plantoir writes "by its own
// updater" only when this file names the version now running, and removes it at
// every launch (AppUpdates.ConsumeUpdatedByItselfMarker). EVERY install deletes
// it before copying, and only an update whose files are all in place writes it,
// so a refused or failed update can never make a later hand install read as
// the updater's. In the state folder, where the app looks, never under {app}.
// Written ONCE: before the [Run] entry that reopens Plantoir, which Inno Setup
// runs ahead of ssPostInstall, or, for an update at quit, which reopens
// nothing, at ssPostInstall. Written at both, it would come back after the
// reopened Plantoir had read and removed it.
function UpdatedByItselfMarker: String;
begin
  Result := AddBackslash(RunningWorkStateFolder) + 'installed-by-its-own-updater.txt';
end;

procedure WriteUpdatedByItselfMarker;
begin
  ForceDirectories(RunningWorkStateFolder);
  SaveStringToFile(UpdatedByItselfMarker, '{#AppVersion}', False);
end;

// The reopening [Run] entry's BeforeInstall. The copy has ended: a scheduled
// deploy that came due during it may run again, and the `app updated` line can
// say who updated Plantoir.
procedure BeforeReopeningPlantoir;
begin
  RunningWorkInstallingEnds;
  if IsUpdate then
    WriteUpdatedByItselfMarker;
end;

// contracts/toolchain.json, windowsNodeVcRuntime.agreeing (#1018): the record
// that this Windows account agreed, and which words it agreed to. The step in
// the app writes the same (LicenceAgreement.cs); LicenceAgreementTests holds
// the two equal.
const
  LicenceTermsVersion = '2026-11-19';

function LicenceAgreedRecord: String;
begin
  Result := ExpandConstant('{localappdata}\Plantoir\licence-agreed.txt');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep = ssInstall then
  begin
    // Looked for again (#700): a hand-run wizard can sit on Restart Manager's
    // page for minutes after PrepareToInstall, and a scheduled deploy can
    // start meanwhile. Still before [InstallDelete]; Abort here ends setup
    // with nothing changed.
    if RunningWorkBeforeChangingFiles(IsUpdate, WantsRelaunch, True) <> '' then
      Abort;
    // A scheduled run that starts during the copy leaves its deploy for later while this is there.
    RunningWorkInstallingBegins;
    DeleteFile(UpdatedByItselfMarker);
    if not IsUpdate then
    begin
      Exec('taskkill.exe', '/F /IM plantoir-mcp.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Exec('taskkill.exe', '/F /IM llama-server.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    end;
  end;
  if CurStep = ssPostInstall then
  begin
    RunningWorkInstallingEnds;
    RunningWorkInstalledCleanly;
  end;
  // The teacher agreed on the Licence Agreement page (#1018), so Plantoir's
  // own step never asks them: the record LicenceAgreement.HasAgreed looks for,
  // written before [Run] opens Plantoir. Only an install whose page was SHOWN
  // counts; a silent one (Plantoir's own update included) asked nobody.
  if (CurStep = ssPostInstall) and (not WizardSilent) and WizardForm.LicenseAcceptedRadio.Checked then
  begin
    ForceDirectories(ExpandConstant('{localappdata}\Plantoir'));
    SaveStringToFile(LicenceAgreedRecord, LicenceTermsVersion, False);
  end;
  if (CurStep = ssPostInstall) and IsUpdate and (not WantsRelaunch) then
    WriteUpdatedByItselfMarker;
end;

// #700: a failed or cancelled install must not leave the installing marker
// (ssPostInstall never comes for one). Harmless when it was never written.
procedure DeinitializeSetup;
begin
  RunningWorkInstallingEnds;
end;