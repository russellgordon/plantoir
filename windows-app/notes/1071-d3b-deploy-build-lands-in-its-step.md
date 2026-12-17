# #1071 D3b: a deploy's build writes nothing itself; its changes land in the deploy's step (Mac line)

Started 01:44 on 2026-12-17, hard stop 03:34. Branch `issue/1071-d3b-deploy-build-lands-in-its-step` from `origin/day16/mac-line` 1acf96e83.
Tests first: 2d5df0757 (compiled; RED: 9 failures in 5 of 8 tests).

## What landed

- `MultiDestinationDeployRunner.run`: the build before a deploy passes `--report-preflight-changes` and a new report file in the builds folder, through `PreviewSettingsStep.appPreviewArguments`. `ScriptRunner.answersThePreflightLater` hands the line over as a preview's; `PreviewSettingsStep.report(line:file:)` reads it, checks its SHA-256 and removes the file; the report is held (`heldPreflightReport`) until the legs finish.
- `recordTheDeploysStep`: the report is planned last into the deploy's ONE step (`comparedReads`, `plan`: the preview's code, split out, never copied). A page or the settings changed since the build: the report's part is dropped, the deploy is still a step. No leg succeeded: nothing lands. After the step, `finishRecord`, then `ScriptRunner.answerTheHeldPreflight` writes the held activity lines and shows the console sentences; otherwise both are dropped.
- An outside assistant's deploy (no step, Round 27) does not pass the flag: its build writes as before.
- Scan: the runner's entry is `notAStep` (door entries must live in Models/Undo), no `waitsFor: #1071` left. `PreviewSettingsStep`'s doc and documentation 09 rewritten.
- One mode, no shadow test (Round 25). No contract change (`undo.deployStep.step` already names the preflight writes); nothing for NamedGapLedger.

## Runs

- `UndoDeployPreflightTests` 8 of 8.
- Changed and related: UndoDeployStepTests, UndoWriterScanTests, MultiDestinationDeployRunnerTests, DeployTokenTests, UndoPreviewFoundFoldersStepTests (one source-reading assert turned: a deploy's build now carries the flag; test name kept for the rows that cite it), UndoPreviewDatesStepTests, HeadlessDeployAnswersTests, UndoActionStepsTests, UndoCourseSettingsStepTests, ReferenceLockTests, ExcludedItemsContractTests, ScriptRunnerIntegrationTests, ScriptRunnerStatusTests, AppRulesContractTests, ClaudeCodeLauncherTests, CodexLauncherTests, CopilotLauncherTests: all pass.

## Must-fail rows

`windows-app/notes/1071-d3b-mustfail.json`, 6 rows, each `find` exactly once at head; not run here.

## Set aside (Round 30: the log line that would show each)

- The deploy's step holds `section` (contract `undo.deployStep.step`) while its report part writes `course_config.json`: an Undo of it takes only the section's lease, so another section's build could run beside it. No line shows it.
- A page the teacher saves in the instant between the report's compare and the door's make: the door refuses the whole step and the stamp is written directly. Shown by the trail's "recording the deploy as a change Undo can take back" line.
- Settings that do not read as JSON at landing: the report's part is dropped silently. No line shows it (the deploy step is still made).
