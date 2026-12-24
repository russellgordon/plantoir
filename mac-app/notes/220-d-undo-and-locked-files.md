**Invariant:** a locked file never stops an Undo unless it is the teacher's own, and then the message names it and says how to unlock it.

# #1160: Undo and locked files (rulings 220.4 and 220.5, packet 220-D)

Base `origin/int/74-fifteenth-window`. Started 12:58 on 2026-12-24.

## What was built
- Contract: `shared-rules.json` `undo.lockedFiles` (whose a file is, 14 cases) and six sentences, `editUndo/RedoPageLocked`, `...PageReadOnly`, `...PageReadOnlyOnWindows`. The twelve `editUndo/RedoFileLocked...` and `...FileReadOnly...` sentences are gone. `editUndo/RedoCouldNotTellWhy` is written with "Edit ▸".
- Plantoir's own means hidden by a leading dot, or `course_config.json` (`undo.lockedFiles.plantoirsOwnFiles`): never a file's ending (the review's MEDIUM 1). The same answer decides the naming, so Windows also names a teacher's PDF, picture or video in use.
- The teacher's own file (a page, a picture, a PDF, a script) is never unlocked. The message names it and gives the steps, only when the file itself is locked or read-only and that is what refused it. Otherwise "Wait a moment" stays.
- Plantoir's own file is unlocked after its lock refused the change, and that one change is tried once more. If the Undo is put back, the file is locked again. If it still cannot be changed: "Plantoir could not undo {action}. Choose Edit ▸ Undo again."
- Only the real Undo and Redo do this (`unlocksPlantoirsOwn`). Recovery and making a change do not. Nothing in a course kept for reference is unlocked.
- Files: `UndoLockedFile` on both platforms, `UndoSwap`, `EditUndoWording`.

## Where the packet's premises differed
- A page inside a folder the same Undo moved first was refused at the moved place, so the check looked where nothing is once the folder is put back. The refusal is now named where the page is.
- "This course's settings could not be changed. Wait a moment" stays on the Mac for settings that were in use or not told; a locked settings file says the fallback.
- Windows: the attribute on a FOLDER stops nothing, so a folder is no longer called read-only (`UndoSwap.IsReadOnly`, also asked by Roll Over).
- The Mac's writer scan does not count `lchflags`, so `UndoLockedFile` uses `chflags`, which it counts, after looking that the item is a file.

## Windows: written, not built
A clerk builds the app project and runs, in `Plantoir.Tests`: `UndoAndLockedFilesTests` (new), `EditUndoInUseByAProgramTests`, `EditUndoTheWordsOfRound33Tests`, `EditUndoSaysWhyTests`, `EditUndoMenuTests`, `EditUndoKeptFilesDeletedTests`, `UndoWordingHeldHereTests`, `UndoWriterScanTests`, `UndoSwapTests`, `UndoDoorTests`, `UndoStepContractTests`, `UndoOccupiedPlaceTests`, `UndoDeployFolderTests`, `AssistUndoComesForwardTests`, `RollOverLastStepTests`, `SaveThatStoppedTests`, `ContractTests`. The count for `UndoLockedFile.cs` in `UndoWriterScanTests` (1) was read, not run.

Rows: `vm-tools/guest/220-d-mustfail.json`, 1 to 10 Mac, 11 to 18 Windows.

## Set aside, not built
- A file with a slash in its Finder name ("Quiz 9/10.pdf") is named "Quiz 9:10.pdf" in every Undo message (`EditUndoWording.pageName`).
- A teacher's own file called `course_config.json` in Media counts as Plantoir's.
- Plantoir closed in the middle of an Undo: recovery neither unlocks Plantoir's file nor locks it again.
- A locked FOLDER of Plantoir's own; an access list that denies writing its file: the fallback is said.
- A locked file moved to or from the Trash or Recycle Bin; a deploy folder's locked website files.
- A teacher's page in a course kept for reference is named with the steps to unlock it.
- The activity trail has no line for an unlock; it has one for a file that could not be locked again.
