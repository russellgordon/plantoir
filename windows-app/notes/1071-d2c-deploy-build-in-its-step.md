# #1071 D2c (Windows): a deploy's build writes nothing itself; its changes land in the deploy's step

Started 07:46 (hard stop 09:06).
Branch `issue/949-d2c-deploy-build-in-its-step` from D2a's head 060028107. Tests first: d9be5bf68 (the test class alone; it does not compile without the product commit 8c2a71518).

## Measured before

`git grep -n PreflightReport.Flag` at 060028107: only the previews passed it (`PreviewCommand.BuildOnlyArguments` refused it when `forADeploy`, the window's `PreviewArguments`, the assistant's rebuilds). The deploy's build, from the button and from the assistant, did not: it wrote course_config.json and folder notes itself.

## What landed

- `PreviewReportStep`: the preview's landing split, never copied (the mac's D3b): `CompareReads` (every file read once and compared), `SettingsChangeOf`, `Plan` (into a given step); `Land` calls them.
- `PreflightReport.ForADeploy`: a report whose line is HELD (`Hold`, `HoldAfterTheRun`, `HoldTrailLine`, `TakeHeld`, under a `lock`: the build's output and the deploy's ending may be on different threads). `ScriptRunner` holds a deploy report's line and its step trail lines instead of landing them.
- `PreviewCommand.BuildOnlyArguments`: a deploy's build carries `--report-preflight-changes <file>` when handed one (and the folder's launcher takes it).
- `MultiDestinationDeployRunner`: the build names `PreflightReport.ForADeploy`, passes it, and the held report goes into `RecordTheDeploysStep`.
- `AssistWorkspace` (deploy loop): the assistant window's build does the same; an outside assistant's (`IsOutside`) names none and writes as before (Round 27).
- `UndoDeployRecord.RecordTheDeploysStep` (new overload): the report planned LAST, after the stamp; compared on the bytes planned from; changed since (or settings not JSON): dropped with one `action met an error` line in the mac's words ("recording the folders and folder notes the build found" / "A page or the settings changed during the upload; the next build finds them again."); no leg succeeded: nothing. `FinishRecord` after `Make`. Held trail lines and console sentences only when the report landed (the button: first leg's console; the assistant: progress).
- Scan: the runner's entry is `notAStep` (its one counted write is the stamp written directly when the door refused, D2a's fallback), no `waitsFor`.
- `PreviewReportFileTests`: its "a deploy's build never carries it" asserts turned (a deploy's build carries the flag when handed a file).

## Not changed, and why

- No interface change: no HIG/Microsoft guidance read (nothing a person sees changes but the same sentences a preview shows, on the deploy's console).
- `UndoPreviewFoundFoldersStepTests` named by the brief does not exist on Windows; `UndoPreviewReportStepTests` and `PreviewHeldActivityLinesTests` run in its place.
- No kill test written: the report part goes through the same door Make as D2a's step; a kill at each point of it is D4a's kill test (see D2a's "For D4a").
- Thread safety: `PreflightReport`'s new held state is behind its own `lock`. Existing `PreviewReportStep.AfterTheReadsAreCompared` (a settable static seam) untouched, not audited here.

## Must-fail rows

`vm-tools/guest/1071-d2c-mustfail.json`, 5 rows (brief's 1 to 5), each old found once at 93ab3a568; not run here.

## Set aside (Round 30: the line that would show each)

- The mac's D3b line: the deploy's step holds `section` while its report part writes `course_config.json`. No line shows it.
- A page saved in the instant between the report's compare and the door's make: the door refuses the whole step, the stamp is written directly. Shown by the trail's "recording the deploy as a change Undo can take back" line.
- Settings that do not read as JSON at landing: the report's part dropped, with the "recording the folders and folder notes the build found" line.

## Questions for Russell

- None.

## Runs

- d2c-1 (93ab3a568): did not compile (the test named the wrong class for its course helper).
- d2c-2 (b81c27f2a): 4 of UndoDeployPreflightTests failed: the test's report line was not the build's (`{"sha256": ...}`).
- d2c-3 (4a07c8638): 1 failed, the order test read only `writeFile` ops.
- d2c-4 (f154152bd): 159 passed of 160, 0 failed, 1 skipped. Classes: UndoDeployPreflightTests, PreviewReportFileTests, PreviewCommandTests, UndoDeployStepRecordTests, UndoWriterScanTests, UndoPreviewReportStepTests, PreviewHeldActivityLinesTests, StopQuestionsContractTests, BuiltBeforeDeployingTrailTests, NamedGapLedgerTests, ContractTests, MultiDestinationDeployRunnerTests, AssistTests.

## Unproven

- The runner's and the assistant's wiring is proved by source-reading tests (2 and 8), not by a run: the held line through `ScriptRunner` (`HoldsForADeploy`) and the button's console sentences after the step are not driven by a test. Row 1 and row 4 catch only the source.
- The must-fail rows are not run (the clerk's).
- No kill test (above).
