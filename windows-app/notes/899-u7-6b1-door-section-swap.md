# #899 u7-6b-1: the door can swap one section with no keys route (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-6b1-the-door-swaps-a-section-with-no-keys-route.md`. Base: `origin/issue/899-u7-6b-restore-section` 6e1ac9b38 (a stack: u7-5a, 5b, 5c, 6a, 6a's fix). Branch `issue/899-u7-6b1-door-section-swap`. Started 19:08, hard stop 21:08.

## STATE AT HAND-BACK (20:18, wound down early by the director): written, NOT proven

- Tests first: 2b96a6715, seen RED (does not compile: `outsidePaths`, `sectionListing`, `outside:` missing).
- The code below is written and committed after it, but NOT green: the first build (19:59) stopped at two compile errors, both fixed (`holdsAFileFinderShows` marked `nonisolated`; `pathToSay ?? ""`); the rebuild never got the shared lock (two gates held it, 19:14 to 19:59 and from 20:00), so no test of `UndoSectionContentsTests` has run, and later compile stages may still show errors (likely: more `CourseRestorer` helpers called from the now-`nonisolated` `swapTheSectionsFiles`/`swapASectionForUndo` that need `nonisolated`; `Problem.sectionLeftAsItWas` thrown from a nonisolated context).
- **Next writer:** from this head run `xcodegen generate` (the vendor folders are fetched in this worktree), then `xlock.sh xcodebuild ... -derivedDataPath <worktree>/.dd test -only-testing:QuartzTeachersTests/UndoSectionContentsTests`; fix compile errors by marking the called helpers `nonisolated`; then make the 9 tests green; then run every restore, backup, archive, Undo-door, contract-reading class and the scan (`UndoReplaceContentsTests`, `UndoRestoreFromBackupStepTests`, `SectionRestoreSettleTests`, `OneSectionRestore*`, `RestoreRecoveryTests`, `UndoHeldByZipTests`, `UndoJournalContractTests`, `UndoWriterScanTests`). Must-fail rows (6) are written, not run.
- Not checked yet: whether `UndoOp` encode order of `outside` keeps every existing byte-for-byte test, and whether the `restoreSection` action key in the test's draft is accepted.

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

## Premise for 6b-2 (the restore makes the step)

- **Who calls the door's shape:** `CourseRestorer.restoreSectionFromTheMenu` (about line 1012) makes the step, as `UndoRestoreBackupStep` does for a whole restore: after the safety archive and every refusal, before the record goes `swapping`, the ops are: (1) the section's `replaceContents` (before = the safety archive with `leftOut`/`addOns` from `UndoReplaceContents.leftOutToHold`, but only for what lies inside `section<N>`; after = the backup; listings by `UndoReplaceContents.sectionListing` of the live course and of the unpacked payload, `outside` = `outsidePaths(courseCode:section:)`), (2) the shared pages' `editLine`s for the section's keys and hidden pages, computed BEFORE the swap from `settingPerSectionKeys` / `hidingAPageMadeSinceTheBackup` on the bytes read, (3) the kept set-aside files as the restore makes them. The restore's own swap then carries `journalStep` (`SectionRecord.journalStep`, or `journalStepAtTheSwap` as the whole restore does) and keeps its menu route for the keys it writes in the list's lock (`thenInsideTheLock`), which must then be exactly the step's `editLine`s.
- **`waitsFor`:** the `CourseRestorer.swift` entry for Restore Section N in the writer scan (`UndoWriterScanTests`) drops; `UndoRestoreSetAside` keeps its own step for steps in flight.
- **Tests that must change:** `OneSectionRestore*Tests` and `SectionRestoreSettleTests` (a step on the list after a restore), `UndoActionStepsTests` (a `restoreSection` row, regenerating `undo-action-steps.json`), `UndoWriterScanTests` (the waitsFor entry), and traces (`scripts/make_undo_traces.py`, owed by 6b-2, not touched here).

## Parked

- none

## Set aside

- A small backup zip (pictures in the shared store, #912) as a section's side: `performASection` puts no pictures back (Restore Section N from the menu does not either today); how reached: Undo or Redo of a section restore from a small backup once 6b-2 records one; what goes wrong: the staged listing differs and the direction greys.
