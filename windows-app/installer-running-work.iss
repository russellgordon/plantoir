// Work still running from the installed copy, looked for BEFORE the installer
// changes any file (#700). Included by installer.iss and, unchanged, by the
// harness in installer-tests\, so the code the harness proves is the code
// that ships. Pascal only: no [Section] in this file.
//
// What the night of 2026-11-11/12 measured (documentation/12-windows-app.md ->
// "The installer waits for work that is still running (#700)"): the update
// from 1.9.0 runs 1.9.0's app code with the NEW installer, with
// /NOCLOSEAPPLICATIONS, so Restart Manager closes nothing, and [InstallDelete]
// then empties runtime\node and runtime\python while a process runs from
// them. A preview's node.exe never exits: the copy of runtime\node\node.exe
// failed "in use", the hidden box defaulted to Abort, setup exited 5 and its
// rollback could not put back what [InstallDelete] had removed (a broken
// install). A build's python.exe that had exited by the time [Files] reached
// it gave exit 0 with python311.dll and a loaded cp311 .pyd left beside 3.14.
//
// So, before [InstallDelete] (PrepareToInstall runs before it, and before
// Restart Manager's own check), and again at ssInstall (the last moment before
// [InstallDelete], which a hand-run wizard can reach minutes later):
//   - a preview's serving node.exe is ENDED, with its children: a preview is
//     not work a teacher loses (appUpdates.mayNotInstallWhile: an open preview
//     does not hold an update), and it never exits by itself. It is ended only
//     once nothing else is working, and on a hand-run install only at ssInstall,
//     when the copying is about to begin (#781): until then the teacher can
//     still choose Cancel or Install Later, or the wait can run out, and an
//     install that did not happen must not have cost them their preview;
//   - llama-server.exe on the update path is ended too: the local assistant's
//     engine, which the app that started it has already quit;
//   - any other process whose executable is under {app} (a build's python or
//     node, a deploy's python or wrangler node, a scheduled run's Plantoir.exe,
//     the quitting app itself) is WAITED for, never killed: a deploy cut part
//     way is the one thing a teacher cannot get back;
//   - a launcher (preview.ps1 or deploy.ps1 of a working folder, #779) is
//     waited for too: its PowerShell is outside {app}, and it is about to run
//     a build from there;
//   - a silent install waits up to RunningWorkWaitSeconds and then REFUSES
//     (PrepareToInstall returns a message: exit code 7, nothing changed); a
//     hand-run wizard asks Retry or Cancel instead, with no time limit, but
//     not within RunningWorkGraceAfterEndingMs of ending something, so the
//     python a just-ended preview leaves behind is not asked about as work;
//   - Install and Reopen shows a small window of its own while it waits for
//     work (#781), so the wait is not silent, with one button, Install Later,
//     which refuses as the time limit does. An at-quit install shows nothing.
//
// How processes are found: K32EnumProcesses, then OpenProcess with
// PROCESS_QUERY_LIMITED_INFORMATION and QueryFullProcessImageNameW for the
// path, and NtQueryInformationProcess(ProcessCommandLineInformation) for the
// command line of the few under {app}, and of any powershell.exe. Kernel calls, so nothing here can hang
// the way a WMI query can when the WMI service is slow or broken; no wmic
// (gone from current Windows) and no PowerShell. A process whose path cannot
// be read (another account's, or a protected one) cannot be under this
// per-user {app}. A command line that cannot be read makes a node.exe count as
// WORK, never as a preview: the safe direction is to wait, not to kill.

// CreateCustomForm takes its size since 6.6.0, so an older compiler cannot
// build the waiting window (#781).
#if Ver < 0x06060000
  #error The Plantoir installer needs Inno Setup 6.6 or later. Install the newest Inno Setup 6, then try again.
#endif

#ifndef RunningWorkWaitSeconds
  // Ten minutes. The longest work the documentation has measured on this
  // project's PC: getting a Swift course ready plus its build, 263 s; a full
  // rebuild 63-129 s; a deploy's Cloudflare wait up to 120 s on top of its
  // build; and a scheduled deploy waits up to ten minutes for a busy course
  // before it starts. The app's own gate holds an update for the work it knows
  // of, so the installer meets only work the app did not see. Beyond ten
  // minutes the install is refused, the teacher's copy is left exactly as it
  // was, and the update is offered again.
  #define RunningWorkWaitSeconds 600
#endif

#ifndef RunningWorkSilent
  // Which path a look takes: the silent wait, or the hand-run wizard's
  // Retry/Cancel box. installer.iss never defines this. The harness compiles
  // one installer with it set to False, so a /VERYSILENT /SUPPRESSMSGBOXES run
  // takes the hand-run path and the box answers its default (Cancel) unseen
  // and unheard: a box that would have been shown is a refusal in its log.
  #define RunningWorkSilent "WizardSilent"
#endif

#ifndef RunningWorkGraceAfterEndingMs
  // After this run ENDED something (a preview's server, the assistant's
  // engine), the hand-run wizard looks again for this long before it asks.
  // What it ended leaves remains that are about to go: a preview's
  // build_site.py python exits once its server is gone (measured on the real
  // installer, 2026-11-12: 0.3 s after the ending; B2, silent: nothing running
  // 1.24 s after it). Without this, the look that ended the server counted that
  // python as work and asked "still building or deploying" about a preview.
  // Real work beside a preview is still asked about, this much later.
  #define RunningWorkGraceAfterEndingMs 5000
#endif

#ifndef RunningWorkWindowAfterMs
  // Work seen for this long before the waiting window is shown (ruled
  // 2026-11-13: "after about 2 seconds"), so work that is about to end does
  // not make a window blink.
  #define RunningWorkWindowAfterMs 2000
#endif

