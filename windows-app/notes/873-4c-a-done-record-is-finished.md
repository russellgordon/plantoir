# 873-4c: a restore that died after its commit is finished at the next reading, and what it kept is said once (#873, the mac's #909), 2026-12-07

Branch `issue/873-4c-a-done-record-is-finished`, stacked on `origin/issue/873-4b-the-next-reading-puts-it-back` at bccdcffab. Tests first: 13bf53a7c. Code: CODE_COMMIT.

## For PROGRESS

- Built: the `finish` action in 4b's pass (`RestoreSettle.Finish`): a `done` record of this computer whose owner is gone is finished through 3b1's ONE `RestoreSwap.FinishAfterTheCommit`, called with the record read from disk (so the archive is the one the record names, found by `ArchiveNamed` in the course's backups folder, with the record's `archiveBegan` and `leftOutOnPurpose`); never put back. Not tidied (a keep refused): nothing removed, the copy and its `done` record wait for the next reading.
- What it kept is said once: `keptWhatWasInTheFolder` when the copy was kept whole, else `keptWhatTheArchiveMayNotHold` when files were kept, each with the kept folder's path inside the working folder; nothing when nothing was kept. Through 4b's `RestoreSettle.Sentence`.
- `RestoreWholeCourseWording.KeptWhatWasInTheFolder`, `KeptWhatTheArchiveMayNotHold`.
- Ledger: `keptWhatWasInTheFolder`, `keptWhatTheArchiveMayNotHold` out of `Reason873Shown` (its sentence rewritten); `Reason873Settle` and `Reason873` rewritten to drop "a done record is 873-4c's".
- Rides (review 2a LOW 1): `ModelTests.RestoreReplacesContentsInPlaceKeepsTheFolderAndTheZip`, `ModelTests.RestoreSurvivesReadonlyFilesAndUntraversableLinks` and `KeptCopiesTests.RestoringOverTheCourseKeepsTheCopiesAndClearsTheBuiltSite` archive the course first, as the door does (`ArchiveCourseWithoutRemoving`, then `RestoreWholeCourseFrom` with `archivedFirst` and `archiveBegan`), so the old copy is no longer kept whole and they test what they are named for.

## For 873-8

The Mac's `UndoRestoreSetAside.setAsideAfterASettledRestore` (its `settleOne` 534 to 536) is not called: `RestoreSettle.Finish` is where it goes, before `FinishAfterTheCommit`.

## For documentation 12

At the next reading a `done` record of this computer is finished through the restore's own `FinishAfterTheCommit` (the record and the archive it names read from disk), and where it kept files is said once; a keep the backups folder refuses removes nothing and waits for the next reading.

## Red lines (tests first)

RED_LINES

## Runs (VM B, once each)

RUNS

## Contract cases now run

`settleCases` 3, 9, 10, 12 (`RestoreSettleTests.ADoneRecordIsFinished`); `wording.keptWhatWasInTheFolder`, `keptWhatTheArchiveMayNotHold` (`TheSentencesAreTheContracts`, and filled in the settle's sentence by row).

## Must-fail lines

`vm-tools/guest/873-4c-mustfail.json`, four rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. A `done` record put back instead of finished: `ADoneRecordIsFinished(3)` (course as it was, says `didNotFinish`).
2. The settle's finish told no archive (`record.Archive = null`): `ADoneRecordIsFinished(12)` (every file of the copy kept, not only the one the archive does not hold; row 3 goes red too).
3. The staging removed when the finish was not tidied: `AFinishThatCannotKeepLeavesTheCopyAndItsDoneRecord`.
4. Nothing said when the copy was kept whole: `ADoneRecordIsFinished(9)` (and 10).

## For the clerk

`win-proof.sh vmb 873-4c CODE_COMMIT RestoreSettleTests,RestoreWholeCourseContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests,ModelTests,KeptCopiesTests --red 13bf53a7c --red-classes RestoreSettleTests --mustfail guest/873-4c-mustfail.json`

## Parked questions

PARKED

## Self-check

1. One invariant; no Undo set-aside (873-8), no written-into-items (4d), no claim (873-5), no showing (873-9), no trail line (873-7).
2. One finish: 3b1's `FinishAfterTheCommit`, called by the restore and the settle alike; no second keep.
3. Every case and sentence read from the contract by row or key; the ledger true (two keys out, three reasons rewritten).
4. Nothing removed when the finish was not tidied: `AFinishThatCannotKeepLeavesTheCopyAndItsDoneRecord` proves it.
5. The tests-first commit 13bf53a7c compiled in VM B (app, tests, UI tests); red: RED_SHORT.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
7. No run left going; only VM B's lock, mine, taken and released; VM B parked.
