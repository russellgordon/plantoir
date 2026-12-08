# 873-9d1: a whole-course restore from a backup makes its archive in the background, as the mac does, and the course says "Saving a copy" meanwhile (Russell's ruling 4), 2026-12-07

Branch `issue/873-9d1-the-archive-is-made-in-the-background`, stacked on `origin/issue/873-9b-the-question-says-what-happens-to-the-course` at c9258a613. Tests first: ef318d03c (built and run red in VM A before it was pushed). Product: 1e1d5d4d9, then the head named in the hand-back (pin fix and these notes). No `contracts/` change, no mac change.

## Built

- `CourseRestorer.RestoreWholeCourse` is `async Task<RestoreSwap.Restored>`. The archive alone runs in `await Task.Run(...)` (`CourseArchiver.ArchiveCourseWithoutRemoving`, then the test hold `WhileArchiving`); no `ConfigureAwait(false)`, so the first ask, the space check, the second ask, the third ask (`BeforeTheSwap`), the unpack and the swap stay on the caller's context: the window's thread. `BeginRestore` and the build lease are `using` locals, held across the await. Every caller awaits it (the door; Get Ready reaches it through the door; tests).
- `internal static Func<Task>? WhileArchiving` (null in the app) and `HoldTheArchiveForTestsUntil(releaseFile)`, set only by the Debug argument `--whole-course-restore-holds-its-archive-for-tests` in `App.xaml.cs` (a file-creation wait, never a sleep).
- `SidebarPane.RestoreWholeCourse` (the door): returns, saying nothing, when `RestoreWaits(item.CourseCode)`; then marks `_zipping` inside a `try`, raises `CopyMarkChanged`, `ApplyMenuEnablement` and `RestoreAvailabilityChanged`, awaits the restore, and in the `finally` unmarks and raises all three again; then Reload, select, alerts as before.
- `SidebarPane.CopyMarkChanged` (static, beside `_zipping`): raised at every mark and unmark (Back Up Now, the one-section restore, the whole-course restore). Every `MainWindow` subscribes `ActivityChanged` (menu bar), `RestorePaneChanged` (a stale Restore… pane) and `RowWorkChanged` (`RefreshWorkUnderWay`) to it, as to `CourseActivity.FolderRenameChanged`, and lets go on `Closed`.
- `CourseActivity.WorkUnderWay(folder, code, zippingHere)`: "Saving a copy" (`SavingACopySidebarRow`, one constant, the mac's literal) when this app zips the course or another program holds its `copy` lease; else the rename's words; else null. The row reads `IsZipping` for `zippingHere` in both places it is set.
- Scope 3 (All Backups' Restore… reads `RestoreWaits`) was already built by 9b; this piece adds its pin and updates `FolderRenameButtonsTests.AllBackupsRestoreIsDisabledWhileTheChosenBackupsCourseIsRenamingAFolder`, which 9b's change had turned red (it read the line before `RestoreWaits`).
- Rides with: `FolderRenameRefusalTests.AskWhichRestoreSaysTheRenameSentenceTheOneFunctionReturned` reads the switch-expression arm 7b made: the arm names `FolderRenameUnderWay`, its guard asks `CourseActivity.FolderRenameRefusal(` and binds `renaming`, and it says exactly `(CourseRestorer.BusyTitle(item.CourseCode), renaming)` before the busy arm.

## Mac places copied

- `mac-app/QuartzTeachers/Models/WorkspaceModel.swift` 2905 (`try await CourseArchiver.archiveCourse`, the one await) → `CourseRestorer.RestoreWholeCourse`'s `await Task.Run`.
- `WorkspaceModel.swift` 2859 (`if isBeingCopied(item.courseCode) { return }`) → the door's `if (folder is null || RestoreWaits(item.CourseCode)) return;`.
- `WorkspaceModel.swift` 2864, 2868, 2915, 2929 to 2934 (the lease for the whole run; the asks and the restore on the main actor) → `using` lease and `BeginRestore`; asks and engine on the caller's context.
- `mac-app/QuartzTeachers/Models/CourseArchiver.swift` 169 (`beginCopy`/`endCopy` in a `defer`) → the door's mark in `try`/`finally`. Windows' mark lasts the whole restore, as the brief and the one-section restore have it, not only the zip.
- `CourseArchiver.swift` 470 and 511 (`lastZipRanOnTheMainThread`; `AssistBackupOffTheMainActorTests.swift` 113, 124) → `WholeCourseRestoreInTheBackgroundTests.TheArchiveIsMadeOffTheCallersThreadWithNoContextOfItsOwn`.
- `WorkspaceModel.swift` 2446, 2459 (`isBeingCopied`, `restoreOfABackupWaits`), `SidebarView.swift` 215, `MainWindowView.swift` 214, `AllBackupsView.swift` 229, `SidebarView.swift` 2099 to 2103, 1489, 2010, 2029 → `RestoreWaits` and `IsZipping` (already read by every Restore…, the menu bar's `Copying`, Back Up Now, Remove), now redrawn in every window by `CopyMarkChanged`.
- `SidebarView.swift` 2555 to 2612, 2604 to 2606 (`ProgressView().controlSize(.small)`, `workUnderWay` "Saving a copy" before "Renaming a folder") → the row's existing `ProgressRing` (19b3), named by `CourseActivity.WorkUnderWay`, copy first.

## 5a to 5d

- 5a (a second Restore during the archive): every Restore… reads `RestoreWaits`, true while the mark is set, so it is greyed in every window (`CopyMarkChanged`); a press that gets through returns at the door's first line, before the mark, the trail, any alert (`TheDoorReturnsAtRestoreWaitsThenMarksTheCopyAndUnmarksItHoweverItEnds`; must-fail row 3). Never `anEarlierRestoreDidNotFinish` or `anotherRestoreUnderWay`: Core is never reached.
- 5b (Preview or Deploy started during the archive): `APreviewOrDeployStartedDuringTheArchiveIsRefusedAsBusyAndTheArchiveStays` (both), `busy` by name, archive kept, nothing moved, lease and hold let go.
- 5c (a Reload during the archive): `WhileTheArchiveIsMadeTheLeaseHoldsAndASettleMovesNothing`: no record (`UnsettledRecord` null), `Settle` settles nothing, files unchanged. The settle (`WorkspaceViewModel.Reload` 393 to 395) and the asks (`RefuseIfAnyApplies`, before `Task.Run` and after its await) all run on the window's thread, so a settle can run only while the restore is parked at its await, between the first and second asks, never during an ask.
- 5d (the lease across the await): the same test: the lease file and `CourseIsBeingRestored` hold during the archive, and another program's build claimed after it meets this lease in `WorkLease.FirstInTheWay` (`workLeases.declining`); gone after.

## Red lines (tests first, ef318d03c, VM A)

- `WholeCourseRestoreInTheBackgroundTests` 3 of 8: `TheArchiveIsMadeOffTheCallersThreadWithNoContextOfItsOwn`, `TheDoorReturnsAtRestoreWaitsThenMarksTheCopyAndUnmarksItHoweverItEnds`, `EveryCopyMarkChangeIsAnnounced`. `TheAsksRunOnTheCallersContextBeforeAndAfterTheArchive` was green at the stub (the stub ran everything on the caller's thread); must-fail row 2 is what turns it red.
- `FolderRenameShownTests` 3 of 14: `TheRowNamesACopyBeforeARename`, `AnotherProgramsCopyLeaseIsNamedACopy`, `TheRowReadsTheCopyMarkAndEveryWindowIsToldWhenItChanges`.
- `MenuSectionRestoreClickTests` 1 of 11: `TheCourseIsBusyWhileTheSectionRestoreZipsAndTheResultWaitsForTheSlot` (its pin now reads `CopyMarkChanged`).

## Runs

VM A, once each, at 1e1d5d4d9 (982579b7f for the last two): WholeCourseRestoreInTheBackgroundTests 8/8, RestoreWholeCourseContractTests 126/126, MenuSectionRestoreClickTests 11/11, FolderRenameShownTests 14/14, FolderRenameButtonsTests 18/18, RestoreSettleTests 52/52, StartOfYearTests 20/20, NamedGapLedgerTests 8/8, UndoWriterScanTests 5/5, UndoOpKindsContractTests 78/78, DialogTitleScanTests 7/7, QuestionDialogScanTests 16/16, FolderRenameRefusalTests 25/25, RestoreRefusalContractTests 18/18, RestoreTrailTests 11/11, FolderRenameClaimTests 13/13. UI (first writer): WholeCourseRestoreUiTests 4/5, the held test failing.

### The held UI test's failure (second writer)

Its message, read in VM A: `the row's spinner is named "Busy Saving a copy", not "Saving a copy"`. Two faults, one each side, both fixed:

1. The TEST was wrong (`Plantoir.UiTests/WholeCourseRestoreUiTests.cs` 276): WinUI's own ProgressRing peer puts its localized indeterminate status before the name it is given while it turns ("Busy ..."), as `RenameFolderUnderWayUiTests.SpinnerIsNamed` already reads for "Busy Renaming". The test now reads the name the same way (`SpinnerIsNamed`: the name, or the name's end after a space). The product names the ring by the one constant, as it should.
2. Then the spinner never went after the release: the PRODUCT's Debug-only test seam was wrong (`Plantoir.Core/Models/CourseRestorer.cs` 258 to 283, `HoldTheArchiveForTestsUntil`). .NET's FileSystemWatcher on Windows reaches itself only weakly from its pending read, and nothing else held the awaited chain, so a garbage collection during the hold took the watcher and the release file was never seen. The watcher is now held in a static field (`HeldReleaseWatcher`) while it waits and let go in its continuation. Still an event (file creation), never a sleep or a poll. The app itself is unchanged (the seam is null outside the Debug test argument).

The spinner-gone assertion's message now says what the row reads, how many archives there are and any dialog, so a later failure names itself.

### Second writer's runs (VM A, once each, at 18aca42f4)

UI: WholeCourseRestoreUiTests 5/5 (with the extension below), AllBackupsUiTests 3/3, RestoreSectionDialogUiTests 2/2. Unit: WholeCourseRestoreInTheBackgroundTests 8/8, MenuSectionRestoreClickTests 11/11, FolderRenameShownTests 14/14, FolderRenameButtonsTests 18/18, NamedGapLedgerTests 8/8, UndoWriterScanTests 5/5.

VM A needed `winvm.sh run refetch-runtime.ps1` after its sync (the build refused: no Visual C++ runtime beside node.exe, #965), as the 873 briefs say.

## Must-fail lines

`vm-tools/guest/873-9d1-mustfail.json`, six rows, ASCII, each `old` once at the head. Not run by either writer.

1. The archive inline (a lambda invoked in place of `Task.Run`): `TheArchiveIsMadeOffTheCallersThreadWithNoContextOfItsOwn`.
2. `.ConfigureAwait(false)` on the archive's await: `TheAsksRunOnTheCallersContextBeforeAndAfterTheArchive`.
3. The door's `RestoreWaits` return removed: `TheDoorReturnsAtRestoreWaitsThenMarksTheCopyAndUnmarksItHoweverItEnds`.
4. `WorkUnderWay` never names a copy: `FolderRenameShownTests.TheRowNamesACopyBeforeARename` (and the UI test).
5. All Backups' Restore… without `RestoreWaits`: `AllBackupsRestoreReadsRestoreWaits` (and 9b's `AllBackupsUiTests.RestoreIsGreyedWhileACopyOfTheCourseIsBeingMade`).
6. (`"suite": "ui"`) The backup's pane draws Restore… without `RestoreWaits` (`MainWindow.xaml.cs`, `BackupRestoreEnabled`): `WholeCourseRestoreUiTests.WhileTheArchiveIsMadeTheRowSaysSavingACopyAndTheCoursesCopyActsAreGreyed`, at its pane assertion during the hold.

## For documentation 12

A whole-course restore from a backup makes its archive of the course off the window's thread, as the mac does; the asks, the unpack and the swap stay on it, so the window is held only while files move.
While a copy of a course is being saved (Back Up Now, or a restore's archive) its row shows a small spinner named "Saving a copy", and its Restore…, Back Up Now and Remove are greyed in every window.

## For the director

- Built by the second writer: the held UI test now also selects the backup's sidebar row during the hold and finds its pane's Restore… greyed and the menu bar's Course > Restore from Backup… greyed (the pane reads `RestoreWaits`, the menu `Copying`, the mac's `restoreOfABackupWaits` and `isBeingCopied`, `WorkspaceModel.swift` 2446 and 2459), and both usable again once the copy is saved.
- Parked (edge case): another program's `copy` lease starting or ending shows or clears the row's "Saving a copy" only at the next tree refresh (a Reload, window activation), since no event announces another program's lease; a teacher reaches it by running Back Up Now from the assistant in Claude while Plantoir is open.

## Self-check

1. One invariant; nothing out of scope (no Preview or Deploy greying, no lease file change, no new control or words beyond "Saving a copy"); the row's spinner is the existing one.
2. Only the archive is inside `Task.Run`; the asks, unpack and swap follow the await on the caller's context (no `ConfigureAwait(false)`; must-fail row 2).
3. The mark is the `_zipping` mark Back Up Now and the one-section restore set, in a `try`/`finally`; every reader reads it; every window is told by `CopyMarkChanged`, an event.
4. 5a to 5d each true and each with a test; no timed wait (gates and file-creation waits; deadlines only turn a hang into a failure).
5. The tests-first commit compiled in VM A; red tests named above. Every must-fail `old` ASCII and once at the head.
6. Only VM A's lock, which names this piece, taken and given back; VM parked.
