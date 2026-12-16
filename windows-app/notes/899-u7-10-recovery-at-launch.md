# #899 u7-10: live recovery runs at every launch, before anything is offered (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-10-recovery-at-every-launch.md`, run brief `2026-12-15-RUN.md`. Base: u7-8's head 9cfdc004a (a stack), not `origin/dev`. Branch `issue/899-u7-10-recovery-at-launch`, same worktree as u7-8 (`wt-899-u7-8`). Started 01:15 on 2026-12-16; hard stop 03:25 for the whole line.

## Premise check (01:15 to 01:25, at 9cfdc004a)

- Holds: there is no launch recovery. `UndoRecovery.run` and `recoverAndRederive` are called only from a step's begin and finish (`JournaledWrite`), the trash door (`UndoTrashOp`) and an Undo or Redo (`UndoCheck`). `applicationDidFinishLaunching` already skips the updater under `WorkspaceModel.isRunningTests`, and so does this piece.
- Changed: `recoverAndRederive` always runs `.live`. For shadow, the launch takes the lock and runs `UndoRecovery.run(mode: .shadow)` itself, which records only.
- Changed: recovery now also settles replacement pairs (u7-7a/b) and section restores (u7-6b). Both are inside `UndoRecovery.run`, so the one launch call covers them with no code of its own. They are not re-tested here: u7-7b's kill test and its lows already drive a dead process's Replace through the same `UndoRecovery.run`.
- **Changed (U7e mostly done since U3c):** a step closed `couldNotPutBack` no longer writes the `undo rolled back` line. Since U3c it writes its own event, `undo could not put back a change that stopped`, whose contract line already says "because what it needs to put it back is no longer in the list". `undo rolled back` with "changed by hand since" is written only for `changedByHand`. So there is no line to correct. Test 5 pins the case at launch with the contract's words. `undo.laterPieces.U7` still listed both "recovery at every launch" and the line correction as to do, and is corrected to say both are done (the contract change).
- U7m's gap (a page hand-edited while its kept original waits): test 6 pins it. Launch recovery keeps the hand edit and closes the step changed by hand, so no page is lost and nothing changed.
- Main actor: the call starts a `Task` whose recovery is `@concurrent`, so neither the lock nor the walk runs on the main actor. The flag the menu reads is `UndoLaunchRecovery.hasRun`, with `untilItHasRun()` to await. There is no timed wait.

## The invariant (as built)

`UndoLaunchRecovery.startAtLaunch()` is the second line of `applicationDidFinishLaunching`, and does nothing under the test host. It starts one `Task` per launch whose recovery is `@concurrent`. Live mode runs `UndoRecovery.recoverAndRederive` over the app's list (`UndoJournalLocation.standardJournal()`, trail lines installed). Shadow mode runs `UndoRecovery.run(mode: .shadow)` under the lock, which records only. The mode comes from `UndoSwitch.currentMode`. `hasRun` turns true only after recovery ends, and `untilItHasRun()` awaits it (u7-13 reads one of them before it offers). A list that cannot be locked at launch is left for the next action's recovery, as before.

Contract: `shared-rules.json` -> `undo.laterPieces.U7`. "recovery at every launch" now says it was done in u7-10, and the sentence asking for the `undo rolled back` line to be corrected for couldNotPutBack now says that U3c already settled it. No case and no teacher-visible words changed.

## For documentation 12 (Windows)

At launch, before Edit ▸ Undo can offer anything, run recovery once over the whole list in the switch's mode, off the UI thread (live: repair and re-derive; shadow: record only). Never under the test host. Expose a has-run flag the menu reads. couldNotPutBack writes its own line ("undo could not put back a change that stopped"), never `undo rolled back`.

## Runs

- Tests first 756631516: with `UndoLaunchRecovery` a skeleton (`recover` and `startAtLaunch` empty). Red in a real build, 01:18: all 7 failed, 14 assertions. For example: "the first page is put back" (65 bytes against 43), "nothing left in flight" (1, not 0), "the flag is true and the step is settled", "the launch does not start recovery", and "U7 still lists launch recovery as to do".
- Green at the head: 14 of 14 classes (UndoLaunchRecoveryTests 7, UndoWriterScanTests, SharedRulesContractTests, ContractTextShapeTests, UndoJournalContractTests, UndoKeptCopiesTests, FileFormatsContractTests, AppUpdatesStartTests, SectionDetailStructureTests, UndoRenameFolderStepTests, UndoSettingsStepTests, PreviewBuildRecordTests, ToolchainFingerprintTests, UndoReplaceReferenceStepTests), through xlock. The app was never launched.

## Must-fail lines

`windows-app/notes/899-u7-10-mustfail.json`, 4 rows: no launch call (1); the flag set before recovery (2); recovery run live in shadow (3); couldNotPutBack said with the old "changed by hand" line (4). Each `find` occurs once. Not run by the writer. A fifth row, the test host's guard removed, was not written: running it would start recovery on this Mac's real list.

## Gates owed

Both gates (the contract text changes).

## Parked / Set aside

Parked: none. Set aside: none.

## Self-check

One invariant, no interface change, no new teacher-visible words. Own classes only, through xlock, and Plantoir never launched. House style followed, with no GCD and no timed wait. Must-fail rows written and not run.
