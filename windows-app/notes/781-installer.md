**The invariant: the installer never closes a preview until the copying is about to begin, and never keeps a teacher who chose Install and Reopen waiting without saying so.**

Pieces 3o-2 (items 1 and 2), 3o-3 (items 4 and 5) and item 3 (below). **3o-3's invariant: a problem report tells what the installer did, without a name in it.** Branch `issue/781-installer-win` from `origin/int/74-fifteenth-window` (668015e6a), 2026-12-24. Written, not built: no Inno Setup, compiler or test has seen it. Words: Russell, 2026-11-13, on the issue. Nothing in `contracts/`; nothing for the Mac.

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

#1018 is merged in: both sides of `installer.iss` stand.

## For the clerk (a VM with Inno Setup 6.6 or later; muted; never against a copy a teacher uses)
1. App and tests build (`-p:Platform=x64`), then `InstallerRunningWorkTests`, `InstallerLicencePageTests`, `AppUpdatesContractTests`, `AppUpdaterTests`, `InstallerLogForReportTests`, `ProblemReportTests`, `ReportOfferTests`, `DateTextTests`, `LicenceAgreementTests`, `UndoWriterScanTests`; the rows in `vm-tools/guest/781-win-mustfail.json`.
2. `windows-app\installer-tests\run-harness.ps1`, then the same with `-MustFail`. Nobody touches the VM meanwhile. Both end `0 failed` and "PASS the real Plantoir untouched".
3. A real rehearsal: `publish.ps1` unsigned, and the last signed Windows release to upgrade from. A throwaway working folder with one course.
   a. **First install**, by hand: the licence page, the folder, Finish; Plantoir opens. No box, no waiting window.
   b. **Upgrade by hand over the last release, a preview open in Plantoir, and once more with one from a typed `preview.bat`**: go as far as the page that offers to close Plantoir. The preview still answers in the browser. Cancel: it still answers, and Plantoir works. Again, and go on: the preview closes, the install finishes.
   c. **By hand, with a preview open and a second section building** (`preview.bat` typed for the first, `deploy.bat` for the second): the box appears with both sentences. Cancel: both still run. Picture of the box.
   d. **Install and Reopen, by its arguments** (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /PLANTOIRUPDATE=1 /RELAUNCH=1 "/RETURNTO=<installed Plantoir.exe>" "/LOG=..."`) while `deploy.bat` runs: the window after about 2 seconds; typing in Notepad is not interrupted; the window is behind Notepad and has a taskbar button; Tab, Space and Enter work once it is clicked. Let the deploy finish: the window goes, the copy runs, Plantoir opens. Pictures at 100% and 150%, light and dark.
   e. The same with a preview from a typed `preview.bat` open too, **Install Later**: the preview still answers, the old version opens, the deploy finishes untouched, no file of the new version is there, exit code 7.
   f. The same without `/RELAUNCH=1` (**at quit**): no window at all.
   g. **A deploy set for later is running** (`Plantoir.exe --run-scheduled-deploy`) as d. starts: waited for, with the window; the deploy completes.
   h. After d., Help's problem report from the new version: the installer's log is in it, short, with no name; read it whole.
   i. **Uninstall**: the program's folder and its Start menu entry go; the working folder, its backups and `%LOCALAPPDATA%\Plantoir` are exactly as they were (compare a listing).

## 3o-3: what is here
- Item 5: `Plantoir.Core/Scripting/InstallerLogForReport.cs`, `ProblemReportBuilder` (the bullet is ruling 148), `InstallerLogForReportTests`.
- Item 4: `UpdatedByItselfMarker` is in `RunningWorkStateFolder`; `AppUpdatesContractTests` pins it. `licence-agreed.txt` keeps its place: only a visible install writes it, and the updater, the one thing that passes `/STATEDIR=`, is silent.

## Item 3 (ruling 220.10): built on #1179's branch, written, not built
**The invariant: a scheduled deploy that falls due while Plantoir is being updated is not lost: it goes out at the next opening, once.**
- `ScheduledRun.Execute`: a run that meets a live installer still stops at once, but leaves its task and job (`Ending.LeftForLater`); no record, no notification. One whose `Plantoir.exe` could not start leaves them too.
- It goes out by #1179's door and no other: `TaskScheduling.StartWhatWasMissed` as Plantoir opens, or the task's next try within five minutes of the install's end if Plantoir is not opened. Once only is #1179's too.
- Too late is #1179's rule, unchanged. The installer writes `last-copy-began.txt` and `last-copy-ended.txt`; when the set time lies between their times the trail has ruling 220.10's line.
- Changed from the design above it: the run reads that record, not the opening, and nothing deletes it (the next install writes it again), because the run that finds itself too late is another process.
- **NOT built, needs `contracts/`:** the section's sentence when it is too late after an install. Until then it shows `tooLateToRun`'s, "this computer wasn’t awake at that time", which is untrue for an install. Needed in `shared-rules.json` → `scheduledPublishStopped`: a kind in `kinds` and its sentence in `sentences`, for Windows only (both platforms' tests walk `kinds`, so the Mac needs a way to leave it out). Then `ScheduledPublishOutcome.Kind`, its stored word, sentence and trail line, chosen where `Execute` writes the trail line now. The title is already right.

## Set aside
- The Retry/Cancel box is a Windows error box, so it plays Windows' own error sound, as it has since 1.9.3.
- A copy installed by hand outside the teacher's own folder, in a folder with a name in it: that name is in the log's paths.
- A teacher working in a full-screen window sees only the waiting window's taskbar button.
- A preview whose server cannot be ended is still called "building or deploying" after five seconds.
