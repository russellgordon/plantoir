# #912 W14 (Windows): pictures leave only by the sweep, after every delete, and never one an Undo could still need

## Base

`origin/issue/912-w13b-every-action-meets-a-refused-copy-as-a-failed-one` at cad03ae55. Branch `issue/912-w14-pictures-leave-only-by-the-sweep-after-every-delete`.

- W13b's set-aside item first, as its own pair: tests first 8bda3f330, product 75153df71 (Cancel greyed while the start of the year's Go runs).
- The sweep doors: tests first 22a5ce68c, product 336fadbe2, then c83895c7a (sweeps in the test suite only for a watching test, below).

## W13b's item: Cancel while Go runs

The mac's start-of-year sheet shows only Cancel, `.disabled(true)`, in its `.reading` and `.working` stages (`mac-app/QuartzTeachers/Views/Section/StartOfYearSheet.swift` 800 to 805). Windows now does the same while Go runs off the UI thread: `StartOfYearDialog.CancelIsEnabled(dialog, false)` greys the dialog's Close button (its standard disabled state, as Course Settings' rename already does), and `dialog.Closing` is cancelled while `goIsRunning`, so Escape cannot close the sheet either (the mac's Escape is the disabled Cancel's shortcut and does nothing). Both are undone in the `finally`, before the deferral completes, so the offer's Leave As It Is and the closing on a finished Go work as before. No new sentence, control or confirmation. Pinned by `ARefusedCopyTests.WhileGoRunsTheSheetsCancelIsGreyedAndTheSheetStaysOpen` (a source read; the dialog cannot be shown from a test class).

**Fix round (the W14 review).** MEDIUM: while Go runs the sheet now also shows a spinning wheel in place of its content, as the mac's `.working` stage shows a `ProgressView()` (`StartOfYearSheet.swift` 503 to 505): `StartOfYearDialog.ShowThatGoIsWorking`, the real indeterminate `ProgressRing` the Rename folder sheet uses (`CourseSettingsView.xaml.cs` 473 to 487), centred in the space the content had so the sheet keeps its size; Go then closes the sheet or `ShowTheOffer` replaces the wheel. Tests first 054e9c1d1, product 09ec2af7e. Pinned by `ARefusedCopyTests.WhileGoRunsTheSheetShowsAWheelInPlaceOfItsContent` (source read). LOW 1 (R9): the Cancel test now also checks `goIsRunning = true;` comes before Go's `Task.Run` and `goIsRunning = false;` is in its `finally`. LOW 3: must-fail R10 for the opening door. LOW 2 (keep sweeps on in the suite, tear-down waiting for running sweeps) not done: it needs every scratch-folder tear-down across the suite's classes to await a Debug-only set of running sweeps, not a small change, so the Debug-only `OnlyWhenWatched` stays as the review judged it acceptable.

The links checklist's Publish needed nothing: on Windows it runs after `await show(ui._dialog)` has returned, so its sheet is already closed and there is no Cancel to press while it runs (the mac's `publish()` runs in the press, on the main actor, so its sheet cannot be touched meanwhile either). The same test pins that order as a guard.

## Mac files copied

