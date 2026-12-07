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

VM A, once each, at 1e1d5d4d9 (982579b7f for the last two): WholeCourseRestoreInTheBackgroundTests 8/8, RestoreWholeCourseContractTests 126/126, MenuSectionRestoreClickTests 11/11, FolderRenameShownTests 14/14, FolderRenameButtonsTests 18/18, RestoreSettleTests 52/52, StartOfYearTests 20/20, NamedGapLedgerTests 8/8, UndoWriterScanTests 5/5, UndoOpKindsContractTests 78/78, DialogTitleScanTests 7/7, QuestionDialogScanTests 16/16, FolderRenameRefusalTests 25/25, RestoreRefusalContractTests 18/18, RestoreTrailTests 11/11, FolderRenameClaimTests 13/13. UI: WholeCourseRestoreUiTests 4/5: the new held test `WhileTheArchiveIsMadeTheRowSaysSavingACopyAndTheCoursesCopyActsAreGreyed` FAILS after 29 s; the writer's stop came before its message was read (the suite's summary did not print it). NOT proven: the next writer reads the failure line first.

## Must-fail lines

`vm-tools/guest/873-9d1-mustfail.json`, five rows, ASCII, each `old` once at the head. Not run by the writer.

1. The archive inline (a lambda invoked in place of `Task.Run`): `TheArchiveIsMadeOffTheCallersThreadWithNoContextOfItsOwn`.
2. `.ConfigureAwait(false)` on the archive's await: `TheAsksRunOnTheCallersContextBeforeAndAfterTheArchive`.
3. The door's `RestoreWaits` return removed: `TheDoorReturnsAtRestoreWaitsThenMarksTheCopyAndUnmarksItHoweverItEnds`.
4. `WorkUnderWay` never names a copy: `FolderRenameShownTests.TheRowNamesACopyBeforeARename` (and the UI test).
5. All Backups' Restore… without `RestoreWaits`: `AllBackupsRestoreReadsRestoreWaits` (and 9b's `AllBackupsUiTests.RestoreIsGreyedWhileACopyOfTheCourseIsBeingMade`).

## For documentation 12

A whole-course restore from a backup makes its archive of the course off the window's thread, as the mac does; the asks, the unpack and the swap stay on it, so the window is held only while files move.
While a copy of a course is being saved (Back Up Now, or a restore's archive) its row shows a small spinner named "Saving a copy", and its Restore…, Back Up Now and Remove are greyed in every window.

## For the director

- Not built (scope of the UI test): the held UI test checks the row's spinner, the course's Back Up Now and Remove Course, another course's Back Up Now, and all back after; it does not yet look at the backup pane's Restore… or the menu bar's Restore from Backup… during the hold (both read `RestoreWaits`, pinned and covered by 9b's `AllBackupsUiTests` for All Backups).
- Parked (edge case): another program's `copy` lease starting or ending shows or clears the row's "Saving a copy" only at the next tree refresh (a Reload, window activation), since no event announces another program's lease; a teacher reaches it by running Back Up Now from the assistant in Claude while Plantoir is open.

## Self-check

1. One invariant; nothing out of scope (no Preview or Deploy greying, no lease file change, no new control or words beyond "Saving a copy"); the row's spinner is the existing one.
2. Only the archive is inside `Task.Run`; the asks, unpack and swap follow the await on the caller's context (no `ConfigureAwait(false)`; must-fail row 2).
3. The mark is the `_zipping` mark Back Up Now and the one-section restore set, in a `try`/`finally`; every reader reads it; every window is told by `CopyMarkChanged`, an event.
4. 5a to 5d each true and each with a test; no timed wait (gates and file-creation waits; deadlines only turn a hang into a failure).
5. The tests-first commit compiled in VM A; red tests named above. Every must-fail `old` ASCII and once at the head.
6. Only VM A's lock, which names this piece, taken and given back; VM parked.
