# #949 S1 (Windows): a folder taken out is held by its zip; Back Up Now is not a step

Brief: `vm-tools/briefs/2026-12-17-win-S1-a-folder-held-by-its-zip.md`. Branch `issue/949-s1-held-by-its-zip` from E3d 42533a4ca, with E3d's review round (1a6f8a1be) on it. Started 15:02; hard stop 17:22 (moved 30 minutes for the E3d review round).

## As built

- `UndoFormat.cs`: `UndoOp.HeldBy` read on `removeTree` and `createTree` only (`{zip, identity, inZip, leftOut?, addOns?}`); on any other kind, a zip or inZip not a plain relative path, a leftOut outside the held place, an addOns id with a slash or that is `.` or `..`, or another key: unreadable (the mac's Codable ignores an unknown key; the lists are never shared, S1's review L4). Steps are kept as written, so the bytes stay the maker's.
- `UndoHeldByZip.cs` (new, the mac's file): identity answers (NTFS file ID, size, last write; leftOut too), the unpack at Undo and Redo (identity first for a take-out; unzip into `.<name>.plantoir-undo-<seq>-unzip` beside the place, with its `-unzip-owner` file, listing checked), tidy, recovery's tidy (left while the owner is alive), the zips the list names, the held-place release.
- `UndoCheck.WholeTarget`: a held folder is taken out as any folder (no file blobs) and put in place by the one rename `TakeInTree` uses, from the unzip folder the door passes in.
- `UndoDoor`: Undo and Redo unpack before the plan; anything but available is `NotAvailable` (nothing written, list kept); the unzip folders go when the move ends, whatever the outcome (`using`). `Perform` keeps only the listing for a held op and refuses (not available) a take-out whose zip is not that very zip.
- Menu (`JudgeForTheMenu`): greyed plain when any held zip is gone or changed, by identity alone; the zip is opened only at Undo or Redo.
- Recovery: every run removes the unzip folders of every step on the list unless their owner is a live process. The list's prune (`ReleaseUnneededHolds`) deletes a held-place zip once its step leaves the list, only if still that very zip. `CourseArchiver.PruneBackups` keeps every zip a step on this folder's list names (folder told by its identifier, list read without making anything: `UndoLists.ExistingJournalFor`).
- Back Up Now: unchanged (it already wrote nothing); pinned. The step-contract replay passes its row to `UndoBackUpNowIsNotAStepTests`. The writer scan entry stays `waitsFor: W9` (S2's).
- Ledger: `UndoHeldByCases` (15 rows) and the stepCases backUpNow row let go; `Reason899U5`'s text left.

## Not done (owed by the pieces that make such steps)

- `heldBy.addOns` (Plantoir's add-ons put back from the app's copy): no Windows step carries any before S2, which makes them and replaces the unpack's line; until then such a step would stay offered by the menu (identity alone) and its Undo answer not available, with nothing said (S1's review, L2; no teacher can reach it).
- A small zip's pictures put back from the shared store before the listing check (u7-5c): not here; S4b's restore makes such steps.
- The u7-4 reading of the zip at a move's from going forward: S3's, as the brief says.

## Tests

`UndoHeldByZipTests` (6: every heldByCases row replayed, the reading, the menu by identity, take-out refused with the zip changed, recovery and the live owner, the prune of another folder's list) and `UndoBackUpNowIsNotAStepTests` (4). The tests-first commit does not compile alone (it names `UndoOp.HeldBy` and the prune's list seam): red by build.

## Must-fail

`windows-app/notes/949-s1-mustfail.json`, 10 rows (the mac's six, then taking out without the identity check, Back Up Now writing a step, recovery removing a live unzip, the menu not judging the zip). Not run by the writer.

## Set aside (very unlikely; nothing built)

- Another process's recovery removes an unzip folder between this Undo's unzip and its rename: the Undo answers "file in use", the step stays. Trail: "undo or redo refused … is in use by another program".
- Killed after the rename, before "undone": recovery settles by listing as for any tree. Trail: the recovery line naming the step.
- A folder name holding a dot is not named by E3d's "could not be changed" either (E3d review round). Trail: "… is in use by another program".

## Parked

None for S1. From the E3d round: what "could not be changed" should call Course Settings' file (recommended “Course Settings”).

## Runs (VM A)

- E3d review round 1a6f8a1be: 7 classes, 79 of 79 passed.
- S1 at 60f3364b6: 18 classes (UndoOpKindsTests does not exist), 527 passed, 1 skipped, 528 total. The first run found the writer scan wanting the new door (named) and the replay asking the menu about a listing it never reads (fixed in the test).

## Review round (2026-12-17, review-949-s1; in S2's branch)

- M1, fixed: a list not read fresh (or that throws) makes the backups prune delete nothing this time (`ZipsNamedOnTheList` null). Test `UndoHeldByZipTests.AListNotReadFreshMakesThePruneDeleteNothing`; must-fail row 11.
- L1: the class summary says the source scan pins it. L2: notes and the unpack's comment reworded. L3: an addOns id `.` or `..` unreadable. L4: noted.
