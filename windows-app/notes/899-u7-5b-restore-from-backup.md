# #899 u7-5b: Restore from Backup (the whole course) is one step (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-5b-restore-from-backup-is-one-step.md` (ORDER section 13). Base: u7-5a's reviewed head 701208841, then `origin/issue/899-u7-4-restore-from-archived` f52c10078 merged as the first commit (29d1e44d1; clean, no conflict). Branch `issue/899-u7-5b-restore-from-backup`. Started 17:02, hard stop 19:02.

## For PROGRESS

Mac: Restore for a whole-course backup over a course that is there is ONE step: one `replaceContents` at `courses/<CODE>` (before: the safety archive the restore made first, with what it leaves out held, `leftOut` and `addOns`; after: the backup), and the store's hold for a small backup's pictures (`storeHeld`). The restore is still the one staged swap (`WholeCourseRestore.restore` -> `RestoreSwap.restore`); the step's begin is written once the backup is unpacked, checked and its pictures are in, after the third refusal and before the record goes `swapping`, and the record carries the step (`journalStep`). Undo puts the course back exactly (same folder); Redo restores it again; the backup stays in Backups and the safety archive in Archived. Switch off; nothing a teacher sees changes.

## Premise check (at 29d1e44d1)

- `WorkspaceModel.restoreBackup` (3026) -> `CourseArchiver.archiveCourse` -> `CourseRestorer.restoreBackup` (476) -> `WholeCourseRestore.restore` (321) -> `RestoreSwap.restore` (1078). As the brief says. One unpack: the step reads the payload the swap unpacked (`putMediaBack` hands it over), never a second unpack.
- `Context.journalStep` (u7-5a) is copied into the record at its FIRST write (`unpacking`), before the step can exist (its after listing needs the unpacked payload). Added `Context.journalStepAtTheSwap`, asked once at the `swapping` write: the record names the step before the first move. A kill between begin and `swapping` leaves an `unpacking` record, which the settle removes; the step then lists as before and recovery closes it.
- An ARRIVAL (no course folder): parked (below). `recordArrival` is only reached on an arrival, so an in-place restore's step holds no shelf record.
- `CourseConfiguration.write(to:)`: the restore half is not called on this path; the settings travel inside the swap (they are in the backup). Nothing left outside the step.
- `UndoRestoreSetAside.swapHoldingTheList`, run across the swap in the list's lock, would set aside the restore's own step (it names `courses/<CODE>`): it now keeps the restore's own step (`keeping:`), all others as before.

## Old path, kept or dropped

Today's Restore from Backup for a whole course, `origin/dev` path (`WorkspaceModel.restoreBackup`, `CourseRestorer.restoreBackup`, `WholeCourseRestore.restore`, `RestoreSwap.restore`). The piece keeps that path whole and adds the step beside it, so every item is kept:

1. `isBeingCopied` guard: kept.
2. `CourseActivity.beginRestore`/`endRestore` lease: kept.
3. Refusal before the archive, its sentence and `did not go ahead` line (`beforeTheArchive`): kept.
4. Free-space check, its sentence and line: kept.
5. The safety archive (`archiveCourse`, `archiveBegan`): kept; it is now the step's `before`.
6. Refusal after the archive, its line, the archive left: kept (no step yet).
7. Refusal immediately before the swap (`beforeTheSwap`), its line: kept; it runs BEFORE the step's begin, so a refused restore makes no step.
8. `course restored from a backup` line: kept.
9. `PicturesMissingReport` and the kept-files sentence: kept.
10. Error sentences (`backupCouldNotBeOpenedMessage`, the problem title), `reloadCourses`, selection: kept.
11. Arrival: `ReferenceShelfStore.recordArrival`: kept as it was (no step; parked).
12. A small backup's pictures: the store's shared lock, `putPicturesBack`, `picturesNotPutBack`, `refuseUnlessMediaWasPutBack`: kept.
13. `checkPayload` (settings unreadable): kept.
14. The course hold and `anotherRestoreHoldsTheCourse` with its line: kept.
15. The different-course check (Round 8): kept, before anything; no step (test 8).
16. The record (`unpacking`, `swapping`, `done`) and `RestoreSettle`: kept; `swapping` now carries `journalStep`.
17. `flush(archiveURL)`: kept.
18. `justBeforeTheSwap`: `unlockForARestore`, `clearLocksAtTheTop`, `discardBuiltSites`: kept.
19. `holdingTheListAcrossTheSwap` (set-aside of steps in flight in the course): kept, all but the restore's own step.
20. The swap's way back, newcomers kept, `stoppedPartWay` with its line and sentence: kept.
21. `afterTheCommit` (rename records, `RenameRecordClaim`, reference lock): kept.
22. `finishAfterTheCommit`: the "not in the archive" folder kept in Backups and its line (`noteWhatWasKept`), staging removed: kept.
23. With no archive over a folder that is there: the old copy kept whole in Backups: kept (no step: set aside).
24. On a throw: `lockAfterARestore`, `noteLeftAsItWas`, `problem(for:)`: kept.

