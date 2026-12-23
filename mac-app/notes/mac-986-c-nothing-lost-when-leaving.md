# Mac #986 c: closing, switching app and quitting lose nothing

Started 05:15 on 2026-12-23; hard stop 06:45. Base `int/56-course-settings-second-half` 9ff72e259. Contract commit first, alone: `savingSettings.whenAChangeIsWritten.leaving`.

## HIG, read live 2026-12-23
- File management: "Instead, automatically perform periodic saves while they're editing and when they close a file or switch to another app." and "Help people be confident that their work is always preserved unless they cancel or delete it."
- Launching: says nothing of quitting. Feedback was not read: nothing new is shown.

## What lost what, before this piece
| Way of leaving | Before | Evidence |
| --- | --- | --- |
| Another course, the Planning tab, the page gone | kept | `testThePageGoingAwayWritesWhatIsTyped`, green before any code |
| Another section under "Settings for" | kept | `ChosenSectionSettingsTests`, three tests (986-g) |
| Edit > Undo in any window | kept: the course keeps its object and takes the file under what is typed | by reading, `WorkspaceModel.reloadCourses(keepingUnsavedEdits:)` |
| Another of Plantoir's windows in front | nothing to lose: the text stays in its field | `testAnotherWindowClosingEndsNothing` |
| Closing the window | LOST | red |
| Switching app | not written | red |
| Quitting, a page just closed included | LOST | red |
| Any other reading of the courses (Reload Courses, a section added) | LOST | red |

## How it works
- `SettingsAutosave.finishWhatIsBeingTyped()` ends each edit exactly as Return does, `putRight` included. The form's own window closing, `applicationDidResignActive` and a quit going ahead call it.
- Every autosave is in one weak list; one that is writing is kept by its writing. So a quit waits for the write of a page already closed, by the existing `.terminateLater` path. The edits end after the "keep working" question, so a quit called off touches nothing.
- After switching app, a web address that cannot be one is back in the settings while the field still shows what is half typed, until any other setting changes: the form then draws the good one in the field, with the keyboard still there (measured in the fix round; an earlier claim that the text always stays was wrong). Going on typing works.
- The courses read again hand what is half typed to the new `Course`. If the file is another working folder's, the text is written to the earlier course instead.
- A write that fails at a quit: the quit goes ahead and the trail says it (H3 is held).

## Tests
`SettingsWhenLeavingTests` (20), the real form in a real window except the held write. Eight of the first eleven were red by an assertion first. `testAnotherWorkingFoldersCourseNeverTakesWhatWasTyped` was written with the fix and has not been seen red: its must-fail row is 8. Must-fail rows: `vm-tools/guest/mac-986-c-nothing-lost-when-leaving-mustfail.json` (14), not run.

## Fix round (review `2026-12-23-review-986-c.md`)
- **MEDIUM.** A change waiting for a restore, a rename or an Undo was dropped when its field still had the keyboard, which after a quit or a close it has for good. It is held back only when it was typed in since. Four tests, red first: quit during a restore and a folder rename, close during a restore and an Undo.
- The quit's wait looks again until no autosave is writing. Asking for the autosave (done while the form is drawn) finishes nothing: `.onChange` of the course does (`thePageHasChangedCourse`). A re-read carries only the addresses typed in, not every section's.
- **Second MEDIUM.** The form held its own window strongly, so a closed window showing Course Settings was never let go, and later test classes found its controls twice (`RemovingAsksNothingTests`, `UndoRenameFolderStepTests`). It is held weakly now; `testAClosedFormsWindowIsLetGo`, red first.
- Left: text a write could not keep, then the courses read again (below): it is lost.

## Set aside
- A course renamed while a field in it is half typed: its folder is another one, so the text goes to the old path.
- A change a write could not keep, then the courses read again: Try Again is still shown and has nothing to try. By reading; older than this piece.
