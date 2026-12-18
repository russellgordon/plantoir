# #949 S6 (Windows): deploy later is a step

Start 05:15 (2026-12-18). Hard stop 07:05.

Branch `issue/949-s6-deploy-later-is-a-step`, from 0a90e0c37. Writer: Opus (Windows writer).

## What landed

- `Plantoir.Core/Assist/TaskScheduling.Step.cs` (new, `TaskScheduling` made `partial`): `ScheduleDeployAsAStep` and `CancelScheduledDeployAsAStep`, each ONE section step (actions `scheduleDeploy`, `cancelScheduledDeploy`, holds `section`), ops `external` `scheduledDeploy:<task name>` only. Set: before = not set, or the task's value when the section already has one (a replace, one step); after = `{xml, job}` as written. Cancel: one op per task this folder has for the section, after = not set. The op's write is `UndoScheduledDeployPlaces.Write` (Win-25): no second register or remove. Refused by Task Scheduler: no step, the job taken back by the place, the words as today ("Windows would not accept the scheduled task: ..."), read from a thread-static `LastRegistrationRefusal` / `LastRemovalRefusal` set in `RegisterExactly` / `CancelByName`. Another change under way: `DeployLaterRefusedForAnotherChangeException` with `RefusedForAnotherChange.Said(DeployLaterSet|DeployLaterCancelled(...))` (Round 18, then waitAMoment).
- `TaskScheduling.Schedule` and `Cancel` are now `internal`: no caller in the app or plantoir-mcp can reach them (done-means 1 held by the compiler, and by test 7's source scan).
- Callers: `SidebarPane.xaml.cs` set (madeBy `sheet`) and cancel (madeBy `menu`); `PlantoirTools.ScheduleDeploy` and `CancelScheduledDeploy` through new `AssistWorkspace.ScheduleDeployAsAStep` / `CancelScheduledDeployAsAStep` (`NewUndoStep`, so madeBy is the surface's: `builtInAssistant:<id>` or `outsideAssistant::<id>`, the outside one on a list of its own, M7). The assistant window lands in `AssistToolRunner.RunAsync` -> `IToolServer` -> plantoir-mcp's `PlantoirTools.ScheduleDeploy` / `CancelScheduledDeploy`: the same function as the outside assistants'.
- Not a step (unchanged, `notAStep`): `ScheduledRun.cs` 515 (the run's tidy, D6), `ScheduledDeployRemoval` via `CancelFor` (S2), `PlantoirTools` 1843's rollover turn-off (S7b), `cancel_scheduled_deploy` with nothing set (no step, its existing answer).
- Writer scan: `TaskScheduling.cs` is `door:` with its reason; no `waitsFor` left for U7 there.
- No interface change, no new words. INTERIM-OK: none needed (no interim state built).

## Runs

- s6-1 (head 718307bb5, red at tests-first d0f969629): RED-CHECK 6 of 7 failed at the tests-first commit (the one that passed was test 6, the refusal: the old path also left nothing). Green: 508 of 514 in 21 classes, 5 failed: `TheAssistantsSetAndCancelAreTheSameSteps` (test fault: course target `folder`, the contract's is `local_folder`; nothing was scheduled), `UndoWriterScanTests` x2 (the `deploy.ps1` literal moved into the new file; `door:` is only for `Plantoir.Core/Undo/`, so both entries are `notAStep` with their reasons), and `QuestionDialogScanTests.EveryQuestionWithNoDefaultUsesTheHelper` / `DialogTitleScanTests.EveryDialogIsCounted`, both on `Views/AssistWindow.xaml.cs`, a file this branch does not touch (`git diff 0a90e0c37 --stat`): from the base, explained and unrelated.
- s6-2 (head 80f14a9de): 72 passed of 73, 0 failed, 1 skipped, in `UndoDeployLaterStepTests` (8 of 8), `UndoWriterScanTests`, `ScheduledDeployTests`, `ScheduledRunTests`, `AssistantReadsSettingsAtTheCallTests`. The other 16 classes of s6-1 were green there and nothing they read changed since.

## Must-fail rows

`vm-tools/guest/949-s6-mustfail.json`, 8 rows, every `old` found exactly once at the head (checked by script); not run by the writer. Rows 1 and 2 of the brief (the sidebar calling `Schedule` / `Cancel` directly) cannot compile now that both are `internal`; rows 1 and 2 here break the same thing one level down (the step's `Make` replaced by the direct call), caught by tests 1 and 2. Row 6 and row 8 break the assistants' set and cancel (test 5), row 7 makes the run's tidy a step (test 8).

## Not done (its own piece: S6b)

- The contract replay: `UndoActionStepsOnWindows` (scheduleDeploy, scheduleDeployReplacing, cancelScheduledDeploy), the 18 traces action-283 to action-300 and the five `UndoStepCases` are still held under `Reason899U7` in `NamedGapLedger.cs`; the replay does not make these steps yet. Their values are the mac's `{plist, script}`; they would be laid in Windows' `{xml, job}` form as Win-29 did for action-277 to 282.
- Round 37 number 9 (Remove Scheduled Deploy no longer asks first on Windows): not done. `ConfirmCancelScheduledDeploy`'s question, `ScheduledDeployRemovalWording.Question/Message/RemoveButton/CancelButton`, their tests and the two dialog census counts for `SidebarPane.xaml.cs` go in S6b, with the HIG's Alerts section read live then (not read in this piece, since nothing a person sees changed here).
- `RefusedForAnotherChange`'s `deployLaterSet` / `deployLaterCancelled` are now said; the ledger's `Reason899U7_22` member list still names them as held (S6b releases the line).

## Unproven

- Real Task Scheduler: the set's after is the definition as written (`AsAFile(TaskXml)`), as the mac's is the plist as written. Win-30 measured COM's reading differs from the pipe's in line ends; whether Task Scheduler gives back what `TaskXml` registered byte for byte is not measured. If it does not, Undo of a set on a real machine says the task changed since. Every test here runs on the fake scheduler.

## Questions for Russell

1. (For the director, before S6b) Should the set's recorded after be the definition Task Scheduler reads back once registered, rather than the one written, if the VM shows they differ? That needs a door hook (after read at the write), which no step has yet.

## Set aside (very unlikely; none built)

- A task set before #309 under the old name (`TaskScheduling.OldNameFor`, outside `NamePrefix`): the cancel reads it as cannot tell and the step is refused; trail/alert "Windows would not remove the scheduled task: ..." with the door's words. How reached: a deploy for later set before #309 and never set again.
- The set's earlier task cannot be read (definition unreadable or its program gone): the before is recorded as not set and the door refuses the step; "The scheduled deploy could not be written down: ...". How reached: the program moved by hand while a task stands.
- The job file written and the registration refused and the job then cannot be taken back (`PutBack` fails): no step recorded, a job file left. How reached: the scheduled folder read-only between two calls.
- A set and a cancel on two threads at once: the thread-static refusal words are per thread, so each reads its own; no case found that crosses. How reached: two windows pressing at the same instant.

## Self-check

One invariant; tests first seen red (s6-1 RED-CHECK); own classes plus the readers of the changed files only; 8 must-fail rows, none run; no interim state, no new words, no interface change; no real scheduled task in any test (FakeScheduler); no real site.

## S6b

Start 05:32 (2026-12-18). Hard stop 07:12. Writer: Fable (Windows writer). Tests first: a444f3fcb.

### Job 1: does Task Scheduler give back a definition byte for byte? No.

Measured on VM A, 2026-12-18, `vm-tools/guest/949-s6b-readback.ps1` (one task, "S6b readback probe TEST ONLY delete me", registered, read back through COM twice, registered again from its read-back, deleted in the same run; "left behind: no"): the text of `TaskXml`'s shape (961 characters with LF, 974 with CRLF) came back as 1,159 characters in both cases, never equal, not even with line ends folded. Task Scheduler adds `RegistrationInfo` with `<URI>\<task name></URI>`, re-lays and re-indents every element (Triggers after Settings), drops what is its default (`Enabled`, `ExecutionTimeLimit PT72H`, `RunLevel LeastPrivilege`), adds `IdleSettings`, and writes the user as a SID. Two reads gave the same text, and the read-back registered again gave itself back: a fixed point.

So an Undo of a set on a real machine would have said the task changed since. Done (`TaskScheduling.Step.cs`, `AsTaskSchedulerGivesItBack`): before the step is recorded, the text is registered once under a reading name of its own (`Plantoir deploy reading <guid>`, never the task's name, which may hold the earlier task of a replace), read back, and removed in a `finally`; its URI's reading name becomes the task's, and that form is the op's after, so the op's write registers the fixed point and Undo compares like with like. No door change, no contract change. A refusal at the reading is Task Scheduler's words, as today, nothing written. Test 9 `ASetThatTaskSchedulerRewritesIsStillUndoneAndRedone` (the fake scheduler's new `Normalises`, made a fixed point that names the task, as measured).

### Job 2: the contract replay: NOT done

`Reason899U7`'s rows (the three steps, the 18 traces action-283 to action-300, the five step cases) are still held: the replay needs a schedule laid in Windows' `{xml, job}` form, the Windows action driven by name in `UndoActionStepsOnWindowsTests` and the traces' externals matched (`MatchTheExternal`), more than this piece's budget left. Its own piece. `Reason899U7_22` corrected: deployLaterSet and deployLaterCancelled are said since S6.

### Job 3: Round 37 number 9: done

Apple's HIG, Alerts, read live 2026-12-18 (developer.apple.com's page data; the page itself renders only its title): "Use alerts sparingly." "Avoid displaying alerts for common, undoable actions, even when they're destructive." Remove Scheduled Deploy is one Undo step, so it asks nothing: `ConfirmCancelScheduledDeploy` is `RemoveScheduledDeploy(course, number)`, no dialog; `ScheduledDeployRemovalWording` keeps only `MenuItem`; `RemovalQuestionsContractTests` reads only `menuItem` and checks no dialog (`RemovingAScheduledDeploy_AsksNothingFirst`); `DialogTitleScanTests` 17 to 16 and `QuestionDialogScanTests` 3 to 2 for `SidebarPane.xaml.cs`; `ReferenceInterfaceTests` names the new function. The contract's question words stay, said by neither app, until the Mac's issue takes them out (ledger comment at #1091 Mac B updated; no row holds them, so no gap row).

### Job 4

`QuestionDialogScanTests.EveryQuestionWithNoDefaultUsesTheHelper` and `DialogTitleScanTests.EveryDialogIsCounted` fail on the base on `Views/AssistWindow.xaml.cs` (S5c fixes them): not fixed here, left out of the count.

### Must-fail rows

Rows 9 to 12 added (12 in all): 9 the after as written, 10 the reading task left registered, 11 the reading name kept in the URI (each caught by test 9), 12 the question back (caught by `AsksNothingFirst`). Each `old` found once at the head; none run.

### Set aside (very unlikely; none built)

- The reading task cannot be removed after it is read (removed by hand at that instant, or the service stopped): a task named `Plantoir deploy reading <guid>` is left; its run finds no job and does nothing (ruling 8). Trail: none; how reached: Task Scheduler stopping between two calls.
- Plantoir quits between registering the reading task and removing it: the same leftover. How reached: a crash in that instant.
- The read-back cannot be read (COM and the pipe both fail): the after is the text as written, and a later Undo says changed since. How reached: Task Scheduler stopping between the register and the read.

### Runs (S6b)

- s6b-1 (head feb8ae8b0, red at a444f3fcb): RED-CHECK 1 of 9 failed at tests-first, the new test 9. Green 125 of 129 in 13 classes, 3 failed: the two `AssistWindow.xaml.cs` scans (base, S5c's) and `ReferenceRefusalTests.ARunThatFiresRefusesAndCancellingIsAlwaysAllowed` (test fault from S6: its fake task had no definition, so the cancel step read it as cannot tell; the test now gives it one whose program is there, as Task Scheduler always does).
- s6b-2 (head 7e64ccc8b): 700 passed of 703 in 30 classes (the brief's classes, s6-2's, and every class that scans a file changed here), 2 failed, both the `AssistWindow.xaml.cs` scans (base, left out), 1 skipped.
