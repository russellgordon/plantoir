# The safe carrier for a whole-course change outside Undo (#1070, piece K, Windows)

Ruling 231: a change of a whole course that is not on Edit ▸ Undo is still whole or absent, also when Plantoir is killed midway. **Written on a machine that builds nothing: not built, not run.**

- `ChangeOutsideUndo.Make(course, folder, action, planning)`, never on the UI thread. In this order: the claim (`CourseActivity.BeginChangeOutsideUndo`, which writes a build lease of the whole course); renames, restore and the Unit word; preview, deploy, copy; a preview being built; an Undo; other programs' build, publish, preview and copy leases (an assistant's open session does not refuse); a step of the course in flight on the folder's own list; what an earlier change left; the first page.
- It throws `UndoStepAnotherChangeException` when something is running, and `ChangeOutsideUndoNotPutBackException` when an earlier change stopped for good and still cannot be put back: `WhatIsInTheWay` is the page or the folder. No sentence is written here.
- Nothing in `planning` may wait for a Course Settings save: the course counts as being undone meanwhile, so it would wait for itself.
- The list is `undo\outside-undo\<folder id>\<change id>\` (`OutsideUndoLists`), an ordinary list through the ordinary door. It is removed by judging the list, not the exception: whatever is still in flight on it keeps its way back. Under its own lock go the content and `computer-id`, the segments oldest first, then `.lock`; the empty folder goes once the lock's handle is closed. `UndoJournal.IsMadeOnce` keeps anyone from making it again.
- It is settled at launch (the app and `plantoir-mcp.exe`), when a window opens the folder (which then reads it again), and before the course's next change. One settling at a time in each working folder, never one for all.

**Rejected.** The folder's own list with a flag: a step there cuts, prunes and drops Redo. The temporary-folder list of an outside assistant's change: a kill leaves it where no launch looks. Holding the window's first reading until the settling ends: it would wait on a lock at every opening; it reads again instead.
