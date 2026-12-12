# #912 W13b (Windows): every action meets a refused small copy as it meets a failed copy, off the UI thread

## Base

`origin/issue/912-w13a-every-copy-but-back-up-now-keeps-its-pictures-once` at 306bf5e47. Branch `issue/912-w13b-every-action-meets-a-refused-copy-as-a-failed-one`. Tests first 923b332a8; product edef9503a; test fix 9da6ce3ec (test 8 restored Section 1 from the menu's copy after the unit word had changed the class pages' names, which a one-section restore refuses by design: the restore now runs before the rename).

## Mac files copied

At `origin/dev` eb495c1ae:
- `windows-app/notes/785b-5b-plantoirs-own-copies-keep-pictures-once.md`: "a refused one publishes nothing and is handled by each action as a failed copy is today".
- `mac-app/Tests/QuartzTeachersTests/AssistBackupOffTheMainActorTests.swift` 109 to 160 (each door's copy off the main thread: test 7, as a source read, since Windows has no main-actor flag to read at run time), 196 to 217 (a failed copy is not remembered and is tried again: test 4).

## Every action

A refused copy is the store's `SharedMediaProblem` (W13a). Each action, what a teacher meets, and which thread reaches the door:

| Action | File, line | A refused copy | Thread |
|---|---|---|---|
| Start of the year, the app's Go | `Plantoir.Core/Assist/AssistWorkspace.StartOfYear.cs` 191 (`catch` → `NotDone("backupFailed", …)`), said by `Plantoir/Views/StartOfYearDialog.cs` `Go` as `StartOfYearWording.BackupFailed` | not done, nothing changed, the sheet's backup sentence, trail "(backupFailed)" (test 1) | **moved**: was inside `PrimaryButtonClick` on the UI thread; now `await Task.Run(() => GoAndSayWhereItStopped(…))` under the press's deferral, Go greyed meanwhile (`IsPrimaryButtonEnabled`, no style change) |
| Start of the year, the assistant's | same `catch`, through `AssistantBackup` | `StartOfYearNeedsABackup`, trail as above plus "assistant could not back up the course: <sentence>" | plantoir-mcp process |
| Unit word rename | `Plantoir.Core/Models/UnitWordRenamer.cs` 204, shown by `CourseSettingsView.xaml.cs` 410 (`error.Message`) | throws the store's sentence; nothing changed; the sheet's problem line shows the store's sentence (test 2) | already `Task.Run` (`CourseSettingsView.xaml.cs` 394) |
| Copy a Page | `Plantoir.Core/Models/CoursePageCopy.cs` 556 (`Refusal = "theCopyOfTheCourseCouldNotBeSaved"`) | today's refusal key; nothing written; `Session.BackupName` stays null, so the next Copy copies again (test 3) | already `Task.Run` (`CopyAPageDialog.cs` 369); the session's door lambda (90) runs inside it |
| The assistant window's copy before its first change | `Plantoir.Core/Assist/AssistWorkspace.cs` `AssistantBackup` (trail "assistant could not back up the course: <sentence>", rethrow), each write's `catch` → "ICS3U couldn't be backed up, so … : <sentence>" | refused, the store's sentence, never remembered, tried again (test 4) | plantoir-mcp process |
| MCP `back_up_course` | `Plantoir.Mcp/PlantoirTools.cs` `Guarded` | **changed**: the store's sentence alone (test 6). It used to escape `Guarded` (a `SharedMediaProblem` is not an `IOException`), and the SDK would have answered its own generic error | plantoir-mcp process |
| Section and Classes menus' copy before each change | `AssistWorkspace.cs` `MenuBackup` (`MenuCouldNotBackUpLine` with the store's sentence, rethrow) | the change stops, nothing changed (test 5) | plantoir-mcp process (the menu server) |
| Links checklist's Publish (found here; not in the brief's list) | `Plantoir.Core/Assist/AssistWorkspace.LinksChecklist.cs` 280 (`BackUpOnceForThisConversation`, no catch) | as a failed copy today: the exception leaves `PublishAndRemember` (see Parked) | **moved**: was on the UI thread (`LinksChecklistDialog.cs` 219); now `await Task.Run(() => workspace.PublishAndRemember(sheet).Reply(sheet))` |
| How I Teach | `AssistWorkspace.HowITeach.cs` 248 (`catch` → the save goes on, as today) | as today | plantoir-mcp only (no app caller) |
| Back Up Now | `SidebarPane.xaml.cs` 1751 | whole zip, out of scope | already `Task.Run` |