Tally: kept 24, dropped 0. Added: the step's begin (in `beforeTheSwap`, after the refusals), its close after the restore (`applied`; `failed` when the course was left as it was; `interrupted`, reason `setAsideByARestore`, when the swap stopped part way, as any other step in flight in the course is closed by it).

## What was built

- `Models/Undo/UndoRestoreBackupStep.swift` (new): plans the `replaceContents` (listings of the live course and of the staged payload; `leftOut` zip by u7-3's `CourseArchiver.holdLeftOut` of `UndoReplaceContents.leftOutToHold`; add-ons ids; zip identities), the small backup's pictures (`picturesToHold`, as Delete Backup), `JournaledWrite.beginOps`, the close. In shadow a list that cannot take the step leaves `undo could not record a step` and the restore goes ahead; live, it refuses with nothing moved. While Undo is not live the leftOut zip is deleted at once after the step (no list would release it), as u7-3's.
- `CourseRestorer.restoreBackup`: makes the step for a restore in place over the course the archive was made of.
- `WholeCourseRestore.restore`: `undoStep:`; payload handed over in `putMediaBack`; begin after `beforeTheSwap`; `journalStepAtTheSwap`; set-aside keeps its own step; the close.
- `RestoreSwap.swift`: `Context.journalStepAtTheSwap`, read at the `swapping` write.
- `UndoRestoreSetAside.swift`: `keeping:` / `except:`.
- Rider (review of u7-5a, L1): `UndoTrailHook.restoreKeptFilesLine` and `restoreStoppedPartWayLine`, wired to `course restore kept files` and `course restore stopped part way` (`UndoTrail.install`); `UndoReplaceContents.perform` writes them from the restore's result or its `stoppedPartWay`, and `settleTheCourses` from a settle's outcomes (`noteWhatTheSettleKept`), as `settleUnfinishedRestoresTelling` does. No alert.
- Rider (review of u7-5a fix, L1): the lock-order rule written at `SharedMediaLock`.

## Runs

- Tests first 5378bb0a9: `UndoRestoreFromBackupStepTests` 8 of 9 RED (37 failures: no step on the list, "the step's begin is on the list before the first move", "the restore's record carries the step", every kill point); test 8 (different course) green at the base, as it must be: it guards an unchanged refusal. Log `.dd/red.log` (not committed). Two assertions corrected before that red run, neither weakening the invariant: `backupProblem` nil became "not a refusal" (the restore says where it kept what backups leave out, as before); test 8's zip is the door tests' two-other-courses zip (a renamed `course_code` alone is not what the check refuses).
- After the code: `UndoRestoreFromBackupStepTests` 9 of 9.
- `testWhatARedoKeepsInBackupsIsOnTheTrail` added after the red commit, for the rider's must-fail row.
- Wide run, one `xlock.sh` hold at a time (17:15 to 17:31): 67 classes named, every restore, backup, archive, courses-list, shared-media and contract-reading class plus the Undo classes that read a restore (`UndoReplaceContentsTests`, `UndoRestoreFromArchivedStepTests`, `UndoRemoveCourseStepTests`, `UndoRestoreSetAside*`, `UndoHeldByZipTests`, `UndoStoreHoldTests`, `UndoWriterScanTests`, `JournaledStepTests`, `ReferenceReplacerTests`, `WholeCourseRestoreDoorTests`, `ListCoursesTests`, ...; the list is `.dd/wide.sh`'s, not committed). First pass 849 tests, 2 failures: the scan (the new file not listed; entry added) and `UndoRestoreSetAsideTests.testAStepStoppedBeforeARestoreIsNeverJudgedAgainstTheRestoredCourse` ("exactly one Get Ready on the list" counted the restore's own new step, `2:done`; the count now leaves out `restoreFromBackup` steps, the Get Ready assertion unchanged). Second pass: 850 of 850.
- Scan entries: `RestoreSwap.swift`, `RestoreSettle.swift`, `WholeCourseRestore.swift` and `CourseRestorer.swift` say what they do now; they KEEP `waitsFor` (not as the brief asked) because the arrival from Backups is parked and still goes through them unrecorded. `CourseConfiguration.swift` and `ReferenceShelfStore.swift` unchanged: this path calls neither's restore half (the settings travel in the swap; `recordArrival` only for the parked arrival). New entry `Models/Undo/UndoRestoreBackupStep.swift` (1, door). No count moved.
- `origin/dev` is an ancestor of the head through the stack: no merge needed. Windows suite not run (no Windows code, no contract key).

## Must-fail lines

`windows-app/notes/899-u7-5b-mustfail.json`. Not run by the writer.

## Traces owed

`restoreFromBackup`'s, as u7-3's and u7-4's: the safety archive's name and bytes carry its moment, and `scripts/make_undo_traces.py` has no `replaceContents`; needs the later trace piece (a fixed-clock seam for the archive, `replaceContents` in the trace script). `scripts/make_undo_traces.py` not touched.

## For documentation 12

What Windows must do (W9's door half):
- Restore from Backup of a whole course over a course that is there: after the safety archive, the unpack, the checks, the pictures and the third refusal, and before the record goes `swapping`, write ONE step, action `restoreFromBackup`, `madeBy: menu`, `holds: course`, no section: one `replaceContents` at `courses/<CODE>` (before: the safety archive, `inZip` the course folder's name, the live course's listing; after: the backup, `inZip` the folder the unpack found, the staged payload's listing; `leftOut` the zip of `leftOutToHold` in the held place; `addOns` the ids), blobs the two listings; plus `storeHeld` for a small backup's pictures (`picturesToHold`).
- The record's `journalStep` is written at `swapping` (`<computer id>-<seq>`).
- The swap's set-aside of steps in flight in the course skips the restore's own step.
- Close: `applied` after the commit; `failed`/`begin`/`actionStopped` when the course was left as it was; `interrupted`/`begin`/`setAsideByARestore`/paths `[courses/<CODE>]` when it stopped part way.
- An Undo or Redo of a restore that keeps files, or its settle, writes `course restore kept files` / `course restore stopped part way` as the restore does; nothing to the teacher.
- No contract key added or changed.

## Parked

- An ARRIVAL from Backups (the course folder is not there): no step yet. Teacher terms: "When a course that is not in the sidebar is brought back from Backups, should Undo take it away again, leaving the backup in Backups?" u7-4's `createTree` held by a zip MOVES the zip into the held place; a backup must stay in Backups, so it is a second shape (`heldBy` naming a zip left where it is), not one invariant with this.

## Set aside

- A course folder that is there but is not a course the sidebar lists (no settings): no archive is made, the old copy is kept whole in Backups, and no step is made. Reached after a restore that stopped part way left a folder with no settings; nothing is lost (the copy is in Backups), only Undo is not offered.
- A page saved in the instant between the safety archive and the swap: the step's `before` listing holds it and the archive does not (the restore keeps it in "not in the archive"); Undo is offered and then refused by the listing check with nothing moved. Reached by an edit landing during the archive's zip.
- Undo of a restore of a course kept for reference leaves it unlocked (u7-5a's line): unchanged here.
- Live only: a list that cannot take the step refuses the restore with the step's own error words, which are not ruled words. The switch is off; for u7-21.

## Self-check

1. One invariant (Restore from Backup in place is one step); outside the brief's files: `RestoreSwap.Context.journalStepAtTheSwap` (the record could not name the step otherwise), `UndoRestoreSetAside`'s `keeping:` (the restore would set aside its own step), the two trail hooks and the lock comment (riders). Yes.
2. Tests-first commit 5378bb0a9 compiles and was seen red, 8 of 9 (the ninth guards an unchanged refusal). Yes.
3. Own classes and every restore, backup, courses-list and contract-reading class through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows: 9, every `find` once at the head (script); none run by me. Yes.
5. House style: no `DispatchQueue`, `map`, `filter`, `reduce` or `$0` in added lines (grep 0); MARK sections in the new type. Yes.
6. Switch off, nothing a teacher sees changes, no link code, no interim state. Yes.
7. No contract key new or changed; `scripts/make_undo_traces.py` not touched (Traces owed). Yes.
8. Parked 1, set aside 4. Yes.
