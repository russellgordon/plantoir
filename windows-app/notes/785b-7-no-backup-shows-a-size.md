# 785b-7 (#785): no backup shows a size

Branch `issue/785b-7-no-backup-shows-a-size`. Ruling: Russell, 2026-12-07, "Don't show backup sizes at all. Remember the Time Machine model: don't expose complexity that doesn't help the user. That info is not useful to the user." (ORDER, "RULINGS, 2026-12-07", 1.)

## For PROGRESS

Mac: no backup shows a size anywhere: no Size column, no summary above All Backups' table, no total beside Backups in the sidebar, no size in a row's tooltip, the backup's pane, either delete question or the "backups deleted" trail line, and nothing measures the backups. `BackupSizes.swift` deleted.

## For documentation 12

Added 2026-12-07, the reference doors: Windows removes the course size from Import for Reference's rows (says `importing.wording.courseSectionsAndPages`, held open in `NamedGapLedger` under #785 until then) and the `copiedSoFar` line from its copy, then removes `courseSummary` and `copiedSoFar` from the contract (said on Windows only since this piece, marked in `importing.wording.rule`). Windows does not ask Replace's question yet, so `replacing.wording.beingReplacedValue` ("{sections}, {pages}") reaches it with #826. Line added to `vm-tools/briefs/2026-12-07-windows-no-backup-shows-a-size.md` (vm-tools da5f424).

Owed by Windows (twin piece `2026-12-07-windows-no-backup-shows-a-size.md`): Windows shows no backup size either. It removes `backups.sizeCases` from `contracts/course-management.json`, the two `assist-wording.json` keys `backupSizeCouldNotBeRead` and `backupSizeCouldNotBeReadShort`, and the Mac's two kept constants (`AssistWording.backupSizeCouldNotBeRead`, `backupSizeCouldNotBeReadShort`, and their two lines in `AssistContract.swift`), then regenerates `assist-wording.json` on the Mac. Windows tests that read a key kept for it (unchanged by this piece): `BackupsContractTests.CourseManagement_Backups_SizeCases` (`sizeCases`) and `BackupsContractTests.TheSizeWordingIsTheContracts` (the two wording keys). No Windows test reads a key removed here (`sizeIsLogical`, `sizeIsLogicalWhy`, `keptFoldersCounted`, `keptFoldersCountedWhy`, `restoreWholeCourse.wording.keptFoldersTake`): only a comment in `windows-app/Plantoir.Core/Models/BackupSizes.cs` names `backups.sizeIsLogical`. `documentation/12-windows-app.md` 7098 still describes Windows' size display; the twin rewrites it.

## Base

`origin/day07/integration-mac-1` at 953673769 (`git merge-base --is-ancestor 953673769 origin/dev` failed: not in `dev`). `origin/dev` merged in before the last run: already up to date (no commits on `origin/dev` or the base that the branch lacks).

## HIG read

