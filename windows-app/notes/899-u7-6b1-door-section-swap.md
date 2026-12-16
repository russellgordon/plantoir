# #899 u7-6b-1: the door can swap one section with no keys route (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-6b1-the-door-swaps-a-section-with-no-keys-route.md`. Base: `origin/issue/899-u7-6b-restore-section` 6e1ac9b38 (a stack: u7-5a, 5b, 5c, 6a, 6a's fix). Branch `issue/899-u7-6b1-door-section-swap`. Started 19:08, hard stop 21:08.

## STATE (second writer, started 22:21, hard stop 00:11)

- Tests first: 2b96a6715, seen RED (did not compile: `outsidePaths`, `sectionListing`, `outside:` missing). Code: 12b13faab.
- Compiled green at the first build of this writer, with no further compile fix needed: the first writer's two fixes (`holdsAFileFinderShows` `nonisolated`, `pathToSay ?? ""`) were the last compile errors.
- `UndoSectionContentsTests` 8 of 9 at once; the ninth (`testAnUndoKilledAtEachMoveIsAllOrNone`) failed for a TEST fault, not a code fault: the kill helper copied the whole `courses/` folder and moved the copy back, so the two zips under `courses/_backups` (the safety archive and the held leftOut zip) came back with new file numbers, and the door rightly greyed Undo (`UndoFileIdentity` names the file number). The helper now keeps the live `_backups` folder (the swap never writes there). 9 of 9.
- Settled from the first writer's "not checked yet": `outside` written after `addOns` keeps every existing byte-for-byte test (the classes below pass); the `restoreSection` action key in the test's draft is accepted.
- Classes run after the last product change, 23 of 23 green (323 tests): UndoSectionContents, UndoReplaceContents, UndoRestoreFromBackupStep, UndoRestoreFromArchivedStep, UndoRestoreSetAside, UndoRestoreSetAsideRestore, SectionRestoreSettle, OneSectionRestore, OneSectionRestoreOrder, OneSectionRestoreContract, RestoreRecovery, UndoHeldByZip, UndoJournalContract, UndoWriterScan, UndoDoorGuard, WholeCourseRestoreDoor, RestoreWholeCourseContract, CourseRestorer, CourseRestorerStaged, RestoreDuringAFolderRename, RestoreRefusesADifferentCourse, CourseArchiver, Backup. The scan (`UndoWriterScanTests`) needed two entries the first writer had not made, and was run again alone after them (7 of 7): `Models/CourseRestorer.swift` 22 to 25 (the three staging folders `swapASectionForUndo` makes, as the menu's swap does) and a new `door:` entry for `Models/Undo/UndoReplaceContents.swift` (1: the staging folder a section's side is unzipped into).
- Must-fail rows (6) in `899-u7-6b1-mustfail.json`, written, not run: each `find` occurs once, each `replace` read to compile, `mustFail` names the one test that must fail first.
- Same commit: rows 1 and 4 of `899-u7-6a-mustfail.json` replaced by `vm-tools/rows/899-u7-6a-rows-1-4-reaimed.json` (each `find` occurs once on this head).
- Gates owed: both (contracts changed): the Mac gate, and the Windows pre-check for the ledger hold and `UndoReplaceContentsSectionShapeTests` (not run here).

## The invariant, as built

The door can make and run a step holding a section restore's writes: a `replaceContents` at `courses/<CODE>/section<N>` naming the section's outside files (`outside`), then the shared pages' `editLine`s. The door already moves every `replaceContents` before the other ops (`UndoCheck` about 2508); a section's op dispatches inside `UndoReplaceContents.perform` to `performASection`: the side's zip unpacked into `courses/.internal/restoring/<id>/backup/`, leftOut and add-ons over it on Undo (as for a course), the staged section listing checked against the side's before any move, then `CourseRestorer.swapASectionForUndo`: the same planned moves and the same #909 record as Restore Section N (`swapTheSectionsFiles`), `route: undo`, `journalStep` the step's id, and NOTHING after the commit (no per-section keys, no built site discarded). A settle of a `done` record with route `undo` skips the keys too (`finishASectionAfterItsCommit` returns at once). Judgement, recovery settle and the unsettled check use the course the path names (`courseCode(ofPlace:)`), no longer the path's last part. Nothing calls it outside tests.

