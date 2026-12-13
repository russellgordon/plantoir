# #899 Win-19: a preview the app starts passes its report file, and the report lands (Windows copy of U4d-P1/P2's wiring and U4d-Q's sweep)

Writer: Opus, 2026-12-13, started 18:04, hard stop 19:54. Base: Win-18's head d6c18cfd1 (one stack). Branch `issue/899-wu4d-P2-a-preview-passes-its-report-file`.

## Old path, kept or dropped (listed before code)

A preview from the section window today, in order:
1. The press; the start taken (`TookTheStart`: the work lease and its port); `PreviewStopper.WaitForStopsToFinish`. KEPT.
2. `ScriptRunner.Run("preview.ps1", [code, section, --port, port])`; trail `started preview.ps1 …` (arguments redacted by `ActivityTrail.Note`). KEPT, with two more arguments: `--report-preflight-changes <file>`. The trail line now names the report file's path too (it is in the arguments).
3. `preview.ps1` maps flags to `build_site.py`'s `$argList`. KEPT; the flag's two words are added.
4. The build's preflight wrote `course_config.json`, folder notes, a class's date and a front page's title quotes INSIDE the course, and printed the date and repair sentences to stdout. CHANGED (the brief's two changes): it writes nothing in the course (the step does), and those sentences come from the file's `console` list, shown after the step.
5. Console lines shown; machine lines hidden and recorded through `BuildMachineLines.Record` (health findings, links checklist, problems, the trail markers: `PLANTOIR_DATED:`, `PLANTOIR_REPAIRED:` and the rest). KEPT. The dated and repair trail lines are still written when their lines arrive, as today: holding them until the step is Win-20's.
6. The address announced, Quartz launched, served. KEPT.
7. The run's end: trail `task finished`, the transcript saved, `LastExitCode`. KEPT; before it, a report file never read is removed.
8. The builds folder (`%LOCALAPPDATA%\Plantoir\builds\<id>`): sections, `work`, `working-folder.txt`, `.geogebra-cache`. KEPT; a hidden `.preflight-changes-<GUID>.json` (and the build's `.tmp-<pid>`) exists while the run lasts.

An assistant's rebuild (`AssistWorkspace` 1864, 2076, 2351, through `ILauncherRunner`, which is `plantoir-mcp`'s `LauncherRunner`): the same, except that its lines are read by the MCP capture and its sentences went to the assistant's progress text. KEPT: the sentences are reported to progress, each its own line, once the step is made. A deploy's build (`AssistWorkspace` 1722, `MultiDestinationDeployRunner` 390) and the scheduled wrapper: unchanged, arguments byte for byte (pinned by test 1).

## What landed

