# 873-5g: a restore killed before its first record is settled by the recovery rule (#873, fix round after the proofs of 7c and 8a), 2026-12-07

Branch `issue/873-5g-a-restore-killed-while-unpacking-is-cleared-away`, stacked on `issue/873-8b-the-copy-reaches-undo-before-it-goes` at b56199249. One commit, tests only: add6c9318 (built in VM B before it was pushed). No product change.

## The cause (item 1)

The harness stops at `record:<phase>` BEFORE that record is written (`Plantoir.RestoreHarness/Program.cs` line 95; `RestoreSwap.WriteRecord` calls `hooks.Reached` first, `RestoreSwap.cs` about line 576, after `Directory.CreateDirectory(staging)` about line 511), so a kill at `record:unpacking` leaves an EMPTY staging folder with no record (measured in VM B: the folder listed alone, nothing inside).
`RestoreSettleRule.Decide` (`RestoreSettle.cs` about line 108) leaves a recordless folder younger than a day, so the kill row's "staging folder gone" was wrong, not the settle. 873-5 did not break it: the row fails the same way at 4e's head 9901e2999 in VM B (measured); the PC's earlier pass is unexplained.

Leaving it is right: contract `backups.restoreWholeCourse.recoveryCases` row 1 ("no record, an hour old, only an unpack: left (a section restore, which writes no record, may be unpacking into it)") and row 2 ("no record, two days old, only an unpack: removed"); the mac makes the staging folder (`RestoreSwap.swift` about line 1067) before `step("record unpacking")` (about line 798) and its `RestoreSettle.swift` decide leaves a recordless folder under `unrecordedWaitSeconds` the same way.

So the TEST is fixed: at `record:unpacking` the kill row now asserts the next reading leaves one empty folder, then settles again as of two days later and asserts the staging folder gone. `RestoreSettleTests.AnEmptyFolderARestoreMadeBeforeItsFirstRecordIsLeftThenRemovedADayLater` builds that state on disk without a kill (left at the first reading; `Remove` and `.internal` gone two days later). It is green before and after, since the product does not change; its must-fail rows below are what show it judges the decision.

## Item 2

`ABlockedPutBackWritesItsStoppedRecordIntoTheClaim` asserted INSIDE the `JustBeforeTheBlockedKeep` seam, which runs inside `Settle`'s per-folder `catch { }`, so a failed assertion was swallowed and 8a's row 6 stayed green. The seam now only notes what it sees (a `restore.json` beside the claim; the claim's phase) and the test judges after the pass. By reading, 8a's row 6 (`RestoreRecord.Write(record, staging)`) writes `restore.json` beside the claim and leaves the claim `swapping`, so both assertions turn red. 8a's row 6 already names this test; it is repeated as row 3 of this piece's file.

## Runs (VM B, once each, at add6c9318)

`RestoreKillTests` 33/33 (every kill row), `RestoreSettleTests` 51/51, `RestoreWholeCourseContractTests` 112/112, `RestoreRefusalContractTests` 18/18, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `UndoRestoreSetAsideSectionTests` 21/21. The three restore classes together five times (`guest/873-6b-review-race.ps1 -Times 5`, totals by `guest/873-5f-race-tails.ps1`): 181/181 each run.

## Must-fail lines

`vm-tools/guest/873-5g-mustfail.json`, three rows, ASCII, each `old` once at the head. Not run by the writer.

1. The day's wait removed (`AgeSeconds < 0`): `AnEmptyFolderARestoreMadeBeforeItsFirstRecordIsLeftThenRemovedADayLater` (removed at the first reading); the kill row `record:unpacking` also goes red.
2. `HoldsOnlyAnUnpack` inverted: the same test (kept, not `Remove`).
3. 8a's row 6: `ABlockedPutBackWritesItsStoppedRecordIntoTheClaim`.

## For the clerk

`win-proof.sh vmb 873-5g add6c9318 RestoreKillTests,RestoreSettleTests,RestoreWholeCourseContractTests,RestoreRefusalContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests,UndoRestoreSetAsideSectionTests --mustfail guest/873-5g-mustfail.json` (no red commit: nothing in the product changed).

## Parked

- A whole-course restore killed before its first record leaves an empty folder a teacher never sees for a day; should a whole-course restore write its record before the folder exists (unlike the mac) so the next reading removes it at once? Left as the mac and the contract have it.