Read live on 2026-12-07 (the pages' JSON at developer.apple.com):

- "Lists and tables", macOS: "When it provides value, let people click a column heading to sort a table view based on that column." Decided: Course and Made stay sortable, Made By stays unsortable, nothing new is sortable; the Size column, whose value is gone, goes with its sort. Content: "Keep item text succinct so row content is comfortable to read." Decided: the three columns keep no set widths and share the room.
- "Sidebars": "If you need to include two levels of hierarchy in a sidebar, use succinct, descriptive labels to title each group. To help keep labels short, omit unnecessary words." Decided: the Backups group's title is "Backups" alone, written as Archived's header is (`Text("Backups").accessibilityIdentifier("backupsGroup")`).

- Reference doors (Russell's ruling 4): the import sheet's rows and the Replace question's "Being replaced" row lose only the size. "Lists and tables", read live 2026-12-07: "Keep item text succinct so row content is comfortable to read." Decided: the row keeps code, name, sections and pages and drops the size; the copy keeps its bar and its "Copying …" line and drops the byte count; no row, column or control added.

No new control, sentence, column or alert; no invisible control. The one new contract key, `courseSectionsAndPages`, is the old row's own pattern without `{size}`, so the Mac's sentence stays in the contract.

## Places removed

All in the code commit aa5f51ffe unless named.

- S1 `AllBackupsView` Size column, cell and tooltip.
- S2 to S7 `AllBackupsView.spaceSummary` (total, kept folders' line, unsized line, course lines, sync sentence, "Working out…"), `courseLine`, `unsizedLine`; the table is the pane's first element.
- S8 `SidebarView` header total and `BackupsSectionHeader`; the header is `Text("Backups")` with `backupsGroup`.
- S9 `SidebarView.backupHelp(for:)` returns the subtitle.
- S10 `SidebarView.singleBackupDeleteMessage` loses "It takes …".
- S11 `MainWindowView.backupSizeClause(for:)` and its use.
- S12 `WorkspaceModel.deleteConfirmation` loses `sizes:` and "It takes" / "Together they take".
- T1 `WorkspaceModel.trailLine(for:)` loses `sizes:` and the size.
- Machinery: `backupSizes`, `backupsMeasured`, `keptFolderSizes`, `backupSizeMeasurementsStarted`, both `startMeasuringBackupSizes()` calls, `backupSpace`, `shortSizeDescription`, `sizeDescription(of:)`, `startMeasuringBackupSizes`, `measureBackupSizes`, `beginMeasuringBackupSizes`, `finishMeasuringBackupSizes`; `Models/BackupSizes.swift` (whole file); `BackupRow.bytesForSorting`, `sizes:` and the header comment; `RestoreWholeCourseWording.keptFoldersTake` (it fed only S3); a comment in `SharedMediaSweeping.swift` that named `BackupSizes`.
- H1 to H4 `help/pages/backups.md` and the control `allBackupsColumnSize` in `help/controls.json`, same commit as the column.
- Contract: `sizeIsLogical`, `sizeIsLogicalWhy`, `keptFoldersCounted`, `keptFoldersCountedWhy`, `restoreWholeCourse.wording.keptFoldersTake` removed; `backups.note`, `knownLimits[0]`'s last sentence and `shared-rules.json`'s "backups deleted" `carries` changed as the brief says; `contracts/README.md`'s coverage row for `backups` no longer says the space is counted.
- Tests: `BackupSpaceTests` six measuring tests removed, the confirmation and trail tests keep holds and names only; `BackupRowSortTests` becomes `testTheTableOpensNewestFirstAndSortsByCourseAndMade` (with Made ascending); `AccessibilityTreeTests.testTheBackupsTotalKeepsTheSidebarsMargin` removed; `CourseManagementContractTests` loses the `sizeIsLogical` assert and `testTheSizeCasesAreCountedAsTheContractSays`; `RestoreWholeCourseContractTests` loses the `keptFoldersTake` assert and checks a kept folder locally (a folder, never a link); `DoorCourseHoldTests` drops `sizes: [:]`; `ContainerIdentifiersUITests.testTheBackupsHeaderKeepsItsTotalsIdentifier` and its class-comment sentence removed (UI class: not run here, the gate runs it).
- Doc 09: section renamed "Backups: deleting several (#242)"; the space paragraphs are one paragraph "No backup shows a size (785b-7)" plus an "All Backups" paragraph without sizes; `sizeCases` line; kept folders counted nowhere; `backupsTotal` closing sentence.

## Reference doors (ruling 4), second round

All in one code commit after tests-first ec9320000. Four places removed: (1) `ImportCoursesForReferenceSheet` row summary's size (now `courseSectionsAndPages`); (2) the sheet's copy line `copiedSoFar` ("489 MB of 489 MB") under the bar; (3) `ReferenceReplaceWording.beingReplacedValue`/`rows` lose `size:` (the Replace question's "Being replaced" row, also reached by the assistant through the same `ReferenceReplacer.offer`); (4) Help: `import-for-reference.md` step 3 and `replace-reference-course.md`'s Being replaced line. Measuring code removed: `ReferenceImportWording.courseSummary`, `copiedSoFar`, and the size line in `ReferenceReplacer.offer`. Stays (a rule or a record, not shown as the course's size): `ReferenceImportWording.size` for `zipNeedsMoreRoom` (free space) and Copy a Page (another door); the progress bar's bytes (the bar's value, no number shown); `ReferenceReplacer.counting`'s bytes for the "replaced" trail line (a record of the write, not on screen). No tooltip or accessibility label carried a size (the row and the line were plain `Text`s). Contract: `courseSectionsAndPages` added; `beingReplacedValue` is "{sections}, {pages}" and `replacing.wording.rule` no longer explains `{size}` (no Windows file reads either); `courseSummary` and `copiedSoFar` KEPT, Windows only (Windows `ReferenceImportTests.EverySentenceIsTheContracts` compares them), marked in `importing.wording.rule`; `NamedGapLedger` gains one entry for `courseSectionsAndPages` (#785) so that Windows test stays green. Leftovers: `backups.teacherBackupsPrunedWhy` reworded (no test on either platform pinned the old words; doc 09 13891 and 14348 quote it as history and are left); `backups.md` front matter loses "disk space" and "storage" (nothing on the page is about them). Tests: `NoBackupShowsASizeTests` gains `testTheReferenceDoorsNameNoCourseSize`, `testTheContractCarriesNoReferenceCourseSize` and a `teacherBackupsPrunedWhy` assert; the Help test gains the keywords and the two reference pages. Doc 09: the import and Replace paragraphs say no size. Must-fail M6 to M9.

## Checked, no size

The Archived section and pane; the restore questions (`RestoreWholeCourseWording.confirm*`, `OneSectionRestore`); the assistant and MCP server (backup names only; no tool result carries a size); Import for Reference's and Replace's lists show the COURSE's size (parked by the brief, left as it is).

## What stays

Free-space checks (`WholeCourseRestore.spaceShortfall`, `sizeText`, `zipNeedsMoreRoom`); the shared Media store's accounting and trail; the saved copy's trail bytes; the two Windows-only wording constants, each marked "Said on Windows only; removed with 2026-12-07-windows-no-backup-shows-a-size."; `backups.sizeCases`.

## Must-fail rows

`windows-app/notes/785b-7-mustfail.md`, M1 to M5, for the clerk. Each anchor checked unique in its file.

## Runs

- Tests-first commit 5b358413a, on the base: `NoBackupShowsASizeTests` 4 of 4 red. Failing lines: "XCTAssertFalse failed - This deletes them for good — unlike removing a course, nothing is kept. Together they take 10 MB." (57, 58); trail 82 (no "deleted 1 backup of ICS3U: …" line; it carried ", 1.5 MB"); scan 137 (findings starting "SidebarView.swift:199 holds they take", "SidebarView.swift:241 holds BackupSizes", …); contract 152, 153, 156, 164 ("backups.sizeIsLogical is still in the contract", …, "The \"backups deleted\" line still carries a size"). Help test: both red ("the Backups page still says 'size'", `allBackupsColumnSize` present).
- After the code: the nine classes, 152 tests, 0 failures, `** TEST SUCCEEDED **` (NoBackupShowsASize 4, BackupSpace 9, BackupRowSort 1, CourseManagementContract 18, RestoreWholeCourseContract 8, AccessibilityTree 10, DoorCourseHold 23, AssistContract 12, SharedRulesContract 67). The UI target compiled in the same build.
- `/usr/bin/python3 -I -B help/build_help.py --check`: 0 failures, 3 warnings (all on other pages: start-of-year sentence length, `rollOverToANewYear`, `rollOverButton`). Every `help/tests/test_*.py`: OK (8 files).

- Reference doors round: tests-first ec9320000 seen red on the code before it (`testTheReferenceDoorsNameNoCourseSize` 191: "ImportCoursesForReferenceSheet.swift:480 holds courseSummary(", …; `testTheContractCarriesNoReferenceCourseSize` 208, 210, 215; `teacherBackupsPrunedWhy` 160; Help test 2 red). After the code: CourseManagementContract 18, FactsQuestion 3, NoBackupShowsASize 6, QuestionKeys 22, ReferenceCreation 14, ReferenceImport 33, ReferenceReplacer 22, SharedRulesContract 67: 185 tests, 0 failures. `build_help.py --check` 0 failures (the same 3 warnings, other pages); every help test OK. `origin/dev` merge: already up to date. `NamedGapLedger.cs` not compiled here (one `Owed` line and one reason, the shape of its neighbours): the Windows proof builds it.

## Self-check

1. Tests-first commit compiles on the base and was seen red: yes, lines above.
2. The grep over `mac-app/QuartzTeachers contracts` is empty; `BackupSizes.swift` is gone; `backupSizeCouldNotBeRead` appears only in `AssistWording.swift`, `AssistContract.swift` (each marked) and `contracts/assist-wording.json` (plus doc 09, doc 12, the GUI-IMPROVEMENTS history row and the new test's token list).
3. Nothing measures backups: `fileSize|attributesOfItem` in `WorkspaceModel.swift` and `Views/`: `WorkspaceModel.swift` 1974 (`removeStrayFile`: whether a stray file is already gone), `SectionDetailView.swift` 3353 (a built page's modification date). Neither is a backup's size.
4. `git diff` on `Views/` adds only the "Backups" header line and its identifier, plus rewritten comments, the shortened tooltip return and the detail sentence without its size clause.
5. `backups.sizeCases` and the two `assist-wording.json` keys are still there; no Windows file changed except these two notes files.
6. Help check clean, every help test green, the classes green.
7. No `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0` in added lines; `NoBackupShowsASizeTests` has its MARK sections.
8. No interim sentence in code, contract, Help or doc 09 beyond the Windows-only markers and `backups.note`; doc 09's "until 785b-7" is past tense history.

## Parked

- (The brief's own) Import for Reference and Replace show the course's size: settled by ruling 4 ('Remove it too.') and done in the second round.

## For the director

- `backups.teacherBackupsPrunedWhy` (contract, line 7) still says "so the space is shown and deleting old ones is made easy". The brief did not list it, so it is unchanged; it is now untrue of the Mac. One-line fix if you want it in this piece.
- `help/pages/backups.md`'s front-matter keywords still list "disk space" and "storage"; the brief keeps Help changes to H1 to H4 (piece 9 owns the rest).
