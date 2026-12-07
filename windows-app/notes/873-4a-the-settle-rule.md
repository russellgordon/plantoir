# 873-4a: what the next reading does with a restore that did not finish is one pure rule (#873, the mac's #909), 2026-12-07

Branch `issue/873-4a-the-settle-rule`, stacked on `issue/873-3c-section-left-out-folders` at 7184cefa1. Tests first: 9abed0401. Code: 45b2cbaf2.

## For PROGRESS

- Built: `Plantoir.Core/Models/RestoreSettle.cs`, `RestoreSettleRule` with `Action` (leave, remove, putBack, finish, keep), `Saying` (the Mac's five keys), `Facts` (the contract's eight `facts` keys), `UnrecordedWaitSeconds` (86 400) and `AnotherComputersWaitSeconds` (14 days), and `Decide`, the Mac's `RestoreSettleRule.decide` in its order: a live settler's claim; no record; another computer's record; a live owner; then the phase (phases are `RestoreRecord`'s constants). Pure: no disk, clock or process. Nothing calls it yet; 873-4b's pass and 873-5 will, and nothing else decides.
- `NamedGapLedger.Reason873Settle` rewritten: it now names the pass that acts on `Decide` (873-4b to 4e, 873-5) as what is owed, not the rule. Its five wording keys stay held (the sentences are the pass's).

## The replays

- `RestoreWholeCourseContractTests.EveryRecoveryCase`: a theory over `backups.restoreWholeCourse.recoveryCases` by name (13). Every `facts` key must be one of the eight the replay knows (an unknown key fails the row, never skipped) and every one of the eight must be present; `action` and `says` (null for none) are compared through the contract's spelling of the C# member names.
- `TheContractHoldsTheRecoveryCases` (at least 13) and `TheWaitsAreTheContracts` (`recoveryWaits.unrecordedSeconds`, `anotherComputersSeconds` equal the two constants).

## For documentation 12

Windows decides a settle with `RestoreSettleRule.Decide` (`RestoreSettle.cs`), the Mac's rule line for line; the pass that reads a staging folder into its facts and acts is 873-4b and 873-5.

## Red lines (tests first)

Against the stub that throws `NotImplementedException` (9abed0401, VM A): `RestoreWholeCourseContractTests` 13 of 89 failed, all 13 `EveryRecoveryCase` rows; the waits and every other test passed.

## Runs (VM A, once each, on 45b2cbaf2)

App build x64: Build succeeded. `RestoreWholeCourseContractTests` 89 of 89, `NamedGapLedgerTests` 8 of 8, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78: 180 of 180 passed.

## Must-fail lines

`vm-tools/guest/873-4a-mustfail.json`, six rows, all in `RestoreSettle.cs`, each test `FullyQualifiedName~RestoreWholeCourseContractTests.EveryRecoveryCase`; the row each turns red:

1. claim check dropped (`if (false)`): row 12 ("a record another live settler has claimed") gets putBack.
2. `HoldsOnlyAnUnpack` treated as always true: row 3 ("holding a section's set-aside files") gets remove.
3. another computer's swapping record returns putBack: row 10 ("another computer's swapping record, fifteen days old").
4. live-owner check dropped: row 5 ("swapping, its owner still running") gets putBack.
5. neither-end check dropped: row 8 ("swapping with an original at neither end") gets putBack.
6. `stopped` returns `StoppedPartWay`: row 13 ("stopped, its owner gone").

Not run by the writer; the clerk runs them.

## For the clerk

`win-proof.sh vma 873-4a 45b2cbaf2 RestoreWholeCourseContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests --red 9abed0401 --red-classes RestoreWholeCourseContractTests --mustfail guest/873-4a-mustfail.json`

## Parked questions

- A record whose `phase` is a word this build does not know (a later version's) is decided as "no phase": kept, `setAsideFilesKept`. The Mac cannot decode such a record at all. Is that the wanted reading? A teacher reaches it only by opening a folder with an older Plantoir on one computer after a newer one wrote a record on the same computer.

## Self-check

1. One invariant (the rule); no pass, disk, sentence or trail touched.
2. One function, `RestoreSettleRule.Decide`, decides; it reads no disk, clock or process.
3. Every row and both waits read from the contract by name and key; an unknown fact key fails its row.
4. The tests-first commit 9abed0401 compiled in VM A; its red tests are the 13 `EveryRecoveryCase` rows.
5. Every must-fail `old` is ASCII and occurs exactly once at 45b2cbaf2 (checked by script).
6. No run left going; only VM A's lock, mine, taken and released; VM A parked.
