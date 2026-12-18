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
