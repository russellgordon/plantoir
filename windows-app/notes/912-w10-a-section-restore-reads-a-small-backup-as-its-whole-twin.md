# #912 W10 (Windows): a section restore reads a small backup as its whole twin, and every door that reads a backup is accounted for

## Base

`origin/issue/912-w9-a-backup-that-will-not-open-or-save-says-so-in-russells-words` at ec5e89a29. Branch `issue/912-w10-a-section-restore-reads-a-small-backup-as-its-whole-twin`.

Commits:
- The review of W7b to W9 (`vm-tools/briefs/2026-12-12-912-w7b-w9-review.md`), its three LOWs first, as their own pair:
  - cba015f12 (test): `WholeCourseRestoreSmallBackupTests.ASmallBackupFindsItsPicturesInTheCourseWhenTheStoreLacksThem` (LOW 1). The store is emptied and the course keeps its pictures. The pictures come back byte for byte, and `PicturesNotPutBack` is empty. A guard, green on the base. Its must-fail row is L1 below.
  - 8a5d4c891 (product, comment only): the `<summary>` of `CourseRestoreLeftAsItWasLine` moved back above its method in `ActivityTrail.cs` (LOW 2).
  - LOW 3: the must-fail row R5 for W7b's test 4 `AFolderThatCannotBeWrittenSaysUndosSentence` is added to `vm-tools/guest/912-w7b-mustfail.json`. It maps the denied folder's `UnauthorizedAccessException` to `CouldNotSave` instead of `CouldNotKeepForUndo`. Test 4 is a `[MakeFolderDenyBitesFact]`; in VM B the deny bites (W5's notes).
- Tests first bb4b9b56b: the four guards below, and the shared fixture `Plantoir.Tests/SmallSectionBackupTwins.cs`. Then 80c1a0812, the fix to test 4's repository-root search (see "Runs").
- No product commit: every guard was green on the base (see "Runs").

## Mac files copied

- `windows-app/notes/785b-6c-a-section-restore-reads-a-small-backup-as-whole.md` (whole) and `785b-6d-the-reference-doors-read-a-small-backup-as-whole.md` ("Every reading door").
- `mac-app/Tests/QuartzTeachersTests/OneSectionRestoreTests.swift`:
  - 589 to 604 (`testTheMenuRestoresASectionFromASmallBackupAsFromItsWholeTwin`).
  - 605 to 620 (`testTheOfferReadsTheSameSectionsFromASmallBackup`).
  - 1068 to 1190 (`SmallSectionBackupFixture`, translated as `SmallSectionBackupTwins`).
- `AssistSectionRestoreTests.swift` 250 to 266 (`testTheAssistantWindowRestoresASectionFromASmallBackup`).

## Where Windows differs

- **The fixture.** The twins sit on `SectionSwapFixture`'s course and restore Section 2, not Section 1. Section 2's key is on `Notes/Syllabus.md`, the fixture's shared page. The whole twin is `CourseArchiver.BackUpCourse` (an assistant's backup for Section 2). The small twin is W5's `WriteSmallBackup` of the same course. Both items share the whole twin's time and maker, so the menu's done sentence can be compared whole.
- **The assistant window's test calls its engine directly.** It calls `CourseRestorer.RestoreSectionSayingWhatWasKept` with the item, not `AssistSectionRestore.RestoreSayingWhatWasKept`. That door opens with `BackupItem.From(backupPath, …)`, which refuses every `_shared-media` name until W11. So this is W11's door to open, not this row's. Once W11 lists small backups, the window's own `From` check passes and the engine tested here does the rest.
- **The offer's test is a theory.** It runs twins of a two-section course and twins of a three-section course; the Mac's has two sections only.
- **Test 4 is Windows' own** (the Mac's 6c says it in prose). It reads the source of each section door in `CourseRestorer.cs`: `RestoreSectionSayingWhatWasKept`, `RestoreSectionFromTheMenu`, `RestoreStaging`, `Extract`, `PayloadIn` and `SwapSectionHoldingTheList`. It also reads `OneSectionRestore.cs`, `MenuSectionRestore.cs` and `AssistSectionRestore.cs` whole.

## Every reading door

