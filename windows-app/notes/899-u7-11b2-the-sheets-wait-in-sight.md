# #899 u7-11b-2 (Mac): a sheet's button while the Undo list is busy

Started 04:18 on 2026-12-17; hard stop 05:58 (brief: 100 minutes). Branch `issue/899-u7-11b2-the-sheets-wait-in-sight` from `origin/day16/mac-line` (8f6d49c90), worktree `wt-899-u7-11b2`.

Ruling (Round 19 number 2, his words): "the sheet stays open, its Save (or Rename, Add, Remove) greyed with a small spinner beside it, until the change is made; then it closes as today."

## The callers still waiting (at 8f6d49c90)

`git grep -n "\.make()"` outside `Models/Undo/`, the synchronous main-actor ones (the already-detached `CourseArchiver` 272/354, `CoursePageCopier` 1165, `CourseRenamer` 366, `SpecialFolderRenamer` 520/765 left out):
`AppSettings` 365; `ClassesDatedLater` 175; `CourseConfiguration.writeAsOneStep` 1701 (Course Settings Save, Set School Year); `CourseRestorer` 324, 409; `HowITeachPage` 219; `LinksChecklistOffer` 288; `LinksChecklistPublisher` 537; `ObsidianFigureAddOns` 630; `PreviewSettingsStep` 387; `ReferenceShelfStore` 221, 750, 852; `ScheduledDeploy` 1584, 3413; `SectionAdder.addSection` 147 (Add Section sheet); `SectionTimetable` 474; `SiteHealthRepair` 591; `TodaysClassOnTheFrontPage` 140, 322; `NewCourseCreator` 566; `CourseSettingsView.createFoldersOnDisk` 1660. Plus the doors that take the lock themselves (`UndoRestoreBackupStep`, `UndoRestoreSectionStep`, the trash door in `WorkspaceModel`). More than one piece.

## Done here

- **Course Settings' Save** (and Course > Save Course Settings, ⌘S): `CourseConfiguration.writeAsOneStepOffTheMainActor`, the same plan, read-again loop and finish, the step awaited through `makeOffTheMainActor()`. `save()` hands `saveNow()` to the wait.
- **The Add Section sheet**: `SectionAdder.addSectionOffTheMainActor`; `addSection` split into `planTheSection`, the make, `refusal` and `finish`, in the same order, so the sync form (still called by tests and the contract players) and the async form cannot drift apart.
- **One shared piece**, `Views/Helpers/ButtonWaitsForTheList.swift`: `ButtonWaitsForTheList` (`@Observable`, `start` runs the action and answers nil, doing nothing, while one waits) and the modifier `greyedWithASpinner(whileWaiting:)`.

## Left (named, for the next piece)

Set School Year sheet (`SetSchoolYearSheet.writeJudged`, still `writeAsOneStep`), Course Settings' Add Folder (`createFoldersOnDisk`), pages (`HowITeachPage`, `LinksChecklistOffer`, `LinksChecklistPublisher`, `TodaysClassOnTheFrontPage`), rename sheets (Course and folder renames are already made detached; their buttons do not yet wear the spinner), and the rest of the list above. Each converts the same way: an `...OffTheMainActor` form beside the sync one (or the sync one made async where only the app calls it), the button through `ButtonWaitsForTheList`.

## HIG (read live, 2026-12-17)

- Progress indicators: "Spinners are also good for communicating progress within a small area, such as within a text field or next to a specific control, such as a button." and "Avoid labeling a spinning progress indicator." So: a small spinner, no words, left of the button so the button does not move.
- Sheets: "The Cancel (or Close) button dismisses a sheet without saving any changes." While the change waits it is already handed over and cannot be called back, so Cancel cannot keep that promise then (below).

## Cancel, Escape and the other buttons while it waits

- **Add Section**: Cancel is greyed and Escape does nothing (`interactiveDismissDisabled`), until the section is made; then the sheet closes and the sidebar selects the section, as today. Today the window waited for the list, so a Cancel or Escape pressed meanwhile did nothing either: the sheet had closed by the time the press was read.
- **Course Settings** (a form, not a sheet; no Cancel): Revert, and Course > Revert Course Settings, are greyed while Save waits, as they were in effect while the window waited; Save and ⌘S are greyed (`saveIsEnabled`), so a second press does nothing.
- VoiceOver: the button keeps its name and is read as dimmed; the spinner is hidden from it (no words added). No invisible control.

