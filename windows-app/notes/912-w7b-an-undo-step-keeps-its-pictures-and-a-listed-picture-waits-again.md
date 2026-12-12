# #912 W7b (Windows): an Undo step keeps its pictures, and a picture listed again waits again

## Base

`origin/issue/912-w7a-the-sweep-deletes-only-what-the-rule-decides` at 02d48833f (W7a's notes commit). Branch `issue/912-w7b-an-undo-step-keeps-its-pictures-and-a-listed-picture-waits-again`. Tests first f1df651f3 (stubs that throw `NotImplementedException`; test 5 needs no stub and is red because nothing forgets the record); product 85bb29cde.

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaStore.swift` 954 to 1012 (`keepForUndo`, `releaseForUndo`, `isUsableStepID`) and 1381 to 1421 (`forgetWhenFoundUnneeded`) into `windows-app/Plantoir.Core/SharedMedia/SharedMediaStore.Undo.cs`; 509 to 521 (the call in step 3) into `SharedMediaStore.cs` (the marker comment W5 left is gone); 1919 to 1930 (`exclusiveWaiting(onFolder:)`) as `SharedMediaLock.RecordTurn`.
- Tests: `SharedMediaStoreTests.swift` 317 to 371, 373 to 403, 721 to 750 and `SharedMediaSweepDoorTests.swift` 189 to 213 (store half) into `windows-app/Plantoir.Tests/SharedMediaUndoSeamTests.cs` (tests 1 to 5); `SharedMediaLockTests.TheRecordTurnNeverMeetsTheStoresLock` (test 6).
- `ForgetWhenFoundUnneeded` sits in the Undo partial, not in `SharedMediaStore.Sweep.cs`, only to keep these lines apart from W7a's while W7a is reviewed. It reads with W7a's `SweepRecord.Read` and writes with W7a's `SweepRecord.Encode` (handed a `Decision` holding the record's own values less the forgotten entries). It has no JSON reader of its own.

## The record turn

`SharedMediaLock.RecordTurn(lockPath)`: `LockFileEx` with `LOCKFILE_EXCLUSIVE_LOCK` only (waiting, no `LOCKFILE_FAIL_IMMEDIATELY`) on **byte 1** of `.shared-media\.lock`. The byte is set in the OVERLAPPED's `Offset`, and `Dispose` unlocks the same byte. The system queues a second turn and wakes it when the lock is granted: no timer, no retry. Byte 0 stays the store's shared/exclusive lock and is never touched, so a turn neither waits for a backup's shared hold or a sweep's exclusive one nor holds them up (test 6). Not on a folder: W4 measured `LockFileEx` on a folder handle refused with error 87. It never makes a folder (the store's folder exists by step 3), and where the file cannot be opened it goes ahead without a turn, as `Shared` does. Whether it shuts out another computer is not known and not relied on.

## Where Windows differs

- The record turn is byte 1 of the lock file, where the mac uses `flock` on the store's folder (above).
- A record that cannot be read is an empty record in W7a's `Read`, so nothing is forgotten and nothing is written: the same outcome as the mac's `guard ... return`.
- The rewritten record drops keys W7a's `Encode` does not write (the mac rewrites the object it read and keeps any extra keys); format 1 has no other keys.
- `KeepForUndo` catches `IOException`, `UnauthorizedAccessException`, `NotSupportedException` and `SharedMediaProblem` (from `WriteWhole`), where the mac catches everything.

## Runs

- Tests first f1df651f3, VM B, after `refetch-runtime.ps1` (`[OK] Runtime already in place`): `Plantoir.Tests` build exit 0, 0 errors. Not run (the clerk proves red).
- Product 85bb29cde, VM B, once: `SharedMediaUndoSeamTests`, `SharedMediaLockTests`, `SharedMediaSweepTests`, `SharedMediaWriterTests`, `SharedMediaWordingContractTests`, `SharedMediaListContractTests`, `UndoLockTests`, `UndoWriterScanTests`, `DialogTitleScanTests`, `NamedGapLedgerTests`, `ContractTests`: **105 of 105**, 0 skipped (test 4 ran: the VM's account is stopped by a deny of `CreateFiles | CreateDirectories`). VM B parked and its lock given back.
- `UndoWriterScanTests` list: `SharedMediaStore.Undo.cs` = 1 (`File.Delete` in `ReleaseForUndo`), named `notAStep` with its reason. The Undo list itself is written through `SharedMediaStore.cs`'s `WriteWhole`, which is already listed.

## Must-fail rows

`vm-tools/guest/912-w7b-mustfail.json`, ASCII, each `old` found exactly once in its file (counted: 1, 1, 1, 1). Not run by the writer.

- R1 `KeepForUndo` writes nothing: `AFileAnUndoStepNamesSurvivesASweepAndOneOfTheSameAgeDoesNot`.
- R2 `IsUsableStepId` accepts a leading `.`: `AnUnusableStepIdSaysUndosSentence`.
- R3 the forget call in step 3 removed: `APictureListedAgainWaitsAgainAfterItsBackupIsDeleted`.
- R4 `RecordTurn` locks byte 0: `TheRecordTurnNeverMeetsTheStoresLock`. The first check waits out the 30-second guard behind the shared hold, then fails.

## For documentation 12

- Undo's seam on Windows is `SharedMediaStore.KeepForUndo` / `ReleaseForUndo` / `IsUsableStepId` (`SharedMediaStore.Undo.cs`), the mac's #899 seam line for line; every failure is `CouldNotKeepForUndo`, with the step id or the system's words in `ProgramWords` only.
- Nothing calls them yet: the caller is the mac's U5 (`WorkspaceModel.swift`, about line 3500), and Windows copies it when the mac builds it.
- A small backup being written forgets its checksums from this computer's sweep record (`ForgetWhenFoundUnneeded`, step 3). The app and the MCP server take turns at the record on byte 1 of `.shared-media\.lock` (`SharedMediaLock.RecordTurn`), because a folder cannot be locked on Windows.

## Set aside

- A step id with letters outside ASCII: Undo makes ids as `<computer id>-<seq>`, and a computer id with an accented letter would be refused, so that step could not keep its pictures (Undo's sentence is shown). Only if a computer id ever carries such a letter.
- A record turn between two computers sharing a synced folder: both backups rewrite their own `sweep-<computer>.json`, never each other's, so the turn is not needed there.
- A sweep record with an extra key a later format adds: rewriting it from a backup drops the key. Only a future format could cause this.

## Parked

- None.

## Self-check

1. Tests-first commit f1df651f3 built in VM B after `refetch-runtime.ps1`, before the push: yes.
2. `git grep -n "Thread.Sleep\|Task.Delay\|SpinWait" -- windows-app/Plantoir.Core/SharedMedia`: empty.
3. No marker comment left in step 3: yes (`git grep "W7b puts"` empty).
4. `git diff --stat 02d48833f -- contracts mac-app`: empty.
5. Must-fail rows ASCII, each `old` once: yes.
6. No string a teacher reads added; no interim sentence; edge cases only in "Set aside": yes.
