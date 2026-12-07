# 873-9b: the whole-course Restore question says what truly happens to the course, in the mac's words; lane H's four restore lows (#873, the mac's #909), 2026-12-07

Branch `issue/873-9b-the-question-says-what-happens-to-the-course`, stacked on `origin/issue/873-9a-the-restored-alert-says-what-was-kept` at ed20aa60e. Tests first: dc7ded4d3 (built and run red in VM A before it was pushed). Product: 67dda6aca. No `contracts/` change, no Mac change.

## For PROGRESS

- `CourseRestorer.WhatHappensToTheCourseNow(current, coursesDirectory, code)` → `ArchivedFirst` (the course is listed), `KeptWithItsBackups` (its folder is there, `RestoreSwap.ItemExists`), else `NothingReplaced`. `RestoreWholeCourse` archives first only when it answers `ArchivedFirst`, so the question and the restore decide from one function.
- `RestoreWholeCourseWording.ConfirmArchived`, `ConfirmKeptWithItsBackups(course)`, `ConfirmNoCourseFolder(course)`, and `Confirmation(whatHappens, course)` picking one.
- The whole-course question in `AskWhichRestore`: title `OneSectionRestoreWording.Title` ("Restore {CODE} from this backup?"), the mac's four paragraphs, the third the picked sentence, then "This backup is kept.". Buttons, default and Escape unchanged (Restore the default, Cancel).
- Ledger: `confirmArchived`, `confirmKeptWithItsBackups`, `confirmNoCourseFolder` out; `Reason873Shown` holds `didNotFinishTitle` (9c) and `keptFoldersTake` (ruling 5) only.
- LOW 1: All Backups' Restore… is greyed while `RestoreWaits` (the question, the copying lease, a zip).
- LOW 2: `ShowRestorePane` keeps the remembered focus until the enabled button it was handed to has loaded and is still the pane's button; a pane drawn again, greyed, before it loads keeps it for the next enabled one.
- LOW 3: `ShowWhenTheSlotIsFree`'s `TaskCompletionSource` is made with `RunContinuationsAsynchronously`. No test can force the ordering inside WinUI's `Closed` (lesson 9): the change is proven by reading only.
- LOW 4: `RestoreOneSection` and `BackUpCourse` take the busy mark inside the `try`, so the `finally` removes it whatever the redraw does. `MenuSectionRestoreClickTests.TheCourseIsBusyWhileTheSectionRestoreZipsAndTheResultWaitsForTheSlot` reads the new shape.

## Mac places copied

- `mac-app/QuartzTeachers/Views/SidebarView.swift` 424 (title `OneSectionRestoreWording.title(course:)`) → `AskWhichRestore`'s whole-course `ContentDialog`, `Title = OneSectionRestoreWording.Title(...)`.
- `SidebarView.swift` 443 to 448 (Restore; Cancel, the cancel action) → `PrimaryButtonText = "Restore"`, `CloseButtonText = "Cancel"`, unchanged.
- `SidebarView.swift` 457 to 466 (four paragraphs and "This backup is kept.", U+2019 in "isn’t") → the dialog's `Content`, `’` written as the mac writes it.
- `mac-app/QuartzTeachers/Models/WorkspaceModel.swift` 2985 to 3002 `wholeCourseRestoreConfirmation(for:)` → `CourseRestorer.WhatHappensToTheCourseNow` with `RestoreWholeCourseWording.Confirmation`.
- `mac-app/QuartzTeachers/Models/RestoreWholeCourseWording.swift` 131, 138, 144 → `ConfirmArchived`, `ConfirmKeptWithItsBackups`, `ConfirmNoCourseFolder`.

## For documentation 12

The whole-course Restore question is titled "Restore {CODE} from this backup?" and ends with what the restore does with the course as it is (archived first, kept with its backups, or nothing replaced), decided by the same function the restore reads before it archives.
All Backups' Restore… greys while a question is asked or a copy of the course is being made, as every other Restore… does.

## Red lines (tests first, dc7ded4d3, VM A)