Code: `UndoReplaceContents.swift` (`performASection`, `sectionNumber(ofPlace:)`, `courseCode(ofPlace:)`, `outsidePaths`, `listing(of:root:)`, `sectionListing`, the widened shape check, factory `outside:`), `UndoFormat.swift` (`UndoOp.outside`, read on `replaceContents` alone, written after `addOns`, named by `pathsNamed` so `wholeOps` keeps every other op off the outside files), `CourseRestorer.swift` (`swapASectionForUndo`; `SectionRecord.journalStep`; the swap's helpers marked `nonisolated`), `RestoreSwap.sectionRouteUndo`.

The notes' lock-order paragraph holds: the door holds the list's lock; `swapASectionForUndo` takes no lock of its own (it never calls `swapHoldingTheList`).

## Contract

- `file-formats.json` -> `undoJournal.opKinds.replaceContents`: a u7-6b-1 clause (section path, `outside`, the section listing, the move by the one-section swap with route `undo`, no keys, wholeOps naming the outside paths).
- `file-formats.json` -> `restoreRecord.fields.route`: `undo`.
- `shared-rules.json` -> `undo.replaceContentsSectionShapeCases`: 8 shape cases (op -> readable), read by `UndoSectionContentsTests.testTheContractNamesTheSectionShape`.

## Tests

`UndoSectionContentsTests` (9): the op's shape and byte-for-byte round trip; wholeOps with a shared-page line; Undo and Redo exact, a left-out folder held by the leftOut zip included; the door's route writes no keys; edits since grey Undo (in the section and an outside file); an Undo killed before each move and at the commit is all or none after recovery, the other direction then offered and working; a settle of the door's `done` record writes no keys; the contract.

## What Windows must do

Held by name in `NamedGapLedger.cs` under `Reason899U5` (u7-6b-1 clause), rows `UndoReplaceContentsSectionShapeCases` (all 8), kept in step by `UndoReplaceContentsSectionShapeTests` (new, NOT run here). At W9: read `outside` on a `replaceContents` (required on a section's folder, forbidden elsewhere), list a section as the contract says, move it by its own one-section swap with route `undo` (no per-section keys, no built-site discard, in the swap or a settle of its done record), judge, settle and put back by the course rules with the course the path names; then drop the rows.

## Parked

- none

## Set aside

- A small backup zip (pictures in the shared store, #912) as a section's side: `performASection` puts no pictures back (Restore Section N from the menu does not either today); how reached: Undo or Redo of a section restore from a small backup once 6b-2 records one; what goes wrong: the staged listing differs and the direction greys.

## Premise for 6b-2 (the restore makes the step)

- **Who calls the door's shape:** `CourseRestorer.restoreSectionFromTheMenu` (line 1018 on this head) makes the step, as `UndoRestoreBackupStep` does for a whole restore: after the safety archive and every refusal, before the record goes `swapping`, the ops are: (1) the section's `replaceContents` (before = the safety archive with `leftOut`/`addOns` from `UndoReplaceContents.leftOutToHold`, but only for what lies inside `section<N>`; after = the backup; listings by `UndoReplaceContents.sectionListing` of the live course and of the unpacked payload, `outside` = `outsidePaths(courseCode:section:)`), (2) the shared pages' `editLine`s for the section's keys and hidden pages, computed BEFORE the swap from `settingPerSectionKeys` / `hidingAPageMadeSinceTheBackup` on the bytes read, (3) the kept set-aside files as the restore makes them. The restore's own swap then carries `journalStep` (`SectionRecord.journalStep`, or `journalStepAtTheSwap` as the whole restore does) and keeps its menu route for the keys it writes in the list's lock (`thenInsideTheLock`), which must then be exactly the step's `editLine`s.
- **`waitsFor`:** the `Models/CourseRestorer.swift` entry in `UndoWriterScanTests` (line 153, count 22) NARROWS, it does not drop: its clause "the one-section restores from a backup and their swap, with the section's keys rewritten on shared pages outside the section and the section's website marker kept when its built site is thrown away" goes, and the count falls by the writes that move into the step; "keeping the files a restore set aside", "removing a restore's staging folder" and the Restore from Archived unpack stay. `UndoRestoreSetAside` keeps its own step for steps in flight.
- **Tests that must change:** `OneSectionRestore*Tests` and `SectionRestoreSettleTests` (a step on the list after a restore), `UndoActionStepsTests` (a `restoreSection` row, regenerating `undo-action-steps.json`), `UndoWriterScanTests` (the waitsFor entry), and traces (`scripts/make_undo_traces.py`, owed by 6b-2, not touched here).
