# #949 S4b (Windows): Restore from Backup of a whole course is one step

Brief: `vm-tools/briefs/2026-12-17-win-S4b-restore-from-backup-is-one-step.md`. Branch `issue/949-s4b-restore-from-backup-is-one-step` from S4a bd6aa8dfb. Started 20:57, hard stop 22:57 (brief: 120 minutes; prompt: 23:15).

## As built

- `UndoDoor`: `Perform(UndoOpsDraft)` split into `BeginOps` (read back, paths, blobs, heldBy, recovery, begin) and the make; `BeginOnly(draft)` begins a step whose change the action makes itself, `CloseBegun(seq, ...)` closes it (`applied`; `failed`/`begin`/`actionStopped`; `interrupted`/`begin`/`setAsideByARestore`/paths). `Journal` exposed for the step id.
- `RestoreSwap.Hooks.BeginTheStep(payload, isAnArrival)`: called after the unpack, the different-course check, the settings, the pictures, the archive's flush and the third ask, once the arrival is decided, before the `swapping` record, which carries the step it returns (`journalStep`). A throw refuses the restore with nothing moved.
- `Undo/UndoRestoreBackupStep.cs` (new): over a course with a safety archive, one `replaceContents` at `courses/<CODE>` (before: the safety archive, `inZip` the course folder's name, the live listing; after: the backup, `inZip` the unpacked folder, the payload's listing; `leftOut` and `addOns` from `CourseArchiver.HoldWhatTheArchiveLeavesOut`, made internal); as an arrival one `createTree` held by the backup where it is (no move); `PicturesToHold` for a small backup (as Delete Backup). No step for a folder there with no archive (set aside). Close: applied, interrupted when the swap stopped part way, otherwise failed (and the leftOut zip deleted).
- `CourseRestorer.RestoreWholeCourse` (internal overload with the list, for tests) makes the step through the hook; `RestoreWholeCourseFrom` closes it; another change holding the list refuses with Restore Course's Win-36 sentence and trail line, as S3.
- `UndoRestoreSetAside.SwapHoldingTheList(ownStep:)`: the swap never sets aside the restore's own step.
- Get Ready's Restore Course goes through the same door, so it makes the step too (as the mac's one door).

## Not done (as the first writer left it; items 1 to 4 and the S4a LOWs but 4 were done by the second writer, below)

- Still owed: the S4a review's LOW 4 (test 12's record shape); the mac's "other part refused at the swap" test for a mixed step; over a course, the kill-point test (begin before the first move, `journalStep` at `swapping`); the S3 review's LOWs 2 and 4; the VM look (a window capture).

## Tests

`UndoRestoreFromBackupStepTests` (5) and `UndoArrivalFromBackupsStepTests` (2), one file, tests-first 55fa86370: red by build (the internal `RestoreWholeCourse` overload absent; the file also lacked two usings, added at 0cdad054a, so its red is not a clean one). Writer scan entry added for the new file.

VM A, runs/s4b-5 at e336fc918: 12 classes (the 7 new tests, `UndoReplaceContentsTests`, `UndoHeldByZipTests`, `UndoRestoreFromArchivedStepTests`, `RestoreWholeCourseContractTests`, `RestoreTrailTests`, `UndoWriterScanTests`, `RestoreSettleTests`, `CourseRestorerStagedTests`, `SmallBackupSentenceTests`, `NamedGapLedgerTests`), 316 passed of 317, 1 skipped, 0 failed. s4b-3 found that the older restore tests keep their backup outside the working folder; such a backup now makes no step (see Set aside). s4b-4 was lost to Windows Update restarting VM A.

## Must-fail

`windows-app/notes/949-s4b-mustfail.json`, 10 rows, every `old` found once (script). Not run.

## Set aside (from the mac; nothing built)

