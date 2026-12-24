**The invariant: the installer never closes a preview until the copying is about to begin, and never keeps a teacher who chose Install and Reopen waiting without saying so.**

#781 items 1 and 2 (piece 3o-2). Branch `issue/781-installer-win` from `origin/int/74-fifteenth-window` (668015e6a), 2026-12-24. Written, not built: no Inno Setup, compiler or test has seen it. Words: Russell, 2026-11-13, on the issue. Nothing in `contracts/`; nothing for the Mac.

## What is here
- `installer-running-work.iss`: a preview is ended only when nothing else is working, and on a hand-run install only at `ssInstall`, so Cancel, Install Later and the ten-minute limit all keep it; below Inno Setup 6.6 it stops with `#error`; the box adds "A preview that is open will be closed."; the waiting window with Install Later (Install and Reopen only, after 2 seconds of other work, behind the window in use, no sound).
- `installer.iss`: one more argument on the two calls (False in `PrepareToInstall`, True at `ssInstall`), and one comment.
- `installer-tests/`: five new cases, two changed, seven new must-fails.
- `InstallerRunningWorkTests`: seven new tests, the old ones moved to the new shape. `documentation/12-windows-app.md` says why.

## Premises that had changed
- #779 and #700's grace are in. Leaving the preview open means its python must not be counted as work, which #700 had declined to work out: the look now reads who started whom, and that the parent started first (Windows reuses ids).
- The issue names `Application.ProcessMessages`: Inno's Pascal has no `Application`. The window's messages are read with Windows' own calls.
- `CreateCustomForm` changed in Inno 6.6.0. The documentation's proofs used 6.7.3; this needs 6.6 or later.
- An update refused at once (an outside assistant, Plantoir opened again) used to close a preview first when it happened to be listed first. It no longer does.

## Where this meets #1018 (`origin/issue/1018-agree-win`, ecc2a2bbc)
No shared line: `git merge-tree` is clean for `installer.iss` and the installer tests. 3o-3 will meet it: its new `LicenceAgreedRecord` sits directly under `UpdatedByItselfMarker`, and its `ssPostInstall` block directly above the one that writes that marker.

## For the clerk (a VM with Inno Setup 6.6 or later; muted; never against a copy a teacher uses)
1. App and tests build (`-p:Platform=x64`), then `InstallerRunningWorkTests`, `InstallerLicencePageTests`, `AppUpdatesContractTests`, `AppUpdaterTests`; the rows in `vm-tools/guest/781-win-mustfail.json`.
2. `windows-app\installer-tests\run-harness.ps1`, then the same with `-MustFail`. Nobody touches the VM meanwhile. Both end `0 failed` and "PASS the real Plantoir untouched".
3. A real rehearsal: `publish.ps1` unsigned, and the last signed Windows release to upgrade from. A throwaway working folder with one course.
   a. **First install**, by hand: the licence page, the folder, Finish; Plantoir opens. No box, no waiting window.
   b. **Upgrade by hand over the last release, a preview open in Plantoir, and once more with one from a typed `preview.bat`**: go as far as the page that offers to close Plantoir. The preview still answers in the browser. Cancel: it still answers, and Plantoir works. Again, and go on: the preview closes, the install finishes.
   c. **By hand, with a preview open and a second section building** (`preview.bat` typed for the first, `deploy.bat` for the second): the box appears with both sentences. Cancel: both still run. Picture of the box.
   d. **Install and Reopen, by its arguments** (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /PLANTOIRUPDATE=1 /RELAUNCH=1 "/RETURNTO=<installed Plantoir.exe>" "/LOG=..."`) while `deploy.bat` runs: the window after about 2 seconds; typing in Notepad is not interrupted; the window is behind Notepad and has a taskbar button; Tab, Space and Enter work once it is clicked. Let the deploy finish: the window goes, the copy runs, Plantoir opens. Pictures at 100% and 150%, light and dark.
   e. The same with a preview from a typed `preview.bat` open too, **Install Later**: the preview still answers, the old version opens, the deploy finishes untouched, no file of the new version is there, exit code 7.
   f. The same without `/RELAUNCH=1` (**at quit**): no window at all.
   g. **A deploy set for later is running** (`Plantoir.exe --run-scheduled-deploy`) as d. starts: waited for, with the window; the deploy completes.
   h. **Uninstall**: the program's folder and its Start menu entry go; the working folder, its backups and `%LOCALAPPDATA%\Plantoir` are exactly as they were (compare a listing).

## Steps for 3o-3 (#781 items 3, 4, 5)
Branch from this one, after #1018 has merged (see above).
1. Item 4: `UpdatedByItselfMarker` in `installer.iss` becomes `AddBackslash(RunningWorkStateFolder) + 'installed-by-its-own-updater.txt'`, and the `ForceDirectories` before it is written uses `RunningWorkStateFolder`. The app already reads it from `AppDataRoot.Current`. Change `AppUpdatesContractTests.TheInstallerLeavesTheMarkerOnlyAfterAFinishedUpdate` (it pins `{localappdata}\Plantoir\`). #1018's `licence-agreed.txt` has the same shape: ask its writer whether the app reads it from the same folder before touching it.
2. Item 3: `RunningWorkInstallingBegins` and `RunningWorkInstallingEnds` leave a last-install record (start and end, UTC) in the state folder, written also when an install fails; at the next opening Plantoir compares it with each scheduled deploy whose time fell inside it and which left no record, and writes one trail line. Check first what `ScheduledRun` already records when it stands down, so that no run is told twice. A trail line is read by a teacher in the report: its words need a ruling.
3. Item 5: `ProblemReportBuilder.About` gains "What the installer did the last time Plantoir was updated" (ruling 148, letter for letter) only when a log is included; `BuildZip` adds the newest `installer-*.log` under 30 days old, each line through `LogRedactor.Redacting`, runs of per-file entries collapsed to a count. Test with a real log from step 3 of the rehearsal. Correct `AppUpdates.NextInstallerLog`'s comment and doc 12, which both say the log is not in the report.

## Set aside
- The Retry/Cancel box is a Windows error box, so it plays Windows' own error sound, as it has since 1.9.3.
- A teacher working in a full-screen window sees only the waiting window's taskbar button.
- A preview whose server cannot be ended is still called "building or deploying" after five seconds.
