# #873 integration tree (2026-12-07)

Branch `day07/integration-873`, made from `origin/issue/873-9d3f-the-menu-comes-back-when-the-copy-ends` (0e9722787, the top of the stack, based on 45c54a98e) with `origin/dev` (953673769) merged in with `--no-ff`. Nothing under `mac-app/` changed beyond what the merge brought.

## What conflicted and how it was settled

Two files, both under `contracts/`; every other file (PROGRESS.md, documentation, `NamedGapLedger.cs`, the Undo tests) merged on its own.

- `contracts/README.md`, the census rows for #909 and #785. The stack rewrote the #909 row's last words to "**On Windows since #873**"; `dev` (785b) rewrote the #785 row (`shownNameCases`, `sweepRunsWhen`, `sweepCases` 38, `wording` 17 keys, the fourth trail event). Kept the stack's #909 row and `dev`'s #785 row.
- `contracts/course-management.json` → `backups.restoreWholeCourse.reasonCases` and `reasonWhy`. The stack (873-7a) gave rows 1 to 3 `windows` forms and added a Windows sentence to `reasonWhy`; `dev` (785b-6b) added a fourth row ("the unpacker's own words, which name the backup's file, are not shown", error key `unpacker`, reason "it is damaged or incomplete") and a sentence about it to `reasonWhy`. Kept all four rows (row 3 with its `windows` form, row 4 as `dev` wrote it, no Windows form) and joined the two `reasonWhy` texts: the stack's whole text, then `dev`'s unpacker and disk-full sentences.

## Held by name (Windows cannot run these until #912, small backups)

All under `Reason912SmallBackupRestore` in `windows-app/Plantoir.Tests/NamedGapLedger.cs`; no made-up Windows answer.