- `preview.ps1`: case `'--report-preflight-changes'` taking one value (none: `❌ --report-preflight-changes requires a value`, exit 1, P1's words, written with `ConvertFromUtf32(0x274C)` as the file's other ❌); `$argList += @("--report-preflight-changes", $REPORT_PREFLIGHT_CHANGES)`.
- `Plantoir.Core/Scripting/PreflightReport.cs` (new, public; the app project cannot see Core's internals): `ForAPreview(workingFolder, course, madeBy)` names `.preflight-changes-<GUID>.json` in `BuildsRootFor(folder)` after sweeping that folder; `Hand(line)` once per report (read once, removed whatever comes next, `PreviewReportStep.Land`); `HandAfterTheRun(line)`; `Finish()` removes an unread file and frees the name; `NamesInUse()`.
- `PreviewCommand`: `BuildOnlyArguments(…, reportFile)` adds the two words to a rebuild only, and only when the folder's `preview.ps1` takes the flag (the `--for-deploy` reason, review M4 of #828: `plantoir-mcp` never refreshes launchers); `PreviewArguments(course, section, port, reportFile)` for the serving preview; `LauncherTakes(folder, flag)`.
- `ScriptRunner.Run(…, preflightReport)`: the report line (`PreflightReport.IsTheLine`, prefix and a space) is handed once; when the step was made its `console` sentences go through new `TranscriptBuilder.AppendFinishedLines`, each its own finished line after the chunk that carried the line, never inside the line still arriving; when no step was made nothing is shown, except the door's own sentence (`PreviewReportLanding.Said`) when it stopped part way or could not finish, so a failure reaches the console and the preview carries on. `FinishRun`, and every early return of `Run` (a run that never starts), finish the report.
- Section window: both `_previewRunner.Run("preview.ps1"` sites (1751, 2074) use `PreflightReport.ForAPreview(workspacePath, _course, "sheet")` (the mac's `UndoStepMaker.sheet`) and `PreviewCommand.PreviewArguments`.
- Assistant: one `RunAPreviewBuild` for the three rebuilds; maker `UndoMadeBy` (the mac's `AssistSiteWork` takes its caller's maker), list and door as `NewCourseUndoStep`. The MCP capture keeps the run's first report line (`LaunchOutcome.PreflightChangesLine`, new, optional), and the report is handed after the run ends, since that process reads the outcome, not a live transcript.
- The sweep: Windows has no sweep of a builds folder for missing courses (`discardBuildsForMissingCourses` has no twin; `DiscardBuildsForMissingWorkingFolders` removes a whole builds folder only when its working folder is gone, so no preview of it runs). New `BuildOutputLocation.DiscardLeftoverReportFiles(buildsRoot, namesInUse)` applies Q's rule to report files only (a named one and its `.tmp-<pid>` stay; any other goes; nothing else touched), run each time a report is named. Test 7 reads the contract's two report-file cases.
- Ledger: `PreviewLauncherFlags` `--report-preflight-changes` removed. Scan: `PreflightReport.cs` (1, notAStep), `BuildOutputLocation.cs` 4 to 5; `PreviewCommand.cs` and `ScriptRunner.cs` texts say a preview the app starts writes nothing in a course outside the step; `MultiDestinationDeployRunner.cs` unchanged.

## Runs (VM B; commit line checked after every sync)

- Tests first 528237311 (on cafc45f1c, a compile fix to the test): `PreviewReportFileTests` 8 failed of 9. Green there: `TheLineIsHandedOncePerRun` (the stub never hands, so nothing lands either way; must-fail row 3 proves the guard).
- Head 936ce7201: 20 classes (`vm-tools/guest/899-wu4d-P2-classes.ps1 All`), 354 passed, 0 failed. `SharedPythonTestFilePasses` row `test_build_site_preflight_report.py`: passed.
- Pre-check (`win-precheck.sh vmb 936ce7201 wu4d-19-pre`): see the hand-back. This branch changes no file under `scripts/`.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-P2-mustfail.json`, 9 rows, each `old` found once at 936ce7201: (1) the flag dropped from the section window's run; (2) the flag added to a deploy's build; (3) the once-per-run guard dropped; (4) the file not removed after reading; (5) the sweep's in-use check dropped; (6) a file never read left at the run's end; (7) the sentences shown when no step was made; (8) the assistant's rebuild drops its file; (9) `preview.ps1` hands the build no flag.

## Set aside

- The app's sweep removes a report file `plantoir-mcp` (another process) is using: the names in use are per process. A teacher reaches it by pressing Preview while an assistant's rebuild of another section is building. That rebuild's report is gone, so nothing lands and nothing is shown; the next preview reports the same changes again (as the run order's first set-aside line).
- A folder whose `preview.ps1` is older than the app, reached through `plantoir-mcp` before the window has refreshed the launchers: no flag is passed, so that one rebuild's preflight writes in the course as it did before this piece. The section window always refreshes the launchers first.

## Parked

None.

## For the director

- Gates: `preview.ps1` is a launcher, not `scripts/` or `contracts/`. The Mac ships `preview.sh`, not `preview.ps1`; no file the Mac ships changed. PC suite only.
- The trail's `started preview.ps1 …` line now carries the report file's path (redacted as any argument).

## Self-check

1. One invariant; files: the brief's, plus `TranscriptBuilder.cs` (`AppendFinishedLines`), `Plantoir.Mcp/LauncherRunner.cs` and `LaunchOutcome` (the assistant's line), the new `PreflightReport.cs`.
2. Tests-first commit compiles and was seen red (above).
3. Own classes only, in a VM; no PC, no suite; no timed waits in a test (runs staged with `StageARunForTests`, ended with `FinishRunNumber`, awaited with `WaitUntilFinished`).
4. Must-fail rows in the JSON, every `old` unique; none run by me.
5. Bytes: none of Windows' own written bytes change; the report file is the build's.
