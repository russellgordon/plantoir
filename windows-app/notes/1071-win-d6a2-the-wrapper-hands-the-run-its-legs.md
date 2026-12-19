# #1071 D6a2 (Windows): the scheduled deploy's wrapper hands the run its legs, and the run makes the step

Start 21:22 (2026-12-18), hard stop 23:02. Branch `issue/949-d6a2-the-wrapper-hands-the-run-its-legs` from D6a's head 91ddb7f1f. VM A (`vma`), lock owner `wd6a2`.

## Commits

- 209f8dad0 rider: `AnotherJobsScheduleStepIsUntouched` now asserts exactly one `scheduleRan` line, seq 2, `Job`. The clerk re-runs D6a's row 6 (`1071-wd6a-mustfail.json`, the row named "8 another job's Schedule Deploy step runs out too") against this head: it must go red. Why it stayed green: the door wrote a `scheduleRan` for the other job's step too, and the fold ignores a line whose job is not the step's, so no state changed and no test counted lines. Also `UndoDoor.TakeOffTheScheduleOf` walked every done step; the mac walks only steps below the deploy's own seq (`JournaledWrite.swift` 463). Matched: it now takes `deploySeq` and skips `seq >= deploySeq`.
- b01f709a2 tests first, RED by compile on VM A (`ScheduledRunLegs` missing, `World.Lists` missing, `WriteWrapperScript` takes 10 arguments).
- 137e44e44 product; ac417f0a1 writer scan entry and two tests updated for the new wrapper; c6af08847 one more test (no direct stamp when a leg failed).

## What landed

- `ScheduledRunLegs` (new, `Plantoir.Core/Assist`): names the `.legs` file (`<ScheduledScriptsDirectory>\<SafeName(task)>-<guid>.legs`), reads it into `UndoDeployLeg`s from `decision.DeploysTo` by index (exit 0 = succeeded; no `leg` line = not succeeded; replaced line = `UndoDeployRecord.LastLineIn`), and records through `RecordTheDeploysStep` with `ScheduledDeployThatRan = job.TaskName` and madeBy from `MadeByOfTheScheduledRun`. No leg succeeded: returns before the list is opened. `NoStep`/`RefusedNothingChanged` with every leg succeeded and a fingerprint: `SectionPublishState.RecordPublish` directly (AssistWorkspace's rule). The file is deleted in a `finally`.
- `ScheduledRun.Execute`: names the file and takes `FragmentNames` before writing the wrapper; records in a `finally` around `world.RunWrapper`, inside the leases. `World.Lists` (internal) is the test seam; null = `UndoLists.Current`.
- `TaskScheduling.WriteWrapperScript(..., legsPath)`: the fingerprint line after the fingerprint step; every leg captured with `Start-Process` and both redirects (the remade-marker scan stays Cloudflare-only); `Select-String -SimpleMatch UndoDeployRecord.MarkerPrefix` on both logs, appended after the leg's `leg<TAB>index<TAB>exit` line; plain run with only the `leg` line when `$healthDir` is missing. The `scheduled\pending` sentinel block is gone. `SafeName` is internal now.
- The trail sentence "(scheduled deploy)" moved letter for letter to `ScheduledDeployCompletion.NoteWhatWentOut`, used by `ConsumePending` and the run (written when the step holds the stamp, and when the stamp is written directly).
- Folder leg (done-means 5): captured and handed over; with no kept place `RecordTheDeploysStep` makes no op for it and writes no trail line (`UndoDeployRecord.cs` 351-359: the note is only for a leg whose `KeptPlace` is not null). The mac's `testAFolderLegIsNotRecordedAndTheTrailSaysSo` does not hold on Windows; left for D6b, which gives folder legs their kept places.
- Writer scan: `ScheduledRun.cs`'s reason says the run's deploy goes through the door; `ScheduledRunLegs.cs` named (1, its own hand-over file). No ledger row held for the run's step or stamp.
- Not changed: `PublishAndLauncherContractTests.TheTwoRulesThatAreNotOutcomesAreAnsweredByTests` still names `ScheduledDeployCompletionTests.ConsumePending_...` for "a deploy scheduled to run overnight records the same way" (still true for an old wrapper); the reviewer may want it pointed at `UndoScheduledDeployRunStepTests.ARunsLegsAreOneDeployStepWithTheStamp`.

## Runs (VM A)

- 137e44e44: 250 passed, 3 failed, 1 skipped of 254 (17 classes). The 3 were fixed in ac417f0a1 and re-run: UndoScheduledDeployRunStepTests, ScheduledRunTests, UndoWriterScanTests 49 passed, 1 skipped.
- c6af08847: UndoScheduledDeployRunStepTests 14 of 14.
- Classes: UndoScheduledDeployRunStepTests, ScheduledWrapperRunTests, UndoScheduledDeployPlaceTests, UndoDeployStepRecordTests, UndoDeployStepTests, ScheduledRunTests, ScheduledDeployCompletionTests, PreviewCommandTests, PublishAndLauncherContractTests, ScheduledDeployReusesTheLastBuildTests, ScheduledHealthFindingsTests, ScheduledPublishOutcomeTests, SectionFingerprintPythonParityTests, UndoWriterScanTests, NamedGapLedgerTests, UndoFoldMovesContractTests, UndoDeployLaterStepTests.

## Must-fail rows

`vm-tools/guest/1071-wd6a2-mustfail.json`, 8 rows, each `old` found once at c6af08847. Not run by me. Plus D6a's row 6 against this head.

## Set aside (Round 30: the line that would show each)

- Plantoir.exe killed after the wrapper and before recording: a `.legs` file left in the scheduled scripts folder, and the trail's scheduled-publish outcome with no `applied` for a `deploySection` after it.
- The wrapper killed between a leg's end and its `leg` line: the leg's host shows a new deploy; the step lacks that leg's op.
- A wrapper set before bundle 3: its sentinel still consumed by `ScheduledDeployCompletion`.
- The applied closing kept in memory when the lock stayed busy (D6a's line).
