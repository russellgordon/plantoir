# #912 W4 (Windows): the walk refuses before the store is touched; the store's file steps and its lock

## Base

`origin/issue/912-w3-the-stores-sentences-come-from-the-contract` at d461971af. Tests-first commit dce7855ad (stubs that throw; built in VM B, tests and UI tests, before push); product commit 65da65cf7; fix commit 7e95656f1 (the Undo writer scan names the two new writers; the sweep test makes the store's folder, which a sweep never makes, as the mac's `exclusiveIfFree` does not).

## Mac files copied

- `SharedMediaStore.swift` 199 to 225 (`WalkedFile`, `WalkedMedia`), 283 (`mostMediaEntries`), 1423 to 1560 (`walkMedia`, `walk`) into `Plantoir.Core/SharedMedia/SharedMediaWalk.cs` (`SharedMediaWalkedFile`, `SharedMediaWalked`, `SharedMediaWalk.Media`).
- `SharedMediaStore.swift` 1560 to 1620 (`checksum`, `flushToDisk`, `moveRefusingAnExistingName`), the copy half of `keep` (622 to 670) and `SharedMediaFiles.swift` 160 to 240 (`copy`, `clearFlags`) into `Plantoir.Core/SharedMedia/SharedMediaFiles.cs` (`Checksum`, `KeepCopy`, `MoveRefusingAnExistingName`, `FlushToDisk`, `Remove`). `writeWhole` and `createStoreFolders` are W5's (nothing here writes a list or makes the store).
- `SharedMediaStore.swift` 1855 to 1939 (`SharedMediaLock.shared`, `exclusiveIfFree`, `release`) into `Plantoir.Core/SharedMedia/SharedMediaLock.cs`, with Windows' `Undo/UndoLock.cs` for `LockFileEx`. `exclusiveWaiting(onFolder:)` is W7's: measured below, not built.
- Tests: `SharedMediaStoreTests.swift` 700 to 720, 896 to 930 (the walk's half), 1089 to 1142 (the copy's half, as the read-only attribute), 1313 to end, 410 to 457 (the lock half) into `SharedMediaWalkTests`, `SharedMediaFilesTests`, `SharedMediaLockTests`; `CourseArchiverWalkTests` guards the predicate's move.

## The shared predicate

Before: `CourseArchiver.AddFolder` tested `ExcludedFromArchives.Contains(Path.GetFileName(file))` for a file, and for a folder the same name test then `(new DirectoryInfo(sub).Attributes & FileAttributes.ReparsePoint) != 0`. After: both are `CourseArchiver.IsLeftOutOfArchives(path, isFolder)` (internal static), called by `AddFolder` and by `SharedMediaWalk`; `AddFolder` does exactly what it did (`CourseArchiverWalkTests.TheWholeZipLeavesOutWhatItDidBefore`, literal entries, green at the tests-first commit and after). The predicate keeps `AddFolder`'s bare reparse-point test rather than `UndoLinks.Look`, so the zip is unchanged (the brief's rule: the SAME code, not a second copy). `PlantoirAddOnsIn` is not called (it concerns `.obsidian\plugins` only), said in the class comment.

## The lock

`Shared`: `LockFileEx` with flags 0 (neither `LOCKFILE_EXCLUSIVE_LOCK` nor `LOCKFILE_FAIL_IMMEDIATELY`) on byte 0, on a `CreateFileW` handle with `FILE_FLAG_OVERLAPPED`; a queued request waits on the grant's own event (`GetOverlappedResult`, waiting), no limit, no loop. `ExclusiveIfFree`: both flags; refused at once is null. A lock file that cannot be opened: `Shared` goes ahead unheld (`IsHeld` false), `ExclusiveIfFree` null. `Shared` makes the lock's folder unless told not to, as the mac's `creatingFolder`; `ExclusiveIfFree` never does.

Contract clause, `contracts/file-formats.json` → `sharedMediaStore.layout[".lock"]`:
- Before: "Windows uses an exclusive open of the same file."
- After: "Windows uses LockFileEx on the same file: shared and waiting for a backup or a restore, exclusive and without waiting for a sweep."
Nothing else under `contracts/` changed (`git diff --stat` against the base: 1 file, 1 line). `git grep` for both sentences under `mac-app/`: no hits; no Mac code reads it. The Mac gate is owed at the stack's merge window.

## Measured: LockFileEx on a folder

In VM B (Windows 11 on Apple silicon, NTFS), a directory opened by `CreateFileW` with `FILE_FLAG_BACKUP_SEMANTICS`, read-only or read-write: `LockFileEx(LOCKFILE_EXCLUSIVE_LOCK | LOCKFILE_FAIL_IMMEDIATELY)` is refused with error 87 (`ERROR_INVALID_PARAMETER`) both ways. A byte-range lock cannot be held on a folder on Windows: W7 needs a lock FILE for the mac's `exclusiveWaiting(onFolder:)`. Script `vm-tools/guest/912-w4-measure-folder-lock.ps1`; nothing committed for it.

