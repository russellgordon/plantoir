# #1114 (Mac): the prune knows a removal's archive

Started 03:58; hard stop 04:58. Base `origin/dev` 9b6b6fec6.

## Seen red (commit b381cf9e8)
- Walk 1 (`testAnUndoneRemovalsArchiveOutlivesADroppedRestoreOfIt`): the held archive was deleted (identity `absent`) and Redo Remove Course came back `notAvailable`.
- Walk 2 (`testARolledBackRemovalsArchiveRestoredLaterStaysWithTheRestore`): the restore's own prune (at its closing) already put the archive back into Archived, so it was not held right after the restore; Undo Restore came back `notAvailable`.

## Fix (commit 80d2a83ac)
`UndoPruning.releaseUnneededHolds` reads the zips named on the list from the fold inside the lock (`UndoHeldByZip.zipsNamed(onTheListOf:inWorkingFolder:root:)`, the body `zipsNamedOnTheList` already had, a removal's move `from` included) and passes them to `releaseZipsInTheHeldPlace(namedOnTheList:)`, which neither deletes nor `putBack`s a named zip.

## Walk 2's shape
Windows removes the course a second time before the restore. On the Mac a second Remove Course in the same second names its archive the same (`timestampedName` checks no name, and `zip -r` updates an existing archive in place), so the test takes the course folder out by hand instead. Parked for Russell.

## Classes run
UndoRemoveCourseStepTests, UndoRestoreFromArchivedStepTests, UndoHeldByZipTests, UndoReplaceContentsTests, AssistRestoreSectionStepTests, UndoKeptPlaceSweepTests, RestoreRecoveryTests, UndoWriterScanTests: 110 run, 0 failed, 1 skipped (the release check).

## Must-fail rows
`1114-mustfail.json`, 4 rows (not run here).

## Rider
Not reached (budget).