No whole-zip fall-back anywhere: `CourseArchiver.cs` is not touched.

## Where Windows differs

- Test 7 is a comment-stripped source read of `windows-app/Plantoir` (a door call inside a `Task.Run(` lambda, or in a method whose every call in its file is, four methods up); the mac pins `lastZipRanOnTheMainThread` at run time. The assistant's and menus' writes run in `plantoir-mcp.exe`, which has no UI thread.
- `back_up_course`'s refusal is an ordinary answer (no `IsError`), as every other refusal from `Guarded` is.

## Runs

- VM B (`winvm.sh` lock as `912-w13b`, wake, sync). `guest/912-w8a-full-fetch.ps1` first: `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests first built before push: 579ce93e3 (`BUILD-EXIT 0`), then amended to 923b332a8 (test 7 follows a helper method's callers) and built again: `guest/912-w13b-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors. Not run there; on it the clerk should see tests 6 (`back_up_course` lets the store's problem escape `Guarded`) and 7 (the start of the year's Go and the links checklist's Publish on the UI thread) red, and tests 1 to 5 and 8 green (guards, as the brief expects).
- The class list is written into `guest/912-w13b-classes.ps1` (W13a's 116 classes plus `ARefusedCopyTests`, `QuestionDialogScanTests`, `UndoLinksChecklistStepTests`, `LinksChecklistGateContractTests`, `LinksChecklistShowingTests`, `LinksChecklistWordingContractTests`, `SharedMediaRestoreTests`, `SharedMediaRestoreContractTests`): passed on the command line it was too long for `prlctl exec` (`PrlJob_GetResult: Invalid argument`).
- edef9503a, one run: 1694 of 1695, test 8 red (the slip above). 9da6ce3ec, the pushed head, one run: **1695 of 1695**, 0 skipped (`TEST-EXIT 0`). Includes `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`.
- Only these notes were added after the run. VM B parked and unlocked. `Plantoir.UiTests` not built or run (no UI class touched).

## Must-fail rows

`vm-tools/guest/912-w13b-mustfail.json`, ASCII, each `old` found once in its file on the product commit (R1 1, R2 1, R3 1, R4 1, R5 1). Not run by the writer.

- R1: the start of the year's `catch` sets `backup = ""` and carries on: test 1 red.
- R2: Copy a Page's session sets `BackupName` before its copy: test 3 red (`BackupName` not null).
- R3: the assistant records the conversation's copy before it is made: test 4 red (the second write makes no copy).
- R4: the start of the year's Go called without `Task.Run`: test 7 red.
- R5: `SharedMediaProblem` has no inner exception, so in place of the brief's R5: `back_up_course` answers `refused.ToString()` (the program's words): test 6 red.

## For documentation 12

- A refused small copy is met by every action as a failed copy is today (#912 W13b): start of the year not done ("backupFailed"), unit word and assistant/menu writes refused with the store's sentence in place of the system's, Copy a Page refused as `theCopyOfTheCourseCouldNotBeSaved`; never a whole-zip fall-back.
- Every app path to `CourseArchiver.BackUpCourse` runs off the UI thread: the start of the year's Go and the links checklist's Publish moved into `Task.Run` here; the assistant and the menus copy in plantoir-mcp.
- `back_up_course` answers a refused copy with the store's sentence (`PlantoirTools.Guarded`); `ARefusedCopyTests` pins all of it, and test 8 restores a copy from each action through every read door.

## Set aside

- Cancel pressed while the start of the year's Go is running off the UI thread; reached by pressing Cancel (or Escape) during a slow copy; the dialog closes and Go finishes on its own, so what it says is not shown (the change and its trail line are still made).

## Parked

- The links checklist's Publish has no `catch` for a failed (or refused) copy: the exception leaves `PublishAndRemember` and the dialog's `catch (AssistRefusal …)` does not take it, today as before this row. Should it say the start of the year's backup sentence, or "Nothing was changed: …" as its other refusals do?

## Self-check

1. Tests-first 923b332a8 built in VM B after the full fetch, before push.
2. Every action listed above with its refusal and its thread.
3. `git grep -n "Archive(" -- windows-app/Plantoir.Core/Models/CourseArchiver.cs`: 4 lines, as on W13a; `CourseArchiver.cs` untouched.
4. `git diff --stat` on `contracts/` and `mac-app/`: empty.
5. Must-fail rows ASCII, each `old` once.
6. No string a teacher reads added (`back_up_course` now answers the contract's existing sentence); one edge case, in "Set aside".