## Where Windows differs

- Links: the walk leaves out directory reparse points as Windows' own whole zip does, where the mac's `zip -r` follows folder links; a file link is read through, as `CreateEntryFromFile` reads it.
- Folders: Windows' whole zip writes no folder entries, so test 1 compares FILES with the zip and folders with a literal list (`Media`, `Media/empty`, `Media/unit 2`); the walk returns every folder, an empty one included, as the mac's does.
- Order: files of a folder first, then its folders, as `AddFolder` lists them; the mac walks one listing.
- The name refusal (`MediaNameCannotBeKept`) is built and called, but NTFS names never hold the backslash or NUL that `IsSafeMediaPath` refuses, so no test can make one on this disk.
- Modes: none; the list writes 420 and 493 (W2).
- The read-only attribute is the copy's only attribute to clear; a reference course's Windows lock is a deny entry (`ReferenceLock.cs`), which a newly made file never takes from its source. The copy streams bytes into a new file (not `File.Copy`, which carries attributes and alternate data streams).
- Flush: `FileStream.Flush(true)` on a read-write open of the copy (`FlushFileBuffers` needs write access), where the mac `fsync`s a read-only descriptor.

## Runs

- Tests-first dce7855ad, VM B: `Plantoir.Tests` build exit 0, `Plantoir.UiTests` (x64) build exit 0. Not run (the clerk proves red).
- Product 65da65cf7, VM B, once: `SharedMediaWalkTests`, `SharedMediaFilesTests`, `SharedMediaLockTests`, `CourseArchiverWalkTests`, `UndoLockTests`, `UndoWriterScanTests`, `BackupsContractTests`, `FileFormatContractTests`, `SharedMediaSweepRuleContractTests`, `SharedMediaListContractTests`, `SharedMediaWordingContractTests`, `DialogTitleScanTests`, `UndoOpKindsContractTests`, `NamedGapLedgerTests`, `FolderRenameButtonsTests`: 204 passed of 206. Red: `SharedMediaLockTests.ASharedHolderWaitsForTheSweep` (the test took `ExclusiveIfFree` before the store's folder existed: a test fault) and `UndoWriterScanTests.EveryWriterIsTheDoorOrNamedWithAReason` (the two new writers not on its list). Both fixed in 7e95656f1; those two classes re-run: 9 of 9.
- `AFolderThatCannotBeListedIsNamed` ran (not skipped): the VM's account is stopped by a deny of `ListDirectory`.
- Mac, this Mac, under `xlock.sh`, own derived data (removed after): `SharedMediaContractTests` and `FileFormatsContractTests` on 7e95656f1, 31 of 31 passed, TEST SUCCEEDED.

## Must-fail rows

`vm-tools/guest/912-w4-mustfail.json`, ASCII, each `old` counted once in its file (Python `str.count`, all 1):
- R1 `CourseArchiver.cs` predicate no longer skips reparse points: `SharedMediaWalkTests.TheWalkHoldsWhatTheWholeZipHolds` (literal list) and `CourseArchiverWalkTests.TheWholeZipLeavesOutWhatItDidBefore`.
- R2 the Media test `OrdinalIgnoreCase`: `SharedMediaWalkTests.AFolderSpelledOtherwiseIsNotMedia`.
- R3 the entry check never reached: `SharedMediaWalkTests.TooManyEntriesIsRefusedBeforeAnythingIsWritten`.
- R4 the copy made by `File.Copy` (carries read-only): `SharedMediaFilesTests.ACopyNeverCarriesTheReadOnlyAttribute` (rewritten in fix round 1).
- R5 the kept copy's rename refuses an existing name: `SharedMediaFilesTests.ADamagedKeptFileIsReplacedByTheCheckedCopy` (rewritten in fix round 1; it first pinned the opposite of the Mac).
- R6 `Shared` exclusive: `SharedMediaLockTests.TwoSharedHoldersShareIt` (fails at its 30-second guard).

## For documentation 12

- The small backup's walk of Media on Windows reads what Windows' whole zip holds, by the one predicate `CourseArchiver.IsLeftOutOfArchives`; folder links are left out, as the whole zip leaves them out.
- The store's lock on Windows is `LockFileEx` on `.shared-media\.lock`: shared and waiting for a backup or a restore, exclusive and without waiting for a sweep (the contract's clause since W4).
- `LockFileEx` cannot lock a folder on Windows (error 87, measured): W7's folder lock needs a lock file.

