# #899 u7-5c: a course brought back from Backups that is not in the sidebar is one step (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-5c-a-course-arriving-from-backups-is-one-step.md`. Base: `origin/issue/899-u7-5b-restore-from-backup` e1ca25469 (a stack), then `origin/issue/899-u7-4-restore-from-archived` ed050393b merged as the first commit (23bdf9394; one conflict, the scan entry of `CourseRestorer.swift`: u7-4's wording with u7-5b's clause, count settled by the scan run). Branch `issue/899-u7-5c-arrival-from-backups`. Started 17:38, hard stop 19:58.

## For PROGRESS

Mac: Restore from Backup of a course that is NOT in the sidebar (an arrival) is ONE `restoreFromBackup` step: one `createTree` at `courses/<CODE>` held by the backup where it is in Backups (`heldBy` naming the backup, no move of it in the step), the shelf's record of the arrival (`editJSON` members of `courses/.internal/reference-shelf.json`, what `recordArrival` wrote), and `storeHeld` for a small backup's pictures. Begun before the restore's `swapping` record, which names it. Undo takes the course folder out and leaves the backup in Backups; Redo makes it again from that same backup (a small backup's pictures from the store). Switch off; nothing a teacher sees changes.

## Premise check

- The brief asks for "a new `heldBy` shape ... one field that says the zip stays put". Re-checked against the code and the contract: NOT NEEDED. `heldBy.zip` already names where the step LEAVES the zip; only a step that also holds a `move` whose `to` is that path reads it elsewhere going forward (`UndoHeldByZip.zipNow`, u7-4). A `createTree` with `heldBy` and no such move is exactly "the zip left where it is": checked by identity at that path in both directions, never in the held place, so the list's prune never deletes it (`releaseZipsInTheHeldPlace` touches the held place only) and the backups prune keeps it while the step is on the list (`zipsNamedOnTheList`). The contract already allows it (`file-formats.json` opKinds.removeTree: heldBy's zip is "an archive, a restore's safety archive, a backup"; "The same heldBy on a createTree ... a restore"). So no contract key changed: Mac gate only.
- The four scan entries: see Runs.
- Undo takes the folder out through the door's take-out with the listing check (`UndoCheck`, `takeTree`, U4c-8a's as-made tolerance), unchanged; a course changed since greys Undo.
- One gap the brief did not name: Redo of a SMALL backup's arrival unzips a zip that holds no pictures, so the folder made would not list as the step's listing. `UndoHeldByZip.unpack` now fills a folder made from a zip with the pictures its list names, from the store (`putBackPictures`, the same `SharedMediaStore.putPicturesBack` the restore uses; a whole zip passes on). This is what the step's `storeHeld` hold is for.
- A second gap: a kill after the arrival's move and before the record's `done` leaves a `swapping` record, which `RestoreSettle` PUTS BACK. Judged before the settle, the step would read applied and then lose its course. The list's recovery now settles the course first for an arrival as it does for a `replaceContents` (`UndoRecovery`, `UndoReplaceContents.settleTheCourses`).

## Old path, kept or dropped

Today's arrival from Backups (`WorkspaceModel.restoreBackup` -> `CourseRestorer.restoreBackup` -> `WholeCourseRestore.restore` -> `RestoreSwap.restore`, `isAnArrival`):

