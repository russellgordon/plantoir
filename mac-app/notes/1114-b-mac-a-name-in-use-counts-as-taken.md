# #1114, the rest (Mac): a new archive never takes a name that is in use

Started 07:35, hard stop 08:20 (45 minutes). Base `origin/dev` f0dfd377b.

## The invariant
A new archive of a course (or of a section) is never written under a name an archive already has, in Archived (`courses/_backups/<CODE>/`) or in the held place of this working folder's Undo list (`UndoHeldByZip.heldPlace`). So `zip -r` never adds to an existing archive.

## The fix
`CourseArchiver.unusedArchiveName(prefix:moment:courseCode:coursesDirectoryURL:)` replaces `timestampedName`. It stamps the moment; while that name is in Archived or in the held place, it steps the stamp on one second and tries again. Windows instead waits for the clock (`Thread.Sleep` in `CourseArchiver.Archive`); the Mac never waits, by the teacher's Swift rule, and takes the next free second's name. The name keeps the one shape (`<CODE>_yyyy-MM-dd_HHmmss.zip`, or `<CODE>-section<N>_...`), so every reader of the stamp reads it: `ArchivedItem` (the Archived list and its sort), Restore from Archive, `ArchiveStamp.couldHaveBeenStamped` (a stamp up to two days ahead is accepted; this one is seconds ahead at most). The left-out zip in the held place has a name of its own (`<folder>-left-out-<UUID>.zip`, `holdLeftOut`), so it never meets an archive's name.

`archiveCourse` and `archiveAndRemoveCourse` take `moment:` (default `Date()`), the clock handed in only by the tests. Backups are unchanged (they already take `-2`, `-3` through `unusedBackupName`).

## Walks (tests in `UndoRemoveCourseStepTests`)
- (23) `testASecondRemovalInTheSameSecondAfterUndoTakesItsOwnName`. Red: the second removal threw (the move of its archive into the held place met the held one of the same name). Green after.
- (24) `testASecondArchiveInTheSameSecondNeverAddsToTheFirst`. Red: the first archive's bytes changed (`zip -r` added the second course's page to it) and only one archive was listed. Green after.
- (22) `testARolledBackRemovalsArchiveRestoredLaterStaysWithTheRestore` now removes the course a second time, as the Windows test does, instead of taking the folder out by hand.

## Must-fail rows
`1114-b-mustfail.json`, 3 rows (held place not looked in; Archived not looked in; the name taken anyway).

## Classes run
UndoRemoveCourseStepTests, CourseArchiverTests, ArchivedItemTests, ArchiveStampTests, UndoWriterScanTests, UndoBackUpNowIsNotAStepTests, UndoRestoreFromArchivedStepTests, UndoHeldByZipTests: 90 run, 0 failed, 1 skipped (the release check).
