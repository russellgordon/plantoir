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
