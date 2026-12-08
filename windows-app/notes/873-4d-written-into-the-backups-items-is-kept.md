# 873-4d: what a teacher wrote into the backup's folders while they were in the course is kept, never removed with the staging folder (#873, the mac's #909), 2026-12-07

Branch `issue/873-4d-written-into-the-backups-items`, stacked on `origin/issue/873-4c-a-done-record-is-finished` at 813408cbd. Tests first: 3ebfc4dd4. Code: 6178416b6; fixes 55e77920d (one zip rounding constant: `ZipTimeRoundingSeconds` was already there) and 84cfbe0db (the writer scan's entry, 16 to 18).

## For PROGRESS

- Built: `RestoreSwap.WrittenAfterMoment(swappingUtc, zipPath)` (the mac's 1693): the swapping moment, or the zip's last write time plus `ZipTimeRoundingSeconds` when later, `MomentTextRoundedDown`; written by `Restore` in the `swapping` record. `WrittenAfterMoment(record)` reads it (absent: nothing judged written).
- `RestoreSwap.WasWrittenAfter(moment, file, atTheTop)` (the mac's 1725): creation or last write later; deeper than the top also NTFS's change time (`ChangeTimeUtc`, `GetFileInformationByHandleEx` `FileBasicInfo`, opened with `FILE_FLAG_OPEN_REPARSE_POINT`).
- `RestoreSwap.KeepWhatWasWrittenIntoTheBackupsItems` (the mac's 1619): for each move in, the item back in staging; a link never followed or taken (`UndoLinks.Look`; the walk skips reparse points, hidden files included); picked files moved to the newcomers' folder at their path inside the course (`UnusedPath` on a clash); returns whether every picked file moved.
- Called after the live way back (both branches), by the settle's `PutBack` and by this computer's `keep`. All back and a written file still in staging: no `KeepNewcomers`, the staging stays with its `swapping` record (live and settle alike). `KeepTheSetAside` gains `mayRemoveWhatIsLeft` (the mac's 1948).
- Ledger: `Reason873Settle` names only 873-5's part. `RestoreRecord.WrittenAfter`'s comment says it is written.

## What was measured (VM B, Windows 11 ARM, C: NTFS, `%TEMP%`, 2026-12-07)

A file zipped by .NET (`ZipFile.CreateFromDirectory`) and unpacked by `ExtractToFile`, as `UnpackBesideTheCourses` does: zip file 17:17:39.559, its entries 17:17:36.000 (.NET stores the even second rounded DOWN); unpack 17:17:42.654 to .686. Unpacked file: created 17:17:42.678 (the unpack's), written 17:17:36.000 (the entry's), changed 17:17:42.682 (the unpack's). Moved at the top at 17:17:45.7 (a rename, as the swap does): created and written unchanged, changed 17:17:45.733 (the move's: why the top is never judged by its change time). A file inside a folder moved at the top: all three unchanged. Edited in place: written and changed the edit's. Added: all three the add's. Renamed inside a folder: changed the rename's, created and written unchanged. So on NTFS an untouched file of the backup has no time later than `writtenAfter` (the unpack is before the swapping record) and an edit, an add and a rename each are later: the contract's three times hold, as on APFS (creation and content the zip's, inode the unpack's) and exFAT (creation the unpack's, content and inode the zip's). A mac zip's rounding UP is what the two seconds cover; row 13's fixture makes its entries that way.

## For documentation 12

After any way back, Windows moves every file written into the backup's items after the record's `writtenAfter` (creation or last write; deeper, NTFS's change time) to the newcomers' folder before the staging folder goes, and leaves the staging with its record when any such move fails.

## Red lines (tests first)

3ebfc4dd4, VM B: app built (0 errors), tests built. `RestoreSettleTests` 3 of 25 failed (`WhatWasWrittenIntoTheBackupsItemsIsKept` 11 and 13, `AWrittenFileThatCannotBeMovedOutKeepsTheStagingFolder`: the stub `WrittenAfterMoment` throws); `RestoreRecordTests` 2 of 13 failed (`TheSwappingRecordCarriesWrittenAfterNeverBeforeTheZipsTimePlusTwoSeconds`, `APageWrittenIntoTheBackupsFolderBeforeAMoveFailsIsKeptWithTheNewcomers`).

## Runs (VM B, once each)

App build x64 at 55e77920d: Build succeeded. At 55e77920d: `RestoreSettleTests` 25 of 25, `RestoreRecordTests` 13 of 13, `RestoreWholeCourseContractTests` 89 of 89, `NamedGapLedgerTests` 8 of 8, `UndoOpKindsContractTests` 78 of 78, `UndoWriterScanTests` 4 of 5 (the scan's count; fixed at 84cfbe0db: 5 of 5). 218 of 218.

## Contract cases now run

`settleCases` 11 and 13 (`RestoreSettleTests.WhatWasWrittenIntoTheBackupsItemsIsKept`, read by row).

## Must-fail lines

`vm-tools/guest/873-4d-mustfail.json`, five rows, each `old` ASCII and once at 84cfbe0db (checked by script). Not run by the writer.

1. The settle's putBack keep skipped: `WhatWasWrittenIntoTheBackupsItemsIsKept(11)` (no newcomers kept).
2. The zip's time not added: `RestoreRecordTests.TheSwappingRecordCarriesWrittenAfterNeverBeforeTheZipsTimePlusTwoSeconds` (row 13 should go red too: its entries are two seconds past the swapping moment; the row's filter names the record fact only, as a `|` filter cannot be passed).
3. The change time asked at the top too: `WhatWasWrittenIntoTheBackupsItemsIsKept(11)` (row 11's zip is an hour old, so `writtenAfter` is the swapping moment and the swap's top moves come after it: the top files would be kept too). Row 13 stays green: its `writtenAfter` is after the moves.
4. The staging removed while a written file is in it: `AWrittenFileThatCannotBeMovedOutKeepsTheStagingFolder`.
5. The live way back not keeping: `RestoreRecordTests.APageWrittenIntoTheBackupsFolderBeforeAMoveFailsIsKeptWithTheNewcomers`.

## For the clerk

`win-proof.sh vmb 873-4d 84cfbe0db RestoreSettleTests,RestoreRecordTests,RestoreWholeCourseContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests --red 3ebfc4dd4 --red-classes RestoreSettleTests,RestoreRecordTests --mustfail guest/873-4d-mustfail.json`

## Parked questions

- A folder inside a backup's item that cannot be listed at the next reading (its permissions changed by the teacher) is passed over by the walk, so a file written there is removed with the staging; should the staging stay instead? A teacher reaches it only by changing a folder's permissions in the course during the hours it was the backup's, then a crash.

## Self-check

1. One invariant; no claim or other computer's record (873-5), kill row (4e), refusal (873-6a) or trail line (873-7) touched.
2. One function computes `writtenAfter` (`WrittenAfterMoment`); one judges (`WasWrittenAfter`); one keeps (`KeepWhatWasWrittenIntoTheBackupsItems`), called by the live way back and the settle alike.
3. Rows 11 and 13 read from the contract by row; the ledger true (`Reason873Settle` names only 873-5).
4. Nothing removed while a written file is in staging: `AWrittenFileThatCannotBeMovedOutKeepsTheStagingFolder` proves it.
5. The tests-first commit 3ebfc4dd4 compiled in VM B (app and tests); red: the five tests above.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
7. No run left going; only VM B's lock, mine, taken and released; VM B parked.
