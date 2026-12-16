# #899 u7-23 (Mac): greyed while the course is restored

Started 23:25, hard stop 01:25 (120 minutes, the prompt's). Base `origin/day15/mac-stack` ea2053ecc.

## The invariant

While a whole course is being restored from a backup (`CourseActivity.courseIsBeingRestored`, recorded by
`beginRestore` in `WorkspaceModel.restoreBackup`), every item a Rename Course of it greys is greyed, in every
window, with "Available once the course restore has finished" (`shared-rules.json` → `undo.wording.restoreCourseUnderWayMenuReason`,
`CourseActivity.availableOnceTheCourseIsRestored`) beneath it where the rename shows a line; when the restore ends,
however it ends (`defer endRestore`), all come back. Nothing else greys; quick changes grey nothing.

HIG, Menus (read live 2026-12-15): "Show people when a menu item is unavailable. An unavailable menu item often
appears dimmed and doesn’t respond to interactions." The reason line follows pm-5's pattern.

## The items (every place a Rename Course greys, now also greyed by the restore)

- Course row menu and Course ▸ Rename / Add Section… / archive / restore, menu bar `structuralHold`: `CourseActivity.structuralHoldReason` (rename, then restore, then `busyDescription`).
- Section menu's start-of-year group (Get Ready…, its Undo, Publish Pages That Links Lead To…): `SidebarView.whyTheStartOfYearGroupWaits(restoring:)`.
- Copy a Page… (both course rows, `copyAPageItem`), with the line beneath it.
- Menu bar's Get Ready and Copy a Page: `situation.folderRenameUnderWay = workspace.longChangeIsUnderWay`.
- Section view: Preview and Deploy enablement, the preview's own guard, their help tag (`SectionDetailView.greyedReason(restoring:)`), the Section menu's verbs (`verbMayRunNow`), Deploy's hold (`SectionDetailVerbs`).
- Restore… of a backup (sidebar, window, All Backups) and of an archive (sidebar, window): `restoreOfABackupWaits`, `restoreFromArchivedWaits`.
- Assistant window's Restore Section N…: `AssistSectionRestore.waitsForAWholeCourseRestore`.
- Course Settings: Save (button, ⌘S, menu bar), its line beside Save, the Rename folder sheet's Rename (`folderRenameProblem`).
- The open Copy a Page sheet's Copy, with the course as its source or its destination (`CopyPageSheet.whyTheSourceWaits`, `whyTheDestinationWaits`; the review's M1), with the line beneath it.

## Review fix (2026-12-15, 23:54, hard stop 02:14 for this and u7-7a)

- M1: the open Copy a Page sheet greyed Copy for a rename of its source or destination course, not for a restore. Both checks now ask `courseIsBeingRestored` after the rename, with `availableOnceTheCourseIsRestored`. Two lines in `CourseRestoreGreysTests`' item list, seen red in a real build (six mismatches per test, the three restore tests), then green; must-fail rows 6 and 7.
- L1: the test seam moved above `restoreBackup`'s doc comment.
- Sweep (`git grep` of every rename check in the app): no other open sheet or window greys for a rename and not for a restore. The Unit word sheet greys for neither (a click-time refusal for a rename only); Get Ready's sheet, the links checklist, the assistant's doors refuse at the click, and their openers grey for both.

## Premise check

- A rename and a restore cannot both hold one course: `FolderRenameRun` refuses the swap during a restore, and the restore refuses during a rename. Not built for.
- Restore from Archive (`WorkspaceModel.restore(_:)`) does NOT call `beginRestore` (the brief said it did): it runs at once on the main actor and records nothing, so nothing is shown as under way and it greys nothing (Round 16). Its click-time refusal keeps the rename's rule alone (`isRenamingAFolder`), no new sentence.
- A one-section restore records nothing in `CourseActivity` (no `beginRestore`), so it greys nothing (Round 16).

## Old path, kept

A whole-course restore today, press to end: `beginRestore` (record + course-wide `build` lease), the refusals before the archive, the space check, the archive, the refusal after it, `CourseRestorer.restoreBackup` with the refusal before the swap, the trail line, the kept/pictures alerts, reload and select; `defer endRestore` on every path. All kept; only the greying is added, and a test seam (`whileAWholeCourseRestoreIsUnderWayForTests`, nil in the app) called just after the record is written. No bytes written change.

## Rider (course rename's other reasons)

All four places already say the course's approved words on this base, by `CourseActivity.folderRenameIsUnderWay`'s lookup of `codesBeingRenamed` and n2b's `renameMenuReason`: a section button's greyed reason, Course Settings' Save line, a whole-course restore's refusal, a Rename folder refused at its click. A test per place (`testACourseRenamesOtherReasonsSayTheCoursesWords`); no code change needed.

## What Windows must do

When Windows' restore of a whole course runs long enough to be seen under way, grey everything its Rename Course/Rename folder greys, with `undo.wording.restoreCourseUnderWayMenuReason` beneath, from the same rule; give it all back on every ending. Held in `NamedGapLedger.cs` under `Reason899U7_23` (the int26 sweep, LOW 5) until Win-37 says it.

## Set aside

- A restore in another copy of Plantoir or on another computer: `anotherRestoreUnderWay` refuses at the click; this copy does not grey.
- Save reached by a path that is not a control during a restore (`CourseSettingsView.save()`): every control is greyed; no refusal sentence added.
