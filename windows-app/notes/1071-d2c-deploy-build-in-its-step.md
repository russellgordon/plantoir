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
- Scan: the runner's entry was `notAStep`; the fix round made it `waitsFor: W11a (#1097 ...)` (below).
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

## Fix round (review `2026-12-18-review-1071-d2c.md`)

Started 08:17 (hard stop 09:32).

- MEDIUM 2: two tests in `UndoDeployStepRecordTests` drive the held report through the real code. (14) `TheButtonsBuildLandsItsReportInTheDeploysOneStep`: `RunAsync` with `buildReason: "pages"`, a fake `preview.ps1` that copies the report to the file after the flag and prints its line, a fake `deploy.ps1`; the page and the settings are unchanged each time the first leg starts (the upload's start is the last), ONE deploySection step names the website op, the stamp and the page, and the console sentence is on the first leg's console. (15) `TheAssistantWindowsBuildLandsItsReportInTheDeploysOneStep`: a fake launcher writes the report and returns `PreflightChangesLine`; the page is unchanged at the upload, ONE step names the page, the sentence is reported to `progress`.
- MEDIUM 1 is #1097 (scripts, both platforms), not this piece. The scan entry for `MultiDestinationDeployRunner.cs` is now `waitsFor: W11a (#1097: deploy.py's own rebuild, run under a deploy's leg, still writes the build's changes in the course outside the deploy's step, so the switch stays off until it writes nothing; both platforms; W11a only because this check names no other piece) ...`: it cannot honestly be `notAStep` while deploy.py's rebuild writes, and the scan's check accepts only W7, W8, W9 and W11a. When #1097 lands, the entry goes back to `notAStep`.
- LOW 1: fixed, the comment on `_heldGate` now says each route is confined to one thread and the lock guards the hand-over to `TakeHeld`.
- LOW 2: not fixed: it needs a `contracts/` line, which this piece may not touch.
- Must-fail rows 6 to 9 added (not run): 6 the held branch dropped, 7 `Finish` before `HoldAfterTheRun`, 8 the button's console sentences left off, 9 the assistant's left off. Rows 1 to 5 unchanged.
- Run d2cf-1 (0b941c7f9): 161 passed of 162, 0 failed, 1 skipped, the 13 classes of d2c-4. No product fault found.
