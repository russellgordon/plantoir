# #1068, packet 222-K, the Windows half

**Invariant.** When Roll Over, Copy a Page, curriculum mentions or How I Teach is stopped by a full disk or by a teacher's own page, the sentence says which and what to do.

**Written, not built.** 2026-12-24, on `f2b37a34d` (the contract and the Mac half). No machine was used: nothing here has been compiled or run.

## Premise check

| # | Item | Windows before this |
|---|---|---|
| 1 to 3 | Roll Over's sheet on a full disk: told, carried through `_meta`, said | Owed (`RollOverLastStep.WhatStopped` answered null) |
| 4 | A full disk at the backup keeps 223.1's message | Held, with no test |
| 5 | An assistant's Roll Over | Owed (`AssistWorkspace.RefusalForARolloverThatStopped`) |
| 6 | Curriculum mentions | Owed (the catch round `MakeTheUndoStep`) |
| 7 | How I Teach | Owed (`AssistWorkspace.HowITeach.cs`) |
| 8 | The "ask again" sentences, the page and the front page | **Existed** (`SaveThatStopped.HowToPutItRightAndAskAgain`): reused |
| 9 | The general sentence for want of permission | **Existed** (`UndoActionStep.NoPermissionToChangeAFile`): kept for every other file |
| 10 to 13 | Copy a Page: the cause, the order, the sentence, staying on the screen | Owed |

## What was built

- `UndoStepRefusedException.IsForAFullDisk`: at the Undo list or at a file, by the system's error only.
- Two places where that cause was lost are mended in `UndoSwap` and `UndoTreeReading.Make`: a whole new folder being staged (Copy a Page's pictures into a course with no Media folder yet), and a folder made for a move (`UndoCarryingMoveTests`, through a new seam, `AsTheFolderOfAMoveIsMade`).
- `RollOverLastStep.Stop.AFullDisk`: no record. Asked first, and only of the step, so the backup saved first is not touched.
- `SaveThatStopped.WhatToDoAndAskAgain`: the three assistant changes say their opening, then this. Null for anything else, which keeps its words. No sentence of `SaveThatStopped` changed.
- Copy a Page: `CopyStoppedByAFullDisk` (what is said and how tall), `CopyPageStoppedPanel` (how it looks), and `CopyAPageDialog` goes back to the very panel Copy was pressed on, ticks kept. Copy tries again with no second backup.

## Joins

- **224-E edits How I Teach too.** This piece adds three lines in one catch, `AssistWorkspace.HowITeach.cs` line 317 and the one after it, with the comment above them, before `throw new AssistRefusal(NothingWasSaved(error));`. Keep both.
- **The table.** It follows `PicturesMissingDialog`, the standard in this base. When `PageListTable` is in the same tree it should move onto it. That table shows eight rows; the contract says **four** here (`rowsBeforeItScrolls`), because the checklist is above it, so `PageListTable` needs its cap as a parameter.
- `contracts/README.md`: three rows now say both platforms; other branches edit near them.

## Guidance read (Microsoft Learn, 2026-12-24)

- [Dialog controls](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/dialogs-and-flyouts/dialogs), The three dialog buttons: "ensure that the command area remains visible" (said of the built-in buttons): Copy and Cancel stay those buttons, and the content is fitted above them.
- The same page, DefaultButton: "If the user has placed Keyboard Focus on a control that handles ENTER, the Default Button will not respond to ENTER presses": Return on the table is passed to Copy, the visible default button.
- [Scroll viewer controls](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/scroll-controls), Recommendations: "Use the built-in scroll functionality in the items view, list view": the table scrolls as a list view does, beside the checklist's scroller and never inside it.

## Tests

`CopyAPageFullDiskTests` (the contract's five cases; heights at 1, 3, 4, 5, 8, 9 and 81 rows; the real copy stopped at a page, a picture and the list, then going in), `RollOverLastStepTests`, `UndoActionStepsOnWindowsTests`, `UndoHowITeachStepTests`. `CopyAPageFullDiskUiTests` measures the real dialog at the smallest window with the disk really filled: **a VM only**, with no other job. Its filler is held open with `FileOptions.DeleteOnClose`, so Windows removes it even when the run is killed. `UnitWordRenameFullDiskUiTests` and `ReferenceNameTakenUiTests` fill the disk the older way and would leave their filler behind; they are not changed here. Three existing tests expected the old words and now expect the contract's.

Proof: `vm-tools/guest/222-k-win-proof.json`, 16 must-fail rows. The checklist's 200 cap has no row: at the smallest window the window decides, not the cap.

## To judge with the picture

- Each row repeats a whole sentence under "Page", and a long one is cut at its end with its whole text in a tooltip. The contract asks for these lines.
- Exactly four rows show, with no part of a fifth.

## Set aside

- Choosing a second course in the same Copy a Page sheet copies into it with no backup of that course (already filed).
- The disk fills while an older website record is being brought in, before the step: it still says another program may be using it.
