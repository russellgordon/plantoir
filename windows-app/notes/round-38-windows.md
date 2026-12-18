# Round 38, Windows

Start 08:32, hard stop 10:22 (110 minutes). Branch int/40-round-38 from 043afcc27.

HIG, Alerts, read live 2026-12-18 (alerts.json): the title is "complete and specific", "describe what happened ... and why"; a full-sentence title takes its ending punctuation; tone "direct ... neutral", "avoid being ... accusatory". The new sentences are shown through the existing Undo refusal alert (title = first sentence, message = the rest, `EditUndoWording.Parts`); no new control.

## Job 1 (ffadaf7ef)
- `NamedGapLedger`: `removeCourseObsidianQuestionWithScheduledDeploys` joins #1092's hold (Windows has not built the Remove Course Obsidian question). The six Mac-only sentences (`editUndo/RedoCouldNotTellWhy`, `FileLocked`, `FileReadOnly`) held under #899, V200, `Reason899Round38MacOnly`. There was no existing Mac-only style in the ledger: these are held as `Owed`, so `publish.ps1 -Sign` would refuse the v2.0.0 cut while they stand (they are never owed). Needs a director's decision (a Mac-only list, or `appliesOn` in the contract).
- `undoRollOverNewWebsiteNotDeletedTitle`: Windows neither says nor tests the title (held for S7c); nothing to follow.

## Job 2 (Round 38 number 5)
- `TaskScheduling.CancelScheduledDeployAsAStep(..., out bool byTaskScheduler)` (true only when the thread-static `LastRemovalRefusal` was set by this cancel); `RemovalRefusedSentence`: Task Scheduler's "Windows would not remove the scheduled task: …", the Undo list's "The scheduled deploy could not be removed: …" (the Mac's words in `ScheduledDeploy.swift`; NO contract key holds them: the brief's "contract key the Mac uses" does not exist). Sidebar uses it. The assistant's reply ("That could not be cancelled: …") is unchanged.
- Tests: `UndoDeployLaterStepTests` 12, 13 (the list made unwritable: a file where its folder would be), 14 (source).

## Job 3 (Round 38 number 1, Windows only)
- Today: an in-use refusal (`FileIsInUse`, Win32 32/33 and every rename/delete failure not room or permission) of a teacher's page says Round 33's "“page” could not be changed" (kept); of any other file said nothing. Round 37 number 7's "OneDrive is using" was never built on Windows.
- Now: an in-use refusal naming a file that is not a teacher's page or folder says `editUndo/RedoInUseByAProgram` when Windows names one program, else `…InUseByAnotherProgram`; a Settings change's plain item says them with "this change". An in-use refusal naming no file (the door's "another change under way") still says nothing.
- `IProgramUsingAFile` seam; real `ProgramUsingAFileByRestartManager` (RmStartSession / RmRegisterResources / RmGetList / RmEndSession; session ended in `finally`; no changeable static). Named only when every holder (Plantoir's own process left out) gives the same non-empty `strAppName` (several processes of one program are one program); none, two different names, a nameless holder, or any failure: "another program". `EditUndoMenu` asks it off the UI thread just after the refusal, with the file under the working folder.
- Real test: in-process `FileShare.None` handle, counted with `countsThisProcess: true` (not a child process); the app's look-up leaves Plantoir out.
- Not written: an end-to-end Choose with a held non-page file (EditUndoFolder makes pages only).

## Set aside
1. `Classify` in UndoSwap calls every rename/delete failure that is not room or a read-only file "in use": such a file now says "another program is using…" (support log: "<file> is in use by another program").
2. Only Plantoir itself holds the file: "another program" (support log the same).

## Questions for Russell
(none new; the ledger point above is the director's)
