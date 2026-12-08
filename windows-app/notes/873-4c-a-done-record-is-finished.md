# 873-4c: a restore that died after its commit is finished at the next reading, and what it kept is said once (#873, the mac's #909), 2026-12-07

Branch `issue/873-4c-a-done-record-is-finished`, stacked on `origin/issue/873-4b-the-next-reading-puts-it-back` at bccdcffab. Tests first: 13bf53a7c. Code: c4171b4fd (row 12 also checks that ONLY the file the archive does not hold is kept, tightened after the red run so must-fail 2 has a test to turn red).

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

13bf53a7c, VM B: app, tests and UI tests built. `RestoreSettleTests` 6 of 22 failed: `ADoneRecordIsFinished` rows 3, 9, 10, 12 (the finish was not acted on: no settle returned) and `TheSentencesAreTheContracts` for `keptWhatWasInTheFolder` and `keptWhatTheArchiveMayNotHold` (the stubs threw). `AFinishThatCannotKeepLeavesTheCopyAndItsDoneRecord` passed on red, as it must (nothing acted on removes nothing); it is must-fail 3's guard.

## Runs (VM B, once each)

At c4171b4fd: app, tests and UI tests built. `RestoreSettleTests` 22 of 22, `RestoreWholeCourseContractTests` 89 of 89, `NamedGapLedgerTests` 8 of 8, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78, `ModelTests` 8 of 8, `CourseBackupTests` 15 of 15 (the two riding tests are in this class of `ModelTests.cs`), `KeptCopiesTests` 12 of 12. 237 of 237.

## Contract cases now run

`settleCases` 3, 9, 10, 12 (`RestoreSettleTests.ADoneRecordIsFinished`); `wording.keptWhatWasInTheFolder`, `keptWhatTheArchiveMayNotHold` (`TheSentencesAreTheContracts`, and filled in the settle's sentence by row).

## Must-fail lines

`vm-tools/guest/873-4c-mustfail.json`, four rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. A `done` record put back instead of finished: `ADoneRecordIsFinished(3)` (course as it was, says `didNotFinish`).
2. The settle's finish told no archive (`record.Archive = null`): `ADoneRecordIsFinished(12)` (every file of the copy kept, not only the one the archive does not hold; row 3 goes red too).
3. The staging removed when the finish was not tidied: `AFinishThatCannotKeepLeavesTheCopyAndItsDoneRecord`.
4. Nothing said when the copy was kept whole: `ADoneRecordIsFinished(9)` (and 10).

## For the clerk

`win-proof.sh vma 873-4c c4171b4fd RestoreSettleTests,RestoreWholeCourseContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests,CourseBackupTests,ModelTests,KeptCopiesTests --red 13bf53a7c --red-classes RestoreSettleTests --mustfail guest/873-4c-mustfail.json`

## Parked questions

- A finish that is not tidied but kept part of what the archive does not hold says `keptWhatTheArchiveMayNotHold` for the part kept, and the next reading may keep the rest into a second folder and say it again (as the Mac does); is two sentences right there? A teacher reaches it only when a file in the old copy cannot be moved (open in another program) during the reading after a crash.

## Self-check

1. One invariant; no Undo set-aside (873-8), no written-into-items (4d), no claim (873-5), no showing (873-9), no trail line (873-7).
2. One finish: 3b1's `FinishAfterTheCommit`, called by the restore and the settle alike; no second keep.
3. Every case and sentence read from the contract by row or key; the ledger true (two keys out, three reasons rewritten).
4. Nothing removed when the finish was not tidied: `AFinishThatCannotKeepLeavesTheCopyAndItsDoneRecord` proves it.
5. The tests-first commit 13bf53a7c compiled in VM B (app, tests, UI tests); red: `RestoreSettleTests` 6 of 22.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
7. No run left going; only VM B's lock, mine, taken and released; VM B parked.
