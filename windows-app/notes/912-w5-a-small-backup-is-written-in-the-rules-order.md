# #912 W5 (Windows): a small backup is written in the write rule's order

## Base

`origin/issue/912-w4-the-walk-refuses-before-the-store-is-touched` at b2de5a606 (W4's fix round). Branch `issue/912-w5-a-small-backup-is-written-in-the-rules-order`. Tests first fea515ed1 (with stubs that throw `NotImplementedException`, so every new test is red on it); product de5a4f93c; test 1's list comparison ab24d7f92.

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaStore.swift` 116 to 185 (`WritePoint`, `Hooks`, `Written`; `ArchiveRules` not copied), 253 to 345 (properties, paths, initializer), 380 to 746 (`writeSmallBackup`, `writeSmallBackupSteps`, `pathOf`, `keep`, `zipPages`), 1425 to 1430 (`createStoreFolders`), 1575 to 1585 (`writeWhole`).
- Tests, `mac-app/Tests/QuartzTeachersTests/SharedMediaStoreTests.swift` 108 to 151, 158 to 207 (stop half), 209 to 264, 270 to 308 (mend half), 526 to 549, 700 to 714, 756 to 838 (the sentence halves), 896 to 1020 (writer half), 1089 to 1111 (write half), into `windows-app/Plantoir.Tests/SharedMediaWriterTests.cs` (13 tests).

## What was built

- `Plantoir.Core/SharedMedia/SharedMediaStore.cs`: `partial class SharedMediaStore` with the courses folder, clock, computer (`ThisComputer.Id`), `processIsRunning` (stored for W7a), `Hooks`, internal `MostMediaEntries` (200,000). Paths `BackupsFolder`, `StoreFolder`, `FilesFolder`, `ListsFolder`, `PendingFolder`, `LockPath` from `SharedMediaNames` (four constants added there: `BackupsFolder`, `FilesFolder`, `ListsFolder`, `PendingFolder`; `StoreFileOf`, `BackupListOf`, `UndoListOf`, `PendingListOf` now build from them, same strings). `WriteSmallBackup` in the mac's order with the mac's tidy-up; `Keep` with the mac's early return when the kept file checks out (review LOW 4); `ZipPages`; `WriteWhole`.
- `SharedMediaFiles.KeepCopy` gained `removingTheTemporaryAfterAFailure` (default true), passed `TidiesUpAfterAFailure`, as the mac's `keep` removes its temporary only when tidying (review LOW 3). Raw `IOException` and `UnauthorizedAccessException` out of `KeepCopy` are mapped in `Keep` as the mac's 643 to 650: `MediaUnreadable` when the source no longer reads, `CouldNotSave(words)` otherwise (review LOW 3).
- `UndoWriterScanTests`: `SharedMediaStore.cs` named, 6 calls, `notAStep` with the reason.
- The forget line: a comment where the mac calls `forgetWhenFoundUnneeded`, naming W7b. No code.

## The zip

- Before: `public static ZipFolder(folderPath, archivePath)` built the add-on set and called `AddFolder`.
- After: that public method calls a new `internal static ZipFolder(folderPath, archivePath, leavingOutMedia, smallBackupList)`, which is the old body plus two things: with `leavingOutMedia`, `<course>\Media` is added to the left-out set (passed only when the walk found a folder listed as exactly `Media`; NTFS cannot hold `Media` and `media` side by side, so the set's ignore-case compare cannot catch another folder); with a list, the entry `.plantoir-backup.json` is added at the zip's root after the pages. The public method passes false and null, so the whole zip is unchanged: `CourseArchiverWalkTests.TheWholeZipLeavesOutWhatItDidBefore` green after (in the 146).
- Written to `_backups\<CODE>\.writing-<uuid>.zip`, then read back: `ZipFile.OpenRead`, every entry read to its end, the list entry compared byte for byte with what was written and decoded with `SharedMediaList.Decode`; a missing, different or refused list is `BackupDidNotReadBack`. A reader error while reading the entries is a system error, so `CouldNotSave(words)`, as the mac's `unzip -t` failing is.
- CRC finding: .NET 9.0.23's reader shows no CRC-32 check on read. In the VM's `System.IO.Compression.dll` there is a `Crc32Helper` (the writer's) and no CRC-mismatch message resource (`CrcMismatch`, `CRC` searched as ASCII and UTF-16, both absent). So "every entry read to its end" proves the deflate streams decode, not that their bytes match their CRC. No checker was added, as the brief says.

## Where Windows differs

- The read-back seam: `Hooks.ZipBeforeItIsReadBack(temporaryZip)` (internal), the mac has none, because no NTFS name makes a list the decoder refuses (W4).
- No `ArchiveRules`: the walk and the zip already share `CourseArchiver.IsLeftOutOfArchives` (W4); said in the class comment.
- No trail line here: `backup kept its Media files once` and `backup could not be saved` are W13's ledger rows; `Written` carries the counts.
- The forget line is left for W7b, as a comment only.
- The list goes into the zip from memory (`CreateEntry`), where the mac adds it from a temporary folder in the store with a second `zip` run; so there is no `.incoming-` list folder to tidy.
- `Hooks.Reached` throwing anything is wrapped as `CouldNotSave(its message)` by the outer catch, as on the mac.

## Runs

- Tests first fea515ed1, VM B, after `refetch-runtime.ps1`: `Plantoir.Tests` build exit 0, 0 errors. Not run (the clerk proves red).
- de5a4f93c, VM B, once: the 14 classes (`SharedMediaWriterTests`, `SharedMediaWalkTests`, `SharedMediaFilesTests`, `SharedMediaLockTests`, `CourseArchiverWalkTests`, `SharedMediaWordingContractTests`, `SharedMediaListContractTests`, `SharedMediaSweepRuleContractTests`, `BackupsContractTests`, `FileFormatContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`, `NamedGapLedgerTests`, `ContractTests`): 145 of 146. Red: `TheZipHoldsThePagesAndTheListAndNoMedia`, my own extra assertion that the `Written.List` record equals the list read back. The record keeps the clock's ticks, the encoded list keeps milliseconds. A test fault; ab24d7f92 compares the encoded bytes instead.
- ab24d7f92, VM B, the same 14 classes: 146 of 146, 0 skipped. `APictureThatCannotBeWrittenIsNotCalledUnreadable` ran (not skipped): the VM's account is stopped by a deny of `CreateFiles`.
- VM B was parked and its lock given back. (My first wait loop never started: a zsh variable holding a command is not split into words. I stopped it and took the lock by hand, as owner `912-w5-test`, then released it under that name.)

## Must-fail rows

`vm-tools/guest/912-w5-mustfail.json`, all in `SharedMediaStore.cs`, ASCII, each `old` counted once (Python `str.count`, all 1). Not run (the clerk does).
- R1 the keep loop skipped (`long? bytes = 0;`): `AStopAtEveryPointLeavesNoPublishedZipWithoutItsFiles` (at `ZipPublished` the zip names files the store lacks).
- R2 a kept file trusted by its existence alone: `ADamagedKeptFileIsMendedByTheNextBackup`.
- R3 the read-back compare and the decode both removed (two edits): `AListThatDoesNotReadBackIsNeverPublished`.
- R4 `CreateStoreFolders()` before the walk: `ARefusedBackupTouchesNothing`.
- R5 `leavingOutMedia: true` always: `AFolderSpelledOtherwiseStaysInTheZip`.
- R6 a failed copy whose source still reads called `MediaUnreadable`: `APictureThatCannotBeWrittenIsNotCalledUnreadable` (it ran in the VM, so the row stands).

## For documentation 12

- A small backup on Windows is `SharedMediaStore.WriteSmallBackup`, written in the mac's steps 0 to 7; nothing calls it until W13.
- Both zips come from one `CourseArchiver.ZipFolder` body; the small one leaves out `Media` only when the walk found it exactly so, and adds `.plantoir-backup.json` at the root.
- The zip is read back before it gets its name; .NET 9's reader does not check CRC-32, so the read-back proves the entries decode and the list matches, not the CRCs.

## Set aside

- A Media file held open by another program while hashing: a teacher has a picture open in an editor that locks it; the backup stops with `MediaUnreadable` naming it (the ruling), and nothing more is built.
- A second backup of the same course in the same second from two processes: a teacher clicks twice very fast (W13's door decides); the second is refused `NameAlreadyTaken` at the move, and its kept files are left for the sweep.
- A course folder on a volume that cannot rename over a file (some network shares): a teacher keeps the working folder on a NAS; `WriteWhole` fails as `CouldNotSave` and the backup is not made.

## Parked

None.

## Self-check

1. Tests-first commit fea515ed1 built in VM B after `refetch-runtime.ps1`, before the push. Yes.
2. `git grep -n "Thread.Sleep\|Task.Delay\|SpinWait" -- windows-app/Plantoir.Core/SharedMedia`: empty.
3. `TheWholeZipLeavesOutWhatItDidBefore` green after: yes, in the 146.
4. `git diff --stat b2de5a606 -- contracts mac-app`: empty.
5. Must-fail rows ASCII, each `old` once: yes.
6. No string a teacher reads added, no trail line, no control, no interim sentence; edge cases only in "Set aside": yes.