## Tests (`SheetWaitsInSightTests`)

The list's lock held as another process holds it; once the step waits, a main-actor probe reads the sheet: open, its button greyed; then the lock is let go, the change is made once (one step on the list) and the sheet closes; a second press while it waits returns nil and runs nothing. Rows for Add Section and Save Course Settings, a row for the shared wait, and a source row that both sheets use the wait and the async forms.

## Runs

- After the look's fix: the 10 classes that add a section (SheetWaitsInSightTests, SectionAdderTests, UndoAddSectionStepTests, UndoActionStepsTests, RefusedForAnotherChangeTests, UnitWordRenameHoldsTests, CourseManagementContractTests, CourseRestoreGreysTests, ReferenceInterfaceTests, ExcludedItemsContractTests) green, 0 failures.
- Green before the look: 33 of 33 classes, 541 tests, 0 failures, 1 skipped (own class, the changed files' classes and every source reader of them).
- Tests first (978254b75), red in a real build: Add Section `["refused: RefusedForAnotherChange(...Section 2 could not be added because another change is still being made.)", "probe: sheet open, button pressable"]` is not `["probe: sheet open, button greyed", "made, closed"]`; Save `["refused: theListIsBusy", "probe: sheet open, button pressable"]`; the source row named both sheets.

## Must-fail lines

`windows-app/notes/899-u7-11b2-mustfail.json`, 9 rows, each `find` once (checked by script): 1 and 2 the shared wait (second press; the button back before the change), 3 Add Section's step on the main actor, 4 Save's step on the main actor, 5 the sheet back on the sync form, 6 Save without the spinner, 7 the course's copy showing the new section while the step waits, 8 and 9 a greyed button still wearing the accent (the look's findings). None run by the writer. None can wait for ever: a step on the main actor gives up after the lock's 2 s.

## The look (2026-12-17, under `SCREEN.lock`)

My own Debug build (`dd-wt-899-u7-11b2`), its own `--state-dir` and working folder (the example course EXC2O) in the scratchpad. Section 3 added once to make the folder's list; then the Add Section sheet opened, the list's `.lock` held by a separate `flock` process, Return pressed, the app's window alone captured (`screencapture -l`), the lock let go.

- Seen: the sheet open; Cancel greyed; Add Section greyed with a small spinner to its left; Add Section did not move. After the lock was let go the sheet closed by itself and `section4` was on disk.
- **Found and fixed:** while it waited, the sheet read "EXC2O already has sections 1, 2, 3 and 4." and, in red, "Section 4 of EXC2O already exists.": `planTheSection` set the course's copy to the new sections before the make (always so; invisible while the window waited). The copy now keeps the sections it has until the step is made (`finish` reads the file back, as before); test 1's probe now reads the sections too, and must-fail row 7 guards it.
- **Second look, found and fixed:** with a number that can be added, the greyed Add Section still wore the accent blue (`defaultButton(isEnabled:)` did not know of the wait), which #364 settled reads as enabled. Add Section's `isEnabled`, and Course Settings' accent choice for Save, now count the wait; the source row checks both; rows 8 and 9.
- **Third look, at e24c72541:** section 6 asked for while the lock was held: "EXC2O already has sections 1, 2, 3, 4 and 5.", no warning, Cancel greyed, Add Section greyed (grey, not blue) with the spinner to its left; Escape pressed while it waited left the sheet open; once the lock was let go the sheet closed by itself and `section6` was on disk. Window-only crop kept at `vm-tools/briefs/2026-12-17-u7-11b2-look.png`. App quit by its pid, `SCREEN.lock` given back. Course Settings' Save was not looked at on screen (its tests and the source row hold it).

## For Windows (documentation 12)

A sheet's or form's button whose change waits for the Undo list: the button greyed with a small unlabelled progress ring beside it, the sheet open, until the change is made; then it closes as before. A second press does nothing; Cancel and Escape do nothing meanwhile; in Course Settings, Revert is greyed too. No contract key changed.

## Set aside

- An edit typed into Course Settings while its Save waits (at most the lock's 10 s) is replaced by the file as saved, as `finishWrite` reads the file back. Reached by typing during a busy Save; the edit is lost and must be typed again. No support-log line shows it.

## Parked

None.

## Gates owed

Mac gate only (no `contracts/`).
