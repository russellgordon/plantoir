# #1111 part a (Mac): a refused Undo or Redo of a deploy to a folder loses nothing

Started 23:34, hard stop 01:14 (100 minutes). Branch `issue/1111-a-mac-a-refused-folder-move` from 6945d49f8.
Stopped at the token budget: only the rider landed. The main piece is NOT done.

## Rider (batch 6's review, L1)
- `UndoKeptPlaceSweep.sweepOnce`: skips the sweep (and does not mark the list swept) while the list holds a line
  this version cannot read (`fold.unreadableLines > 0` or any barrier). A later start sweeps once it is gone.
- Test `UndoKeptPlaceSweepTests.testAFolderALineThatCannotBeReadNamesIsKept` (a newer-format `begin` naming a
  `deploy-` folder): red before the fix (line 243), green after. Must-fail row 10 in
  `mac-app/notes/1071-eve-batch-6-mustfail.json`.

## Found while writing the main piece (for the next writer)
- The Mac lines: `UndoFolderDeploy.exchange` 371-424 (the held place's rename, 415-423, has no put-back);
  `move` 309-359 (the exchange-back of earlier files ignores its result, 344-348); the door's swap target
  `UndoCheck.swift` 1583-1601 (a refused move is `refusedAfterSwapping`, so the step closes failed and stays on its
  list); the door's `.notPutBack` answer at `UndoCheck.swift` 2878 leaves the step in flight but does NOT call
  `UndoStepsLeftHere.note` (JournaledWrite 346 and 568 do, for a begin); the door's recovery at 2615 runs with
  `settlingStepsLeftHere` false; the menu's reading `UndoJournal.availability` (`UndoCheck.swift` 2582) over
  `UndoFold.offer` 609-611 greys both items for any in-flight newest step. The Mac's per-process mark exists
  already: `UndoStepsLeftHere` (`UndoLaunchRecovery.swift` 361, a `Mutex`), so no new mark is needed.
- A held file marked immutable (`chflags uchg`, "a file that cannot be replaced") does not reach the held
  place's rename on the Mac: `FileManager.copyItem` carries the flag onto Plantoir's own spare copy beside the
  destination, so the FIRST rename is refused (EPERM) and that spare copy cannot be removed: an immutable
  `.plantoir-exchange-index.html` is left in the deploy folder. Seen in a red run of a test that was then
  reverted. Nothing of the teacher's is lost, but the folder is littered. The tests for this piece need another
  way to refuse only the held place's rename (an injected mover per object), and the copies should not carry
  the immutable flag.
- Recovery judges a folder deploy op as one state (`UndoFolderDeploy.state`): a half-moved folder reads as
  `.after`, so settling a given-up Redo through recovery would close it `redone` without moving the rest. The
  settle for a step given up on here must first move the files back to where the step started.