- `RestoreWholeCourseContractTests` 7 of 126 failed: `ConfirmArchivedIsTheContracts`, `ConfirmKeptWithItsBackupsIsTheContracts`, `ConfirmNoCourseFolderIsTheContracts`, `TheQuestionsLastParagraphIsPickedByWhatHappensToTheCourse` (all three ways), `TheRestoreArchivesExactlyWhenTheQuestionSaysItWill(listed)` (the stub said `NothingReplaced`).
- `WholeCourseRestoreUiTests` 2 of 4: `TheQuestionForAListedCourseSaysItIsArchivedFirst`, `TheQuestionForAFolderThatIsNotAListedCourseSaysItIsKeptWithItsBackups`.
- `AllBackupsUiTests` 1 of 3: `RestoreIsGreyedWhileACopyOfTheCourseIsBeingMade`.

## Runs (VM A, once each, at 67dda6aca)

`RestoreWholeCourseContractTests` 126/126, `NamedGapLedgerTests` 8/8, `DialogTitleScanTests` 7/7, `QuestionDialogScanTests` 16/16, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `MenuSectionRestoreClickTests` 11/11 (its scan reads the busy mark's new shape), `FolderRenameRefusalTests` 24/25: `AskWhichRestoreSaysTheRenameSentenceTheOneFunctionReturned` fails at the base ed20aa60e too (it looks for `case CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay`, which 08ba8eb9c turned into a switch-expression arm); outside this change, not touched. UI classes (the UI suite form, which builds the x64 app first): `WholeCourseRestoreUiTests` 4/4, `AllBackupsUiTests` 3/3, `RestoreSectionDialogUiTests` 2/2.

## Must-fail lines

`vm-tools/guest/873-9b-mustfail.json`, three rows, ASCII, each `old` once at 67dda6aca. Not run by the writer.

1. The picker says `ArchivedFirst` for a folder that is not listed: `TheQuestionsLastParagraphIsPickedByWhatHappensToTheCourse(folderNotListed)` (and UI test d).
2. The question built without the picked sentence (`suite: ui`): `WholeCourseRestoreUiTests.TheQuestionForAListedCourseSaysItIsArchivedFirst`.
3. All Backups' Restore… without `RestoreWaits` (`suite: ui`): `AllBackupsUiTests.RestoreIsGreyedWhileACopyOfTheCourseIsBeingMade`.

The brief's row 4 (the focus forgotten again) is not written: no test reaches it (see "For the director"); a row that turns nothing red would be the fault the standing instructions name.

## For the clerk

`win-proof.sh vma 873-9b 67dda6aca RestoreWholeCourseContractTests,NamedGapLedgerTests,DialogTitleScanTests,QuestionDialogScanTests,UndoWriterScanTests,UndoOpKindsContractTests,MenuSectionRestoreClickTests --red dc7ded4d3 --red-classes RestoreWholeCourseContractTests --mustfail guest/873-9b-mustfail.json` (rows 2 and 3 are UI rows and are skipped there).

## For the director

- Parked (scope 5's test): after Restore Section N finishes, the sidebar selects the section (Windows' `RestoreOneSection`, as the mac's), so no Restore… is on screen for the brief's test to find focus on. The fix is built; the red test is not. Question: should the focus be proven on a Restore Section N refused after its question (the backup's pane stays), and if so by which refusal a test can lay from outside the app? Recommendation: a refusal the test can hold from its own process, if one exists, else accept the fix by reading.
- Parked (edge case): a course listed in the sidebar whose folder has gone since the reload is "archived first" by both the mac and this function, though there is nothing to archive; a teacher reaches it by deleting the course folder in File Explorer while Plantoir is open, then choosing Restore….

## Self-check

1. One invariant plus the four named lows; nothing out of scope touched; nothing on screen the mac does not show (title, words, Restore and Cancel as the mac's, no new control).
2. `WhatHappensToTheCourseNow` decides both the question and the restore's archive; `TheRestoreArchivesExactlyWhenTheQuestionSaysItWill` proves they agree for all three ways.
3. Every sentence by key: the unit tests and UI tests read `course-management.json`.
4. Ledger true: `NamedGapLedgerTests` 8/8, `EveryOtherWordingKeyIsHeldByName` green.
5. Tests-first dc7ded4d3 compiled in VM A (stubs); red tests named above. Every must-fail `old` ASCII and once at the head.
6. No run left going; only VM A's lock, which names this piece, taken and given back; VM parked.
