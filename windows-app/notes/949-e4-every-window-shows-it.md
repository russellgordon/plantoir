# #949 E4 (Windows): after Edit ▸ Undo or Redo, every window on the folder shows the result

Writer started 12:20 on 2026-12-17; hard stop 13:50 (90 minutes). Branch
`issue/949-e4-every-window-shows-it` from `origin/day16/tree-36` a81e7c8b8
(holds E3c). Copies the mac's M4 (`WorkspaceModel.showTheResult`, Round 26).

INTERIM-OK: Russell never uses an unfinished build; nothing here is interim.

## The one invariant

After an Edit ▸ Undo or Redo that moved a step, every open window whose folder
is the step's folder (`WorkingFolder.Comparer`) reads its courses again, a
course with unsaved Course Settings edits kept as the same object re-based on
its file; the step's course (or section) is selected only in the window the
Undo was chosen in; a selection elsewhere naming a course or section now gone
names nothing; no window is brought forward; the preview is not rebuilt; a
window on another folder is not touched.

## What landed

- `Plantoir.Core/Undo/UndoResultShown.cs`: `UndoResultShown.ShowTheResult(folder, course, section, chosen, windows)`
  over `IWindowShowingAnUndo` (folder, courses, selection, read again, told),
  testable without a window. Read, select, then tell (so the page told is the
  one now selected). `MainWindow.ShowTheResult` calls it with
  `WorkspaceViewModel.WindowModels`; the old this-window-only body is gone.
  By the step's folder, not the chosen window's: sweep 32 LOW 3 is covered.
- Re-based, not kept whole: `CourseConfiguration.RebaseOn(fromTheFile)` (the
  mac's `rebaseOnTheFile`) over the existing `Merged`; `CourseRereading`
  calls it on the kept copy with the freshly read course's bytes (no second read).
- Told (the mac's `undoResultsShown`): `WorkspaceViewModel.UndoResultShownHere`;
  `MainWindow.ShowTheUndoResultHere` has the page on screen read again:
  - Course Settings (`CourseSettingsView`): reads only the Course object it was
    made with. Same object (kept, re-based): `ShowTheUndoResult()` builds the
    form again from it (typing kept, as Revert does). A new object: the page is
    made again from the listed course. Reference summary: made again.
  - A section's page (`SectionDetailView`): reads from disk its title (from the
    course), the " — Edited" marker (`RefreshPublishedMarker`) and the Problems
    record (`ReadTheProblems`, via `SectionProblemsView`). It follows the
    listed course (`ShowTheUndoResult(course)`) and reads those again; it is
    NOT made again, since leaving a section page stops a preview being built
    (Round 26: the preview is not rebuilt).
  - Windows has no Planning tab; no other view reads pages from disk on its own.
- `FollowTheStore` (Round 24 rider, review of Win-32 LOW): the four notices
  (`PreviewOpensAtChanged`, `StopQuestionSettingChanged`,
  `CloudflareAccountIdChanged`, `AccountIdFollowedTheStore`) keep their
  listeners in `ListenersOnTheirThreads`, which records each listener's
  `SynchronizationContext` and thread: a notice on the listener's own thread
  is heard at once as before; one from the Undo's thread is posted to the
  listener's thread.

## Interface guidance

No control, word or layout is added or changed. Followed as quoted in the
ORDER (section 2) and Round 26: "The window the teacher is in stays in front;
the other is not brought forward"; Apple HIG, Undo and redo: "Show the results
of an undo or redo." Microsoft's pages were not read again for this piece:
nothing a teacher sees is new (say so if a reviewer wants it). Why none
applies (review LOW 5): no control, word or layout is added; each window's
existing page reads its file again in place, as Revert already does.

## Tests

`UndoEveryWindowShowsItTests` (new, 17; 18 with E5's review LOWs): the mac's ten cases plus the section
selected in the chosen window, the folder matched by `WorkingFolder.Comparer`,
a section taken away, the chosen window moved mid-Undo (sweep 32 LOW 3), and
the two notice-thread cases. `EditMenuWindowTests`' source test now asks for
`UndoResultShown.ShowTheResult(` and the re-read test asks the kept copy is
still unsaved.

Run in VM B: `UndoEveryWindowShowsItTests, EditUndoCommandsTests,
TwoWindowSettingsTests, UndoSettingsStepTests, NamedGapLedgerTests,
EditMenuWindowTests, CloudflareAccountInSettingsTests,
StopQuestionsContractTests`: 96 of 96. Every class whose source names a
changed file or event (73 classes, in three runs): 3,077 passed, 1 skipped, 0 failed. App built x64 in VM B: 0 errors.

Must-fail: `vm-tools/guest/949-e4-mustfail.json`, 9 rows (not run by the writer).

## Not done

- The one look in the VM (two windows, Undo of a Save Course Settings in one,
  the other's Course Settings shows the old value, window captures): not done
  by the writer; it is the clerk's or director's.
- Ledger: none held by name for E4.

## Set aside (very unlikely; not built)

- A Rename folder still only planning in window A's Course Settings when an
  Undo chosen in window B makes A's page again (the course was read again
  whole): the page going away halts the planning, as leaving the page does.
  Reached only by starting a rename's planning in one window and choosing
  Edit ▸ Undo in another before it ends (E2 greys most such Undos). Trail
  line: "undid or redid a change" with no "folder renamed" after it; no line
  names the halt itself.
- An Undo that turns a course into a reference course, or back, while a
  window shows one of its section pages: the page follows the course but stays
  a section page until the teacher selects again. Trail line: "undid or redid a
  change" with the course named.
