# #899 u7-10b: at launch, one settler, and the sidebar shows what it settled (Mac)

Brief: `vm-tools/briefs/2026-12-16-u7-10b-one-settler-at-launch.md`, run brief `2026-12-15-RUN.md`, findings `2026-12-16-sweep-int27.md` (MEDIUM 1, MEDIUM 2, LOWs). Branch `issue/899-u7-10b-one-settler-at-launch` from `origin/issue/899-u7-12-undo-takes-the-lease` (99074f80b), with `origin/day16/integration-27` merged in as the first commit (d2df81cd1; `origin/dev` is inside it). Worktree `wt-899-u7-18`. Started 02:10 on 2026-12-16; hard stop 04:10.

## Premise check (02:10 to 02:20, at d2df81cd1)

Tests first, 68714bc7f, run red in a real build in a scratch worktree at that commit (02:21, 21 tests, 10 failures):

- MEDIUM 1, the lock: holds. `testRecoveryOverADoneRestoreDoesNotWaitForItsOwnLock` waited 10.03 s and heard "ICS3U list could be had: false" (recovery's set-aside asked for the lock it already held).
- MEDIUM 1, two settlers and two endings: holds. `testLaunchWithTheFolderOpenSettlesADoneRestoreOnceAndKeepsItsUndo`: the window's reading settled the record while launch recovery was started (0 waiting, not 1), and the restore's own step was off the list (0, not 1: no Undo). The swap case failed the same way.
- MEDIUM 2: holds. `testNotPutBackIsSaidAndTheNextOpeningPutsItBack` in the app's order (a window opens the folder in this same process): the place still held nothing, not the old course, and nothing was locked. `testAReplaceKilledThenALaunchWithTheFolderOpenShowsTheCourse`: recovery put the old course back, but the window never read again, so it was not in the sidebar.
- `testLaunchWithNoFolderOpenThenTheFolderOpened` was green but took 10.6 s (the same lock wait).

## The invariant (as built)

One order by construction, no second claim:

- `UndoLaunchRecovery` is owed from the app's first moment (never under the test host; a test's `start` owes one). While it is owed and has not run, `WorkspaceModel.reloadCourses` lists the folder but leaves every restore settle to it, and awaits its end (`untilItHasRun`, which also waits for a recovery owed and not yet started, by continuation), then reads the folder once more (`readingAfterRecovery`). So one settler for each record, and a course recovery put back or moved is in the sidebar.
- A settle run inside the list's lock (`UndoRecovery.run` -> `UndoReplaceContents.settleTheCourses`, now handed the writer) carries it in `RestoreSettle.Context.heldList`; the set-aside after a settled `done` restore goes through that writer, never a second `withLock`.
- Both settles pass the restore's own step (`journalStep`'s number) as `except:`, so the step is kept and Undo is offered whichever settles first.
- `ReferenceReplaceWording.couldNotPutBackYet` (not reworded) is made true: a live step this process leaves part way (`JournaledWrite`'s `leftPartWay`, live only) is noted in `UndoStepsLeftHere`. When a window next opens that working folder (`chooseWorkspace`, its first reading only), the reading starts a recovery off the main actor that settles those steps of this folder (`UndoRecovery.run(settlingStepsLeftHere:)`), then reads again. An ordinary reading again (after a restore, a rename) does not, so a stopped step stays in flight there for its offers (Get Ready's restore offer sets it aside). No test pins this narrowing on its own; no row is written for it. The reading after a recovery starts none, so a step still not put back is never retried in a loop.
- The old `openTheFolderAgain` test (recovery before the reading, every process dead) is replaced by one in the app's own order.

No GCD, no polling, no timed sleep. No new teacher's sentence.

## LOWs (own commit)

