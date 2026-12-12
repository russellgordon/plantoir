# #912 W7a (Windows): the sweep deletes only what the rule decides

## Base

`origin/issue/912-w6-a-small-backups-pictures-are-found-before-the-course-changes` at 9290d15f0 (W6's notes commit). Branch `issue/912-w7a-the-sweep-deletes-only-what-the-rule-decides`. Tests first 6efe569a3 (with stubs that throw `NotImplementedException`, so all eight new tests are red on it); product 10e5e743a; writer-scan rename ec97dc056 (the sweep's own removers had names the scan reads as `DeleteFile(` calls).

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaStore.swift` 186 to 198 (`SweepResult`), 226 to 229 (`SweepGatherProblem`), 1014 to 1131 (`sweep`, `kept`, `leftover`), 1132 to 1321 (`gatherSweepInputs`), 1323 to 1379 (`SweepRecord`, `readSweepRecord`, `encodeSweepRecord`), into `windows-app/Plantoir.Core/SharedMedia/SharedMediaStore.Sweep.cs`.
- Tests from `mac-app/Tests/QuartzTeachersTests/SharedMediaStoreTests.swift` 158 to 207 (the sweep half), 410 to 454 (the case half only, no link), 458 to 488, 558 to 599, 607 to 648, into `windows-app/Plantoir.Tests/SharedMediaSweepTests.cs` (tests 1 to 5), with Windows' own tests 6 to 8. Test 1 is in the new class rather than in W5's `AStopAtEveryPointLeavesNoPublishedZipWithoutItsFiles`, as the brief's test list names it.

## The process check

`UndoSwap.ProcessIsRunning(int pid)` (`Plantoir.Core/Undo/UndoSwap.cs`), made `internal` from `private`, body unchanged; `SharedMediaStore`'s default `processIsRunning` is now that function (it was `pid => false`, unused before the sweep). `RestoreSettle.ProcessIsRunning` is left as it is (not touched by this row). Asked only for a pending list whose host is this computer, as the mac.

## Where Windows differs

- No bytes freed: `SweepResult` has no `BytesFreed`; nothing on Windows shows a size (785b-7W) and nothing reads it.
- No trail line here: `Kept` returns the result only; `shared backup Media swept` and "once per folder per reason per run" are W14's.
- The case-insensitive path: the courses folder through another letter case is the same lock file on NTFS, so a sweep through it is `TheStoreIsBusy` while a restore holds the store (test 2), with no link half.
- A leftover that is a folder (a mac's writer can leave one) is removed with `Directory.Delete(recursive)`, as the mac's `removeItem`; Windows' own writers leave only files.
- Folders are listed in ordinal order everywhere (the mac sorts only `lists/` and `pending/`); the decision is the same, since W1 sorts its outputs.

## Runs

- Tests first 6efe569a3, VM B, after `refetch-runtime.ps1` (`[OK] Native runtime ready`): `Plantoir.Tests` build exit 0. Not run (the clerk proves red).
- The classes once, VM B, first on 10e5e743a: 146 of 147, `UndoWriterScanTests.EveryWriterIsTheDoorOrNamedWithAReason` red (the file counted 7 writing calls: the private `DeleteFile(` helper name matched the scan's `DeleteFileW?(`). Renamed the helpers (ec97dc056, no behaviour change), then on ec97dc056, the pushed product head: `SharedMediaSweepTests`, `SharedMediaSweepRuleContractTests`, `SharedMediaWriterTests`, `SharedMediaRestoreTests`, `SharedMediaRestoreContractTests`, `SharedMediaLockTests`, `SharedMediaListContractTests`, `SharedMediaWordingContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`, `NamedGapLedgerTests`, `ContractTests`: **147 of 147**, 0 skipped. No class holds `UndoSwap`'s process tests (`ProcessIsRunning` appears nowhere under `Plantoir.Tests`).
- `UndoWriterScanTests` list: `SharedMediaStore.Sweep.cs` = 3 (`File.SetAttributes`, `File.Delete`, `Directory.Delete`), named `notAStep` with its reason.

## Must-fail rows

`vm-tools/guest/912-w7a-mustfail.json`, ASCII, each `old` found exactly once in `SharedMediaStore.Sweep.cs` (counted: 1, 1, 1, 1, 1, 1). Not run by the writer.

- R1 the sweep goes ahead when `ExclusiveIfFree` is refused: `TheSweepNeverRunsWhileABackupOrARestoreHoldsTheStore`.
- R2 an unreadable Undo list skipped, not reported: `ABackupInTheCloudOrDamagedStopsTheSweep`.
- R3 placeholder names not counted as backups: `ABackupInTheCloudOrDamagedStopsTheSweep` (the list copy is then a list without its zip, removed after a day, and the pictures go).
- R4: the brief's literal row (another computer's pending lists read with `WriterIsRunningHere` true) changes no decision, because W1's `HoldIsHonoured` itself requires `Host == ThisComputer` before it reads `WriterIsRunningHere`. The row breaks the gather's host comparison instead (`==` to `!=`): `APendingListWhoseWriterStillRunsHereKeepsItsFiles` (test 8).
- R5 leftovers never gathered: `WhatACrashMidZipLeavesIsRemovedAfterADay`.
- R6 the record never written: `ARecordReadsInTheFormatsForm` (the literal record stays, two entries, not one) and `EveryPublishedBackupStaysWholeThroughFourDaysOfSweeps` (no file ever waits its day, so files are left).

## For documentation 12

- Windows' sweep is `SharedMediaStore.Sweep()` (`SharedMediaStore.Sweep.cs`), the mac's `sweep` line for line: exclusive lock only if free, every folder and list it must read or it deletes nothing, W1's `Decide`, then store files, its own `sweep-<computer>.json`, lists, leftovers.
- It reports no bytes freed and writes no trail line; W14's doors start it and write the trail from `SweepResult`.
- A pending list's writer is asked about through `UndoSwap.ProcessIsRunning`, only when the list's host is this computer.

## Set aside

- A store folder that is a FILE, not a folder: a teacher (or a sync conflict) puts a file named `.shared-media` in `_backups`; the sweep tries the lock, fails, and says busy forever, deleting nothing (safe; nothing is ever swept there).
- A folder in `_backups` whose listing fails mid-way for one backup folder (permissions changed by an IT policy): the sweep stops with `TheStoreCouldNotBeRead` every time, so the store only grows.
- A leftover whose last-write time is in the far future (a clock that was wrong when the crash happened): never older than a day, so it is never removed; it costs disk space only.
- Two computers set up from one copy of Windows (Russell's question 2): built the same way, nothing for it.

## Parked

- None.

## Self-check

1. Tests-first commit 6efe569a3 built in VM B after `refetch-runtime.ps1`, before the push: yes.
2. `git grep -n "Thread.Sleep\|Task.Delay\|SpinWait" -- windows-app/Plantoir.Core/SharedMedia`: empty.
3. `git grep -n "File.Delete\|Directory.Delete" -- windows-app/Plantoir.Core/SharedMedia`: `SharedMediaStore.Sweep.cs` 566 and 584 (the sweep); `SharedMediaFiles.cs` 159 (`Remove`, the writers' own temporary files); `SharedMediaRestore.cs` 257 (the restore's own marker in staging, W6); and `FilesDeleted` in the sweep's result (a name, not a call).
4. `git diff --stat 9290d15f0 -- contracts mac-app`: empty.
5. Must-fail rows ASCII, each `old` once: yes.
6. No string a teacher reads; no trail line; no interim sentence; edge cases only in "Set aside": yes.