At `origin/dev` eb495c1ae:
- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaSweeping.swift` 1 to 81 (whole): `SharedMediaSweeping.Start` and its four seams.
- `WorkspaceModel.swift` 1258 to 1284 (`pointAtFolder`'s start), 3474 to 3520 (`deleteBackups`: the U5 comment, one start after the loop when something was deleted).
- `CourseArchiver.swift` 71 to 138 (`pruneBackups`: the start after both removals; the early return when the folder cannot be listed starts none).
- `SharedMediaStore.swift` 280 to 290 (`keptLinesWritten`), 1083 to 1118 (the removals line, `kept(_:)`'s bound); `SharedMediaTrail.swift` 33 to 74 (`sharedMediaSweptLine`, `sweptLineIsWritten`, `sharedMediaKeptWords`, word for word in `ActivityTrail.SharedMediaSweptLine`, `SweptLineIsWritten`, `SharedMediaKeptWords`).
- `mac-app/Tests/QuartzTeachersTests/SharedMediaSweepDoorTests.swift` (whole), translated in `Plantoir.Tests/SharedMediaSweepDoorTests.cs`.

## The three doors

- `Plantoir.Core/Models/BackupDeleter.cs` `Delete`, after the loop, when at least one zip went: `SharedMediaSweeping.Start(coursesDirectory)`. The courses folder is a new parameter, passed by both callers as `Workspace.CoursesDirectory(askedIn)` (`Plantoir/Views/SidebarPane.xaml.cs` 819 and 2151); tests that sweep nothing pass null.
- `Plantoir.Core/Models/CourseArchiver.cs` `PruneBackups`, after `KeepTheNewest` of both groups, once per call whether or not anything was pruned.
- `Plantoir/ViewModels/WorkspaceViewModel.cs` `PointAtFolder`, after its `Reload()` (the one funnel of choosing, restoring and inheriting a folder; never in `Reload`, which runs on every read).

`git grep -n "SharedMediaSweeping.Start(" -- windows-app`: three product calls (above), the rest in tests.

## Where Windows differs

- In the test assembly only, a door starts a sweep only for a test that watches for it (`SharedMediaSweeping.OnlyWhenWatched`, Debug only, set by `Plantoir.Tests/TestSweepsOnlyWhenWatched.cs`'s module initializer, never by the product): xUnit runs classes side by side, and an unawaited sweep from one test's pruning held a scratch folder's files while the next test removed it. The mac's suite runs one class at a time.

- The seams are one `SharedMediaSweeping.Watch` (`StartCount`, `LastStarted`, `WhenStarting`, `MakeStore`) held in an `AsyncLocal`, Debug only, so a door run by another test class at the same time (every saved copy prunes) is never counted in a test's watch; the mac's are plain statics in a suite that runs one class at a time.
- The thread check is the test's factory noting `IsThreadPoolThread` and the thread id inside the sweep, in place of the mac's `lastRanOnTheMainThread`: Windows has no main-actor flag.
- The opening door is pinned by a source read of `PointAtFolder` (test 4): the view model is in the app project, which `Plantoir.Tests` does not reference. The behaviour half calls the starter on the store.
- The fixture writes its small backups with the store's writer, as the mac's door tests do, rather than through `CourseArchiver.BackUpCourse` (the brief's wording): the names and moments must be fixed, and the writer is what the door calls.

## For #899's Windows W9

`BackupDeleter.Delete`, at `deleteOne(item)`, carries the comment: W9 inserts, BEFORE this removal, `SharedMediaStore.KeepForUndo(stepId, store.ListOfBackupNamed(zipName, zipPath).Checksums, writtenAt)`, so the sweep after the delete keeps the pictures while the step is on the Undo list. Only the zip leaves at this door; its list copy and pictures are the sweep's. `SharedMediaSweepDoorTests.ADeletedBackupComesBackWithItsPicturesWhileAnUndoStepNamesThem` is the proof that it keeps: with the step's list written before the delete, sweeps at the delete and at 15, 30 and 60 days keep `q`, the zip put back restores complete (`PicturesNotPutBack` empty, every picture byte for byte), and after `ReleaseForUndo` `q` goes only after its wait. The sweep and its starter write no Undo step (test 11).

## Runs

- VM B (`winvm.sh` lock as `912-w14`, wake, sync). `guest/912-w8a-full-fetch.ps1` first: `FULL-FETCH-EXIT 0`, `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests first built before push: 8bda3f330 and 22a5ce68c, `guest/912-w14-classes.ps1 -BuildOnly`, each `BUILD-EXIT 0`, 0 errors. Not run there; on them the clerk should see red: `ARefusedCopyTests.WhileGoRunsTheSheetsCancelIsGreyedAndTheSheetStaysOpen` (on 8bda3f330), and on 22a5ce68c every `SharedMediaSweepDoorTests` test but the guards `TheSweepIsNeverAnUndoStep` and `NothingElseDeletesInTheStore` (green), the stub's `Start` throwing or no door starting a sweep. In test 5 the survival half would pass on the base, and in test 10 the keeping half (the store's own).
- The class list is in `guest/912-w14-classes.ps1`: W13b's 124 classes plus `SharedMediaSweepDoorTests`, `SharedMediaSweepRuleContractTests`, `SharedMediaUndoSeamTests` (every class the brief names is in it).
- 336fadbe2: `-UiBuildOnly` `UI-BUILD-EXIT 0` (the app project, with `SidebarPane`, `WorkspaceViewModel` and `StartOfYearDialog`, builds). The first class run was lost to `PrlJob_GetResult: Invalid argument` (nothing ran); the second: 1751 of 1754, three red: two `ClubNounTests` (an IOException removing a scratch folder whose files an unawaited sweep from the previous test's pruning still held) and `SectionRestoreTests.OneConversationSavesOneCopyHoweverManyChangesItMakes` (the Undo list's lock busy, `TheListIsBusy`, a process-wide list shared with classes running beside it, not the store).
- c83895c7a (the test assembly starts sweeps only for a watching test), the pushed head before these notes, one run: **1754 of 1754**, 0 skipped (`TEST-EXIT 0`). Includes `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`, `ActivityTrailWiringTests`.
- Fix round, VM B after the full fetch (`BUILD-APP-EXIT 0`): tests first 054e9c1d1 `-BuildOnly` `BUILD-EXIT 0` before push; 488448592 `-UiBuildOnly` `UI-BUILD-EXIT 0`, then one class run: **1755 of 1755**, 0 skipped (`TEST-EXIT 0`). Only this line was added after it.
- Only these notes were added after the run. VM B parked and unlocked. `Plantoir.UiTests` built, not run (no UI class touched).