- `undo.laterPieces.U7`: says U7 moves the step off the main actor (u7-11's `makeOffTheMainActor`; the synchronous callers are u7-11b's), and what u7-10b added to launch recovery.
- `undo.rule.recovery`: one sentence for a step this process left part way, settled when a window of this process next opens its folder.
- `file-formats.json` `opKinds.removeTree`: the unzip folder is removed only when no live process uses it (the `unzip-owner` file, u7-11 C-L1).
- `NamedGapLedger.cs`: the two "until then its reader treats trash / storeHeld as unknown" clauses cut from `Reason899U5`; the `UndoStoreHeldCases` summary says no row is held since W9b.
- `ReferenceReplacer` swap: `step.makeOffTheMainActor()` in place of `Task.detached`.
- vm-tools `guest/899-w9a-mustfail.json` R4, R6, R7, R11 and `guest/899-w9b-mustfail.json` rows 6 to 9: marked `supersededBy: guest/899-w9c-mustfail.json`, not re-aimed, never to be run.
- "With the switch off nothing puts back a Replace stopped part way": no code. The switch goes on with the release; the piece that turns it on should note it in case it ships off.
- u7-5a's row 3 re-aimed at the new `settleTheCourses(..., writer: writer)` call. u7-7b's row 1 (`try world.swap(step)`) already did not find its text before this piece (the call is `try await world.swap(step)`); not changed here.

## For documentation 12 (Windows)

At launch, while the launch recovery is owed and has not ended, a window's reading lists the folder but settles no unfinished restore, and reads the folder again once recovery has ended. A restore settle run inside the list's lock sets aside through that same writer. Both settles keep the restore's own step (the record's `journalStep`). A step this process leaves part way is settled when a window of this process next opens that folder, off the UI thread, then the folder is read again.

## Must-fail lines

`windows-app/notes/899-u7-10b-mustfail.json`, 5 rows, each `find` once (checked by script), not run by the writer.

## Gates owed

Both (the contracts' explanations change).

## Parked / Set aside

Parked: none.

Set aside: a restore record settled by an action's own recovery (a step's begin, off the main actor since u7-11) at the same moment as a later reading's settle in the same process. The claim still does not keep two threads of one process apart. A teacher would need a restore killed by another process, then this process's reading and its next action at the same instant after launch recovery ran, which settles every dead process's record first.

## Review fixes (2026-12-16, on u7-12b's branch; review `2026-12-16-review-u7-10b.md`)

- MEDIUM 1: a new window that opens the folder is an opening, as `chooseWorkspace` is: `reopen`'s `.reopen` case (File > New Window or the Dock icon after the last window closed, a restored window, a scheduled deploy's notification) and `adoptFolderForNewWindow`'s `.requested` and `.sameAsOpenWindow` (a window beside one already on the folder) set `opensTheFolderAtThisReading` around their reading. So `ReferenceReplaceWording.couldNotPutBackYet`'s "the next time this working folder is opened" holds there too. The assistant's, the MCP server's and the Section menu's models call `adoptRestoredPath` directly and are not openings.
- L1: `recoveryAReadingWaitsFor` answers a settle already under way before it asks `opening`, so an ordinary reading in a second window waits for it.
- L2: `testTheWindowReadsBeforeRecoveryStarts` (the app's order: the reading, then `start`); green by reading, as the review said. `UndoLaunchRecovery.oweARecoveryForATest()` makes the launch owe one.
- L3 (two lines): a reading that leaves its settles to a recovery does not place or clear built websites; the reading after the recovery does.
- Tests first (9bc60fdb9), RED: `testANewWindowReopeningTheFolderPutsItBack`, `testANewWindowBesideOneOnTheFolderPutsItBack` ("nothing" is not "old"; not in the sidebar), `testAnOrdinaryReadingWaitsForTheOpeningsSettle` (nil is not the settle). Head: UndoLaunchRecoveryTests 13, UndoReplaceReferenceStepTests 12, ReopeningTheLastWorkingFolderTests, AdoptRestoredPathCallersTests and the reading's and scanners' classes: 51 classes, 796 tests, 0 failures.
- Must-fail: `windows-app/notes/899-u7-10b-review-mustfail.json`, 3 rows, each `find` once, not run.
- Set aside: the writer's case stays set aside; nothing built for it.
