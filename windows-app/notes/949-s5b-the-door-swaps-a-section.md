# #949 S5b (Windows): the door swaps a section

Start 04:17; hard stop 05:47.

Brief: `vm-tools/briefs/2026-12-17-win-S5b-the-door-swaps-a-section.md`. Base 366303acb (S5a's head, `dev` merged). Branch `issue/949-s5b-the-door-swaps-a-section`. No `contracts/` change. INTERIM-OK: no interim compatibility; nothing calls the section shape outside tests (S5c makes the step).

## As built

- `UndoFormat.cs`: `UndoOp.ContentsOutside`, read on `replaceContents` alone (any other kind: unreadable), `outside` an allowed key; the shape check is `UndoReplaceContents.HasItsShape` (a course's folder with no outside, or `courses/<CODE>/section<N>` with outside, each path inside the course, none inside the section, none twice); `PathsNamed` names the outside paths, so `wholeOps` keeps every other op off them.
- `UndoReplaceContents.cs`: `SectionNumber`, `CourseCode` (the course the path names, second part), `OutsidePaths` (one source: `CourseRestorer.ReplacedByASectionRestore` less the section's folder), `SectionListing` (the section's folder and items by the course-folder rule, less what a restore makes again, then each outside file present). Judge and recovery state by that listing; an `outside` that is not exactly the restore's own list cannot be told (greyed both ways). `Perform` on a section's op: `CourseRestorer.SwapASectionForUndo`.
- `CourseRestorer.cs`: `SwapASectionForUndo` (side's zip unpacked into staging, leftOut and add-ons over it on Undo, the staged section listing checked, all before any move; then `SwapSectionInPlace` with the menu's outside list and a record of route `undo` and `journalStep`; nothing after the commit; no lock of its own). `FinishASectionAfterItsCommit` writes no keys and discards no built site for route `undo`. `RestoreStaging.Unpack(zip, code, hooks)`.
- `RestoreRecord.UndoRoute = "undo"`.
- The door moves every `replaceContents` first by kind, so a section's op goes the same way (no change in `UndoCheck.cs`).
- Ledger: `UndoReplaceContentsSectionShapeCases` (8) and the two cannotTell `UndoReplaceContentsCases` rows let go; `Reason899U5` named nothing else held, so it is removed. `UndoReplaceContentsSectionShapeTests` now replays the rows.

## Tests

`UndoSectionContentsTests` (new, 6 tests, one a theory of 2): shape cases replayed and outside kept in order; the outside list is the restore's own; Undo and Redo swap the section exactly (whole course compared, so no other file written); an edit since in the section or the timetable greys Undo; an outside list other than the restore's cannot be told; a settle of a done record with route `undo` writes nothing and removes staging. Tests first d703ffab8 (red by build: `ContentsOutside`, `OutsidePaths`, `SectionListing`, `UndoRoute` absent). Code f4f43d0d7.
- `UndoReplaceContentsTests.EveryWholeCourseCaseJudgesAsTheContractSays`: held count 2 and replayed 15 were the old ledger's; now none held, every row replayed (test change, not product).

## Runs (VM A)

- `s5b-1` at f4f43d0d7: 186 of 188, 1 failed (the held count above), 1 skipped.
- `s5b-2` at 7c31a0676 (plus UndoFormat, UndoRestoreFromBackupStep, RestoreSettle): 274 of 276, 1 failed (the replayed count).
- `s5b-3` at f9afbbbe4, the twelve classes (UndoSectionContents, UndoReplaceContentsSectionShape, UndoReplaceContents, SectionRestoreSettle, SectionRestore, MenuSectionRestore, UndoRestoreSetAside, UndoWriterScan, NamedGapLedger, UndoFormat, UndoRestoreFromBackupStep, RestoreSettle): 275 passed of 276, 0 failed, 1 skipped.
- `OneSectionRestoreTests` does not exist on Windows; `SectionRestoreTests` and `MenuSectionRestoreTests` ran in its place. RED of the tests-first commit not run by the writer (red by build; the clerk's `--red`).

## Must-fail rows

`windows-app/notes/949-s5b-mustfail.json`: 7 rows (the Mac's six re-aimed, plus 7: an outside other than the restore's list judged available), each `old` found once at f4f43d0d7. Not run. Row 3 (outside not in `PathsNamed`) names `UndoFormatTests`, which may hold no test that bites it: no wholeOps test with a line on an outside file was written (see Not done).

## Not done (unproven)

- Done-item 3's kill: no test of an Undo killed before each move and at the commit (the Mac's `testAnUndoKilledAtEachMoveIsAllOrNone`). Recovery goes through the S5a settle (route undo finishes with nothing written), untested here.
- Done-item 2's left-out folder held by `leftOut`: the code path (Prepare over the staged payload) is the whole course's; no section test with a `leftOut` zip.
- Byte-for-byte round trip: Windows writes no op itself (the draft's JSON is what the list keeps), so only the read is tested (outside kept in order).
- The Mac's wholeOps test (a shared-page line beside the section op) not copied.
- A section side of a small backup (pictures): set aside, below.

## Second writer

Start 04:30; hard stop 05:45. Commit 26c57b7c9. Run `s5b-4` (VM A, the twelve classes plus RestoreTrailTests): 289 passed of 290, 0 failed, 1 skipped.

- Done-item 3: `UndoSectionContentsTests.AnUndoKilledAtEachMoveIsAllOrNone` (the Mac's): an Undo killed before each move of the section swap and at its commit, then recovery: no record left, the course wholly as it was or wholly as the step left it, and the other way works. Product seams for it: `SwapPoint.Committed` (the Mac's `committed`, reached after `done`), and `UndoReplaceContents.Perform(..., sectionHooks)`.
- Done-item 2: `UndoAndRedoSwapTheSectionExactly` is a theory; with a `leftOut` zip, Undo puts `section2/node_modules/pkg/index.js` back.
- The Mac's wholeOps test copied: `TheSectionAndItsOutsideFilesStandAloneInTheStep`.
- `ASettleOfTheDoorsDoneRecordWritesNoKeys` now carries a `publishForSection2` key on the shared page (the backup's differs): must-fail row 1 stayed green without it.
- Must-fail rows: 3 re-aimed at the wholeOps test, 4 at the kill test; 1's test strengthened; new 8 (leftOut ignored) and 9 (no route on the door's record). 9 rows.
- S5a review LOW 1: `ActivityTrail.NoteSettled` writes the section's own line (`section restore stopped part way`) when the outcome names a section, else the course line; the settle's keep (`KeepASectionsSetAside`) no longer writes it a second time (`KeepTheSetAsideFiles(..., notesIt: false)`). LOW 2: a settled section `done` returns the left-out folders' `KeptAt`, so both lines are written; S5a's notes corrected. LOW 4: the doc comment moved to `ListBusyReason`. No new words. No test of LOWs 1 and 2 added.

## Fix round (review `vm-tools/briefs/2026-12-18-review-949-s5b.md`)

Start 04:42; hard stop 05:42.

- HIGH 1 fixed: `OutsidePaths` keeps only the `FromTheBackup` entries, in the restore's order (the mac's `outsidePaths`): the five paths, never the discarded links checklist. `TheOutsidePathsAreTheRestoresOwnList` now asserts the list read from `contracts/course-management.json → backups.restoreOneSection.filesOutsideTheSection` (treatment fromTheBackup); new `ARewrittenLinksChecklistLeavesUndoAndRedoOffered` (a checklist rewritten since: Undo offered, then Redo offered after the Undo). Must-fail row 10. (Was the first "Set aside" line.)
- MEDIUM 1 fixed: `SectionListing` reads the section by `EveryItem`, leaving out only `RestoreSwap.LeftOutNamesMadeAgain` at any depth (no course-top `KeptInPlace` names at the section's top), and lists an outside folder by its folder line and every item in it (`AddListing`, the mac's `addListing`). The section's own folder has no line, as on the mac (the old listing gave it one, so its hash differed from the mac's). New theory `AnEditSinceInsideAFolderGreysUndo` (published-pages folder; `section2/build/`). Must-fail rows 11, 12. The contract has no hash vector for a section listing.
- LOW 2 fixed (doc comments of `ReadOutside` and `ReadAddOns`).
- LOW 1 left: a section swap's left-out keep writes no `course restore kept files` line (`CourseRestorer.cs` `SwapASectionForUndo`); more than a line, and in S5c's area.
- LOW 3 left: no test of the section stopped-part-way line and the settled `done` keep's line; the round trip tested as read only. Owed by S5c.
- Runs (VM B): `s5b-f1` never started (parked by the script); `s5b-f2` at 4e193af50, the eleven final classes: 280 passed of 281, 0 failed, 1 skipped.

## Questions for Russell

- none

## Set aside

- A small backup zip (pictures in the shared store) as a section's side: no pictures put back by the section swap (the menu's restore does not either). Trail: "undo or redo refused" naming the picture's page.
