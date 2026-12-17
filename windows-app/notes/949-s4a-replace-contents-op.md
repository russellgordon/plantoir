# #949 S4a (Windows): replaceContents, a course's contents replaced in place

Brief: `vm-tools/briefs/2026-12-17-win-S4a-a-courses-contents-replaced-in-place.md`. Branch `issue/949-s4a-replace-contents-op` from S3 bb24e503b, `origin/dev` a501f60e3 merged (one conflict in `NamedGapLedger.cs`: both rows kept, E3d's `AssistScenarios` row and S3's `Reason949Round37` row). Started 17:06, hard stop 18:56.

## As built

- `UndoFormat.cs`: the kind `replaceContents`, known to this version. `before` and `after` read as `UndoContentsSide {zip, identity, inZip, listingSha}`, exactly these four keys; `leftOut {zip, identity}` (in the held place) and `addOns` (one plain name each) read on this kind alone, and on any other kind they make the op unreadable; no other top-level key; `path` exactly `courses/<CODE>` (a section's folder is S5b's and stays unreadable); `blobs` exactly the two listing hashes. `IsWhole` includes it. Writing it back byte for byte: no Windows code writes the op yet (S4b's door does); no round-trip test here.
- `UndoReplaceContents.cs` (new): `Decide` (the How text of `undo.replaceContentsCases`: only the zip the direction opens is checked, leftOut's on Undo, an unsettled restore greys both), `Listing`/`ListingSha` (the course-folder rule less `RestoreSwap.KeptInPlace` at the top and `RestoreSwap.LeftOutNamesMadeAgain` at any depth), `IsAvailable` from the disk (identity alone, `RestoreSettle.UnsettledRecord`), `AddZipsNamed` and `ReleaseZipsInTheHeldPlace`.
- Prunes: `UndoHeldByZip.ZipsNamedOnTheList` names before's, after's and leftOut's zips; `UndoJournal.ReleaseUnneededHolds` releases a replaceContents' zips in the held place when its step leaves (`UndoHeldByZip.NamesHeldZips`, so `Holds`, which the unpack reads, is unchanged); never one a step still on the list names.
- `UndoHeldByZip.IdentityAnswer` made internal (one identity check, not two).
- Ledger: `UndoReplaceContentsCases` holds only the two section rows (S5b).

## Not done (owed, the rest of the brief's invariant)

- The move: `UndoCheck` judges the op `NotReadable` (its `StateOf` default), so the door greys a step holding it and moves nothing. Owed: Undo and Redo through `RestoreSwap` from the side's zip with the other as the restore's archive, `journalStep` = `<computer id>-<seq>` on the record, leftOut unzipped over the staging and add-ons made, the listing checked, all before the first move; contents first in a mixed step, put back when a later op is refused; `wholeOps` (no other op inside its folder); the greying through `IsAvailable` in the door's 1c.
- Recovery: `RestoreSettle.Settle(courses, code)` before the step is judged; the op's state by the course's listing.
- "Done" items 2 and 3 of the brief (a test-made step undone and redone through the door; a killed Undo settled first). The Mac's tests 4 to 14 that need the move are not copied.
- The step's leftOut release when the leftOut zip is not in the held place: unreachable by the reader (it refuses that).

## Second writer (from 18:21, hard stop 20:21)

- The "hang": not reproduced. With `--blame-hang-timeout 2m` (now in `vm-tools/guest/win-proof.ps1`, with HANG lines in the summary) `UndoRestoreFromArchivedStepTests` alone (runs/s4a-hang1) and the fifteen classes (runs/s4a-hang2) finish in about two minutes at cd5afe169: 588 passed of 590, 1 skipped, 1 failed, test 13. No test or product wait without end was found; the stopped run left no log (the VM was parked), so its cause is unknown.
- Test 13 failed because `RestoreSwap.HoldTheCourse` is a named mutex, which the thread that holds it may take again: the test's own hold let the restore go ahead. Fixed in the test (the other restore holds on a thread of its own), ffb08b101. The product is not changed: two restores of one course on one thread at once cannot happen.
- Not started by this writer: everything under "Not done" above (the move, RestoreSettle in recovery, wholeOps, the greying, done-items 2 and 3).

## Tests

`UndoReplaceContentsTests` (new, 8 tests, one a theory of 10): tests-first cf210fd07, red by build (`UndoReplaceContents`, `UndoOp.ContentsBefore` absent). VM A at ae17447ab (the code commit): 13 classes, 549 passed of 551, 1 skipped, 1 failed (`UndoWriterScanTests`: the new file's one delete not counted; fixed in the next commit). The run at the head (ea4709de8, the 13 plus `UndoRestoreFromArchivedStepTests` and `UndoRemoveCourseStepTests`) gave no RUN_DONE in 45 minutes: stopped, VM A parked, lock freed. The head is NOT proven; the S3 review commit's tests 12 to 14 have never run.

## S3 review round (commit "#949 S3 review:")

- M1: the course route of `CourseRestorer.Restore` is wrapped in one catch, `NoteArchivedCourseLeftAsItWas` ("left as it was", unreadable or other problem, the unpacker's words); refusals are noted where asked (`RefuseIfAnyApplies` now gets the archive's name and when), another restore holding the course is noted before its throw, the another-change refusal is marked so it is not noted twice. Tests 12 (`UnreadableSettingsLeaveTheLineAndEverythingAsItWas`), 13 (`AnotherRestoreOfTheCourseRefusesThisOne`). A different course's archive: no test (owed).
- L1: `UnitWordRenamer.ClearRenameRecord` after the restore; test 14 `TheRenameRecordIsCleared`.
- Must-fail `949-s3-mustfail.json` rows 10, 11, 12 added. Not done: L2's missing tests (prune of the held archive, the Edit menu's answer, a section stopped part way), must-fail row 2's assertion, the untrue comment. No separate tests-first commit for this round.

## Must-fail

`windows-app/notes/949-s4a-mustfail.json`, 13 rows, every `old` found once at the head (script). Not run.

## Set aside (very unlikely; nothing built)

- Zips and the course on different volumes: not reachable (Backups is inside the working folder).
- Undo's own restore leaves the reference-course lock and the after-commit tidies uncalled: an Undo of a restore of a course kept for reference leaves it unlocked. Trail: "undo moved a step" naming `restoreFromBackup`.
- A kept-in-place item at the course's top that cannot be read just now makes the listing unreadable, so the step greys (`ListingNow.CannotTell`). Trail: none (greyed silently, as any listing that cannot be read).