## Must-fail rows

`vm-tools/guest/912-w14-mustfail.json`, ASCII, each `old` found once in its file on the product commit (R1 1, R2 1, R3 1, R4 1, R5 1, R6 1, R7 1, R8 1; fix round, on 09ec2af7e: R9 1, R10 1, R11 1, and R1 to R8 still 1 each). Not run by the writer.

- R1: no start in `BackupDeleter.Delete`: tests 1, 2, 5 and 10 red.
- R2: no start in `PruneBackups`: test 3 red.
- R3: the start moved before the delete loop: test 1 red at `WhenStarting` (A's zip still there).
- R4: one start per deleted item: test 2 red (two starts).
- R5: a busy store writes its line: test 7 red.
- R6: the kept-everything memo bypassed (every sweep writes its line): test 6 red (a second line).
- R7: `Start` runs the sweep on the caller's thread (`Task.FromResult`): test 8 red.
- R8: Cancel not greyed while Go runs: `ARefusedCopyTests.WhileGoRunsTheSheetsCancelIsGreyedAndTheSheetStaysOpen` red.
- R9: `goIsRunning = true;` deleted (Escape could close the sheet during Go): the same Cancel test red (the flag is not set before `Task.Run`).
- R10: no sweep when a window opens a working folder (the start in `PointAtFolder` deleted): `SharedMediaSweepDoorTests.OpeningTheFolderSweeps` red (its source read).
- R11: no wheel while Go runs (`ShowThatGoIsWorking(dialog);` deleted): `ARefusedCopyTests.WhileGoRunsTheSheetShowsAWheelInPlaceOfItsContent` red.

## For documentation 12

- A picture leaves `courses\_backups\.shared-media\` only by `SharedMediaStore.Sweep()`, started by `SharedMediaSweeping.Start` at three doors (a delete of one or several backups, each pruning, a window opening a folder) on a thread-pool thread and never awaited; nothing else on Windows deletes in the store (`SharedMediaSweepDoorTests.NothingElseDeletesInTheStore`, owed item 2 settled).
- The sweep writes `shared backup Media swept` itself: the counts when pictures or leftovers went; nothing for a busy store; another kept reason once per store and line per run of the process.
- The Undo of Delete Backup (#899's Windows W9) calls `KeepForUndo` at the place marked in `BackupDeleter.Delete`, before the zip leaves; a picture an Undo list names survives every sweep until released and its wait has passed.

## Set aside

- Closing the window, or quitting, while the start of the year's Go runs (the review's line replaces this notes' first one, which was wrong: nothing holds the window). How a teacher reaches it: pressing Go on a large course, then the window's close box, or signing out, while the sheet sits greyed. What could go wrong: on the last window Plantoir quits at once and Go stops wherever it was, the course possibly part way through being made ready, with no offer to restore it and no trail line saying so (the copy made before Go is in Backups); on another window, the window closes and Go finishes unseen; a prepared update can install at that quit. Left as it is for Russell's ruling (the review's Question 2).
- A sweep started by a door in one test class while another test class reads the same process-wide trail; reached only in the test suite, never by a teacher; a kept-everything line could land in another class's scratch trail if its working folder vanished mid-sweep.

## Parked

- The start-of-year wheel's screen-reader name: the mac's `ProgressView()` has no label and the Rename folder's ring is named by `CourseActivity.RenamingSpinnerLabel`, which says renaming and does not fit; no contract key names it, so the wheel has no name. Question for Russell: should the wheel be read out, and with which words?

## Self-check

1. Tests-first commits 8bda3f330 and 22a5ce68c built in VM B after the full fetch, before push.
2. `git grep -n "SharedMediaSweeping.Start(" -- windows-app`: exactly three product calls.
3. The `ActivityTrailEvents` row for #912 is gone from the ledger, and `Reason912` with it (nothing else named it).
4. `git diff --stat` on `contracts/` and `mac-app/`: empty.
5. Must-fail rows ASCII, each `old` once.
6. No string a teacher reads added (the trail's words are the contract's); no Undo step for the sweep; edge cases only in "Set aside".
