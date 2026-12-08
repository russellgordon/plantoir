# 873-5: a settle acts only under its own claim, and never moves by another computer's record (#873, the mac's #909), 2026-12-07

Branch `issue/873-5-a-settle-moves-only-its-own`, stacked on `issue/873-4e-killed-restores` at 9901e2999. Tests first: c8163f6d0. Code: fc1384d75; fixes 048c075e4 (a settled folder's claim files go with it; the writer scan's count 2 to 4; a name clash in `Reload`) and d4e38f16a (a dead settler's file goes when its claim is taken).

## For PROGRESS

- Built, in `Plantoir.Core/Models/RestoreSettle.cs`: `SettleOne` judges a folder as found, and only if the decision is not `leave` takes a claim with `TakeTheClaim` (record: `settler.<pid>` written first with this process's lease body, then the record, `restore.json` or a dead settler's `restore.settling.<pid>.json`, renamed to `restore.settling.<pid>.json` by `UndoSwap.Rename(..., replace: false)`; no record: the folder renamed to `.settling-<pid>-<name>`), reads the record again under the claim and judges again (`Act`), and gives back with `GiveTheClaimBack` whatever claim is still standing after acting or on a throw. `RecordFile` finds the record and its claimer; `ClaimedByALiveSettler` (this process, or the process `settler.<pid>` names, judged as a restore's lease) feeds 4a's rule; `FolderNameBackFromADeadClaim` renames a dead folder claim back before the pass.
- Another computer's record past `anotherComputersSeconds`: `KeepAnotherComputers` renames the record back to `restore.json`, removes the settler file and moves the whole folder with `MoveToTheBackupsFolder` as `<CODE> restore from another computer <stamp>`; nothing inside moved.
- `UnfinishedOnAnotherComputer(courses, alreadyTold, now)`: one `unfinishedOnAnotherComputer` per other computer's record younger than the wait whose course has no `course_config.json` here, once per staging folder per `alreadyTold`. `WorkspaceViewModel` keeps `_restoresElsewhereAlreadyTold` per window and appends the sentences to `UnfinishedRestoresSaid` at `Reload`.
- `RestoreWholeCourseWording.UnfinishedOnAnotherComputer`. A test seam `RestoreSettle.Seams` (process id, just before the claim rename, just after the claim).
- Ledger: `unfinishedOnAnotherComputer` out; `Reason873Settle` removed (nothing else used it); `Reason873`'s "another computer's record is 873-5's" clause rewritten.

## For documentation 12

The settle acts on a staging folder only under a claim it alone holds: `settler.<pid>` first, then one non-replacing rename of the record to `restore.settling.<pid>.json` (a folder with no record: the folder renamed `.settling-<pid>-<name>`); a live settler's claim is left, a dead one taken, an unused one given back.
Another computer's record is never moved by: younger than 14 days it is left and, while its course has no settings here, said once per window; older, the whole folder is kept as `<CODE> restore from another computer <stamp>`.

## Red lines (tests first)

c8163f6d0, VM A: app build succeeded; `RestoreSettleTests` 11 failed of 29 (rows 1, 2, 4, 5, 6, 7, 8 of the theory, the dead-claim, said-once and not-said facts, the sentence), then the host aborted on the two-thread fact's `NotImplementedException` (thrown on its own threads).

## Runs (VM A, once each)

At d4e38f16a: app build x64 succeeded; `RestoreSettleTests` 34 of 34, `RestoreWholeCourseContractTests` 89 of 89, `NamedGapLedgerTests` 8 of 8, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78. 214 of 214.

## Contract cases now run

`settleCases` 6 and 8 in `EverySettleCaseThisPieceOwns`, so all 13 rows run (with `ADoneRecordIsFinished` and `WhatWasWrittenIntoTheBackupsItemsIsKept`); `wording.unfinishedOnAnotherComputer` in `TheSentencesAreTheContracts`.

## Must-fail lines

`vm-tools/guest/873-5-mustfail.json`, five rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. Live settler's claim ignored: `EverySettleCaseThisPieceOwns` row 6 (put back instead of left).
2. The claim taken by a copy over the name (the record stays): `TwoPassesTogetherOnlyOneActs` (both passes reach the claim). A plain `replace: true` is not a row: the claim's target name never exists while its source does, so no test can see it; the copy is the break that lets two passes both claim.
3. Another computer's record put back after the wait: `AnotherComputersRecordPastTheWaitIsKeptWholeAndNothingMoves`.
4. Settler file written after the rename: `TheSettlersFileIsWrittenBeforeTheClaimRename` (the seam just before the rename).
5. Said at every `Reload`: `AnotherComputersUnfinishedRestoreIsSaidOnceAndNothingMoves`.

## For the clerk

`win-proof.sh vma 873-5 d4e38f16a RestoreSettleTests,RestoreWholeCourseContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests --red c8163f6d0 --red-classes RestoreSettleTests --mustfail guest/873-5-mustfail.json`

## Parked questions

- The brief says nothing is said when another computer's swapping record is kept after 14 days, but 4a's rule and the contract's `recoveryCases` give `stoppedPartWay` for it, and the Mac says it; Windows follows the rule (the Mac). Which is meant? A teacher reaches it by leaving a restore unfinished on one computer for two weeks and opening the folder on the other.
- A pass that throws while holding a claim gives it back; a claim of this process left by anything else is read as live until Plantoir restarts. Reached only by a disk error during a settle.

## Self-check

1. One invariant: the claim, and another computer's records; no refusal, `onlyCourse`, trail line or showing touched.
2. One function takes a claim (`TakeTheClaim`), one gives it back (`GiveTheClaimBack`); one rename, never replacing.
3. Rows 6 and 8 and the sentence read from the contract by row and key; the ledger is true.
4. Another computer's folder is never moved inside: row 8 (left, files equal) and the fifteen-day fact (kept folder equals the staging folder, course unchanged).
5. The tests-first commit c8163f6d0 compiled in VM A (pushed before its build, against the standing order; it built); red: `RestoreSettleTests`.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
7. No run left going; only VM A's lock, mine, taken and released; VM A parked.
