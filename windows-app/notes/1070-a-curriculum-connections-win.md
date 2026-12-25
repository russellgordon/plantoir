# Course Settings' Curriculum connections: the rewrite, the change and the message (#1070, piece A, Windows)

Rulings 93, 107 and 231; `shared-rules.json` → `curriculumRules.connectionForms`. **Written on a machine that builds nothing: not built, not run.** The two buttons and their pictures are not here: they wait for the owner (the fixed set for the pictures).

- `CurriculumConnectionForms.AppliedToATeachersPage`: one page's text in a form, line by line as `in_a_box` and `in_full` in `scripts/test_folded_curriculum_connection.py`. Listed, folded and listed again gives the same bytes; never promised the other way about.
- `CurriculumConnectionChange.MakeAsync`: every page and `curriculum_connections` through `ChangeOutsideUndo`, off the window's thread, asked again for a few seconds (`SavePatience`). The class folders and the setting come from one read of the settings file. A class page is passed over before it is read, so one that is held stops nothing. A page that is not UTF-8 is passed over.
- `CurriculumConnectionsChoice` is what the view binds to: `Form` (the button that is on), `MayChoose` (greyed when false), `Changed`, `ChooseAsync(form)`, which answers null or the `SaveThatStopped` to show. The view gives it the autosave's `WhenEverythingIsWritten`, since a setting being saved is another change of the course; asks `MayChoose` again on `CourseActivity`'s events; and has the other windows read the settings again afterwards (`WorkspaceViewModel.OtherCopiesReread`).
- What stops an earlier change from being put back is said as what stops this one: the page and the program holding it.
- **Thrown, with no words yet** (`connectionForms.owed`): a page that cannot be read though nothing holds it (`CurriculumPageNotReadException`, with the page), and a change left part way (`UndoStepLeftPartWayException`, `UndoStepCouldNotFinishException`, or `ChangeOutsideUndoNotPutBackException` with no file named). What the view says of them waits for the ruling.
- The way back is the other button. The support log has `settings saved` or `settings could not be saved`, with the form and the number of pages.

**Rejected.** `FoldingMarkedConnections` with the markers left out: it drops spaces at line ends and empty lines, so the page would not come back. Reading the class folders from the window's copy: another window may have changed them.