## Self-check

1. Tests-first commit built in VM B (tests and UI tests) before push: yes.
2. `git grep -n "Thread.Sleep\|Task.Delay\|SpinWait" -- windows-app/Plantoir.Core/SharedMedia`: empty.
3. Test 12 green before (tests-first build holds `AddFolder` unchanged) and after (the product run).
4. The one contract clause changed, nothing else under `contracts/`.
5. Must-fail rows ASCII, each `old` once.
6. No string a teacher reads added; no control; no interim sentence; no string literal with a sentence in `SharedMedia/*.cs`.

## Parked

- A file link in Media that leads nowhere: `CreateEntryFromFile` fails on it in the whole zip; should the small backup's walk refuse it, skip it, or let W5's hashing refuse it? (A teacher reaches it by deleting a picture a link in Media points at.)
- A loop of junctions: never entered by either walk, since both skip every directory reparse point; nothing to ask unless links are ever followed.
- W2's question about a Media name with an unpaired surrogate (NTFS allows one; `IsSafeMediaPath` does not refuse it) stays unanswered; nothing built for it here.

## Fix round 1 (2026-12-11, after `vm-tools/briefs/2026-12-11-912-w1-w4-review.md`)

- Tests first 6969f099d: test 8 split. `TheRefusingRenameNeverOverwritesAnExistingName` keeps the refusing rename's half (the Mac's `moveRefusingAnExistingName`, `RENAME_EXCL`, which W5 uses for the finished zip only). `ADamagedKeptFileIsReplacedByTheCheckedCopy` (new) pins the Mac's `keep`: its checked copy is renamed over a damaged file under the final name (`SharedMediaFiles.rename` is a plain `renameat`, `SharedMediaFiles.swift` 325; `keep` 622 to 675). Expected red on 6611d2b30 (its `KeepCopy` throws `NameAlreadyTaken`); the clerk proves it.
- Product cf924923b. HIGH: `KeepCopy` now puts the copy in place with `MoveReplacingAnExistingName` (`File.Move(..., overwrite: true)`, `MoveFileEx` with `MOVEFILE_REPLACE_EXISTING`). `MoveRefusingAnExistingName` stays as its own step for W5's zip. `KeepCopy` no longer throws `NameAlreadyTaken`. LOW 2: the redundant `File.SetAttributes(temporary, FileAttributes.Normal)` is gone (the streamed `CopyBytes` into a new file is the real protection).
- `KeepCopy` does not yet return early when the kept file is already there and checks out (the Mac's `keep` 630 to 634): that check sits with the caller W5 builds, as the W4 brief scoped `KeepCopy` to the copy half. Not changed here.
- LOW 1: `contracts/file-formats.json` `sharedMediaStore.layout[".lock"]`: "Windows' exclusive open exclude each other" became "Windows' LockFileEx exclude each other". **`contracts/` changed: a Mac gate is owed** (already owed at the stack's merge window). `git grep "exclusive open" -- mac-app` finds nothing that reads the sentence.
- Brief corrected in place: item 2, test 8 and R5 of `vm-tools/briefs/2026-12-08-912-W4-the-walk-refuses-before-the-store-is-touched.md`, each with a dated note.
- LOWs 3 and 4 ride with W5: untouched.
- Must-fail rows changed (not run; for the clerk), each `old` counted once (`grep -cF`: 1, 1):
  - R4 now swaps `CopyBytes(sourcePath, temporary);` for `File.Copy(sourcePath, temporary);`, which carries read-only, so `FlushToDisk`'s read-write open is refused: `SharedMediaFilesTests.ACopyNeverCarriesTheReadOnlyAttribute` red.
  - R5 now has `KeepCopy` use `MoveRefusingAnExistingName`: `SharedMediaFilesTests.ADamagedKeptFileIsReplacedByTheCheckedCopy` red.
- For W5 (from the review): unlike POSIX `rename`, `MOVEFILE_REPLACE_EXISTING` fails while another process holds the old kept file open without delete sharing (a restore reading it).
- Runs: NOT RUN. `win-proof.sh vmb 912-w4-fix1 cf924923b <14 classes>` (no red, no rows) took VM B's lock at 21:50 and served the args (`C:\vm-setup\912-w4-fix1-args.json` at 21:51), but the guest's `win-proof.ps1` never made its run folder or a `summary.txt`, and no run process or task was alive at 22:36. Stopped at the 60-minute hard stop by TERM to my own `win-proof.sh`: VM B parked (suspended) and its lock released by the script's own trap. The leftover args file in the guest is left as it is. The clerk's proof covers the classes; if VM B's start step fails again, look at `win-proof-start.ps1` there first.

### Set aside

- None new in this round. (The review's three stand as it lists them, for Russell.)