Searched `windows-app/Plantoir.Core`, `Plantoir` and `Plantoir.Mcp` for `ZipFile.OpenRead`, `ZipFile.Open`, `ExtractToDirectory`, `new ZipArchive`, and the callers of `RestoreSwap.UnpackBesideTheCourses`, `RestoreSwap.ArchiveListing.Read` and `OneSectionRestore.ReadFacts`. `ExtractToDirectory` and `new ZipArchive` appear nowhere, and `Plantoir.Mcp` opens no zip.

- `RestoreSwap.UnpackBesideTheCourses` (`RestoreSwap.cs` 1211, `ZipFile.OpenRead` 1217) is the one unpack. It finds the payload by name, through `CourseRestorer.PayloadIn`, which skips dot names. So the marker at the zip's root is never chosen as the course folder. It is called from three places:
  - `RestoreSwap.Restore` 532, the whole-course restore (Restore…, Get Ready's Restore Course). A small backup reaches it, and it is W8a's: the pictures are put back before anything moves.
  - `CourseRestorer.RestoreStaging.Unpack` 889, both section doors (Restore Section N from Restore from Backup…, and the assistant window's Restore Section N…). A small backup reaches it, and it is this row's. It reads the same sections and pages as the whole twin, never calls the store, and leaves the course's Media as it is (tests 1, 3 and 4).
  - `CourseRestorer.Extract` 1485, an Archived section. A small backup never reaches it: archives are always whole zips made by `CourseArchiver`.
- `OneSectionRestore.ReadFacts` (`OneSectionRestore.cs` 230, `ZipFile.OpenRead` 235) gives the offer's facts. It is called from `SidebarPane.xaml.cs` 1973 (Restore from Backup…'s dialog, before it opens) and by tests. A small backup reaches it, and it is this row's. Its section rule needs two or more path parts and its settings rule exactly two, so the marker (one part) is neither (test 2).
- `RestoreSwap.ArchiveListing.Read` (`RestoreSwap.cs` 288, `ZipFile.OpenRead` 292) is called from two places:
  - `RestoreSwap.cs` 783, the settle's reading of the archive made first. A small backup never reaches it: the archive is always whole.
  - `CourseRestorer.SpaceShortfall` 241, called from `RestoreWholeCourse` 345. A small backup reaches it. It reads the backup zip's uncompressed total as the Mac's `WholeCourseRestore.spaceShortfall` does. A small zip's total leaves out its Media, as the Mac's does (out of scope).
- `SharedMediaStore.ListInsideZip` (`SharedMediaStore.Restore.cs` 27, `ZipFile.OpenRead` 33) is called by `BeginRestore` 118, under W8a's put-back. It reads only the marker.
- `SharedMediaStore` read-back (`SharedMediaStore.cs` 376, `ZipFile.OpenRead`) is W5's writer reading back its own temporary zip. It is not a door.
- `ZipFile.Open(…, Create)` in `CourseArchiver.cs` 427 and `ProblemReportBuilder.cs` 117 only write zips. They are not reading doors.
- `BackupItem.From` and the Backups list are W11's. Named here, not tested.

## Import for Reference and replace on Windows

- `git grep -n -i -E "ReferenceZipSource|PutPicturesBack|ImportForReference|ImportAZip|FromAZip" -- Plantoir.Core Plantoir Plantoir.Mcp`: only the whole-course restore's `PutPicturesBack` (`RestoreSwap.cs` 540), the store's own definition, and Import Courses for Reference's folder import (`ReferenceImport.cs`, which names no zip: `git grep -i zip` on it is empty). Windows imports no zip for reference (#823, `NamedGapLedger.cs` 461 and 522). Nothing to change.
- `git grep -n -E "ReferenceReplacer|NamesABackupHolds|ReplaceReference" -- Plantoir.Core Plantoir Plantoir.Mcp`: no match. Windows replaces no reference course (#826, `NamedGapLedger.cs` 463 and 524). Nothing to change.

## Runs

- VM B (`winvm.sh` lock as `912-w10`, wake, sync). First `guest/912-w8a-full-fetch.ps1` on bb4b9b56b: `FULL-FETCH-EXIT 0`, `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests-first bb4b9b56b built: `guest/912-w10-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors.
- First run on bb4b9b56b, 200 of 201. The one red was test 4 itself: it looked for the repository root by a `contracts` folder, and the test output folder holds a copy of `contracts`, so it read a path under `bin`. Fixed in 80c1a0812 (tests only): the root is the folder that holds the `Dockerfile`, as `AssistSurfaceContractTests.RepoRoot` finds it. In the same run the three twin guards and the LOW 1 test passed on the base.
- Head 80c1a0812, one run: `MenuSectionRestoreTests`, `OneSectionRestoreContractTests`, `SectionRestoreTests` (also the assistant window's section-restore class), `SectionSwapTests`, `KeptCopiesTests`, `WholeCourseRestoreSmallBackupTests`, `SharedMediaWriterTests`, `ReferenceImportTests`, `ReferenceRefusalTests`, `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`: **201 of 201**, 0 skipped (`TEST-EXIT 0`).
- So every W10 test is a guard, green on the base, as the Mac's 6c's three were. The must-fail rows below are what prove they bite.
- No product code changed for W10. The head's code is the code the classes ran on; only these notes were added after the run.
- `UndoWriterScanTests` asked for no new writer. VM B parked (suspended at its dev snapshot) and unlocked.

## Must-fail rows

`vm-tools/guest/912-w10-mustfail.json`, ASCII. Each `old` was counted once at bb4b9b56b with `git grep -F -c`: R1 1, R2 1, R3 1 and 1, L1 1. Not run by the writer; the clerk runs them. Every W10 test is a guard, green on the base, as the Mac's 6c's three were; these rows are what prove they bite.

- R1: the menu's section restore also copies the payload's `Media` over the course's (the Mac's M2). Turns `MenuSectionRestoreTests.TheMenuRestoresASectionFromASmallBackupAsFromItsWholeTwin` red: the whole twin's restore puts the backup's picture over the live one.
- R2: `ReadFacts` counts an entry of one path part as Section 3 (the Mac's M3b, the marker taken for a section). Turns `OneSectionRestoreContractTests.TheOfferReadsTheSameSectionsFromASmallBackup(False, [1, 2])` red, because the small twin reads `[1, 2, 3]`. The three-section case stays green, because there the whole twin holds a Section 3 too.
- R3: `PayloadIn` stops skipping dot names, and the section staging's unpack is given a name the zip does not hold (two edits). The small twin's unpacked folder then holds both `ICS3U` and the marker, so the section doors refuse with "it does not contain …". The whole twin holds one folder and goes ahead. Red: `SectionRestoreTests.TheAssistantWindowRestoresASectionFromASmallBackup` (the small twin throws) and `MenuSectionRestoreTests.TheMenuRestoresASectionFromASmallBackupAsFromItsWholeTwin` (the message differs).
- L1 (the review's LOW 1): the whole-course restore passes `null` for the course's current folder. Turns `WholeCourseRestoreSmallBackupTests.ASmallBackupFindsItsPicturesInTheCourseWhenTheStoreLacksThem` red: no picture is found, so it is refused with `MediaNotPutBack`.
- `vm-tools/guest/912-w7b-mustfail.json` R5 (the review's LOW 3): `KeepForUndo` gives `CouldNotSave` for a folder that cannot be written. Turns `SharedMediaUndoSeamTests.AFolderThatCannotBeWrittenSaysUndosSentence` red. It is the clerk's to run at W7b's head or later.

## For documentation 12

- Windows' section doors read a small backup as its whole twin, with no Media step and no call to the store: Restore Section N (`MenuSectionRestore.Run`), the assistant window's Restore Section N… (`RestoreSectionSayingWhatWasKept`) and the offer's facts (`ReadFacts`). The course's own Media is left as it is.
- The marker `.plantoir-backup.json` at the zip's root is never a section (`ReadFacts` needs two parts), never the settings (exactly two parts) and never the course folder (`PayloadIn` finds the payload by name and skips dot names).
- Only the whole-course restore (W8a) and the space check read a small backup differently: the restore puts the pictures back, and the space check counts the zip's own total. Archived restores never meet a small zip.

## Set aside

None.

## Parked

None.

## Self-check

1. The tests-first commit bb4b9b56b was built in VM B, after the full runtime fetch (`912-w8a-full-fetch.ps1`), before the push.
2. No section door names the store (test 4, green).
3. `git diff --stat ec5e89a29 -- contracts mac-app` is empty.
4. The must-fail rows are ASCII, and each `old` occurs once.
5. Every reading door is listed above.
6. No string a teacher reads was added (the one product change is a comment), and no edge case was built.