1. `isBeingCopied` guard: kept.
2. `CourseActivity` restore lease: kept.
3. Refusal before the archive, its line: kept.
4. Free-space check (`liveCourseURL` nil), sentence and line: kept.
5. No safety archive for a course not listed: kept.
6. Refusal after the (absent) archive: kept.
7. Refusal immediately before the swap: kept; it runs BEFORE the step's begin, so a refused arrival makes no step.
8. `recordArrival` (the shelf files the course by its school year): kept, MOVED into the step (planned in the shelf's lock, written right after the begin, put back if the restore does not go ahead); a step not recorded in shadow still calls `recordArrival` as before. A refused restore now leaves the shelf untouched (before: the arrival was recorded before the restore began, even when it was then refused).
9. The record (`unpacking`, `swapping`, `done`), `RestoreSettle`: kept; `swapping` carries `journalStep`.
10. The one move of the unpacked course into place: kept, by the swap.
11. A small backup's pictures (`putPicturesBack`, `refuseUnlessMediaWasPutBack`, `picturesNotPutBack`): kept.
12. `checkPayload`, the different-course check: kept.
13. `justBeforeTheSwap` (unlock, locks at the top, built sites): kept.
14. `afterTheCommit`: kept.
15. The `course restored from a backup` line, `reloadCourses`: kept.
16. On a throw: `lockAfterARestore`, `noteLeftAsItWas`, `problem(for:)`: kept.

Tally: kept 16 (one moved into the step), dropped 0.

## What was built

- `UndoRestoreBackupStep`: `archiveURL` optional; an arrival plans the `createTree` held by the backup, the shelf's `editJSON` members (`planTheShelf`, inside `ReferenceShelfStore.HeldLock`, released after the write), writes the shelf after `beginOps`, announces it at `applied`, puts it back before `failed`. `isAnArrival(_ step:)` for recovery.
- `CourseRestorer.restoreBackup`: an arrival makes the step instead of calling `recordArrival` first.
- `UndoHeldByZip.putBackPictures`, called by `unpack` for every folder made from a zip.
- `UndoRecovery` / `UndoReplaceContents.settleTheCourses`: an arrival's course settled first.
- Rider 1 (review of u7-5b, LOW 1): in shadow, a restore stopped part way deletes its leftOut zip (`finish`).
- Rider 2 (review of u7-5b, LOW 2): u7-5b's kill test also kills at every record write and removal (between the begin and `swapping`, between `done` and the close).
- Rider 3 (must-fail row 7 of u7-5a stayed green): `testTheBackupTrashedGreysRedo` now asserts `UndoReplaceContents.isAvailable(op, .forward)` before and after the backup is removed.

## Runs

- Merge of u7-4 (23bdf9394): `CourseRestorer.swift`'s scan count settled at 22 (u7-4's); u7-4's, u7-5b's and u7-5a's classes green in the red run (all their tests passed; only the scan's count and my new class failed).
- Tests first 45ebfc327: `UndoArrivalFromBackupsStepTests` 9 of 9 RED (38 failures: no step, no shelf record, no store hold, Redo/Undo not offered, every kill point, the shadow leftOut zip kept); `UndoRestoreFromBackupStepTests` (kill test widened) and `UndoReplaceContentsTests` (row-7 test pinned) green at the base. Log `mac-app/.dd/red.log` (not committed).
- After the code (8d1c6b41c): my class, u7-5b's, u7-5a's, u7-4's and the scan: 56 of 56.
- Wide run, one `xlock.sh` hold: 67 classes (every restore, backup, archive, courses-list, shared-media, shelf, contract-reading class, `UndoActionStepsTests`, `UndoRecovery*`, `UndoHeldBy*`, `UndoStoreHold*`, `UndoRemoveCourse*`, `JournaledStep*`, `WholeCourse*`, `ReferenceReplacer*`): 833 tests, 2 failures, both `ReferenceShelfTests.testEveryArrivalDoorWritesItsPlacement` (its source scan looked for `recordArrival(` in `CourseRestorer.swift`, which Restore from Archived (u7-4) and Restore from Backup both passed only through the call this piece moved into the step): the scan now also reads a placement planned into a restore's step (`planArrival`, u7-4; `UndoRestoreBackupStep` with no safety archive, u7-5c); `ReferenceShelfTests` 20 of 20 after. No contract file changed by the run.
- Scan entries: `RestoreSwap.swift`, `RestoreSettle.swift`, `WholeCourseRestore.swift` drop `waitsFor` (now `notAStep`: the engine of whole-course restores that are each ONE step; the folder-with-no-settings restore stays set aside as in u7-5b). `CourseRestorer.swift` keeps `waitsFor` for the one-section restores (u7-6a/6b), count 22. `ReferenceShelfStore.swift`: `recordArrival` now only for an arrival a shadow list could not take. `UndoRestoreBackupStep.swift` 1 -> 3 (the shelf's write and its put-back).
- Rider 3: u7-5a must-fail row 7 applied alone by me once: `testTheBackupTrashedGreysRedo` RED ("Redo greyed by the backup's identity"), then reverted; green without it (56 of 56 above).

## Must-fail lines

`windows-app/notes/899-u7-5c-mustfail.json`: 8 rows, written, not run by the writer.

## Traces owed

`restoreFromBackup`'s arrival shape (a `createTree` held by a backup in Backups, the shelf's members, `storeHeld`). `scripts/make_undo_traces.py` not touched.

