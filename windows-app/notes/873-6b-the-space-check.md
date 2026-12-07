# 873-6b: a whole-course restore with no room for its archive and its unpack is refused before the archive (#873, the mac's #909), 2026-12-07

Branch `issue/873-6b-the-space-check`, stacked on `issue/873-6a-the-refusals-three-times` at 116cc7482. Tests first: 830461212. Code: 861972eb0.

## For PROGRESS

- `CourseRestorer.Shortfall(courseBytes?, unpackedBytes, free)`, pure (the mac's `shortfall`): null when there is room, exactly enough is room.
- `CourseArchiver.SizeOfWhatAnArchiveHolds(courseFolder)` (`courseBytes`): regular files only, read through `UndoLinks.Look` (a link is never followed), `ExcludedFromArchives` (keptInPlace's names and `.merged_output`) skipped at any depth, for files and folders, as `AddFolder` skips them.
- `RestoreSwap.ArchiveListing.UncompressedBytes` (`unpackedBytes`): the total of 3b2's listing, the one central-directory reader.
- `CourseRestorer.SpaceShortfall` and `FreeSpace` (`DriveInfo.AvailableFreeSpace` of the root of `courses\`; `FreeSpaceForTests`, an `AsyncLocal` seam, null in the app). An unreadable zip or free space gives no shortfall: the unpack's own full-disk error is the fallback (`spaceWhy`), as on the Mac.
- `RestoreWholeCourse`: asked after the first refusal and before the archive (sequence 3); an arrival (no current course, or its folder missing) counts no course. Refused: `RestoreException(RestoreWholeCourseWording.NotEnoughSpace(code, shortfall))`, said by the door's existing catch in the alert a restore's failure is said in (`BackupProblemTitle.Restoring`); no new surface.
- `RestoreWholeCourseWording.NotEnoughSpace`: `{SIZE}` is `ReferenceImport.Size` (decimal units as Explorer's copy dialog writes them), the one Windows size writer, in place of the contract's "as the Finder writes a size". The sentence names the room needed only: no backup size, no internal folder, no mechanism (Russell, 2026-12-07).
- Ledger: `notEnoughSpace` out; `Reason873Refusals` removed (nothing else used it).
- Rides with this piece: `RestoreSettleTests.TwoSettlersRacingForOneRecordOnlyOneTakesTheClaim`: two settlers, each its own process id, held together at the claim by a barrier (no timed wait), both having read the record; exactly one claim is taken, no failure, one settled, the course as it was. 873-5 must-fail row 2 (claim by `File.Copy` to `restore.settling.<pid>.json`) lets both copies succeed under their own names, so `claims` is 2: red by reading. Row 2's `test` now names this test.

## For documentation 12

A whole-course restore asks, before it archives the course, whether the disk holding `courses\` has room for the archive (the bytes an archive would hold) plus the unpacked backup (the zip's uncompressed total); if not it is refused with `notEnoughSpace`, saying how much more room is needed, and nothing is archived or written.

## Red lines (tests first, 830461212, VM B)

App build succeeded; `RestoreWholeCourseContractTests` 8 failed of 98: `EverySpaceCase` rows 1 to 4, `NotEnoughSpaceIsTheContracts`, `WhatAnArchiveWouldHoldCountsOnlyItsOwnFiles`, `TheUnpackedTotalIsTheSumOfTheEntriesLengths`, `EveryOtherWordingKeyIsHeldByName` (the ledger still held `notEnoughSpace`). The refused-restore facts in `RestoreRefusalContractTests` were not run red (that class was not in the red run); stubs threw `NotImplementedException`.

## Runs (VM B, on 861972eb0)

App x64 build succeeded. `RestoreWholeCourseContractTests` 98/98, `RestoreRefusalContractTests` 18/18, `CourseBackupTests` 15/15, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `DialogTitleScanTests` 7/7, `QuestionDialogScanTests` 16/16. `RestoreSettleTests`: first run 33/35 (`TwoSettlersRacingForOneRecordOnlyOneTakesTheClaim` and the existing `TwoPassesTogetherOnlyOneActs` failed, 44 ms and 26 ms; the suite tool printed no message), second run 35/35. FOR THE CLERK: run `RestoreSettleTests` several times; both race tests failing together on a first run is unexplained.

## Contract cases now run

`spaceCases` 1 to 4 by name (`EverySpaceCase`, none ran before); `wording.notEnoughSpace` (`NotEnoughSpaceIsTheContracts`, and filled in the refused fact).

## Must-fail lines

`vm-tools/guest/873-6b-mustfail.json`, four rows, each `old` ASCII and once at 861972eb0 (checked by script). Not run by the writer.
1. Course bytes left out: `EverySpaceCase` row 2.
2. Exactly enough read as short: `EverySpaceCase` row 4 (also `ARestoreWithExactlyTheRoomGoesAhead`).
3. An arrival counted as archiving (`courseBytes ?? unpackedBytes`): `EverySpaceCase` row 3, through `Shortfall` with a null course.
4. The check asked after the archive: `RestoreRefusalContractTests.ARestoreWithNoRoomIsRefusedWithNotEnoughSpaceAndNothingIsArchivedOrStaged` (an archive is written).

## What AvailableFreeSpace returned

Not measured on the VM's disk (budget); the refused fact uses the seam. `DriveInfo` takes the root of the path, so a `courses\` behind a mount point folder or a junction is measured on the root's volume, not the target's. Parked below.

## For the clerk

`win-proof.sh vmb 873-6b 861972eb0 RestoreWholeCourseContractTests,RestoreRefusalContractTests,RestoreSettleTests,CourseBackupTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests,DialogTitleScanTests,QuestionDialogScanTests --red 830461212 --red-classes RestoreWholeCourseContractTests,RestoreRefusalContractTests --mustfail guest/873-6b-mustfail.json` (and 873-5's row 2 against `TwoSettlersRacingForOneRecordOnlyOneTakesTheClaim`).

## Parked questions

- A working folder whose `courses\` sits on another disk mounted into a folder (or reached through a junction) is measured on the drive letter's volume: should the check read the target volume (`GetDiskFreeSpaceEx` on the path) instead? Reached by a teacher whose working folder is on a mounted second disk.
- The Mac counts a course folder that exists; Windows counts it only when a current course was passed and its folder exists. A course folder present but not loaded (no `current`) counts as an arrival. Reached by restoring over a folder whose settings cannot be read.

## Self-check

1. One invariant: the space check; no trail line, no `ranOutOfSpace`, no UI change.
2. One function each: `Shortfall` (pure), `SizeOfWhatAnArchiveHolds`, `ArchiveListing.UncompressedBytes`; one size writer, `ReferenceImport.Size`.
3. Every case and the sentence read from the contract by name or key; the ledger is true (`NamedGapLedgerTests`, `EveryOtherWordingKeyIsHeldByName`).
4. Nothing archived or staged when refused: `ARestoreWithNoRoomIsRefusedWithNotEnoughSpaceAndNothingIsArchivedOrStaged`.
5. The tests-first commit 830461212 compiled in VM B before it was pushed; its red tests are named above.
6. Every must-fail `old` is ASCII and once at the head (script).
7. No run left going; only VM B's lock, mine, taken and released; VM B parked.