- `restoreWholeCourse.faultCases` 15: `dev` renamed it ("a small backup none of whose pictures can be found is refused before anything moves", fault key `smallBackupNoPicturesFound`, was `smallBackupMarker`). The existing #912 hold now names the new name, or `EveryHeldFaultCaseIsStillInTheContract` would fail.
- `restoreWholeCourse.reasonCases` row 4, "the unpacker's own words, which name the backup's file, are not shown": a new ledger area `RestoreWholeCourseReasonCases`; `RestoreWholeCourseContractTests.EveryReasonCase` runs a held row through `HeldCaseStillStopsAtItsGap` (it must still stop at "an error Windows does not meet"), and the new fact `EveryHeldReasonCaseIsStillInTheContract` keeps the hold honest.
- `restoreWholeCourse.wording.picturesNotPutBack` and `onePictureNotPutBack` (785b-6b's sentences for pictures not put back).

Nothing else `dev` added reaches a Windows reader: `backups.sharedMedia` (`shownNameCases`, `sweepRunsWhen`, the new `sweepCases`, its 17 `wording` keys) has no reader on Windows (unrun, as before), and the trail event "backup could not be saved" was already held under #912 by `dev` itself.

## Runs

Once, VM A, at f06ce9219 (the merge plus the holds), after `refetch-runtime.ps1`: one build, then each class on its own (`vm-tools/guest/873-int-classes.ps1`, `--filter FullyQualifiedName~Plantoir.Tests.<Class>.`). Everything green, 615 of 615; nothing the merge broke beyond the holds above, and no product fault found.

| Class | Passed |
|---|---|
| RestoreWholeCourseContractTests | 128 of 128 |
| RestoreSettleTests | 52 of 52 |
| RestoreRefusalContractTests | 18 of 18 |
| RestoreRecordTests | 13 of 13 |
| RestoreTrailTests | 11 of 11 |
| RestoreKillTests | 33 of 33 (in the VM; the PC kill rows are the clerk's) |
| WorkLeaseContractTests | 10 of 10 |
| ContractTests | 30 of 30 |
| NamedGapLedgerTests | 8 of 8 |
| UndoWriterScanTests | 5 of 5 |
| UndoOpKindsContractTests | 78 of 78 |
| UndoStackContractTests | 125 of 125 |
| DialogTitleScanTests | 7 of 7 |
| QuestionDialogScanTests | 16 of 16 |
| CourseBackupTests | 15 of 15 |
| KeptCopiesTests | 8 of 8 |
| "ModelTests": no class has that name; it is the file `ModelTests.cs`, whose other eleven classes were run (PreviewLease, ArchivedItem, SectionAdder, ArchiveRoundTrip, WindowMemoryCodec, CourseActivity, BuildFreshness, FolderContainer, CourseRenamer, UnitDayAndSectionIndex, ProblemReportEnvironment) | 58 of 58 |

Not run here: the PC whole suite, the Mac gate (the merge changes `contracts/`; no Mac build was made on this tree), the UI classes.

Sweep fixes (2026-12-07, after window D's sweep, head d1aa4d254):
- Findings 2 to 5: the words of `windows-app/PROGRESS.md` (2433 and a new #873 line), `documentation/12-windows-app.md` (the kept-files line), `contracts/README.md` (`reasonCases` 4; `summaryCases` the mac's alone) and `documentation/09-mac-app.md` now say what is built; 873-9c and rulings 1, 2, 3, 5 are said as owed on both platforms. Finding 1's ledger line (`NamedGapLedger.cs` 487) waits for the mac's new sentences, not a question; 9c not built, `UnfinishedRestoresSaid` not wired.
- Finding 8: `CourseRestorer`'s test seams (`FreeSpaceForTests`, `WhileRestoringTheWholeCourse`, `WhileArchiving`, `HoldTheArchiveForTestsUntil`, `JustAfterTheArchive`) and their four call sites are behind `#if DEBUG`; `HoldTheArchiveForTestsUntil` stays `public` because its caller is the app's own Debug block (the app is not an InternalsVisibleTo friend); no script builds the tests in Release. `RestoreSettle.Seams` left as it was (passed in, internal).
- VM A, d1aa4d254: WholeCourseRestoreInTheBackgroundTests 11/11, NamedGapLedgerTests 8/8, ContractTests (filter `~ContractTests`) 1654/1655 (the one is #1034's `EveryQuestionTheMacDeployLauncherAsksIsGuardedAtTheTopLevel`), RestoreWholeCourseContractTests 128/128, DialogTitleScanTests 7/7, UI WholeCourseRestoreUiTests 6/6.
- Left for Russell: findings 6 (link-skipping walks) and 7 (sentences in code, `notEnoughSpace` size), and the `{REASON}` edge case of an entry landing outside its folder.

## day08 R merge

`day08/integration-873-R` = `origin/day07/integration-873` (9715977fc) with `origin/issue/873-R10m-another-computer-check-again` (7f91791b1) merged, merge commit f542b29db, no conflicts. Built in VM A: app build exit 0, test build exit 0. Classes `RestoreWholeCourseContractTests`, `RestoreSettleTests`, `NamedGapLedgerTests`: 183 passed of 188, 5 red (all in the expected list):

1. `RestoreSettleTests.EverySettleCaseThisPieceOwns(row: 7)`, RestoreSettleTests.cs:150. Expected "ICS3U is as it was before the restore. So...", actual "A restore that did not finish had set som..." (setAsideFilesKept, R2w).
2. `RestoreSettleTests.TheSentencesAreTheContracts(key: "setAsideFilesKept")`, RestoreSettleTests.cs:1079. Same texts (R2w).
3. `RestoreSettleTests.TheSentencesAreTheContracts(key: "unfinishedOnAnotherComputer")`, RestoreSettleTests.cs:1079. Expected "ICS3U is being restored on another comput...", actual "A restore of ICS3U was started on another..." (R10w).
4. `RestoreSettleTests.AnotherComputersUnfinishedRestoreIsSaidOnceAndNothingMoves`, RestoreSettleTests.cs:782. Same reworded sentence (R10w).
5. `RestoreWholeCourseContractTests.EveryOtherWordingKeyIsHeldByName`, RestoreWholeCourseContractTests.cs:492 (new keys not yet held, R1w/R2w/R3w/R5w).

Not red, though the order listed it as expected: every `NamedGapLedgerTests` test passed. No red outside the expected list.
