# #899 Win-20: a preview's dated-pages and repair lines are written only after its step (Windows copy of U4d-5b2's held lines and P2's "write the held lines whole, in print order")

Writer: Opus, 2026-12-13, started 18:33, hard stop 19:58. Base: Win-19's head 9c82ac72f (one stack). Branch `issue/899-wu4d-5b2-a-previews-activity-lines-wait-for-its-step`. U4d-5bfix is superseded by P1 (the file is never shortened): not built.

## Old path, kept or dropped (listed before code)

What `BuildMachineLines.Record` does today for the two markers, in order, on every reader:
1. `PLANTOIR_DATED:` → `PagesDatedByTheBuild.Parse` → `ActivityTrail.Note(PagesDatedByTheBuild, TrailSentence, course, section, moment)`; answers `Read(null, null, WasMachineLine: true)`: no finding, no checklist.
2. `PLANTOIR_REPAIRED:` → `BuildRepairReport.Parse` → `Record(moment)`: `ActivityTrail.Note(FolderProblemRepaired, …)` for a repair this app knows, nothing for one it does not; answers `Read(null, null, true)`.
3. The console: both lines are machine lines, hidden by `TranscriptBuilder` (the transcript's own rule, not `Record`'s answer); in `plantoir-mcp` never progress, never the tail.

All KEPT. Only the moment of the trail line moves, and only on a run whose report goes to the preview step: the section window's previews (`ScriptRunner` with a `PreflightReport`) and an assistant's rebuild (`plantoir-mcp`, a run whose arguments carry `--report-preflight-changes`). A deploy's build, a scheduled run (`ScheduledHealthFindings`, unchanged), setup, and any run without a report: recorded at once, as before.

## What landed

- `BuildMachineLines.IsAStepsTrailLine(line)`: the two markers' own `IsMarkerLine`. The readers are not split; the held lines are written later through `Record` itself, so the words are today's.
- `ScriptRunner`: `_heldStepTrailLines` (the mac's `heldStepTrailLines`). While `_preflightReport` is set, a step line is held, not recorded. `HandThePreflightReport` takes the held lines, clears them, and writes them through `Record` in the order printed only when `landing.Made`; a step refused, stopped part way or not finished drops them silently (P2's rule: nothing to show; the next preview reports the pages again). No report line before the end: nothing is written; the next run forgets them in `BeginRunNumber` (the Windows point every run, test seams included, passes, as the mac's `forgetWhatThePreviousRunSaid`).
- `plantoir-mcp`: `OutputCapture(progress, holdsTheStepsTrailLines)` holds the two lines when the run names a report file (`arguments.Contains(PreflightReport.Flag)`), and `LaunchOutcome.HeldStepTrailLines` (new, optional) carries them. `AssistWorkspace.RunAPreviewBuild` writes them through `Record`, in order, only when `HandAfterTheRun`'s landing was made.
- No ledger row, no contract key, no Windows bytes changed; no file under `scripts/` or `contracts/`.

## Runs (VM B; commit line checked after every sync)

- Tests first d1ea5d3ac: `PreviewHeldActivityLinesTests` 6 failed of 7. Green there: `ARunWithNoStepRecordsThemAtOnce` (today's behaviour, kept; must-fail row 5 proves the guard).
- Head a3d19501d: 15 classes (`vm-tools/guest/899-wu4d-5b2-classes.ps1 All`; its `AssistTests` name matches no class and runs nothing), 266 passed, 0 failed.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-5b2-mustfail.json`, 7 rows, each `old` found once: (1) the dated line recorded at once on a stepped run; (2) the held lines written when the step was refused; (3) the held lines not cleared at the next run; (4) the held lines written at the run's end with no report line; (5) a run with no step holds its lines too; (6) `plantoir-mcp`'s capture records them at once; (7) the assistant writes them when its step was refused.

Not covered by a row: `LauncherRunner.Run` passing `namesAReport` to the capture (the test builds the capture directly; starting a real `powershell.exe` launcher in a unit test is outside this piece).

## Set aside

- A dated or repair line printed AFTER the report line on a stepped run: held and dropped at the next run, as the mac does. The build prints both before its report line: `build_site.py` prints `PLANTOIR_REPAIRED:` (front page repair) and `PLANTOIR_DATED:` (the date pass) earlier in the run, and its `PLANTOIR_PREFLIGHT_CHANGES:` line comes after the date pass (build_site.py :11598), so a teacher does not reach it. Not checked: a serving preview's watch rebuild printing the markers again later in the same run.

## Parked

None.

## Self-check

1. One invariant; files: `ScriptRunner.cs`, `BuildMachineLines.cs`, `LauncherRunner.cs`, `AssistWorkspace.cs` (`LaunchOutcome`, `RunAPreviewBuild`), the new test class.
2. Tests-first commit compiles and was seen red in VM B.
3. Own classes only, in a VM; no PC, no suite; no timed waits (runs staged, driven with lines, ended with `FinishRunNumber`, awaited with `WaitUntilFinished`).
4. Must-fail rows in the JSON, every `old` unique; none run by me.
5. Bytes: none changed.
