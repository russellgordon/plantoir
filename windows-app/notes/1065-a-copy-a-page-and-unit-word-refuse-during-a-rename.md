# 1065-a: Copy a Page into a course and Rename Unit Word refuse while a Rename folder holds that course (#1065)

Base `origin/dev` 45c54a98e (unmoved at the last run; no merge needed). Branch `issue/1065-a-copy-a-page-and-unit-word-refuse-during-a-rename`.

## Built

- `mac-app/QuartzTeachers/Views/CopyPage/CopyPageSheet.swift`: the deploy check left `refusal` for one static function, `CopyPageSheet.whyTheDestinationWaits(workspacePath:destination:)`. It asks `CourseActivity.courseIsRenamingAFolder(folderPath:courseCode:)` first and answers `CourseActivity.folderRenameIsUnderWay(course: destination.displayCode)`, then the deploy check and its sentence as before, else nil. `refusal` calls it. Nothing else changed: the sentence shows in the sheet's existing `copyPageRefusal` text, Copy greys through `canCopy`, and `copy()` asks `refusal` again on the main actor before `CoursePageCopier.backingUp(` and `CoursePageCopier.copying(`, so a rename that began while the sheet was open is refused before any backup or write.
- `mac-app/QuartzTeachers/Views/CourseSettings/UnitWordRenameSheet.swift`: `busyProblem(courseCode:displayCode:workingFolderPath:)` asks the rename first (`folderRenameIsUnderWay(course: displayCode)`), then `courseIsBusy` as before; the doc comment names the rename. `performRename()` passes `course.displayCode`; the sentence lands in `failure`, the sheet stays open, `isRenaming` never becomes true, nothing is planned, backed up or written.
- `mac-app/Tests/QuartzTeachersTests/DoorCourseHoldTests.swift`: its one call passes `displayCode: "ICS3U"`.
- No new sentence, surface, control, menu change, contract change or Windows change.

## Tests first, red

Commit 58c4b4046 (compiles; `whyTheDestinationWaits` existed and asked only the deploy; `busyProblem` had the parameter and asked only `courseIsBusy`). New class `FolderRenameRefusesCopyAndUnitWordTests`, run alone: 4 tests, 4 failures listed by XCTest (2 tests red, 2 assertions each):

- `testCopyAPageIntoACourseBeingRenamedIsRefusedWithTheRenameSentence` RED: `XCTAssertEqual failed: ("nil") is not equal to ("Optional("A folder in ICS3U is being renamed right now. Try again once the rename has finished.")") - a rename alone`; `("Optional("Available once ICS3U’s deploy has finished")") is not equal to (… renamed …) - a rename and a deploy: the rename is asked first`.
- `testRenameUnitWordOnACourseBeingRenamedIsRefusedWithTheRenameSentence` RED: `("nil") is not equal to (… renamed …) - a rename alone`; `("Optional("ICS3U is previewing or deploying right now. Stop that first, then rename.")") is not equal to (… renamed …) - a rename and a deploy: the rename is asked first`.
- `testCopyAPageAsksTheDestinationAgainBeforeItBacksUpOrCopies`: a GUARD (source reading), green on the base.
- `testRenameUnitWordAsksBeforeAnythingIsWritten`: a GUARD (source reading), green on the base.

## Must-fail lines

Full log: `windows-app/notes/1065-a-mustfail.log`. Each row applied in place, built, run with the new class only, restored byte for byte (SHA-256 checked).

- M1 rename question removed from `whyTheDestinationWaits`: `testCopyAPageIntoACourseBeingRenamedIsRefusedWithTheRenameSentence` RED.
- M2 deploy asked above the rename: same test RED (the claim-plus-deploy assert only).
- M3 `refusal` back to its inline deploy check: `testCopyAPageAsksTheDestinationAgainBeforeItBacksUpOrCopies` RED.
- M4 `copy()`'s second ask removed: same test RED (XCTUnwrap of `if let refusal {`).
- M5 rename question removed from `busyProblem`: `testRenameUnitWordOnACourseBeingRenamedIsRefusedWithTheRenameSentence` RED.
- M6 `courseIsBusy` asked before the rename: same test RED (the claim-plus-busy assert only).

6 of 6 red.

## Runs

Classes (the brief's seven plus every class that names `busyProblem(` or `CopyPageSheet.`: `AccessibilityTreeTests`, `CopyPageChecklistSizeTests`, `SheetTitleScanTests`): FolderRenameRefusesCopyAndUnitWordTests, DoorCourseHoldTests, CoursePageCopyTests, UnitWordRenamerTests, PlaceholderFieldNamesTests, RestoreDuringAFolderRenameTests, UndoSweepFindingsTests, AccessibilityTreeTests, CopyPageChecklistSizeTests, SheetTitleScanTests. After the code: 129 tests, 0 failures, 0 skipped (`.dd/run-green.log`). All through `vm-tools/xlock.sh`.

## Interface reading

Read live (developer.apple.com HIG JSON, 2026-12-07):

- Sheets: "When people close a sheet, they expect to return to the parent view or window." The refusal does not close or replace either sheet: the sentence shows inside the sheet the teacher is in, where that act's deploy or busy refusal already shows, and no second sheet or alert is opened.
- Buttons: "Ensure that each button clearly communicates its purpose." Copy and Rename keep their labels; Copy greys through `canCopy` with the reason beside it (as for a deploy); no button, invisible control or confirmation was added.

## For PROGRESS

Mac: Copy a Page into a course and Rename Unit Word refuse at the click while a Rename folder holds that course, with `undo.wording.renameFolderUnderWay` named by the display code, asked before the deploy or busy question (#1065, 1065-a).

## For documentation

- Copy a Page: refuses in the sheet's refusal line (`copyPageRefusal`, Copy greyed) while a Rename folder holds the destination course, and again in `copy()` before the backup and the copy.
- Rename Unit Word: refuses at the press of the sheet's Rename, the sentence in the sheet's failure line, before the plan, the backup and the rename.

## Parked

- Is a Rename folder that begins AFTER the click passes (during Rename Unit Word's plan or backup, or Copy a Page's backup) meant to be held off by these acts? Reach: a second window starts a Rename folder of the course in the seconds a unit-word rename or copy is backing up. Not built; the deploy check has the same window today.

## For the director

- The brief's question on greying menu items stands unanswered; nothing greyed here.
- `contracts/` untouched; no Windows file changed.

## Self-check

1. One invariant; nothing out of scope touched (no Links offer, Get Ready, contracts, assistants, menus, Windows). Yes.
2. Rename asked before deploy/busy at both acts, with `folderRenameIsUnderWay(course:)` and the display code (`git grep` shows the two new calls: CopyPageSheet.swift 402, UnitWordRenameSheet.swift 203). Yes.
3. Nothing backed up, planned or written by a refusal; Copy a Page asks again in `copy()` (guard test, M4). Yes.
4. No new surface, sentence, invisible control or confirmation; HIG lines quoted above. Yes.
5. Tests-first commit 58c4b4046 compiled and was red; 6 of 6 must-fail rows red and restored. Yes.
6. House-style grep over the diff empty; MARK sections in the new class. Yes.
7. No run left going (`pgrep -fl "wt-1065-a/.dd"` empty); no lock held. Yes.
