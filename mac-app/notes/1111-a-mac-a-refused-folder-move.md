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

## Round 2 (director, 23:44; hard stop 00:44): the put-back alone
- `UndoFolderMover` (in `UndoFolderDeploy.swift`): rename, remove and put-back, given to each list as
  `UndoJournal.folderMover` (the real one by default) and carried by the swap target `.folderDeploy`; tests give
  their own list a mover that refuses one place. No static, no opt-out.
- `exchange`: when the held place's rename (or its removal) is refused, `putTheDestinationBack` copies the spare
  copy beside the held place whole beside the destination, renames it in, then removes the spare copy; a
  destination that held nothing has its copy of the held file removed. `move` exchanges the earlier files back,
  as before, and reports failure as today: the step returns to its list, the folder wholly on its starting side.
- A put-back refused removes nothing: the destination holds the new file, the held place its own file unchanged,
  and the destination's old file exists twice, as the spare copy beside the held place and as the copy beside the
  destination (in the deploy's folder, which no clean-up of the list deletes). The earlier files were exchanged
  back. `leftover` reads it as a cut after the first rename, so the next Undo or Redo of that step settles it. But
  the step was recorded failed and is back on its list: a new step that drops the Redo list prunes the held
  place's spare copy, leaving only the one beside the destination, under a hidden name. That is the start of the
  later piece (left part way, the mark, choosing again).
- Tests: `UndoDeployFolderAndFirstTests` four new (refused Redo at the second of three files, refused Undo, refused
  removal, put-back refused); red at ec690e2e3 (6 failures in 4 tests). Must-fail rows: `mac-app/notes/1111-a-mustfail.json`, 4.
- `UndoWriterScanTests`: `UndoFolderDeploy.swift` 22 to 25.

## Part a2 (director, 00:10): a move refused twice stays in flight, and can be chosen again
Started 23:59, hard stop 01:29 (90 minutes). Branch `issue/1111-a2-mac-a-move-refused-twice` from 1a1bf07e3.
Pays M1 of `2026-12-18-review-1111a-mac.md`, with L1, L3, L4.

- `UndoFolderDeploy.exchange` answers `ExchangeResult` (exchanged, refused, leftPartWay); a put-back refused is
  left part way. `moveSaying` answers `MoveResult`: an exchange-back refused (L4: no longer `_ =`) is left part
  way too. `move` keeps its old answer for the reverse path.
- `UndoSwap`: a folder left part way makes `refusedAfterSwapping` answer `notPutBack` (the earlier targets are
  still reversed). The door's `.notPutBack` notes the step in `UndoStepsLeftHere` when it moves a folder, after
  the move has returned. Never on disk; no new opt-out.
- The menu (`UndoJournal.availability`, `movesGivenUpOnHere`): an Undoing or Redoing step made by this very
  pid and noted here is offered as it will be once settled (`UndoFold.offer(now:givenUpOnHere:)`: an Undo's
  as done, a Redo's as undone). The door's own offer is unchanged. Another live process's step stays greyed.
- The door's recovery runs with `settlingMovesGivenUpHere`: for a noted step, `putBackTheMovesGivenUp` first
  moves each folder back to the side the move started from (`moveSaying` the other way: leftovers settled,
  files already there skipped, so no `.plantoir-exchange-` copy stays: L3), then the ordinary settle closes it
  (nothing took effect) and `keepOnlyThoseStillInFlight` forgets the mark before the new move. A put-back
  still refused leaves it in flight, `leftByRecovery` = `.couldNotWrite(the deploy's folder)`: the door's
  `leftNewest` path gives the same alert. The launch path's `settlingStepsLeftHere` gets the same put-back,
  so the false premise about `state(of:root:)` no longer bites there either.
- L1: `putTheDestinationBack`'s comment corrected; a refused copy is now left part way, never plain failure.
- Tests (`UndoDeployFolderAndFirstTests`, 7 new): red at f3896ddfc, 5 of 23 (the two settled-then-moved
  tests pass on the base, where the step closed failed; they guard the settle). Green after: the class, and
  UndoWriterScanTests, UndoLaunchRecoveryTests, UndoStoppedStepTests, UndoKeptPlaceSweepTests,
  UndoMenuAnswerTests, EditUndoCommandsTests, UndoDeployGreyedTests, UndoDoorGuardTests,
  RefusedForAnotherChangeTests, JournaledStepTests, UndoActionStepsTests, UndoOpKindsTests,
  UndoKeptPageUnderAVisibleNameTests: 273 passed, 1 skipped (pre-existing), of 274.
- Must-fail rows: `1111-a-mustfail.json` rows 5 to 9 (mine); rows 1 and 2 re-aimed at the new text, same intent.

## Part a3: the put-back judges each file (2026-12-19)

Writer (Opus), started 00:19, hard stop 01:39. Base 218a4dcc3. Brief `2026-12-19-mac-1111a3-the-put-back-judges-each-file.md`.

- Invariant 1 (review of a2, HIGH 1): `UndoFolderDeploy.putBackEachFileJudged` (shared for #1111 point 2) judges each file by hash after its leftovers are settled: wanted side left, heading-to side exchanged back, neither side (changed by hand) never moved, overwritten or taken into the held place. `putBackTheMovesGivenUp` answers `PutBackAnswer`; at `UndoRecovery.swift` near 151: every verifiable file back, then the ordinary settle closes the step `interrupted` and clears the list (`undo.recoveryCases`); a Redo that had moved the hand-changed page (its old page only in the held place, `fileWhoseOldPageIsOnlyHeld`) stays in flight with `.changedSince(firstPath: deploy folder)`, the held place kept (Windows fix D exception).
- L2: the judged put-back moves nothing back the other way on a refusal; with the cause still there the first exchange is refused and no file of the deploy folder is rewritten. The door's own forward move after a settle still exchanges back on its refusal (unchanged).
- Tests (door, `move`): the menu greys a given-up step while a page is changed since, so "chosen again" goes through the list's door (the assistant's path). The fixture's `refusedPartWay` leaves one file (`index.html`) moved, not two of four.
- Must-fail rows 10 to 13 (mine); not run.
- NOT done: invariant 2 (MEDIUM 1, settle at a new change), L1 (lease), L4 (menu checks in the new-step tests), the must-fail row for the settle at a new change. Stopped on the token budget.
- Classes run: UndoDeployFolderAndFirstTests 27 of 27; UndoDeployRealFolderLegTests, UndoDeployStepTests, UndoKeptPlaceSweepTests, UndoScheduledDeployRunStepTests, UndoWebsiteOpFormatTests, UndoWriterScanTests, UndoLaunchRecoveryTests: 65, 1 skipped (pre-existing), 0 failures.

## Part b: a cut-off folder move is put back at the next start (2026-12-19)

Writer (Opus), started 00:32, hard stop 01:52. Base 5f3ae295c. Brief `2026-12-19-mac-1111b-a-cut-off-folder-move-is-put-back-at-the-next-start.md`.

- `UndoRecovery.run`, after the schedule check: an `undoing` / `redoing` step of a DEAD process that moves a folder goes through `UndoFolderDeploy.settleACutOffMove` before `settle`. Every file of every folder op on the heading side (`verdict` heading `.alreadyThere`): only the leftovers settled, the settle records it made. A folder not there (`.cannotTell`): left to the settle, which leaves it in flight. Else `putBackEveryFolder` (the shared core of `putBackTheMovesGivenUp`, now counting files) runs part a3's `putBackEachFileJudged` on each folder op on its own (leftovers first; a file on neither side never moved; the held-only exception left in flight, `.changedSince`).
- `settle(foldersPutBack:)`: files put back before it make the outcome `rolledBack` (one `rolledBackLine`, its count including them), never `nothingTookEffect`; with a file in the way, `interrupted` as before. Given-up-here steps (parts a2/a3) pass 0: unchanged. A live process's step never reaches it (the lease check at the top).
- Tests (`UndoDeployFolderAndFirstTests`, 7 new). The cut is stood in by `UndoKillPoints` `.afterTheLastSwap` (the folder is the last swap target, `UndoCheck.swift` 593), then the files it had not reached exchanged back through the mover; the next start is `UndoRecoveryLeases.recoverHolding` on a new list whose `processIsAlive` says dead. Red at ac81ff6aa: 4 tests, 10 failures (Redo recorded `done` with the folder mixed; Undo left mixed; copies left).
- Must-fail rows: `mac-app/notes/1111-b-mustfail.json`, 6; not run.
- NOT done: the two-folder-ops-in-one-step test (each op is judged on its own in `putBackEveryFolder`'s loop, but no test proves it).
- Classes run: UndoDeployFolderAndFirstTests 34, UndoLaunchRecoveryTests, UndoWriterScanTests, UndoDeployStepTests, UndoDeployRealFolderLegTests, UndoKeptPlaceSweepTests, UndoStoppedStepTests, UndoJournalContractTests, UndoDeployWebHostTests, UndoActionStepsTests, JournaledStepTests: 176 passed, 1 skipped (pre-existing), of 177.
