# Batch M, the Windows half: rulings 58 and 67 of Round 43 (2026-12-23)

Started 06:54, hard stop 08:14. Built in a VM (`vma`) only.

## 58: a page kept by Undo has a name the teacher can find

- `UndoRecovery.KeepPagesWhosePlaceIsTaken` also takes a `.md` page the step
  edited in place that now holds neither recorded side. A page held by another
  program waits for a later try.
- A second copy is `(kept by Undo) 2`, for pages and folders
  (`UndoSwap.VisibleName`). A file already on a disk under the old name is an
  ordinary page: nothing looks for it, nothing converts it.
- The trail line says "from a change that stopped".
- Found by the Mac's review: the swap marks a kept original Hidden, and nothing
  took that off, so a page kept since W8b-21c had a visible name File Explorer
  did not show. `RenameToAVisibleName` takes it off first. Whether the
  teacher's own page was Hidden cannot be told after a kill, so it goes too.

## 67: a removal's band goes with Undo and comes back with Redo

- `RemovalBannerMove.After` reads the step just moved;
  `EditMenuChoice.RemovalBanner` carries it; `UndoResultShown.ShowTheResult`
  hands it to every window on the folder, also when the choosing window has
  closed and from the assistant's window.
- The course is the step's own, never the task's name ("CS CLUB" is "CS-CLUB" there).
- Remove Group is not on Windows (#827).

Must-fail rows: `vm-tools/guest/win-batch-M-mustfail.json`, not run by the writer.
