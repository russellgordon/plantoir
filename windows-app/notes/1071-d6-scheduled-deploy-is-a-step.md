# #1071 D6: a deploy set for later is a step when it runs (Mac line)

Started 02:11 on 2026-12-17, hard stop 04:11. Branch `issue/1071-d6-scheduled-deploy-is-a-step` from `origin/day16/mac-line` b32daf7a7.

## Step 1: D4a fix review, MEDIUM A, and D3b review LOW 1

- `UndoWebsiteRecovery` moved, unchanged, out of `UndoWebsiteHost.swift` into `UndoWebsiteRecovery.swift` (the only touch of the host file: a deletion at its end).
- `settle` takes the cut-off steps' leases, reads each website ahead (`UndoMovePlaces.readAhead`) and passes that same places to `recoverHolding`: inside the list's lock only a roll-back reaches the host. A host that did not answer (a reading, or a roll-back turned down) is asked again only on `UndoRefusedSwaps`' schedule (key `website settling#<folder>`).
- Tests first 374852d52 (RED: both new `UndoDeployWebHostTests` rows failed at head).
- D3b LOW 1: `noteTheReportWasDropped`, one `action met an error` line when the build's report part is dropped. u7-26 LOW 1 (rides on): `removeKeptPlaces` writes one line, with no path, when a kept folder cannot be removed.

## Step 2: D6

- `UndoScheduledDeployRun.record` (Models/Undo): after the job's script exits, `runScheduled` hands it the log from `logSizeBeforeRunning` on and the fragments there before the run. One `deploySection` step on the list of the job's own working folder (`ScheduledDeploy.workingFolderURL(forCourseDirectory:)`), with a `website` op per web line, the fragments the run made, and the stamp when every leg succeeded (`recordTheRun`'s new `stamp` closure takes the sentinel's destinations; the step holds the stamp, written directly only when the door changed nothing or no step is made). No line at all: nothing recorded, the Schedule Deploy step stays.
- One place makes a deploy's step: `UndoDeployRecord.recordTheWebsite` and `recordTheMadeFragments`, called by the runner and by the run.
- The Schedule Deploy step leaves in the lock that writes the deploy step's `applied`: `JournaledWrite.finish(takingOffTheScheduleOf:)` appends D2's `scheduleRan` line for the newest done step that set that job (`UndoOpsDraft.scheduledDeployThatRan`, `JournaledStep.scheduledDeployThatRan`).
- `madeBy` is the scheduling step's (derived, not asked); with that step gone, `sheet`.
- One mode (no shadow test, Round 25). No contract change: D2's `scheduleRan` already names the line; nothing for NamedGapLedger.

## Where the brief was changed, and why

- Brief's fallback taken: the web-host step and the leaving step land. **D6b** (owed): folder legs (`PLANTOIR_KEEP_REPLACED_IN`) and the build's report (case 7) in a scheduled run. Today a folder leg of a scheduled deploy records no op and writes one trail line ("recording a deploy set for later to a folder"), which is case 6's behaviour for every job.
- D6's own tests were written with the code in one pass, not seen RED; the 8 D6 must-fail rows stand for it.

## Runs

- `UndoScheduledDeployRunStepTests` 7 of 7; `UndoDeployWebHostTests` 21 of 21; `UndoDeployPreflightTests` 8 of 8.
- Changed and related, 336 tests in 21 classes: all pass but `RealHomeTripwireTests.testOnlyTheSeamAsksForTheHomeFolder`, which fails at the base too (`UndoWebsiteHost.swift` 419, `NSUserName()` in D4a's Keychain read; D4b's file, not changed here).

## Must-fail rows

`windows-app/notes/1071-d6-mustfail.json`, 10 rows, each `find` exactly once at head; not run here.

## Set aside (Round 30: the log line that would show each)

- The app open on the same section while the run records: the menu refreshes when Plantoir becomes active. The journal's lines show it.
- Two jobs for the same section and moment from two working folders: each removes its own step by label. The journal's `scheduleRan` line names the job.
- A deploy step the door refuses in the scheduled run (list busy past its wait): the stamp is written directly, the Schedule Deploy step stays. Shown by the trail's "recording the deploy as a change Undo can take back" line.