const
  RwProcessQueryLimitedInformation = $1000;
  RwProcessBasicInformation = 0;
  RwProcessCommandLineInformation = 60;
  RwWaitSeconds = {#RunningWorkWaitSeconds};
  RwGraceAfterEndingMs = {#RunningWorkGraceAfterEndingMs};
  RwWindowAfterMs = {#RunningWorkWindowAfterMs};

  // What a teacher reads. Plain words (CLAUDE.md rule 1): no "runtime",
  // "script", "process" or "toolchain". Windows mechanics with no mac
  // counterpart (the mac's updater is Sparkle), so they live here and the
  // reason is in documentation/12-windows-app.md.
  RwStillWorkingRetry =
    'Plantoir is still building or deploying a course.' + #13#10#13#10 +
    'Wait for it to finish, then click Retry. Or click Cancel to install another time.';
  // Added to the question above when a preview is open (#781, ruled 2026-11-13).
  RwPreviewWillBeClosed = 'A preview that is open will be closed.';
  // The waiting window (#781, ruled 2026-11-13). Its title is the app's name.
  RwWaitingTitle = 'Plantoir';
  RwWaitingSentence =
    'Plantoir will finish updating when the course it is building or deploying is done.';
  RwWaitingInstallLater = 'Install Later';
  RwRefusedForWork =
    'Plantoir is still building or deploying a course, so the new version was not installed. ' +
    'Run this installer again once that has finished.';
  RwRefusedForAssistant =
    'An assistant in another app is using Plantoir, so the new version was not installed.';
  RwRefusedReopened =
    'Plantoir was opened again, so the new version was not installed. It will be offered again.';

  // What the reopened app is told (AppUpdates.UpdateNotInstalledForWorkArgument).
  RwNotInstalledForWorkArgument = '--update-not-installed-for-work';

  // The markers in the state folder (AppUpdates.NotInstalledMarker and
  // AppUpdates.InstallingMarkerPrefix).
  RwNotInstalledMarker = 'update-not-installed.txt';
  RwInstallingMarkerPrefix = 'installing.';
  // When the last copy began and ended (AppUpdates.WasBeingInstalledAt).
  RwLastCopyBeganMarker = 'last-copy-began.txt';
  RwLastCopyEndedMarker = 'last-copy-ended.txt';

function RwGetCurrentProcessId: Cardinal;
  external 'GetCurrentProcessId@kernel32.dll stdcall';

function RwEnumProcesses(lpidProcess: AnsiString; cb: Cardinal; var lpcbNeeded: Cardinal): BOOL;
  external 'K32EnumProcesses@kernel32.dll stdcall';
function RwOpenProcess(dwDesiredAccess: Cardinal; bInheritHandle: BOOL; dwProcessId: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function RwCloseHandle(hObject: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';
function RwQueryFullProcessImageName(hProcess: THandle; dwFlags: Cardinal; lpExeName: String; var lpdwSize: Cardinal): BOOL;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function RwNtQueryInformationProcess(ProcessHandle: THandle; ProcessInformationClass: Integer;
  ProcessInformation: AnsiString; ProcessInformationLength: Cardinal; var ReturnLength: Cardinal): Integer;
  external 'NtQueryInformationProcess@ntdll.dll stdcall';
// A FILETIME is one 64-bit number.
function RwGetProcessTimes(hProcess: THandle; var CreationTime, ExitTime, KernelTime, UserTime: Int64): BOOL;
  external 'GetProcessTimes@kernel32.dll stdcall';
function RwGetTickCount: Cardinal;
  external 'GetTickCount@kernel32.dll stdcall';

// For the waiting window (#781). A window message is read into a plain buffer,
// never a record: MSG is laid out differently for a 32-bit and a 64-bit Setup.
function RwMsgWaitForMultipleObjects(nCount: Cardinal; pHandles: THandle; fWaitAll: BOOL; dwMilliseconds, dwWakeMask: Cardinal): Cardinal;
  external 'MsgWaitForMultipleObjects@user32.dll stdcall';
function RwPeekMessage(lpMsg: AnsiString; Wnd: HWND; wMsgFilterMin, wMsgFilterMax, wRemoveMsg: Cardinal): BOOL;
  external 'PeekMessageW@user32.dll stdcall';
function RwTranslateMessage(lpMsg: AnsiString): BOOL;
  external 'TranslateMessage@user32.dll stdcall';
function RwDispatchMessage(lpMsg: AnsiString): Longint;
  external 'DispatchMessageW@user32.dll stdcall';
function RwGetForegroundWindow: HWND;
  external 'GetForegroundWindow@user32.dll stdcall';
function RwSetForegroundWindow(Wnd: HWND): BOOL;
  external 'SetForegroundWindow@user32.dll stdcall';
function RwGetClassName(Wnd: HWND; lpClassName: String; nMaxCount: Integer): Integer;
  external 'GetClassNameW@user32.dll stdcall';
function RwSetWindowPos(Wnd, WndInsertAfter: HWND; X, Y, cx, cy: Integer; uFlags: Cardinal): BOOL;
  external 'SetWindowPos@user32.dll stdcall';
function RwGetWindowLong(Wnd: HWND; nIndex: Integer): Longint;
  external 'GetWindowLongW@user32.dll stdcall';
function RwSetWindowLong(Wnd: HWND; nIndex: Integer; dwNewLong: Longint): Longint;
  external 'SetWindowLongW@user32.dll stdcall';

var
  // One look: the processes under {app} and the launchers, in parallel arrays.
  RwPids: array of Cardinal;
  RwParents: array of Cardinal;
  RwStarted: array of Int64;
  RwPaths: TArrayOfString;
  RwCommandLines: TArrayOfString;
  // Processes this installer has already tried to end. One still there on the
  // next look counts as work, so a process that cannot be ended is waited for
  // and refused like any other rather than "ended" for ever.
  RwTriedToEnd: array of Cardinal;
  // Processes already named in the setup log as waited for, so each is named once.
  RwLogged: array of Cardinal;
  // The Plantoir.exe processes under {app} at the FIRST look of this setup
  // (the app still quitting, a scheduled run). One that appears after it, on
  // the update path, is the teacher opening Plantoir again: refused at once.
  RwPlantoirAtStart: array of Cardinal;
  RwLookedOnce: Boolean;
  // When this setup last ended something (RwEnd), for the hand-run grace.
  RwEndedAny: Boolean;
  RwLastEndedTick: Cardinal;
  RwGraceLogged: Boolean;
  // Which of this look's processes belong to an open preview (RwFindPreviews),
  // parallel to RwPids.
  RwOfPreview: array of Boolean;
  // The processes of a preview this setup has ended, about to go by themselves.
  RwLeaving: array of Cardinal;
  // The waiting window (#781): nil when it is not shown.
  RwWaitingWindow: TSetupForm;
  RwWaitingWindowFailed: Boolean;
  // The teacher chose Install Later in it.
  RwInstallLater: Boolean;

function RwByte(const Buffer: AnsiString; Offset: Integer): Cardinal;
begin
  Result := Ord(Buffer[Offset + 1]);
end;

function RwDword(const Buffer: AnsiString; Offset: Integer): Cardinal;
begin
  Result := RwByte(Buffer, Offset) or (RwByte(Buffer, Offset + 1) shl 8) or
            (RwByte(Buffer, Offset + 2) shl 16) or (RwByte(Buffer, Offset + 3) shl 24);
end;

// The command line, or '' when it cannot be read. The answer is a
// UNICODE_STRING followed by its characters in the same buffer; the header is
// 8 bytes in a 32-bit caller (Setup is one) and 16 in a 64-bit one, and the
// characters (plus at most a terminator) fill the rest, so the header is what
// the returned length leaves over.
function RwCommandLineOf(Handle: THandle): String;
var
  Buffer: AnsiString;
  Returned, Chars, Header, I: Cardinal;
begin
  Result := '';
  Buffer := StringOfChar(#0, 65536);
  Returned := 0;
  if RwNtQueryInformationProcess(Handle, RwProcessCommandLineInformation, Buffer, 65536, Returned) <> 0 then
    Exit;
  if Returned < 8 then Exit;
  Chars := RwByte(Buffer, 0) or (RwByte(Buffer, 1) shl 8);
  if Returned < Chars then Exit;
  Header := Returned - Chars;
  if Header >= 16 then Header := 16 else Header := 8;
  if Header + Chars > 65536 then Exit;
  I := 0;
  while I + 1 < Chars do
  begin
    Result := Result + Chr(RwByte(Buffer, Header + I) or (RwByte(Buffer, Header + I + 1) shl 8));
    I := I + 2;
  end;
end;

// The process that started this one, or 0 when that cannot be read. The answer
// is a PROCESS_BASIC_INFORMATION, asked for at its exact size: 24 bytes in a
// 32-bit caller, with the parent at 20, and 48 in a 64-bit one, at 40.
function RwParentOf(Handle: THandle): Cardinal;
var
  Buffer: AnsiString;
  Returned: Cardinal;
begin
  Result := 0;
  Buffer := StringOfChar(#0, 64);
  Returned := 0;
  if RwNtQueryInformationProcess(Handle, RwProcessBasicInformation, Buffer, 24, Returned) = 0 then
    Result := RwDword(Buffer, 20)
  else if RwNtQueryInformationProcess(Handle, RwProcessBasicInformation, Buffer, 48, Returned) = 0 then
    Result := RwDword(Buffer, 40);
end;

// When this process started, or 0 when that cannot be read.
function RwStartOf(Handle: THandle): Int64;
var
  Created, Exited, Kernel, User: Int64;
begin
  Result := 0;
  Created := 0;
  if RwGetProcessTimes(Handle, Created, Exited, Kernel, User) then Result := Created;
end;

// A launcher running from a working folder (#779): powershell.exe started on
// that folder's preview.ps1 or deploy.ps1, as preview.bat, deploy.bat and
// Plantoir itself start them. PowerShell is outside {app}, and so for the
// launcher's first seconds, and between two of its steps, nothing under {app}
// is running although a build is about to. It counts as WORK: a preview's ends
// by itself once its server is ended. Anybody else's deploy.ps1 does not
// count: the folder must hold both launchers and courses\, as every working
// folder does. One typed at a PowerShell prompt (.\deploy.ps1) runs inside
// that prompt, whose command line does not name it: not seen here.
function RwIsLauncher(const Path, CommandLine: String): Boolean;
var
  Script, Folder: String;
  At: Integer;
begin
  Result := False;
  if Lowercase(ExtractFileName(Path)) <> 'powershell.exe' then Exit;
  At := Pos(' -file ', Lowercase(CommandLine));
  if At = 0 then Exit;
  Script := Trim(Copy(CommandLine, At + 7, Length(CommandLine)));
  if Copy(Script, 1, 1) = '"' then
  begin
    Delete(Script, 1, 1);
    At := Pos('"', Script);
  end
  else
    At := Pos(' ', Script);
  if At > 0 then Script := Copy(Script, 1, At - 1);
  if (Lowercase(ExtractFileName(Script)) <> 'preview.ps1') and
     (Lowercase(ExtractFileName(Script)) <> 'deploy.ps1') then Exit;
  Folder := ExtractFileDir(Script);
  if Folder = '' then Exit;
  Result := FileExists(Folder + '\preview.ps1') and FileExists(Folder + '\deploy.ps1') and
            DirExists(Folder + '\courses');
end;

// Fill RwPids/RwParents/RwStarted/RwPaths/RwCommandLines with every process whose executable is
// under AppDir, and every launcher (RwIsLauncher). False when the list of processes itself could not be had.
function RwLookUnder(const AppDir: String): Boolean;
var
  Ids: AnsiString;
  Needed, Count, I, Pid, Size, Room: Cardinal;
  Handle: THandle;
  Path, Prefix: String;
  N: Integer;
  Found: Boolean;
begin
  Result := False;
  SetArrayLength(RwPids, 0);
  SetArrayLength(RwParents, 0);
  SetArrayLength(RwStarted, 0);
  SetArrayLength(RwPaths, 0);
  SetArrayLength(RwCommandLines, 0);
  Prefix := Lowercase(AddBackslash(AppDir));
  // K32EnumProcesses cannot say how many processes there are: it fills the
  // buffer, and a full buffer (Needed = its size) may have left some out. So
  // a full answer is asked again with twice the room, from 8,192 ids (a busy
  // PC runs about 300) up to 131,072; still full after that, the list counts
  // as unreadable, the safe default below. The harness cannot fill 8,192
  // ids, so this branch is reasoned, not run.
  Room := 8192;
  while True do
  begin
    Ids := StringOfChar(#0, 4 * Room);
    Needed := 0;
    if not RwEnumProcesses(Ids, 4 * Room, Needed) then Exit;
    if Needed < 4 * Room then Break;
    if Room >= 131072 then Exit;
    Room := Room * 2;
  end;
  Result := True;
  Count := Needed div 4;
  if Count = 0 then Exit;
  for I := 0 to Count - 1 do
  begin
    Pid := RwDword(Ids, I * 4);
    if Pid <= 4 then Continue;
    Handle := RwOpenProcess(RwProcessQueryLimitedInformation, False, Pid);
    if Handle = 0 then Continue;
    Path := StringOfChar(#0, 1024);
    Size := 1024;
    if RwQueryFullProcessImageName(Handle, 0, Path, Size) then
    begin
      SetLength(Path, Size);
      // Only a PowerShell's command line is read for the second question.
      Found := Pos(Prefix, Lowercase(Path)) = 1;
      if not Found then
        if Lowercase(ExtractFileName(Path)) = 'powershell.exe' then
          Found := RwIsLauncher(Path, RwCommandLineOf(Handle));
      if Found then
      begin
        N := GetArrayLength(RwPids);
        SetArrayLength(RwPids, N + 1);
        SetArrayLength(RwParents, N + 1);
        SetArrayLength(RwStarted, N + 1);
        SetArrayLength(RwPaths, N + 1);
        SetArrayLength(RwCommandLines, N + 1);
        RwPids[N] := Pid;
        RwParents[N] := RwParentOf(Handle);
        RwStarted[N] := RwStartOf(Handle);
        RwPaths[N] := Path;
        RwCommandLines[N] := RwCommandLineOf(Handle);
      end;
    end;
    RwCloseHandle(Handle);
  end;
end;

// A whole token of the command line, never a substring: `--serve` is what the
// launcher adds to Quartz for a preview and never for a build (preview.ps1
// Test-IsServing and scripts/stop_preview.py use the same separator).
function RwHasToken(const CommandLine, Token: String): Boolean;
var
  Padded: String;
begin
  Padded := ' ' + CommandLine + ' ';
  StringChangeEx(Padded, #9, ' ', True);
  Result := Pos(' ' + Token + ' ', Padded) > 0;
end;

// A preview's server: node.exe running Quartz's bootstrap-cli.mjs with
// --serve (build_site.py starts it as `node <output>\quartz\bootstrap-cli.mjs
// build --concurrency 1 --serve --port N --wsPort M`). A build's node has no
// --serve; wrangler's node runs wrangler's own script, never bootstrap-cli.mjs.
function RwIsPreviewServer(const Path, CommandLine: String): Boolean;
begin
  Result := (Lowercase(ExtractFileName(Path)) = 'node.exe') and
            (Pos('bootstrap-cli.mjs', Lowercase(CommandLine)) > 0) and
            RwHasToken(CommandLine, '--serve');
end;

function RwIn(const List: array of Cardinal; Pid: Cardinal): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 0 to GetArrayLength(List) - 1 do
    if List[I] = Pid then
    begin
      Result := True;
      Exit;
    end;
end;

function RwAlreadyTried(Pid: Cardinal): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 0 to GetArrayLength(RwTriedToEnd) - 1 do
    if RwTriedToEnd[I] = Pid then
    begin
      Result := True;
      Exit;
    end;
end;

// Whether this look's process I is one that runs a preview's server: the
// build_site.py python, or the launcher that started it. A deploy is neither.
function RwRunsAPreview(I: Integer): Boolean;
var
  Name, Line: String;
begin
  Name := Lowercase(ExtractFileName(RwPaths[I]));
  Line := Lowercase(RwCommandLines[I]);
  Result := ((Name = 'python.exe') and (Pos('build_site.py', Line) > 0)) or
            ((Name = 'powershell.exe') and (Pos('preview.ps1', Line) > 0));
end;

// Whether this look's process Parent started its process Child. Windows keeps
// the id of a parent that has gone, and gives that id to a new program in time,
// so the id alone is not enough: a parent also started before its child.
function RwStartedBy(Child, Parent: Integer): Boolean;
begin
  Result := (RwParents[Child] = RwPids[Parent]) and
            (RwStarted[Parent] > 0) and (RwStarted[Parent] <= RwStarted[Child]);
end;

// Fill RwOfPreview (#781): each preview server of this look, the python and
// the launcher that are only waiting for it, and whatever any of those started.
// Without this a preview that is kept open would be counted as work through
// its python, which is the same python.exe as a build's. Found by who started
// whom; a parent or a start that cannot be read leaves the process counted as WORK, the
// safe direction (the teacher is asked, and nothing is ended). A server this
// setup has already tried to end no longer makes a preview.
procedure RwFindPreviews;
var
  I, J, Count: Integer;
  Changed: Boolean;
begin
  Count := GetArrayLength(RwPids);
  SetArrayLength(RwOfPreview, Count);
  for I := 0 to Count - 1 do
    RwOfPreview[I] := RwIsPreviewServer(RwPaths[I], RwCommandLines[I]) and (not RwAlreadyTried(RwPids[I]));
  repeat
    Changed := False;
    for I := 0 to Count - 1 do
      if not RwOfPreview[I] then
        for J := 0 to Count - 1 do
          if RwOfPreview[J] and (not RwOfPreview[I]) then
            if RwStartedBy(I, J) or (RwStartedBy(J, I) and RwRunsAPreview(I)) then
            begin
              RwOfPreview[I] := True;
              Changed := True;
            end;
  until not Changed;
end;

procedure RwEnd(Pid: Cardinal; const Path, Why: String);
var
  ResultCode, N: Integer;
begin
  Log(Format('Running work: ending %s (pid %d, %s)', [Path, Pid, Why]));
  // /T: the server's own children go with it. taskkill.exe is in every
  // Windows; installer.iss already ends plantoir-mcp the same way.
  Exec('taskkill.exe', Format('/F /T /PID %d', [Pid]), '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  N := GetArrayLength(RwTriedToEnd);
  SetArrayLength(RwTriedToEnd, N + 1);
  RwTriedToEnd[N] := Pid;
  RwEndedAny := True;
  RwLastEndedTick := RwGetTickCount;
end;

// True while what this setup ended may still be leaving (the hand-run grace).
function RwJustEndedSomething: Boolean;
begin
  Result := RwEndedAny and (RwGetTickCount - RwLastEndedTick < RwGraceAfterEndingMs);
end;

// End every preview server of this look, and remember what only waited for one.
// Returns how many were ended.
function RwEndPreviews: Integer;
var
  I, N: Integer;
begin
  Result := 0;
  for I := 0 to GetArrayLength(RwPids) - 1 do
    if RwOfPreview[I] then
    begin
      N := GetArrayLength(RwLeaving);
      SetArrayLength(RwLeaving, N + 1);
      RwLeaving[N] := RwPids[I];
    end;
  for I := 0 to GetArrayLength(RwPids) - 1 do
    if RwOfPreview[I] and RwIsPreviewServer(RwPaths[I], RwCommandLines[I]) then
    begin
      RwEnd(RwPids[I], RwPaths[I], 'a preview''s server');
      Result := Result + 1;
    end;
end;

// ---- The waiting window (#781) -----------------------------------------------

procedure RwInstallLaterClick(Sender: TObject);
begin
  RwInstallLater := True;
end;

// Enter presses the one button. (Space is Windows' own; Enter on a button is
// the message loop's work, and this window has none but RwWaitASecond.)
procedure RwWaitingWindowKeyDown(Sender: TObject; var Key: Word; Shift: TShiftState);
begin
  if Key = 13 then RwInstallLater := True;
end;

// Alt+F4 does nothing: closed, the window would leave a wait nobody can see.
procedure RwWaitingWindowCloseQuery(Sender: TObject; var CanClose: Boolean);
begin
  CanClose := False;
end;

procedure RwHideWaitingWindow;
begin
  if RwWaitingWindow = nil then Exit;
  RwWaitingWindow.Free;
  RwWaitingWindow := nil;
  Log('Running work: the waiting window is closed');
end;

// Show the window, once. It is never put over what the teacher is doing: it
// does not take the keyboard, and it goes directly BEHIND the window in use,
// with a taskbar button of its own (TSetupForm gives itself no owner in a
// silent install). With nothing but the desktop in use there is no window to
// go behind, and going behind the desktop would hide it. No sound: a form
// makes none, where a message box would. A window that cannot be made is
// logged and the wait goes on as before; it is no reason to lose an update.
procedure RwShowWaitingWindow;
var
  Sentence: TNewStaticText;
  Later: TNewButton;
  InUse: HWND;
  ClassName: String;
  Got: Integer;
  Style: Longint;
begin
  if (RwWaitingWindow <> nil) or RwWaitingWindowFailed then Exit;
  try
    InUse := RwGetForegroundWindow;
    ClassName := StringOfChar(#0, 256);
    Got := RwGetClassName(InUse, ClassName, 256);
    ClassName := Lowercase(Copy(ClassName, 1, Got));
    if (ClassName = 'progman') or (ClassName = 'workerw') then InUse := 0;

    RwWaitingWindow := CreateCustomForm(360, 112, True, True);
    RwWaitingWindow.Caption := RwWaitingTitle;
    RwWaitingWindow.BorderIcons := [];
    RwWaitingWindow.KeyPreview := True;
    RwWaitingWindow.OnKeyDown := @RwWaitingWindowKeyDown;
    RwWaitingWindow.OnCloseQuery := @RwWaitingWindowCloseQuery;

    Sentence := TNewStaticText.Create(RwWaitingWindow);
    Sentence.Parent := RwWaitingWindow;
    Sentence.AutoSize := False;
    Sentence.WordWrap := True;
    Sentence.Left := ScaleX(16);
    Sentence.Top := ScaleY(16);
    Sentence.Width := RwWaitingWindow.ClientWidth - ScaleX(2 * 16);
    Sentence.Caption := RwWaitingSentence;
    Sentence.AdjustHeight;

    Later := TNewButton.Create(RwWaitingWindow);
    Later.Parent := RwWaitingWindow;
    Later.Caption := RwWaitingInstallLater;
    Later.Width := RwWaitingWindow.CalculateButtonWidth([RwWaitingInstallLater]);
    Later.Height := ScaleY(23);
    Later.Left := RwWaitingWindow.ClientWidth - ScaleX(16) - Later.Width;
    Later.Top := RwWaitingWindow.ClientHeight - ScaleY(16) - Later.Height;
    Later.OnClick := @RwInstallLaterClick;
    RwWaitingWindow.ActiveControl := Later;

    // GWL_EXSTYLE (-20): WS_EX_NOACTIVATE ($08000000) while it is being shown,
    // and WS_EX_APPWINDOW ($40000), which keeps its taskbar button meanwhile.
    Style := RwGetWindowLong(RwWaitingWindow.Handle, -20) or $00040000;
    RwSetWindowLong(RwWaitingWindow.Handle, -20, Style or $08000000);
    RwWaitingWindow.Visible := True;
    if (InUse <> 0) and (InUse <> RwWaitingWindow.Handle) then
    begin
      // SWP_NOSIZE, SWP_NOMOVE, SWP_NOACTIVATE.
      RwSetWindowPos(RwWaitingWindow.Handle, InUse, 0, 0, 0, 0, $13);
      if RwGetForegroundWindow = RwWaitingWindow.Handle then RwSetForegroundWindow(InUse);
    end;
    // From here a click on it, or on its taskbar button, brings it forward.
    RwSetWindowLong(RwWaitingWindow.Handle, -20, Style);
    Log('Running work: showing the waiting window');
  except
    RwWaitingWindowFailed := True;
    Log('Running work: the waiting window could not be shown: ' + GetExceptionMessage);
    // Never a half-made one, without its button.
    RwHideWaitingWindow;
  end;
end;

// One second until the next look. While the window is shown its messages are
// answered as they arrive (a plain Sleep would freeze it), and Install Later
// ends the wait at once. Only that window's own messages are taken: Setup's
// hidden windows are left as they were before there was one.
procedure RwWaitASecond;
var
  Started, Passed: Cardinal;
  Message: AnsiString;
begin
  if RwWaitingWindow = nil then
  begin
    Sleep(1000);
    Exit;
  end;
  Started := RwGetTickCount;
  Passed := 0;
  while (Passed < 1000) and (not RwInstallLater) do
  begin
    // QS_ALLINPUT. PM_REMOVE is the 1 below.
    RwMsgWaitForMultipleObjects(0, 0, False, 1000 - Passed, $04FF);
    Message := StringOfChar(#0, 64);
    while RwPeekMessage(Message, RwWaitingWindow.Handle, 0, 0, 1) do
    begin
      RwTranslateMessage(Message);
      RwDispatchMessage(Message);
    end;
    Passed := RwGetTickCount - Started;
  end;
end;

// '' when nothing under AppDir is still working, so files may be changed now;
// otherwise the sentence the install is refused with. Updating: the app's own
// update (/PLANTOIRUPDATE=1). Silent: a silent install (wait up to
// RwWaitSeconds; no box can be answered) as against a hand-run wizard (Retry
// or Cancel, no time limit). Relaunch: Install and Reopen, the one install that
// shows the waiting window (never at quit). PastCancelling: the copying is about
// to begin (ssInstall), with no page left before it to Cancel from. Until then a
// hand-run install ends no preview. A silent one has no pages, so it ends a
// preview as soon as nothing else is working; not before, because Install Later
// or the end of the wait can still stop it.
function RunningWorkRefusal(const AppDir: String; Updating, Relaunch, Silent, PastCancelling: Boolean): String;
var
  Started, Elapsed, OtherSince: Cardinal;
  I, Work, Other, Ended, Previews: Integer;
  Name, Line, Question: String;
  OtherSeen: Boolean;
begin
  Result := '';
  Started := RwGetTickCount;
  OtherSince := Started;
  OtherSeen := False;
  while True do
  begin
    if RwInstallLater then
    begin
      Log('Running work: the teacher chose Install Later; refusing, nothing changed');
      Result := RwRefusedForWork;
      Exit;
    end;
    if not RwLookUnder(AppDir) then
    begin
      // The list of processes could not be had at all. Go ahead: refusing
      // every install on a machine where this one call fails would be a fault
      // of its own, and going ahead is what every installer before #700 did.
      Log('Running work: the list of processes could not be read; going ahead without looking');
      Exit;
    end;
    if not RwLookedOnce then
    begin
      RwLookedOnce := True;
      for I := 0 to GetArrayLength(RwPids) - 1 do
        if Lowercase(ExtractFileName(RwPaths[I])) = 'plantoir.exe' then
        begin
          SetArrayLength(RwPlantoirAtStart, GetArrayLength(RwPlantoirAtStart) + 1);
          RwPlantoirAtStart[GetArrayLength(RwPlantoirAtStart) - 1] := RwPids[I];
        end;
    end;
    RwFindPreviews;
    // Work holds the install. Other is the part of it the waiting window
    // speaks of: not the app still quitting, and not what an ended preview
    // leaves behind for a moment. Previews are open ones, left alone so far.
    Work := 0;
    Other := 0;
    Previews := 0;
    Ended := 0;
    for I := 0 to GetArrayLength(RwPids) - 1 do
    begin
      Name := Lowercase(ExtractFileName(RwPaths[I]));
      Line := RwCommandLines[I];
      if RwOfPreview[I] then
      begin
        // Not work, and kept while there is any: ended below.
        if RwIsPreviewServer(RwPaths[I], Line) then Previews := Previews + 1;
      end
      else if RwAlreadyTried(RwPids[I]) then
      begin
        if not RwIn(RwLogged, RwPids[I]) then
        begin
          Log(Format('Running work: pid %d (%s) is still there after being ended; waiting for it', [RwPids[I], RwPaths[I]]));
          SetArrayLength(RwLogged, GetArrayLength(RwLogged) + 1);
          RwLogged[GetArrayLength(RwLogged) - 1] := RwPids[I];
        end;
        Work := Work + 1;
        if not RwJustEndedSomething then Other := Other + 1;
      end
      else if Name = 'plantoir-mcp.exe' then
      begin
        if Updating then
        begin
          // The same refusal as InitializeSetup's, for one started after it
          // looked (bundle-8 ruling 2): it may be publishing in a folder the
          // app has never opened, and it serves for days, so no wait helps.
          Log(Format('Running work: an assistant in another app is connected (pid %d); refusing', [RwPids[I]]));
          Result := RwRefusedForAssistant;
          Exit;
        end;
        // A hand-run install ends it at ssInstall, as it always has.
      end
      else if Name = 'llama-server.exe' then
      begin
        if Updating then
        begin
          RwEnd(RwPids[I], RwPaths[I], 'the assistant''s engine, left by the app that quit');
          Ended := Ended + 1;
        end;
        // A hand-run install ends it at ssInstall, as it always has.
      end
      else if (Name = 'plantoir.exe') and Updating and
              (not RwHasToken(Line, '--run-scheduled-deploy')) and
              (not RwIn(RwPlantoirAtStart, RwPids[I])) then
      begin
        // The teacher opened Plantoir again while this waited: installing
        // under them is what must not happen. Refused at once, and nothing
        // is reopened (one is open).
        Log(Format('Running work: Plantoir was opened again (pid %d); refusing', [RwPids[I]]));
        Result := RwRefusedReopened;
        Exit;
      end
      else if (Name = 'plantoir.exe') and (not Updating) and
              (not RwHasToken(Line, '--run-scheduled-deploy')) then
      begin
        // A hand-run install: Restart Manager offers to close the window
        // (CloseApplications=yes), after this function, as it always has.
        // A scheduled run has no window and is work: it falls through below.
      end
      else
      begin
        if not RwIn(RwLogged, RwPids[I]) then
        begin
          // The image and pid only, never the command line: a deploy's can
          // name an account, and this log is kept in the app's Logs folder.
          Log(Format('Running work: waiting for %s (pid %d)', [RwPaths[I], RwPids[I]]));
          SetArrayLength(RwLogged, GetArrayLength(RwLogged) + 1);
          RwLogged[GetArrayLength(RwLogged) - 1] := RwPids[I];
        end;
        Work := Work + 1;
        if ((Name <> 'plantoir.exe') or RwHasToken(Line, '--run-scheduled-deploy')) and
           (not (RwIn(RwLeaving, RwPids[I]) and RwJustEndedSomething)) then
          Other := Other + 1;
      end;
    end;

    if Silent and Updating and Relaunch then
    begin
      if Other = 0 then
      begin
        OtherSeen := False;
        RwHideWaitingWindow;
      end
      else if not OtherSeen then
      begin
        OtherSeen := True;
        OtherSince := RwGetTickCount;
      end
      else if RwGetTickCount - OtherSince >= RwWindowAfterMs then
        RwShowWaitingWindow;
    end;

    // Previews go only once nothing else is working, so that an install which
    // stops while it waits has closed nothing.
    if (Work = 0) and (Previews > 0) then
    begin
      if (not Silent) and (not PastCancelling) then
      begin
        Log('Running work: only a preview is open; it stays open until the copying begins');
        Exit;
      end;
      Ended := Ended + RwEndPreviews;
    end;
    if (Work = 0) and (Ended = 0) then
    begin
      Log('Running work: nothing under ' + AppDir + ' is running; going ahead');
      Exit;
    end;
    if Work > 0 then
    begin
      if Silent then
      begin
        Elapsed := (RwGetTickCount - Started) div 1000;
        if Elapsed >= RwWaitSeconds then
        begin
          Log(Format('Running work: still running after %d s; refusing, nothing changed', [Elapsed]));
          Result := RwRefusedForWork;
          Exit;
        end;
      end
      else if RwJustEndedSomething then
      begin
        // What this run just ended may still be leaving (a preview's python):
        // look again rather than ask about a preview (the hand-run grace).
        if not RwGraceLogged then
        begin
          Log(Format('Running work: just ended a preview or the assistant''s engine; looking again for up to %d ms before asking', [RwGraceAfterEndingMs]));
          RwGraceLogged := True;
        end;
      end
      else
      begin
        Question := RwStillWorkingRetry;
        if Previews > 0 then
        begin
          Log('Running work: asking, with a preview open beside the work');
          Question := Question + #13#10#13#10 + RwPreviewWillBeClosed;
        end;
        if SuppressibleMsgBox(Question, mbError, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then
        begin
          Log('Running work: the teacher chose Cancel; refusing, nothing changed');
          Result := RwRefusedForWork;
          Exit;
        end;
        Log('Running work: the teacher chose Retry; looking again');
        Continue;
      end;
    end;
    // Look again: what was ended must be seen gone, and work that started
    // while this waited (a scheduled deploy firing) is seen by the next look.
    RwWaitASecond;
  end;
end;

// True when a Plantoir window is already open from {app} (any Plantoir.exe
// there that is not a scheduled run), so a refusal must not start another.
function RwPlantoirIsOpen: Boolean;
var
  I: Integer;
begin
  Result := False;
  if not RwLookUnder(ExpandConstant('{app}')) then Exit;
  for I := 0 to GetArrayLength(RwPids) - 1 do
    if (Lowercase(ExtractFileName(RwPaths[I])) = 'plantoir.exe') and
       (not RwHasToken(RwCommandLines[I], '--run-scheduled-deploy')) then
    begin
      Result := True;
      Exit;
    end;
end;

// After a refusal on the update path: [Run] never runs after one, so this is
// the only way back into Plantoir. Never when a Plantoir window is already
// open (the teacher came back; a second copy is the fault #700's review found).
//   - Refused for work (after a wait of up to ten minutes): reopened only when
//     the teacher's Install and Reopen asked for it (/RELAUNCH=1). An at-quit
//     install (no /RELAUNCH) stays closed: the teacher quit, and a window
//     appearing minutes later on a classroom screen is a surprise. Either way
//     the refusal marker (below) puts the line on the trail at the next launch.
//   - Refused for an outside assistant: within a second, like InitializeSetup's
//     refusal (ruling 12), so reopened whenever /RETURNTO names the app, with
//     the argument that refusal has always used.
//   - Refused because Plantoir was opened again: nothing to reopen.
procedure RunningWorkReopenAfterRefusal(const Refusal: String; Relaunch: Boolean; const ReturnTo: String);
var
  ResultCode: Integer;
begin
  if (ReturnTo = '') or (Refusal = RwRefusedReopened) then Exit;
  if RwPlantoirIsOpen then
  begin
    Log('Running work: Plantoir is already open; not starting another copy');
    Exit;
  end;
  if Refusal = RwRefusedForAssistant then
    Exec(ReturnTo, '--update-not-installed', '', SW_SHOW, ewNoWait, ResultCode)
  else if Relaunch then
    Exec(ReturnTo, RwNotInstalledForWorkArgument, '', SW_SHOW, ewNoWait, ResultCode);
end;

// ---- Markers in the state folder (AppUpdates) --------------------------------

// The app's state folder: /STATEDIR= when the app was started with a
// redirected one (--state-dir; AppUpdates.InstallerArguments passes it), else
// {localappdata}\Plantoir, where an installed copy keeps it.
function RunningWorkStateFolder: String;
begin
  Result := ExpandConstant('{param:STATEDIR|}');
  if Result = '' then Result := ExpandConstant('{localappdata}\Plantoir');
end;

// A refusal leaves a record (#700 review): an at-quit refusal reopens nothing
// and setup's own log is only written when the app asked for one, so the next
// launch reads this, writes "update held while work is under way" with the
// version that waited, and deletes it (AppUpdates.ConsumeNotInstalledMarker).
procedure RunningWorkWriteRefusalMarker(const Reason: String);
begin
  ForceDirectories(RunningWorkStateFolder);
  if SaveStringToFile(AddBackslash(RunningWorkStateFolder) + RwNotInstalledMarker,
                      '{#AppVersion}' + #13#10 + Reason + #13#10, False) then
    Log('Running work: wrote the refusal marker (' + Reason + ')')
  else
    Log('Running work: could not write the refusal marker');
end;

function RwReasonOf(const Refusal: String): String;
begin
  if Refusal = RwRefusedForAssistant then Result := 'assistant'
  else if Refusal = RwRefusedReopened then Result := 'reopened'
  else Result := 'work';
end;

function RwInstallingMarker: String;
begin
  Result := AddBackslash(RunningWorkStateFolder) + RwInstallingMarkerPrefix + IntToStr(RwGetCurrentProcessId);
end;

// At ssInstall, once the last look found nothing: a scheduled run of Plantoir
// that starts during the copy stops at once while this is there (ScheduledRun,
// AppUpdates.LiveInstaller) and leaves its deploy for later. One started while
// [Files] is replacing Plantoir.exe may fail to start at all; its task stands,
// so that deploy goes out later too (#781). The second file's time says when
// the copy began: a deploy found too late says that an install was the reason.
procedure RunningWorkInstallingBegins;
begin
  ForceDirectories(RunningWorkStateFolder);
  SaveStringToFile(RwInstallingMarker, IntToStr(RwGetCurrentProcessId) + #13#10 + 'PlantoirSetup' + #13#10, False);
  SaveStringToFile(AddBackslash(RunningWorkStateFolder) + RwLastCopyBeganMarker, '{#AppVersion}' + #13#10, False);
end;

// Before the [Run] entry that reopens Plantoir (which comes ahead of
// ssPostInstall), at ssPostInstall and in DeinitializeSetup, so the reopened
// Plantoir never meets it and a failed or cancelled install
// cannot leave it (a marker left by a killed setup is stale: its process is
// gone, and the reader deletes it). The time the copy ended is written only
// when one had begun and not yet ended: the calls after the first do nothing.
procedure RunningWorkInstallingEnds;
begin
  if FileExists(RwInstallingMarker) then
    SaveStringToFile(AddBackslash(RunningWorkStateFolder) + RwLastCopyEndedMarker, '{#AppVersion}' + #13#10, False);
  DeleteFile(RwInstallingMarker);
end;

// A finished install: an older refusal no longer explains anything.
procedure RunningWorkInstalledCleanly;
begin
  DeleteFile(AddBackslash(RunningWorkStateFolder) + RwNotInstalledMarker);
end;

// The one call installer.iss makes, from PrepareToInstall and again at the
// start of CurStepChanged(ssInstall): '' to go ahead, or the refusal (which
// PrepareToInstall returns, for exit code 7, and ssInstall turns into Abort,
// exit code 3). Every refusal, silent or hand-run, leaves the marker.
// PastCancelling: True only from ssInstall. The waiting window is there only
// while this waits, never while files are copied.
function RunningWorkBeforeChangingFiles(Updating, Relaunch, PastCancelling: Boolean): String;
begin
  try
    Result := RunningWorkRefusal(ExpandConstant('{app}'), Updating, Relaunch, {#RunningWorkSilent}, PastCancelling);
  finally
    RwHideWaitingWindow;
  end;
  if Result <> '' then
  begin
    RunningWorkWriteRefusalMarker(RwReasonOf(Result));
    if Updating then
      RunningWorkReopenAfterRefusal(Result, Relaunch, ExpandConstant('{param:RETURNTO|}'));
  end;
end;