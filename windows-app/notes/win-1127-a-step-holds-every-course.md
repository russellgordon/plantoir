# #1127, Windows half: a step with no course holds every course it removes

Branch `issue/1127-win-a-step-holds-every-course`, from the Mac half at 11a887ee1. Nothing under `contracts/` or `mac-app/` is changed.

- `UndoStepLease.Of` gives a list: one lease for a step with a course, as before; for a step with no course, the whole course of every `courses/<name>` its `removeTree` ops name. Read from the ops; nothing new is written in the step.
- `UndoHeldLeases` takes them in one fixed order (folder, course, section) and never waits: the move looks again after taking, and one held course lets all go. A throw part way through the taking lets go what was taken; `CourseActivity.BeginUndoMove` that throws holds nothing.
- Asked by the menu (`UndoMenuReading.WithHolds`), the look after the Obsidian yes (`EditUndoMenu`), the move, and both recoveries.
- After an Undo of such a step, `ReferenceCourseUpkeep.LockCoursesBroughtBack` locks each reference course brought back while it is still held. A lock that fails is a trail line; the next read of the folder tries again.
- An Undo of a step WITH a course does not lock in the move today: the next read of the folder does (`BringUpToDate`). Left as it is.
- Not built: Obsidian on Redo (parked for Russell) and Remove Group itself. Nothing in the app makes such a step yet.
- Must-fail rows: `vm-tools/guest/win-1127-mustfail.json`.
