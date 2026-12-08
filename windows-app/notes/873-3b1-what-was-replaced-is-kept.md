# 873-3b1: after every move, the set-aside copy is removed only when it exists somewhere else (#873, the mac's #909), 2026-12-07

Branch `issue/873-3b1-what-was-replaced-is-kept` from 3's head 36741b68e (9fc00d4e8 plus the test-only 1b commit; used as it was). Brief `vm-tools/briefs/2026-12-07-873-3b1-what-was-replaced-is-kept.md`.

## For PROGRESS

- `RestoreSwap.Restore` decides, under the hold, in the step that plans the moves: an arrival keeps nothing; no archive and a course folder that is there sets `record.KeepsWhatWasReplaced = true`, written in the `swapping` record (and so in `done`). The door decides nothing.
- `RestoreSwap.FinishAfterTheCommit(staging, record, courses, hooks)` (the mac's `finishAfterTheCommit`) is the one finish after the commit: clears the unit-word rename record, locks again if kept for reference, then, when `as-it-was\` exists and the record keeps what was replaced, moves the copy whole through `MoveToTheBackupsFolder` to `courses\_backups\<CODE>\<CODE> as it was before restoring again <stamp>`. A failed move returns `Finished(Tidied: false, …)` and removes nothing: the copy and the `done` record stay in staging. Then the copy removed (`RemoveUnlocking`: `ClearWhatStopsTheRemoval`, then `DeleteTree`), then the staging folder. A one-line comment marks where 3b2's branch goes. It reads only the record and the disk, so 873-4c's settle can call it.
- `RestoreSwap.Restored` (moves made, `LeftTidyingForLater`, `KeptWhatWasReplacedAt` as a path inside the working folder, `KeptWhatTheArchiveMayNotHoldAt` null until 3b2) is returned by `Restore`, `CourseRestorer.RestoreWholeCourseFrom` and `RestoreWholeCourse`; callers that ignored the result still do. Nothing new on screen (`keptWhatWasReplaced` stays held under `Reason873Shown` until 873-9).
- `RestoreSwap.KeptBeforeRestoringAgainName` (`keptFolders.names.keptWhatWasReplaced`). `RestoreRecord.KeepsWhatWasReplaced` is now written.
- Review 1's six LOWs, each below with its test.

## The replay now archives first (and why)

The replay called `RestoreWholeCourseFrom` with no archive over a folder that is there. With this piece that restore keeps the old copy whole in `courses\_backups\ICS3U\`, and row 1's `kept: false` would go red: row 1 is the door's restore, which archives first. So the replay, as the mac's (76 to 81), archives the course first when its folder is there (`Fixture.ArchiveTheCourse`, the mac's `archiveTheCourse` 732: every file dated 60 seconds before the archive's start, made and changed, then `CourseArchiver.ZipFolder` into `courses\_backups\ICS3U\ICS3U_2026-11-14_031500.zip`, so 3b2 can reuse it) and passes the archive. The archive is made before any lock is laid. This is the ground the built pieces changed. `RestoreSaid` (the in-use and read-only facts) takes an archive made by its caller before a file is held open. `EveryMoveStaysInsideTheCourses` stops at move 7 (no finish), so it is unchanged. `RestoreRecordTests` test the engine's record, not the door: they restore without an archive and now keep the copy, which none of them looks at; left as they are.

## Review 1's LOWs

- LOW 1 (item 5): the unpack's `catch` says `ArchiveUnreadable(ReasonWithoutStagingPaths(error))`. Test `AnUnpackThatFailsNamesNoStagingFolder` (a zip holding `ICS3U/index.md` twice).
- LOW 2 (item 6): `CourseRestorer.MoveEntry` moves a file with `UndoSwap.Rename(from, to, replace: false)` and throws `IOException` with `HResult` `0x80070000 | code`; the comment corrected. Tests `AFileMovedOntoANameAlreadyThereIsRefusedAndBothStay` (183), `AFileHeldOpenIsRefusedThroughMoveEntryAsASharingViolation` (32), `MoveEntryMovesAFileByARenameNeverByACopy` (source scan). The first two were green before the change too (`File.Move` gave the same codes); they hold the codes `WhatRefused` reads.
- LOW 3 (item 7): `WhatRefused` is computed inside the way back's `try`, before the relock in the `finally`. Test `WhatRefusedIsReadBeforeTheReferenceLockIsPutBack`.
- LOW 4 (item 8): `Reason873KeptFolders` rewritten: the archive's listing and the deeper left-out names are 3b2's; the copy is kept whole when no archive was made (since 3b1) and otherwise removed with nothing kept; no Windows test reads `keptFolders.notInTheArchiveCases` yet. Row 19 stays held under it.
- LOW 5 (item 9): must-fail row 8 (`using var hold` to `var hold`). Checked in my own run on a never-pushed commit a915badb9: `TheHoldIsLetGoHoweverTheRestoreEnds` failed, 1 of 1 (the hold stays owned by the test thread, so the fresh thread cannot take it).
- LOW 6 (item 10): `ReferenceLock.Unlock` and `DiscardBuiltSites` run in `JustBeforeTheSwap`, inside the swap's `try`; a throw there is `SwapStopped(0, null, error)` (`Failed` is now nullable; `WhatRefused` names nothing for it). New seam `Hooks.JustBeforeTheSwap` (null in the app). Test `AThrowJustBeforeTheSwapTakesTheWayBack`.

## For documentation 12

- The keep after the commit: once every move is made, one function (`FinishAfterTheCommit`) moves the set-aside copy whole to `courses\_backups\<CODE>\<CODE> as it was before restoring again <stamp>` when no archive was made of a course folder that is there (decided under the hold, written in the record); a keep that fails removes nothing and leaves the `done` record for the next reading.
- Every move a rename, never a copy: a folder with `Directory.Move`, a file with `MoveFileEx` without `MOVEFILE_COPY_ALLOWED`; a move that cannot be done in place is refused and the restore is left as it was.

## Red lines (tests first)

Tests-first commit **3aac0326d** (compiles; the API shape only: `Restored`, `Finished`, `Hooks.JustBeforeTheSwap` not yet called, the name), VM A, `RestoreWholeCourseContractTests`: 7 failed of 55: `ARestoreWithNoArchiveOverACourseKeepsWhatWasReplacedWhole`, `TheSwappingRecordSaysKeepsWhatWasReplacedOnlyWhenNoArchiveWasMade`, `WhenTheKeepFailsNothingOfTheCopyIsRemoved`, `AnUnpackThatFailsNamesNoStagingFolder`, `MoveEntryMovesAFileByARenameNeverByACopy`, `WhatRefusedIsReadBeforeTheReferenceLockIsPutBack`, `AThrowJustBeforeTheSwapTakesTheWayBack`. Green before as expected: row 1 with the archive, `AnArrivalKeepsNothing` (nothing wrote the key), the two MoveEntry code facts (above).

## Runs (VM A, once each, on 909cee495)

App build (x64 Debug): succeeded, 0 errors. `RestoreWholeCourseContractTests` 55/55, `RestoreRecordTests` 11/11, `CourseBackupTests` 15/15, `SectionSwapTests` 12/12, `SectionRestoreTests` 31/31, `ReferenceLockTests` 11/11, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5 (`CourseRestorer.cs` 22 to 21: the file's `File.Move` is gone; `RestoreSwap.cs` stays 14: the keep's move goes through `MoveToTheBackupsFolder`'s existing `MoveEntry`), `UndoOpKindsContractTests` 78/78: 226 of 226.

## Must-fail lines

`vm-tools/guest/873-3b1-mustfail.json`, eight rows as the brief lists them; every `old` ASCII and checked to occur once at the head. The test that goes red for each: 1 `ARestoreWithNoArchiveOverACourseKeepsWhatWasReplacedWhole` (no folder kept); 2 `WhenTheKeepFailsNothingOfTheCopyIsRemoved` (the copy removed, the result tidied); 3 `AnArrivalKeepsNothing` (the arrival's record carries the key); 4 `AnUnpackThatFailsNamesNoStagingFolder`; 5 `MoveEntryMovesAFileByARenameNeverByACopy`; 6 `WhatRefusedIsReadBeforeTheReferenceLockIsPutBack` (says locked); 7 `AThrowJustBeforeTheSwapTakesTheWayBack` (a raw `SwapStopped` escapes); 8 `RestoreRecordTests.TheHoldIsLetGoHoweverTheRestoreEnds` (seen red here). Rows 1 to 7: for the clerk's proof.

## Left for the next piece

Nothing of this brief. 3b2: the `else` of `FinishAfterTheCommit` (the comment marks it), `archiveBegan`, `leftOutOnPurpose`, row 19.

## Parked questions

None.

## Self-check

1. One invariant and the six LOWs; nothing out of scope touched (no listing, no settle, no `writtenAfter`, no Undo seam, no alert).
2. One function each: `FinishAfterTheCommit` finishes after the commit; `MoveToTheBackupsFolder` moves into the backups folder; `ReasonWithoutStagingPaths` makes a reason; `MoveEntry` moves an entry, never by copying; `RemoveUnlocking` removes a folder (and `RemoveStaging` now calls it).
3. The kept folder's name is read from `keptFolders.names` in the tests; the ledger's reason is true.
4. Nothing of the copy is removed when its keep fails: `WhenTheKeepFailsNothingOfTheCopyIsRemoved`.
5. The tests-first commit 3aac0326d compiles; its red tests named above.
6. Every must-fail `old` is ASCII and occurs exactly once at the head.
7. No run left going; VM A's lock was mine and is released; the VM is parked.
