# 785b-7, Windows: no backup shows a size (#912)

Brief: `vm-tools/briefs/2026-12-07-windows-no-backup-shows-a-size.md` (with its "Added 2026-12-07: the reference doors" section), under the writer rules `2026-12-07-873-WRITER.md`. Ruling: Russell, 2026-12-07, "Don't show backup sizes at all. Remember the Time Machine model: don't expose complexity that doesn't help the user."

## Base

`origin/issue/785-mp3-the-backup-could-not-be-saved` at 438ea2de5, as the director named (it holds the Mac's 785b-7, its lows and review-2 fixes, and MP2/MP3). `origin/dev` is already an ancestor of that head: nothing to merge. Branch `issue/785b-7-windows-no-backup-shows-a-size`, worktree `wt-785b-7-windows`.

Where the brief and the head differ (followed the head, or the facts on it):
- The brief names `origin/issue/785b-7-no-backup-shows-a-size` as the base; the director named the MP3 head. Used the director's.
- Test 3's token `together"` also matches File Explorer's `"reveal together"` record in `Views/FolderActions.cs:55`, which is not a size. The scan uses `} together"` (the end of the old `{…Describe(…)} together"` clause) instead; every other token is the brief's.
- The brief puts test 1 in `BackupsContractTests`; the old trail tests it changes (278, 312) are in `BackupDeleterTests` in the same file. Test 1 is in `BackupsContractTests` as named; `BackupDeleterTests` is run too.
- The Mac's lows note (`785b-7-lows.md`, "For the Windows twin") says Windows owes the MB out of `AssistWorkspace.MenuBackedUpLine` and the assistant's backup line. Done here, so the Windows lines match what the Mac now writes. The reference import's trail line also carried a size (`({size} in {s} s)`); the Mac's names none, so Windows' now says only the seconds.
- The reference doors section removes `importing.wording.rule`'s sentence marking `courseSummary`/`copiedSoFar` as Windows only; the Mac's `NoBackupShowsASizeTests.testTheContractCarriesNoReferenceCourseSize` asserted that sentence. Its last assertion now checks that neither key is in `importing.wording` (one Mac test file beyond the brief's four lines; no Mac product file beyond them).

## Guidance read

Microsoft, "List view and grid view" (https://learn.microsoft.com/windows/apps/design/controls/listview-and-gridview, read live 2026-12-08): ListView "works better for items that have text as a focal point"; Extended selection as used. The page also says "If you need to display collections in multiple columns or in a table-like format, you should *not* use ListView. Instead, consider using a DataGrid control." All Backups was already a ListView with a column grid before this piece; the brief allows no new control, so it stays (parked below). No new control, sentence or column; no invisible control.

## Places removed (all in 3e626d0ec; tests first 491750379)

- W1: the Backups group's tooltip ("4 backups take 29.3 MB together.", "N not counted: …"): `MeasureBackupSizes`, `BackupsSummarySentence` and `_backupSizeGeneration` gone; nothing measures after a reload.
- W2: each backup row's tooltip is its subtitle only, as made; `SidebarRow.Tooltip` is now a plain init property (nothing sets it later).
- W3: All Backups' summary sentence gone.
- W4: All Backups' course lines gone.
- W5: the "take space in your {service} storage" sentence gone.
- W6: the Size column, its cell and tooltip, and its sort button gone; `widths` is `{ 80, 200, 150 }`; `AllBackupsOrder.Column` is `{ Course, Made }` and `Sorted` takes `IReadOnlyList<BackupItem>`. `MinWidth` stays 520: the three columns, two gaps and the rows' padding still need about that, and the dialog's buttons sit under it.
- W7: `ConfirmDeleteBackups` lost its `sizes` parameter and the ", … together" clause.
- Trail: `BackupDeleter.TrailLine(outcome, madeByOtherSessions)` (no `sizes`); the single delete no longer measures its zip. `ActivityTrail.Event.BackupsDeleted`'s comment reworded.
- `BackupSizes.cs` (with `MeasurementGeneration`) deleted; `AssistWording.BackupSizeCouldNotBeRead` and `BackupSizeCouldNotBeReadShort` deleted.
- Trail lines (lows note): `MenuBackedUpLine` lost its `megabytes`; the assistant's "backed up the course as" line lost its MB; the reference import's line lost its size.
- Reference doors: Import for Reference's rows say `ReferenceImport.CourseSectionsAndPages` (`importing.wording.courseSectionsAndPages`); the copy dialog shows the bar only (no `copiedSoFar` line); `CourseSummary`, `CopiedSoFar` and their wording entries gone. Windows has no Replace a Reference Course door yet (#826), so there is nothing to change there.
- Tests removed with the code: `CourseManagement_Backups_SizeCases`, `TheSizeWordingIsTheContracts`, class `BackupSizesTests`, `MakeFile` and its `DeviceIoControl` (only the size case used them), `AllBackupsOrderTests.BySize_…` and the Size rows of the other order tests (rewritten with Course).

## Checked, no size

The single delete question; the restore questions; the Archived rows; `ReferenceImport.Size` stays for `RestoreWholeCourseWording`'s disk-room sentence (a free-space check, not a backup's size). `ReferenceImport.Found.ByteCount` stays (read by `ReferenceImportTests`' timing line).

## Contract and Mac lines

- `course-management.json`: `backups.sizeCases` removed; `backups.note` loses "and how the space they take is counted", the Windows-only sizeCases sentence and the byte-formatting sentence (it described only sizeCases).
- `assist-wording.json`: `backupSizeCouldNotBeRead`, `backupSizeCouldNotBeReadShort` removed, in the same commit as the Mac's `AssistWording.backupSizeCouldNotBeRead`/`…Short` and their two lines in `AssistContract.wording()`.
- `shared-rules.json` → `referenceCourses.importing.wording`: `courseSummary` and `copiedSoFar` removed; `rule` now ends "a row says courseSectionsAndPages, on both apps."; `machineryCheck`'s size sentence now "No sentence names a course's size, on either app (785b-7)."
- `NamedGapLedger`: `Reason785` and its `courseSectionsAndPages` entry removed.
- Documentation: 09 (three sentences now past), 12 (the 785b-7 owed item and the section "Backups: no size shown, and deleting several"), `contracts/README.md` (the backups row notes sizeCases' removal).

## Runs

VM B (Windows 11 B), `winvm.sh suite unit`, own classes only:
- Tests first, 491750379: UI test project built (0 errors); BackupsContractTests, AllBackupsOrderTests, NoBackupShowsASizeTests: 4 of 13 failed, exactly the four new tests (red).
- Code, 3e626d0ec: UI test project built (0 errors); BackupsContractTests, BackupDeleterTests, BackupSizesTests (no longer exists: 0 tests), AllBackupsOrderTests, NoBackupShowsASizeTests, DoorCourseHoldTests, NamedGapLedgerTests, UndoWriterScanTests, AssistTests, DialogTitleScanTests, UndoOpKindsContractTests, SubjectMenuLayoutContractTests, ReferenceImportTests, SectionMenuServerTests: 166 of 167 passed; the one failure was `ReferenceImportTests.EverySentenceIsTheContracts`'s floor (24 compared against a floor of 25, because two sentences left the contract and one came out of the ledger). Floor lowered to 24 in 201282a91; ReferenceImportTests then 21 of 21.

Mac, `xlock.sh`, own derived data (`.dd`), at 3e626d0ec: `AssistContractTests` and `NoBackupShowsASizeTests`, 21 tests, 0 failures.

## Must-fail rows

`vm-tools/guest/785-no-size-w-mustfail.json` (not run; the clerk runs them). Each `old` checked with `grep -cF`: R1 1, R2 1, R3 1, R4 1. ASCII only.
- R1: `TrailLine` appends ", 1 KB together": turns `BackupsContractTests.TheTrailLineNamesNoSize` red.
- R2: `Column { Course, Made, Size }`: turns `AllBackupsOrderTests.ThereIsNoSizeColumn` red.
- R3: the header gains `("Size", AllBackupsOrder.Column.Made, 3, "allBackupsSortSize"),`: turns `NoBackupShowsASizeTests.NoScreenNamesABackupsSize` red.
- R4: `"sizeCases": [],` before `"deleteCases"`: turns `NoBackupShowsASizeTests.TheContractCarriesNoBackupSize` red.

## For documentation 12

Written (section "Backups: no size shown, and deleting several (#283; sizes removed by 785b-7)").

## Parked

- Microsoft's list-view page says a table-like, multi-column collection should use a DataGrid, not a ListView; All Backups has been a ListView with columns since #283. Keep it, or open a piece to move it to a DataGrid?
- An older trail file still holds "backups deleted" and "backed up the course as" lines with sizes; left as it is (as on the Mac)?

## Self-check

1. Tests-first commit 491750379 built in VM B (app, tests and UI test project: Build succeeded, 0 errors) and seen red (4 of 13 failed: the four new tests) before the push.
2. `git grep` for `BackupSizes|BackupSizeCouldNotBeRead|backupSizeCouldNotBeRead|sizeCases|allBackupsSortSize` over windows-app, mac-app/QuartzTeachers, contracts (notes excluded): only the new tests' own tokens (`NoBackupShowsASizeTests.cs`) and `shared-rules.json`'s `importing.zips.sizeCases` (the import's zip-size check, a different list, out of scope).
3. No new string a teacher reads.
4. Must-fail rows ASCII, each `old` once (above).
5. Mac `AssistContractTests` and `NoBackupShowsASizeTests`: see Runs.
6. No timed wait, no interim sentence.

## Review fixes (2026-12-08, review `2026-12-08-785b-7-windows-review.md`)

Tests first daad1d0aa (built in VM B: test project built; the app build stopped on #965's runtime check, refetched with `refetch-runtime.ps1`); fixes be107a5c8 and after.
- M1: `NoBackupShowsASizeTests` gains `NoTrailLineNamesASize` (exact `MenuBackedUpLine` ending "(2.0 s)", and a scan of every `ActivityTrail.Note(`, `TrailLine(` and `MenuBackedUpLine(` statement in `AssistWorkspace.cs` and `ReferenceImport.cs` for ` MB`, `KB`, `Size(`, `bytes`, `together`) and `TheImportSaysNoSize` (no `courseSummary`/`copiedSoFar` key and no `{size}`/`{copied}` in `ReferenceImport.Wording`); the screen scan gains `CourseSummary`, `CopiedSoFar`, `ReferenceImport.Size(`.
- L1: a backup row is made again when its tooltip changes, as the Archived rows are (`SidebarPane.xaml.cs`).
- L2: `ActivityTrail.cs`' `AssistantBackedUpACourse` and `SectionMenuBackedUpACourse` comments, and `AssistantBackup`'s, say no size.
- L3: `ReferenceImport.cs` discards the byte count (`var (made, _)`) with a comment saying why.
- L4: `contracts/README.md` backups row re-derived: `pruneCases`, `deleteCases`, 5 + 3; the 2026-09-25 paragraph notes sizeCases' removal.
- L5 (file name) and L6 (the import's seconds) left, as directed.

Must-fail rows added to `vm-tools/guest/785-no-size-w-mustfail.json` (ASCII, each `old` counted once): R5 Section menu line gains "1.0 MB" and R6 the assistant's line gains "(1.0 MB)" and R7 the import trail gains `Size(1000)`: `NoTrailLineNamesASize` red; R8 the import row gains `ReferenceImport.Size(1000)`: `NoScreenNamesABackupsSize` red; R9 `ReferenceImport.Wording` gains `"courseSizeOnWindows" = "{size}"`: `TheImportSaysNoSize` red.

Runs, VM B (`vm-tools/guest/785b7fix-classes.ps1`), at 8088753f3: app (Debug and Release), UI test project and tests built, 0 errors; NoBackupShowsASizeTests 4/4, SubjectMenuLayoutContractTests 7/7, DialogTitleScanTests 7/7, UndoWriterScanTests 5/5, NamedGapLedgerTests 8/8, ReferenceImportTests 21/21 (52 of 52). The new guards are green on this branch because the sizes are already gone; their red is the must-fail rows R5 to R9, for the clerk.
