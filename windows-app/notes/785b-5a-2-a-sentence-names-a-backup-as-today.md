# 785b-5a-2 (#785): every sentence that names a backup's file names it as it reads today

Branch `issue/785b-5a-2-a-sentence-names-a-backup-as-today`, stacked on 5a-1 (bd15f469a). Touches `contracts/`: both gates, batch B.

## For PROGRESS

- `BackupItem.nameAsShown(_:)` (`nonisolated static`): a small name (by `SharedMediaStore.isSmallBackupName`) loses `SharedMediaStore.smallBackupEnding` before `.zip`; any other name is unchanged. `BackupItem.from` now reads its name through it, so there is ONE way of taking the ending off (5a-1's `dropLast` in `from` replaced).
- 11 sentence sites call it, each inside its builder: `StartOfYearWording` `undoAvailable`, `writeFailed`, `restoreOffer`, `undoLeftSome`, `backupHoldsIt`; `CopyPageWording.theBackupTaken`; `AssistWording` `thePlaceForTheCopyIsStillTaken`, `theCopyCouldNotBeMadeHidden`, `backedUpCourse`; `AssistSectionRestore.Problem.unreadableBackup`'s `errorDescription`; the inline start-of-year `detail` in `AssistToolRunner` ("The course was backed up first, as “…”").
- No template changed; `contracts/assist-wording.json` byte for byte the same after `Plantoir --write-contracts` (only `course-management.json` in `git status`).
- Contract: `backups.sharedMedia.shownNameCases` (five: menu small, assistant small, before-an-action small, `-2` menu small, a whole name unchanged) and `shownNameWhy`. AUTHORED.
- Doc 09, "Small backups", "Where and what" bullet: one sentence.

## For documentation 12

Windows' sentences that name a backup's file fill it with the name `backups.sharedMedia.shownNameCases` gives (the small ending off; a whole name unchanged); the trail keeps the real name. Windows grep: no Windows file reads `shownNameCases` (`grep -rln shownNameCases windows-app`: empty). No Windows file changed.

## HIG

"Writing" read live (developer.apple.com, 2026-12-06). The result follows "Create a list of common terms, and reference that list to keep your language consistent" and "Consistency builds familiarity": a backup is called by the same name in every sentence, the name it has always had, and "avoiding jargon": no word of the mechanism reaches a teacher.

## Every site (sentence, trail, identifier)

From `grep -rn "lastPathComponent" mac-app/QuartzTeachers | grep -i backup` plus the builders' callers.

Sentences (through `nameAsShown`, inside the builder):
- `StartOfYearWording` undoAvailable / writeFailed / restoreOffer / undoLeftSome / backupHoldsIt (callers: `StartOfYearSheet.swift` 165, 208, 294, 508, 537; `AssistToolRunner` writeFailed; `StartOfYearPreparation` 233, 250).
- `CopyPageWording.theBackupTaken` (caller `CopyPageResultView` 117, fed by `CopyPageSheet` 558).
- `AssistWording.thePlaceForTheCopyIsStillTaken`, `theCopyCouldNotBeMadeHidden` (callers `AssistToolRunner` 4368, 4469), `backedUpCourse` (caller `AssistToolRunner` 6127, and `AssistContract` 232 with a sample whole name).
- `AssistSectionRestore.Problem.unreadableBackup` (thrown at 248, 255): its `errorDescription` shows the name, so the same.
- `AssistToolRunner` inline start-of-year `detail` (was 3288).

Trail lines (real name kept): `AssistToolRunner` 2017, 2023 (`assistantBackedUpLine`, `sectionMenuBackedUpLine`), 3275 (`sectionMadeReadyLine`), 7082 (`HowITeachPage.trailLineForAWrite`); `AssistSectionRestore` 171 (`trailLine`); `StartOfYearPreparation` 220, 257, 274, 292; `UnitWordRenameSheet` 293, 313, 326 (all three are `ActivityTrail.note` lines); `ReferenceReplacer` 527 (`describe` goes only to `failureTrailLine`'s detail), 584/626 and 990 (trail lines).
Identifiers (real name kept): `WorkspaceModel` 2865, 2880, 2912, 2935, 3225 and `WholeCourseRestore` 333 (`backupFileName` to the restore and the store, which names the backup by `{CODE}`/`{WHEN}`); `ReferenceReplacer` 1089 (`backupThatHolds`, a trail line's value); `StartOfYearPreparation` 86 (`backupFileName`, a value handed to the sheet's builders, which apply the function themselves); `BackupItem` 195, 262 (the parser and `isSmall`).

## Must-fail lines

Log: `windows-app/notes/785b-5a-2-mustfail.log`. 4 of 4 red, each restored byte for byte.
- M1 (`nameAsShown` returns its argument): `testEverySentenceNamesASmallBackupAsItsWholeTwin` names each builder (e.g. `AssistWording.backedUpCourse`, `AssistSectionRestore.Problem.unreadableBackup`), the contract cases fail, and 5a-1's `testTodaysParserListsASmallBackupAsItsWholeTwin` goes red too, since `from` reads through the same function (54 failures).
- M2 (`theBackupTaken` stops calling it): `SharedMediaContractTests.swift:452 ... CopyPageWording.theBackupTaken: A copy of ICS3U from before this is saved as ICS3U_backu…`, and every `shownNameCases` small case (15 failures).
- M3 (everything after the stamp dropped): `SharedMediaContractTests.swift:471 ... ("ICS3U_backup_2026-12-06_101500.zip") is not equal to ("ICS3U_backup_2026-12-06_101500-2_men…` and the maker cases (18 failures).
- M4 (`assistantBackedUpLine` given the shown name): `StartOfYearTests.swift:420 ... testTheAssistantIsToldASmallBackupsNameAsItsWholeTwin : XCTAssertTrue failed` (the trail does not name the real file). The assertion was in the test from the tests-first commit.

## Runs

- Tests first (2e6be81e9) on the base: compiled; SharedMediaContractTests + the new StartOfYearTests test: 17 tests, 33 failures, every one in the new tests. Quoted: `SharedMediaContractTests.swift:454: ... testEverySentenceNamesASmallBackupAsItsWholeTwin : XCTAssertEqual failed: ("Backed up ICS3U to ICS3U_backup_2026-12-06_101500_menu-s…`; `SharedMediaContractTests.swift:452: ... AssistSectionRestore.Problem.unreadableBackup: The copy sa…`; `SharedMediaContractTests.swift:465: ... testEveryShownNameCaseIsWhatTheContractSays : XCTUnwrap failed ... No shownNameCases`; `StartOfYearTests.swift:418` and `:419` (`detail` names the small file). The trail assertion (`:420`) is green on the base, as it should be. The contract test compares through `CopyPageWording.theBackupTaken` in the tests-first commit; `BackupItem.nameAsShown` is called by name only in the implementation commit (one line).
- The start-of-year `detail` is driven through `AssistToolRunner` by injecting `backUpACourse` (already a `var`), no new plumbing: `StartOfYearTests.testTheAssistantIsToldASmallBackupsNameAsItsWholeTwin`.
- Implementation (03b7ed97d): SharedMediaContractTests, BackupTests, StartOfYearTests, StartOfYearRestoreOfferTests, CoursePageCopyTests, SharedRulesContractTests, RestoreRecoveryTests, and the classes that pin a touched builder or read `assist-wording.json`: AssistSectionRestoreTests, DuplicateAsNextClassTests, BackupSpaceTests, ClassPlanningContractTests, AssistContractTests, AssistToolRunnerTests, ClubNounTests, MenuVoiceTests, NextClassUnitsTests, PreviewWhileDeployingTests: 468 tests, 0 failures.

- `origin/dev` merged before the last step: already contained (`git merge origin/dev`: "Already up to date"), so no merge commit; the 468-test run above is on the final code (the must-fail runs restored every file, `git diff` empty after each).

## Left for the next piece

- Writing small copies (5b); restoring them (6a to 6d).

## Parked

- A backup renamed by hand in Finder to an upper-case `.ZIP` small name is not small by the store's rule, so a sentence would show its ending. Reached only by renaming in Finder. Build nothing?

## For the director

Self-check:
1. Tests-first commit compiles and was seen red; failing lines quoted under "Runs". Yes.
2. Every site from the grep classified above; every sentence site goes through `nameAsShown`; no trail line or identifier does. Yes.
3. No template changed; `git diff contracts/assist-wording.json` empty after `--write-contracts`. Yes.
4. One rule: `grep -rn "shared-media" mac-app/QuartzTeachers` finds the ending spelled only in `SharedMediaStore.swift` (the other hits are the store folder `.shared-media`, temp file names and trail comments). Yes.
5. HIG "Writing" read live; named under "HIG". Yes.
6. House style over the new lines: no GCD, map, filter, reduce or `$0`; no new type authored. Yes.
7. No Windows file changed; no edge case built. Yes.

## Fix 1 (review 1 of 4, 5a-1 and 5a-2)

Commits: tests first e53be0d26 (compiled; red on base b4b96a81e: 21 failures, every one in the new tests), fix 9a6f27a33.

- **M1 fixed.** The six refusal builders in `ReferenceImportWording` (`zipCouldNotBeOpened`, `zipIsNotSafeToOpen`, `zipHoldsSeveralCourses`, `zipIsFarLargerThanACourse`, `zipNeedsMoreRoom`, `zipHoldsNoCourse`) apply `BackupItem.nameAsShown` inside the builder, so `ReferenceZipSource.openNow`'s `zipName` and `sentence(for:zip:unpackedBytes:)` need no change; `ImportCoursesForReferenceSheet` 366 shows `Text(BackupItem.nameAsShown(chosenURL.lastPathComponent))`. Placed in the builders rather than carried in `ReferenceImportRequest` because `nameAsShown` leaves every name that is not a small backup's unchanged, so a zip chosen in the Open panel keeps its name exactly as today (tested with `Last year's ICS3U.zip`), and one place is the rule. The trail (`zipTrailLine(zip: chosenURL…)`, `ReferenceImporter`'s `from:` lines 157 to 919 and `ReferenceReplacer`'s `source`, all trail only) keeps the real name. Templates unchanged (`ReferenceCreationTests` pins them with `{zip}`, green).
- Tests: `SharedMediaContractTests.testEveryImportRefusalNamesASmallBackupAsItsWholeTwin` (each builder, small, whole and elsewhere names), `testAnImportFromASmallBackupIsRefusedByItsWholeTwinsName` (drives `ReferenceZipSource.openNow` on a small-named file that is not a zip, and on one from elsewhere), `testTheImportSheetShowsTheChosenZipByItsShownName` (code-line scan of the sheet: every `Text` reading `chosenURL` goes through `nameAsShown`; exactly one found).
- **L1 fixed.** `BackupTests.testEveryActionsCopyIsPlantoirsOwn` reads code only (`codeWithoutComments`, everything from `//` dropped) and looks for `.beforeAnAction`; `StartOfYearSheet.swift` is dropped from its list (it forwards the occasion; pinned by `StartOfYearTests`' `OccasionsAsked` behaviour test). Green on the base, as the code was right; its must-fail is below.
- **L2 fixed.** `CourseArchiver.pruneBackups` comment: "before an action it took for them (getting a course ready for a new year, renaming the unit word, replacing a reference course, Copy a Page; 785b-4)", no longer "before adding a section". Comment only, no test.
- **L3.** One line added to piece 8's row in `vm-tools/briefs/2026-12-06-785b-ORDER.md` (vm-tools eb5c76d, pushed).

### Every other site checked (by how the value flows, not by the word "backup")

Origins of a backup's file name: `BackupItem.fileURL` (the list), the URL `CourseArchiver.backUpCourse` returns, and the Import chooser. Every reader:
- Sentences already through `nameAsShown` (5a-2): the eleven builders and `AssistToolRunner` 3288; the assistant's 4368, 4469, 6127, 7082 reach builders or the trail.
- Import for Reference: the six builders and the sheet's reading view, now through it. `SidebarView` 221 (backup row) and 268 (archive row: archives are never small) are the only entry points besides the chooser at the sheet's line 50.
- Trail or identifiers only: `WorkspaceModel` 2865 to 3225 (`backupFileName` to restore and store), 3069, 3097, 3752 to 3777 (`trailLine(for deletion:)`); `CourseRestorer` 218 to 729 (paths); `AssistSectionRestore` 172; `UnitWordRenameSheet` 293, 313, 326; `CopyPageSheet` 558 (feeds `theBackupTaken`, which applies it); `ReferenceImporter` 157 to 919 and `ReferenceReplacer` 623, 646 (trail).
- Views scanned for `lastPathComponent`, `fileName`, `chosenURL`, `zipName` in a `Text`, alert or label: `SectionScheduleSheet` 197, 310 (a timetable file), `AgentGuidanceSheet` 55, 58 (agent files), `WorkspacePickerView` 66 (the working folder), `FolderActions` 107 (pages), `CoverageTabView` 92: none can hold a backup. No accessibility label shows a file name (`importBackupForReference-\(item.id)` is an identifier, not read aloud).
- **Two sites that show the SYSTEM's own error text, which can name the real file** (not fixed; each belongs to a later piece's door, and the text is the system's, not a Plantoir sentence): `WorkspaceModel` 3731 (`"… could not be deleted: \(deletion.failed[0].reason)"`, the reason is `removeItem`'s `localizedDescription`, which quotes the file name; piece 8's delete door) and `CourseRestorer` 1460 (`archiveUnreadable(reason)` from `ditto`'s stderr, which starts with the zip's path; a restore of a small backup, pieces 6a to 6c). Also `WorkspaceModel` 2493 and 2970/3253 show `error.localizedDescription` of a backup or restore that failed, which can carry a path the same way. For the director.
- No scan test for the general rule: a name reaches a sentence through variables of any name (`zipName`, `chosenURL`, `backupName`, `reason`), so a line scan either needs an allow-list of every non-backup `Text(… lastPathComponent)` (brittle) or misses the flow, as the review showed of 5a-2's own grep. The rule is held where the name meets a sentence: inside every builder, plus the one scan of the import sheet's `Text`.

### The question: Import for Reference on a small backup

Imports WITHOUT its pictures: `ReferenceZipSource.openNow` (`Models/ReferenceZipSource.swift` 231 to 311) unpacks the zip as it is and asks the store nothing, so the course comes in with Media's pictures missing, no refusal. No small copy exists until 5b writes one, and ORDER piece 6d (batch gate C) puts Media back from the store or refuses; nothing a teacher can reach before then.

### Fix-1 must-fail (log: `785b-5a-2-mustfail.log`)

All three in one build (each fails a different test), restored byte for byte from copies, `git diff` empty after.
- F1: `zipHoldsNoCourse` stops calling `nameAsShown`: `SharedMediaContractTests.swift:498/499/500 … testEveryImportRefusalNamesASmallBackupAsItsWholeTwin … zipHoldsNoCourse`. RED.
- F2: the sheet's `Text(chosenURL.lastPathComponent)` restored: `SharedMediaContractTests.swift:556 … ImportCoursesForReferenceSheet.swift:366 shows the chosen file's real name`. RED.
- F3 (L1): `UnitWordRenamer` passes `.teacherPressedBackUp // was .beforeAnAction` (the word left in a comment): `BackupTests.swift:457 … UnitWordRenamer.swift does not say its copy is saved before an action` (the old scan passed this), and `BackupTests.swift:416 testOnlyThePressedBackUpIsTheTeachersOwnCopy`. RED.

### Fix-1 runs

Red: `.dd/run-fix1-red.log` (SharedMediaContractTests + BackupTests: 35 tests, 21 failures, all new). Green: `.dd/run-fix1-green.log`, 26 classes (5a-2's 17 plus CourseArchiverTests and the import sheet and wording classes: ObsidianAddOnsTests, OlderLayoutImportTests, QuartzCheckoutImportTests, ReferenceCreationTests, ReferenceImportTests, SheetTitleScanTests, UndoWriterScanTests, WorkLeaseLivenessTests): 588 tests, 0 failures.

### Parked (fix 1)

- A zip from elsewhere whose own name ends `_shared-media.zip` would be shown without that ending. Reached only by naming a zip that way by hand. Build nothing?
