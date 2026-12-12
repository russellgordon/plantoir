# #912 night 1w (Windows): three unreadable backups each say why

## Base

`origin/issue/785-n1-three-unreadable-backup-alerts` a0fe44a51 (night-1, on integration-8). Branch `issue/912-n1w-three-unreadable-backup-alerts`.

## Built

- `RestoreWholeCourseWording.BackupHoldsNoCopy`, `BackupSettingsUnreadable`, `BackupPictureListUnreadable` (contract keys of the same names, `{CODE}` the course), pinned byte for byte by `RestoreWholeCourseContractTests.ThreeUnreadableBackupsAreRussellsWords`.
- Two kinds, as W9's `BackupWillNotUnpack`: `CourseRestorer.BackupHoldsNoCopy(expectedName)` (thrown by `PayloadIn`) and `CourseRestorer.BackupSettingsUnreadable()` (the section restore's settings read, the click-time check, and `Problem` for the engine's `Failure.Unreadable` with `SettingsCouldNotBeRead`). Their MESSAGES stay the archive's sentences letter for letter, so Restore from Archived (an archived section, an archived course; `SidebarPane` shows `error.Message`) says what it said (the Mac's review M1).
- `AlertForARefusedRestore`, the one function both Backups doors use, tells the three apart by kind (`SharedMediaProblem` with `Case == ListUnreadable` for (c)) and says "This backup could not be opened." over the case's message. Any other refusal is "Could not restore {CODE}" as before.
- `OneSectionRestore.RefusalAtTheClick` now returns the refusal as an exception, so `MenuSectionRestore` says the click-time (b) by kind through the same function; every other click refusal keeps its title and sentence.
- Import for Reference on Windows reads no backup (`ReferenceImport` copies from a folder), so there is no reference door to keep; the list's own sentence stays the exception's message (guarded in the (c) test and by must-fail row 3).
- Escape: no change; R3w/R10w alerts are the same `ShowError` ContentDialog, whose Esc closes as OK, as before.

## Tests first, red

Tests-first commit ac60d3152 (stubs return ""): red by design `RestoreWholeCourseContractTests.ThreeUnreadableBackupsAreRussellsWords`, `EveryFaultCase("the backup's settings do not read")`, `EveryOtherWordingKeyIsHeldByName` (now passes the keys only with the said set; red on base), `UnreadableBackupKindsTests` (a), (b), (c), `MenuSectionRestoreTests.RestoreSectionNOfABackupWhoseSettingsCannotBeReadSaysSo`. Green guard: `UnreadableBackupKindsTests.RestoreFromArchivedKeepsTheArchivesWords`. The (a) fixture holds HIST2O and MPM2D, as the Mac's test does (a single other folder is taken by the unpacker's fallback; the Mac parked that).

## Runs

VM A through `win-proof.sh` (classes only; `winvm.sh suite` with a filter runs nothing, as `run-tests.ps1` takes no `-Filter`). Own classes (`UnreadableBackupKindsTests`, `RestoreWholeCourseContractTests`, `ContractTests`, `OneSectionRestoreContractTests`, `WholeCourseRestoreSmallBackupTests`, `BackupDoorTests`, `SharedMediaRestoreTests`, `MenuSectionRestoreTests`, `SectionRestoreTests`) plus all 83 other source-scan classes: 1274 of 1275 at cbca143e2; the one red, `RestoreWholeCourseContractTests.AnArchivedCourseWhoseSettingsDoNotReadIsRefused` (`Assert.Throws` of the exact type met the new kind), now `ThrowsAny` and the old sentence letter for letter; that class with the two new-test classes 167 of 167 at the head. The first run at 8ac8e0590 built the app (exit 0); the later two had `FETCH-RUNTIME-EXIT 1` and `BUILD-APP-EXIT 1` with no error line, on unchanged product code (VM fetch, not the change); the clerk's proof rebuilds.

## Must-fail rows

`vm-tools/guest/912-n1w-mustfail.json`, 4 rows, every `find` once at head (checked by script): (1) (a) back to a plain refusal; (2) the title choice drops the three; (3) the list's own sentence becomes (c); (4) Restore from Archived loses its old words for (b). Not run.

## HIG

Alerts (read live 2026-12-12): "If the title is a complete sentence, use sentence-style capitalization and appropriate ending punctuation." "keep it as short as possible, using complete sentences, sentence-style capitalization, and appropriate punctuation." Russell's title and messages unchanged; the existing alert, OK alone, no invisible control.

## For documentation 12

Restore from Backup… and Restore Section N say "This backup could not be opened." with one of three messages for a backup holding no copy of the course, with unreadable course settings, or with an unreadable picture list; told apart by the failure's kind in `AlertForARefusedRestore`; Restore from Archived keeps the archive's sentences.

## Set aside

none

## Parked

- Same as night-1's: a backup holding exactly one folder of another course is taken by the fallback, not refused as (a).

## Self-check

1 one invariant; 2 tests first ac60d3152, red listed; 3 own and source-scan classes only, VM A; 4 four rows, finds unique, not run; 5 C# follows its files; 6 no interim state; 7 contract keys pinned; 8 Set aside: none.
