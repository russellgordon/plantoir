# 873-5f: one settler takes a claim, and a settled put-back is finished (#873, fix round after review 2c), 2026-12-07

Branch `issue/873-5f-one-settler-takes-a-claim`, stacked on `issue/873-7b-the-trail-at-the-restore` at 6279e28f6. Tests first: 2da3ef19d (built in VM B before it was pushed). Code: ce8480b8d; 73a93b9e3 (the writer scan's count).

## For PROGRESS

- HIGH 1: `UndoSwap.RenameIfNoOneElseHasIt(from, onto, isFolder)`, the one exclusive rename: `CreateFileW(DELETE | SYNCHRONIZE, share 0, OPEN_EXISTING)` (`FILE_FLAG_BACKUP_SEMANTICS` for a folder), then `SetFileInformationByHandle(FileRenameInfo, ReplaceIfExists false)` through that handle. A second opener gets 32 while the first holds the handle and 2 after its rename, so it loses and moves nothing. A 32 is tried again up to `RenameTries` with `RenameRetryPause`, as `RenameWithRetries` does: another reader holding the file for a moment is not a winner, and after the winner's rename the next try finds no source (2) and loses. Used for both claims in `RestoreSettle.TakeTheClaim` (the record, and the recordless folder); `UndoSwap.Rename` is unchanged for every other caller.
- HIGH 2: `HoldsOnlyTheClaim` counts every `settler.*` file as the claim's (`IsASettlersFile`), and the settled branch deletes them all (`SettlerFilesIn`) before `RemoveStaging`, so a put-back that settled everything removes the staging folder whole, as the mac does, and never gives the claim back as `swapping`.
- LOW 1: `CourseArchiver.SizeOfWhatAnArchiveHolds` leaves out an entry that vanishes or cannot be read (an `IOException` or `UnauthorizedAccessException` on listing a folder or reading an entry), as the mac's walker skips it, so no raw .NET message leaves the restore; the refusal or the restore goes on with the count of what could be read.
- `UndoWriterScanTests`: `UndoSwap.cs` 26 to 28 (the open with `DELETE` and the rename by handle), its reason names the claim's rename.

## Red lines (tests first, 2da3ef19d, VM B)

`RestoreSettleTests` 2 failed of 37: `APutBackSettledWithAnotherSettlersFileInTheFolderIsFinished` (the staging folder handed back), `TwoSettlersRacingForOneRecordlessFolderOnlyOneTakesTheClaim` (two claims). `RestoreWholeCourseContractTests.AFolderThatCannotBeReadIsLeftOutOfTheCount` 1 of 1 failed (the count threw).

## Runs (VM B, once each, at ce8480b8d and 73a93b9e3)

`RestoreSettleTests` 37/37, `RestoreWholeCourseContractTests` 110/110, `RestoreRefusalContractTests` 18/18, `RestoreRecordTests` 13/13, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5 (4/5 at ce8480b8d: the count of `UndoSwap.cs`, fixed in 73a93b9e3), `UndoOpKindsContractTests` 78/78.

The reviewer's reproduction (`guest/873-6b-review-race.ps1 -Times 10`, the three restore classes together), VM B at 73a93b9e3: 0 failures of 10, each run 165 of 165 (totals read from each run's log by `guest/873-5f-race-tails.ps1`).

## Must-fail lines

`vm-tools/guest/873-5f-mustfail.json`, three rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. The bare `MoveFileExW` put back in the claim (`ExclusiveRename` replaced by `Rename(..., replace: false)` inside the helper, both claims): `RestoreSettleTests.TwoSettlersRacing*`. The recordless race went red at the tests-first commit; the record race is red only when the window opens (review 2c: 10 of 18 under the three classes together), so read row 1 by the recordless test.
2. Only this settler's own `settler.<pid>` counted: `APutBackSettledWithAnotherSettlersFileInTheFolderIsFinished`.
3. Both catches of the count removed (each alone stays green, since the parent's per-entry catch takes the child folder's throw): `AFolderThatCannotBeReadIsLeftOutOfTheCount`.

## For the clerk

`win-proof.sh vmb 873-5f 73a93b9e3 RestoreSettleTests,RestoreWholeCourseContractTests,RestoreRefusalContractTests,RestoreRecordTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests --red 2da3ef19d --red-classes RestoreSettleTests,RestoreWholeCourseContractTests --mustfail guest/873-5f-mustfail.json`

## Parked

- No other merged caller relies on a bare move as a claim, by reading: `FolderNameBackFromADeadClaim` renames a dead folder claim back (both settlers may, harmlessly), and the exclusive claim follows it.
- A loser that writes its `settler.<pid>` file just as the winner removes the settled folder whole can make `RemoveStaging` meet a new file; is that leftover file a case to handle? Reached only by two settlers on one folder at once.

## Self-check

1. One invariant: one settler takes a claim, a settled put-back is finished; LOW 1 rides as the brief says. Nothing else in the settle, the trail, Undo or the Mac touched.
2. One function for the exclusive rename (`RenameIfNoOneElseHasIt`), one for "is this a settler's file" (`IsASettlersFile`).
3. Tests first compiled in VM B before the push. No timed wait in a test; barriers only.
4. VM B's lock mine, released; VM B parked. VM A untouched.
