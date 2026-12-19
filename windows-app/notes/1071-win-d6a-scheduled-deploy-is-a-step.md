# #1071 D6a (Windows): a deploy set for later is a step when it runs (part done)

Start 19:18 (2026-12-18), hard stop 20:58. Branch `issue/949-d6a-scheduled-deploy-is-a-step` from `origin/dev` 52bc7e991. Tests first 6ba926b9d (RED by compile: `UndoActionStep.ScheduledDeployThatRan`, `UndoDeployRecord.MadeByOfTheScheduledRun` did not exist); product e3bcf3ad2; test fix 133274292 (a missing `using`).

## What landed (the list half of the invariant)

- `UndoOpsDraft.ScheduledDeployThatRan` and `UndoActionStep.ScheduledDeployThatRan` (the mac's `JournaledStep.scheduledDeployThatRan`). The door passes it to `Finish("applied")`, whose one hold (`WriteClosingOrKeep`'s `thenInTheSameHold`) first writes one `scheduleRan` line (`UndoDeployStep.ScheduleRanLine`) for EVERY done step on the list that set that job (`UndoDeployStep.SetsTheScheduledDeploy`), then recovers and prunes. The contract says every one; the mac writes only the newest (`UndoOpsDraft.scheduledDeployThatRan`): Windows follows the contract.
- `UndoDeployRecord.MadeByOfTheScheduledRun(folded, job)`: the newest done set step's madeBy, `sheet` when none (the mac's `schedulingStep`).
- The run's step is still made by the one function, `RecordTheDeploysStep`; the run sets `step.ScheduledDeployThatRan` before calling it. No leg succeeded: no step and so no line (the mac's rule at `UndoScheduledDeployRun.swift` 64's guard: nothing recorded, the Schedule Deploy step stays).

## NOT done: `ScheduledRun` does not call it yet (the brief's premise does not hold)

- The leg logs do not survive: the wrapper itself removes each Cloudflare leg's `$deployLog` (`TaskScheduling.cs` 930) before `world.RunWrapper` returns, and a Netlify or folder leg's output is not captured at all (`& launcher` into the wrapper's stdout, which `RunWrapperForReal` does not read).
- The stamp is written by the wrapper itself (`TaskScheduling.cs` 1006, `$allSucceeded -and $fingerprint`), not by C#, so it cannot land in the step without moving it out of the wrapper.
- Both need the wrapper to hand the run each web leg's `PLANTOIR_DEPLOY_REPLACED:` line, the fingerprint and whether every leg succeeded (a file the run names, as the Cloudflare marker's record does), and the stamp written by the run through the step. That is wrapper work, its own piece (with D6b, which needs the same for folder legs and the build's report).

## Runs (VM B)

- wd6a-1 (133274292): 143 passed of 144, 0 failed, 1 skipped. Classes: UndoScheduledDeployRunStepTests, UndoScheduledDeployPlaceTests, UndoDeployStepRecordTests, UndoDeployStepTests, ScheduledRunTests, UndoWriterScanTests, NamedGapLedgerTests, UndoFoldMovesContractTests, UndoDeployLaterStepTests.

## Must-fail rows

`vm-tools/guest/1071-wd6a-mustfail.json`, 6 rows, each `old` found once at e3bcf3ad2: the job not passed to the draft; madeBy always sheet; no scheduleRan; scheduleRan in a second hold; only the newest set step; another job's step runs out too. Not run by me.

## Set aside (Round 30: the line that would show each)

- The applied closing kept in memory because the lock stayed busy 10 seconds: the `scheduleRan` lines are not kept with it, so the Schedule Deploy step stays on the list. Shown by the journal: an `applied` for the deploy step with no `scheduleRan` after it.
- A run killed between the step and its lines: not possible; `applied` and the lines are appended in one hold, so a kill leaves either the step in flight (recovery) or both.
- A task set before bundle 3 (the old wrapper): drains, as `ScheduledRun.cs` says.