## What Windows must do

- Restore from Backup of a course with no folder at `courses/<CODE>`: after the unpack, the checks, the pictures and the refusal before the swap, and before the record goes `swapping`, write ONE step, action `restoreFromBackup`, `madeBy: menu`, `holds: course`, no section: one `createTree` at `courses/<CODE>` whose `heldBy` is the backup where it is (`zip` its path in Backups, `identity`, `inZip` the folder the unpack found), `blobs` the listing alone, listing by the rule for a course's own folder read from the unpacked course; then one `editJSON` per member of `courses/.internal/reference-shelf.json` that the arrival changes (filed by its school year, as `recordArrival`), decided in the shelf's lock and written right after the begin, put back if the restore does not go ahead; and `storeHeld` for a small backup's pictures. No `move` of the backup: the zip is never taken to the held place.
- The record's `journalStep` at `swapping`. Close `applied` after the commit; `failed`/`begin`/`actionStopped` (shelf put back) when it did not go ahead.
- Redo (making a folder from any `heldBy` zip) fills it with the pictures the zip's list names, from the store, before the listing check.
- Recovery settles the course's unfinished restore (`RestoreSettle`) before judging such a step, as for a `replaceContents`.
- No contract key added or changed.

## Parked

- none

## Set aside

- A backup on another volume (brief): not reachable through Backups, which is inside the working folder.
- The backup renamed by hand between the restore and Redo (brief): the identity check greys Redo (`zipGone`), nothing more.
- The shelf file written by something else between the arrival's write and a failed restore's put-back: the put-back writes only when the shelf still holds the arrival's bytes; otherwise the arrival's record stays. Reached only by a group change in another window in that instant.
- A shelf whose change cannot be split into members (`memberChanges` nil) or that cannot be written after the begin: the step is not made (shadow: `recordArrival` as before) or the restore does not go ahead (live). Reached only by a hand-edited shelf file.
- An arrival of a course kept for reference: `afterTheCommit` locks it; Undo's take-out of a locked folder is unchanged door behaviour (u7-5a's line for the reference lock).
- An Undo or Redo of an arrival while another restore of the same course is unsettled: judged by the listing alone (a `replaceContents` greys on an unsettled record; a `createTree` does not look).

## Self-check

1. One invariant (an arrival from Backups is one step); outside it only what it needs (pictures on Redo of a zip, settle before recovery) and the three riders. Yes.
2. Tests-first commit 45ebfc327 compiles and was seen red, 9 of 9 new tests. Yes.
3. Own classes and every restore, backup, archive, courses-list, shared-media and contract-reading class through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows: 8, every `find` once at the head; none run by me (u7-5a's row 7 run once, as the prompt allowed). Yes.
5. House style: no `DispatchQueue`, `map`, `filter`, `reduce` or `$0` in added lines (grep 0). Yes.
6. Switch off, nothing a teacher sees changes, no new sentence, no interim state. Yes.
7. No contract key new or changed (Mac gate only); `scripts/make_undo_traces.py` not touched. Yes.
8. Parked 0, set aside 6. Undo leaves the store's hold while the step is on the list (Redo needs the pictures), released by the list's prune as u7-5b's; the brief's "Undo removes ... the store hold" read that way. Yes.
