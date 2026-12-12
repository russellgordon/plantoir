# #912 W11a (Windows): a small backup is listed, sorted and pruned as its whole twin

## Base

`origin/issue/912-w10-a-section-restore-reads-a-small-backup-as-its-whole-twin` at a08dce0ea. Branch `issue/912-w11a-a-small-backup-is-listed-as-its-whole-twin`.

Commits:
- Tests first bc985bf54: `Plantoir.Tests/SmallBackupListingTests.cs` (five tests and the `FrozenBackupNames` helper) and two facts in `BackupsContractTests` (test 6). `BackupItem.IsSmall` and `BackupItem.NameAsShown` are stubs that throw `NotImplementedException`, so the tests compile on the base.
- Product 881e1e496: `BackupItem.NameAsShown`, `BackupItem.IsSmall`, `BackupItem.From` reading through `NameAsShown`, and `SharedMediaWording.ShownInBackups` handing the name to `From` as given (its own strip removed).

## Mac files copied

- `windows-app/notes/785b-5a-1-a-small-backup-is-listed-as-its-whole-twin.md` (the rule).
- `mac-app/QuartzTeachers/Models/BackupItem.swift` 207 to 214 (`isSmall`), 267 to 341 (`nameAsShown`, `from`), at `origin/dev` eb495c1ae.
- `mac-app/Tests/QuartzTeachersTests/SharedMediaContractTests.swift` 14 to 39, 40 to 84, 85 to 98, 918 to 960; `BackupTests.swift` 539 to 568; `CourseArchiverTests.swift` 40 to 72 (translated as tests 1 to 5).

## Where Windows differs

- `From` keeps its old `.zip` check (any case) and then reads `NameAsShown(Path.GetFileName(filePath))`; the Mac reads `pathExtension.lowercased()`. Same outcome for every contract case.
- Test 6 is Windows' own: the prune and delete cases run again with each assistant and menu name given the small ending (the Mac's 5a-1 says it in prose).
- The store is not skipped by name in `FindBackups` or `FindArchivedItems`: `_backups\.shared-media\` is read as a course folder and its top-level files (`.lock`, `sweep-*.json`) parse as nothing; its subfolders are never read. Test 4 pins it; no fix was needed.
- None in `ShownInBackups`: it now matches the Mac's `shownInBackups` (`mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaWording.swift` 88 to 101), which hands the name to `from` as given.

## The frozen parser

`FrozenBackupNames.IsListed` in `SmallBackupListingTests.cs` is the text of `BackupItem.From` and `BackupMaker.Reading` at tag v1.9.3 (`git tag --sort=-creatordate | head -1` is v1.9.3 on 2026-12-12; no later tag), answering only whether a name is listed. Its comment says it must never change.

## Runs

- VM B (`winvm.sh` lock as `912-w11a`, wake, sync). First `guest/912-w8a-full-fetch.ps1` on bc985bf54: `FULL-FETCH-EXIT 0`, `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests-first bc985bf54 built: `guest/912-w11a-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors. Not run there; the clerk sees them red on it (tests 2, 4, 5 and both test-6 facts; tests 1 and 3 are guards, green on the base).
- Product 881e1e496, one run: `SmallBackupListingTests`, `BackupsContractTests`, `AllBackupsOrderTests`, `CourseCatalogTests`, `NoBackupShowsASizeTests`, `SharedMediaWordingContractTests`, `WholeCourseRestoreSmallBackupTests`, `KeptCopiesTests`, `ModelTests`, `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`: **101 of 101**, 0 skipped (`TEST-EXIT 0`).
- Only these notes and the VM scripts were added after the run. VM B parked and unlocked.

## Must-fail rows

`vm-tools/guest/912-w11a-mustfail.json`, ASCII. Not run by the writer; the clerk runs them. Each `old` counted once with `git grep -F -c` at 881e1e496: R1 1, R2 1, R3 1, R4 1, R5 1 (the same text as R1), R6 1.

- R1: `From` reads the file name as it is. Red: tests 2, 4, 5 and both test-6 facts.
- R2: `IsSmall` always false. Red: test 2 and test 4.
- R3: `NameAsShown` drops the maker and the counter as well as the ending. Red: test 2 (the maker and the moment's counter differ from the twin's).
- R4: a small name's maker is read as the teacher's. Red: test 5 (nothing pruned) and test 2 (the maker).
- R5: `From` keeps the ending while `ShownInBackups` no longer strips it: the same edit as R1, run against test 3, which turns red (the moment is `WhenNotRead`).
- R6: `FindBackups` lists every top-level `.zip`. Red: test 4 (the `.writing-` name is listed).

## For documentation 12

- Windows lists, sorts and prunes a small backup as its whole twin: `BackupItem.From` reads `NameAsShown`, the one place the `_shared-media` ending comes off; `FilePath` keeps the real name for restore, reveal, delete and the trail.
- `IsSmall` is read from the file name by code only; nothing a teacher sees differs, and no backup shows a size.
- Owed items 1 and 8 close on this row's rule, merged with W14: v1.9.3's parser (frozen in the tests) still lists no small name, so an older copy never shows or prunes one.

## Set aside

- Two copies of one moment, one small and one whole, side by side (an assistant copy written small and the same second's whole copy from another computer): a teacher reaches it only by syncing two computers that backed up in the same second; they list as two rows with the same words, and pruning orders them by name.

## Parked

None.

## Self-check

1. Tests-first bc985bf54 built in VM B after the full fetch, before the push.
2. `git grep -n "shared-media" -- windows-app/Plantoir.Core windows-app/Plantoir windows-app/Plantoir.Mcp`: only `SharedMediaNames.cs` 17 (the store folder) and 23 (the ending); comments aside.
3. `git diff a08dce0ea` of `SubtitleFor`, `KeptDescriptionFor`, `BackupMaker`, `AllBackupsOrder.cs` and every view: empty.
4. `git diff --stat a08dce0ea -- contracts mac-app`: empty.
5. Must-fail rows ASCII, each `old` once.
6. No string a teacher reads added; `IsSmall` read by no view; the one edge case is under "Set aside".
