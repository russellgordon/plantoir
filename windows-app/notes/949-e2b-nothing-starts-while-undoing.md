# #949 E2b (Windows): nothing starts while an Undo moves a section

Started 04:59 on 2026-12-17; hard stop 06:15. Branch `issue/949-e2b-nothing-starts-while-undoing` from E2a's head (062911ec3), worktree `wt-949-e2b`.

## The invariant

While an Undo or Redo of this copy moves a section, nothing in this copy starts there: Preview, Deploy and the section's other items are greyed, a sibling section's are not; while it moves any part of the course (the Mac's `courseIsBeingUndone`), the course's Rename, Add Section, Keep a Copy, Back Up Now, Remove Course, Restore… and Course Settings' Save too. Greyed only, no sentence; given back on `CourseActivity.UndoHoldsChanged`, raised by `EndUndoMove` however the move ends (E2a's `finally`).

## What was built

- `CourseActivity.SectionIsBeingUndone(folder, course, section)` (null or 0: any part; a course-wide move meets every section) and `CourseIsBeingUndone`, read from E2a's `_undoMoves`.
- `SubjectMenuRules.WhileUndoing(situation, aPartOfTheCourseIsUndone, theSectionIsUndone)`: folds the answers into the existing facts, as the Mac folds them into `structuralHold`, `busy` and `folderRenameUnderWay`. Any part: `StructuralHold`, `Busy`, Save off. The row's own work (on a section row, the section itself; elsewhere, any part): `Copying`, `FolderRenameUnderWay`. The section itself: Preview and Deploy off, `Deploying`, `VerbIsRunning`, every Revise blocked. A sibling section row keeps its section items.
- `MainWindow.SituationFor` returns the folded situation, so the menu bar, the click-time check (`MainWindow.Menus.cs` line 381, which is also the keyboard shortcut's door) and the sidebar's − read it. The window redraws on `UndoHoldsChanged`.
- Section window: Preview and Deploy greyed with no reason added (`copying || undoing` into `SectionButtons`); redrawn on `UndoHoldsChanged`; a press past them returns silently; the deploy door returns its existing `DeployDidNotFinish`; the assistant's preview doors hand back the existing `PreviewDidNotBuild` (see Parked).
- Course Settings: Save greyed (no sentence beside it); Ctrl+S past it writes nothing and says nothing; redrawn on `UndoHoldsChanged`.

## E2a review HIGH 1 (its own commit, 496945820)

`UndoLeaseCheck.IsHeld` skips an `assist` lease whose process is one of this app's own window servers (`WindowServers.Find`); that assistant's work still counts, section-precise, through `AssistActivity`. Tests: `UndoLeaseTakingTests.PlantoirsOwnAssistantWindowHoldsNothingWhileIdle` (offered with the window open and idle, greyed while it works, offered after) and `AnOutsideAssistantsLeaseStillGreysTheStep`. LOW 1 (an outside hold ending while Plantoir is in front) not done: did not fit.

## Parked (words)

- The in-app assistant reaching Preview or Deploy of a section an Undo is moving is refused with the existing "did not build" / "did not finish" sentences, which go on to point at the output; no ruled sentence says an Undo is under way. Recommended: the Mac's way, wait for the move to end (an event, no words), or a ruled sentence. Its other write tools (Publish Pages and the rest) are not refused here: the same question.

## Not done

- The sidebar course row's own right-click menu (Rename, Back Up Now, Keep a Copy on the row) reads its own facts, not `SituationFor`; not greyed for an Undo. The menu bar's items are.
- LOW 1 and LOW 2 of the E2a review.

## Set aside

- A click landing in the instant between an Undo beginning and the menu redrawing: the click-time check reads the situation again, so it is refused silently. Trail line: none.

## Must-fail rows

`windows-app/notes/949-e2b-mustfail.json`, 6 rows (brief row 5, a sibling greyed too, course items, the menu not redrawn, the section window's buttons, the HIGH), each `old` found exactly once (checked by script). Not run by the writer.

## Runs (VM A)

- Tests first 33e8a641f (stubs): not run red by the writer; the clerk's `--red`.
- Head b0fcfd8fc: 72 classes (own, UndoLeaseTakingTests with the HIGH's two, every class that reads a changed file, ContractTests, NamedGapLedgerTests, DateTextTests, CourseSettingsHeldFileTests): 880 passed, 1 skipped, 0 failed. `CopyGreysPreviewAndDeployTests` and `CourseRestoreGreysTests` scan the buttons' calls and now read `copying || undoing`. The list is the default of `vm-tools/guest/949-e2b-classes.ps1`.

## Gates

PC suite at the merge window. No Mac gate: `contracts/` unchanged.
