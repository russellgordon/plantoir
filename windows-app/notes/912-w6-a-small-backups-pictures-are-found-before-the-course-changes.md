# #912 W6 (Windows): a small backup's pictures are found before the course changes, and put back exactly

## Base

`origin/issue/912-w5-a-small-backup-is-written-in-the-rules-order` at 77a83438c (W5's notes commit). Branch `issue/912-w6-a-small-backups-pictures-are-found-before-the-course-changes`. Tests first 36533e734 (with stubs that throw `NotImplementedException`, so every new test but `TheCaseCountIsAtLeastSix` is red on it); product 03d752c68.

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaStore.swift` 747 to 952 (`list(insideZipAt:)`, `list(inUnpackedBackupAt:backupFileName:)`, `refuseUnlessItsMediaWasPutBack`, `list(ofBackupNamed:zipURL:)`, `listData(insideZipAt:)` folded into `ListInsideZip`, `forBackup`, `putPicturesBack`, `beginRestore`, `checksumsOfMedia`, `pathsNotHeld`) into `windows-app/Plantoir.Core/SharedMedia/SharedMediaStore.Restore.cs`; 1663 to 1851 (`SharedMediaRestore`: `Filled`, `canBeRestored`, `fill`, `folderPart`, `end`; `Source` became a full path) into `SharedMediaRestore.cs`.
- Tests: `SharedMediaContractTests.swift` 209 to 284 into `Plantoir.Tests/SharedMediaRestoreContractTests.cs` (one theory row per case); `SharedMediaStoreTests.swift` 42 to 106 (without link, loop and Unicode-form rows), 270 to 300, 410 to 434 (lock half), 512 to 518, 652 to 682, 842 to 854, 1113 to 1121, 1143 to 1176 into `Plantoir.Tests/SharedMediaRestoreTests.cs` (8 tests).
- `SharedMediaWriterTests`' `MakeAwkwardCourse`, `Name` and `Write` went from private to internal so the restore tests share W5's awkward course. `SharedMediaFiles.CopyBytes` went from private to internal for `Fill`'s copy step.

## Where Windows differs

- No mode: the list carries none on Windows (W2: written, ignored when read), so `Fill` sets no permissions on files or folders.
- Dates by `File.SetLastWriteTimeUtc` from the list's `modified`; a failure is ignored, as the mac's `setModified` is unchecked.
- A source is a full path (the store's file, or the walked course file's `SourcePath`), not an open folder handle as on the mac.
- The unpacker the tests use is `RestoreSwap.UnpackBesideTheCourses`, which keeps the marker at the root as a restore will.
- `Fill` moves the checked copy with `MoveRefusingAnExistingName` after removing whatever file is at the name (the mac's `remove` then `rename`); a move that still fails is counted missing.
- `Directory.CreateDirectory(payload)` failing is `RestoreFolderUnreadable` here; on the mac a `createDirectory` error would carry the system's words out.
- No trail line: `backup Media not found` is W8's ledger row; `Filled.Missing` carries the paths for the alert and its count for the trail.
- CRC-32: no W6 path relies on the zip reader checking it. The list entry is decoded and every path and checksum in it checked by `SharedMediaList.Decode`; every file put back is re-hashed after the copy and counted missing when it does not match. A flipped byte inside the list that still decodes could only name a wrong checksum, which then finds nothing and is counted missing.

## Measured: names Windows cannot make

One throwaway test (`Measure912W6Tests`, on an unpushed scratch commit e7a681c44, deleted after), VM B, both names in the store with good bytes beside `Media/plain.png`; `Missing` before `Fill` was empty for all three.
- `Media/graph: unit 2.png`: **counted missing** (Russell's recommended answer). The copy under its `.incoming-` name worked and checked out; the move to the name with a colon failed and was counted missing. No file `Media\graph` and no alternate data stream was left; the temporary was removed.
- `Media/ends with a dot.`: **put back under another name**, `Media\ends with a dot` (Windows drops the trailing dot), 500 bytes, counted put back, not missing. Parked below.

## Runs

- Tests first 36533e734, VM B, after `refetch-runtime.ps1` (exit 0): `Plantoir.Tests` build exit 0. Not run (the clerk proves red).
- The classes once, VM B, on scratch commit e7a681c44 (product 03d752c68 plus the one throwaway measurement file, nothing else changed): the 14 classes (`SharedMediaRestoreContractTests`, `SharedMediaRestoreTests`, `SharedMediaWriterTests`, `SharedMediaWalkTests`, `SharedMediaFilesTests`, `SharedMediaLockTests`, `SharedMediaWordingContractTests`, `SharedMediaListContractTests`, `SharedMediaSweepRuleContractTests`, `BackupsContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`, `NamedGapLedgerTests`, `ContractTests`): **153 of 153**, 0 skipped. The one other test in the run, the measurement, fails on purpose (154 total).
- VM B was taken as owner `912-w6-writer`, parked and unlocked by the same script.

## Must-fail rows

`vm-tools/guest/912-w6-mustfail.json`, ASCII, each `old` counted once against 03d752c68 (Python `str.count`, all 1). Not run (the clerk does).
- R1 the store's copy trusted by its existence (`File.Exists(kept)`): test 1 (`a damaged copy in the store counts as missing`) and test 4 (`noCourse.Missing` empty).
- R2 the course's current Media never searched (`current = null;`): test 1 (`missing from the store but still in the course's Media`); also test 7.
- R3 `CanBeRestored` always true: test 1 (`none can be found anywhere`).
- R4 `Fill` leaves the marker: test 5 (the door still refuses after `Fill`); also test 3.
- R5 the missing append removed on the copy-does-not-match branch: test 4 (its last half: a store file found good, then damaged before `Fill`).
- R6 the restore takes no lock (`storeLock = null`): test 8.

## For documentation 12

- A small backup's Media is put back on Windows by `SharedMediaStore.BeginRestore` (decides everything under the shared lock, before the course changes) and `SharedMediaRestore.Fill` (copies, re-checks, names, dates), then the marker goes; nothing calls them until W8 and W10.
- `RefuseUnlessItsMediaWasPutBack` is the door's guard: anything at `.plantoir-backup.json` in the unpacked folder refuses with `MediaNotPutBack`.
- A picture whose copy fails or does not match is counted missing, never skipped; Windows sets no mode and gives each file its listed date with `SetLastWriteTimeUtc`.

## Set aside

- A listed name ending in a space, or a reserved device name (`CON.png`, `nul`): a teacher restores on Windows a small backup made on a Mac whose Media held such a name; Windows may make the file under another name or fail, and the picture is then counted missing or put back under a name the pages do not link to.
- Two listed paths that differ only in case (`Media/A.png`, `Media/a.png`): a backup made on a case-sensitive Mac volume; on NTFS the second overwrites the first and only one picture comes back under both links.
- A restore whose payload already holds a folder at a listed file's name: only a damaged or hand-made zip could do it; that picture is counted missing.
- A crash in the middle of `Fill`: the payload is staging, never the course, so an `.incoming-` file is left in staging for the restore's own clean-up of staging (W8).
- The store's lock file unreachable (a working folder on a read-only share): the restore goes ahead without a lock, as the mac does; a sweep there cannot take its lock either.

## Parked

- For Russell's question 1: a listed name ending in a dot (`Media/ends with a dot.`) is put back by `Fill` under the name without the dot and counted put back, not missing; the page that links to the dotted name will not find it. Should Windows count such a name missing (as a colon name already is), or leave it as it is? Nothing built.

## Self-check

1. Tests-first commit 36533e734 built in VM B after `refetch-runtime.ps1`, before the push: yes.
2. `git grep -n "Thread.Sleep\|Task.Delay\|SpinWait" -- windows-app/Plantoir.Core/SharedMedia`: empty.
3. 6 of 6 `restoreCases` green: yes (in the 153).
4. `git diff --stat 77a83438c -- contracts mac-app`: empty.
5. Must-fail rows ASCII, each `old` once: yes.
6. No string a teacher reads added (every refusal is an existing `SharedMediaProblem`), no trail line, no interim sentence; edge cases only in "Set aside": yes.
