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