- A course folder there with no settings: no archive, the old copy kept whole in Backups, no step. Trail: the restore's own line.
- A page saved between the safety archive and the swap: Undo offered, then refused by the listing check, nothing moved. Trail: "undo or redo refused … changed since".
- Undo of a restore of a course kept for reference leaves it unlocked (S4a's line).
- The backup renamed by hand before Redo: Redo greyed (identity).
- A backup outside the working folder (never in the app, where Backups is inside it; only older tests do it): no step, the restore goes ahead as before. Trail: the restore's own line, no step on the list.

## Second writer (from 22:20, hard stop 01:00)

Tests first b7247b93e (built; red at runtime in s4b-6 and s4b-7's red check, 3 of 10) and fcf10fc39 (the two-op test).

- Item 1: recovery settles the course's unfinished restore (`RestoreSettle`) before judging an arrival's `createTree` (`UndoRestoreBackupStep.IsAnArrival`, `UndoReplaceContents.SettleTheCourses` takes the arrival's createTree too). Test `AKilledArrivalIsAllOrNone`: the step in flight at `record swapping`, the record's `journalStep` naming it at the move, a kill at every point (folder and list copied at the point, put back after, owner and process gone, recovery, the next reading): all or none, no staging with a record, no step in flight. Its last point is after the close: an arrival keeps no set-aside copy, so no hook falls between `done` and the close.
- Must-fail row 4 (stayed green): the swap's set-aside ran on the app's list, not the test's, so the step was never in reach. `RestoreWholeCourse(…, undo)` now hands the swap the same list the step is on (in the app both were already the working folder's own). Row 4 unchanged; it should now go red.
- Item 2: Redo of an arrival from a small backup puts its pictures back from the store before the listing check (`UndoHeldByZip.PutBackPictures`, the mac's `putBackPictures`). Test `RedoOfASmallBackupPutsItsPicturesBack` (also asserts the `storeHeld` op). Over a course: `RedoOfASmallBackupOverTheCoursePutsItsPicturesBack` (the S4a review's owed test; the path was already there).
- Item 3: recovery puts a mixed step's course contents back by the restore the other way before the swap (`UndoRecovery`, the mac's 1246); stopped or refused leaves the step in flight. Test `UndoReplaceContentsTests.ATwoOpStepKilledAtEachPointIsAllOrNone` (3 points). The mac's "other part refused at the swap" test not copied.
- Item 4: `UndoReplaceContents.Perform` writes `course restore stopped part way` on a stop and `course restore kept files` for what it kept (the S4a review's LOW 1). Test `WhatARedoKeepsInBackupsIsOnTheTrail`. The settle's lines were already written by `RestoreSettle` (`ActivityTrail.NoteSettled`).
- Item 5, S4a review: LOW 1 (above), LOW 2 (the in-lock set-aside gets recovery's trail: `Seams.HeldListTrail`), LOW 3 (the archived route notes the engine's kinds: ran out of space, a move failed, stopped part way), LOW 5 (S4a's notes corrected), LOW 6 (two stale comments). LOW 4 (test 12's record shape) not done. S3 review: LOW 3's comment fixed; its dead branch kept (ModelTests pins its words). S3 LOW 2's and 4's tests not done.
- Must-fail rows 11 to 16 added (16 rows), not run.
- Guest script `vm-tools/guest/949-s4b-failtext.ps1`: a failed test's message from the last `winvm suite` run.

## Fix writer (from 02:51, hard stop 03:51)


- Cause of `AKilledArrivalIsAllOrNone`'s red (s4b-7, s4b-10, s4b-f1; the message from `winvm suite` and the failtext script, s4b-f2: `Expected: Undone, Actual: NotAvailable` at the Undo after a kill once the course is there): the test's "process gone" deleted the working folder and copied it back, so the backup in Backups became another file (file number and modified time), and the arrival's `createTree`, held by that very zip by identity, was rightly greyed. The test was wrong, not the product: a real kill leaves the backup as it was. The test now moves the backup aside and back around the copy. (The failtext script reads only `winvm suite`'s `unit-run.txt`; a proof run's logs go with the snapshot when it parks.)
- Review LOW 2: a test-only seam `RestoreSwap.Hooks.BeforeTheStepIsClosed` in `RestoreWholeCourseFrom`, between the restore's end and the step's close; the test's last point is there (done written, the step in flight), replacing the after-the-close point of 8ed47501f, and the test asserts it is reached. Must-fail row 17 (its removal), not run.
- Review LOW 3: `RedoOfASmallBackupOverTheCoursePutsItsPicturesBack` deletes the course's `Media` before the restore, so the picture is only in the store.
- Review LOW 5: the stale "Not done" list above rewritten.
- Left: review LOW 1 (a begin the list cannot take: the Mac's could-not-record sentence and trail line), LOW 4 (the archived route's refused move noted as a move that failed; the unreachable `Failure` branch), LOW 6 (the owed tests listed above).
- Proof at 0693a1abc, VM B, run s4b-f4: `UndoArrivalFromBackupsStepTests`, `UndoRestoreFromBackupStepTests`, `UndoWriterScanTests`: 15 passed of 16, 0 failed, 1 skipped. (s4b-f3 ended after its start with no summary: VM B parked under it; retried once.)
