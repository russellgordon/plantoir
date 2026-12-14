# #899 Win-18: a preview's report lands as ONE step (Windows copy of U4d-5, 5f, 5b2 and P2's landing)

Writer: Opus, 2026-12-13, started 17:52, hard stop 19:32. Base: Win-17's head adbe4e5b0. Branch `issue/899-wu4d-5-a-preview-report-lands-as-one-step`.

## Old path, kept or dropped (listed before code)

Today on Windows `preview.ps1` passes no `--report-preflight-changes`, so `build_site.py`'s preflight writes inside the course itself, in this order: `course_config.json` (only `shared_folders`, `shared_files`, `per_section_folders`, `per_section_files`, `expandable`), then each page it rewrites (a found folder's folder note, a class's date, a front page's title quotes). KEPT, unchanged: nothing calls the lander from a preview yet (Win-19 wires the flag and the line). The lander lands exactly those: the five members (any other refuses the whole report) and the pages the report names, nothing more.

## What landed

- `Plantoir.Core/Models/PreviewReportStep.cs`: `Land(byte[] reportFile, string lineSha, Course, UndoStepMaker, undo, door)` and `Land(Report, …)`, returning `PreviewReportLanding` (`Console` when the step was made; otherwise nothing landed; `Said` carries the door's sentence when a step stopped part way or could not finish, so a failure is a value, never swallowed). `Sha256InLine`, `ReportIn` (Newtonsoft with `DateParseHandling.None`), `WholeNumber` (no booleans, no fractions), `IsAPageInsideTheCourse`. Every file read once and compared; settings planned through a new `CourseConfiguration.PlanRecordOnDisk(change, path, byte[] read, step)` (the mac's `planRecordOnDisk(_:at:read:into:)`; the old overload is unchanged); pages through `WriteBytes(…, plannedFrom: read)`; splice in BYTES.
- Windows-only path rule added to the mac's: a page path holding `\` or `:` is not a `/`-separated name inside the course (on Windows either would be a separator, a drive or a stream).
- Replay: `preview` and `previewDatedAndQuoted` in `Converted`, driven by the report rebuilt from the recording (members' after; each other file a whole-before splice). Ledger: `"preview"`, `"previewDatedAndQuoted"` and `action-247` to `action-252` removed; `Reason899U4d` untouched.
- Rider (commit 1771cb0dd, Win-16 review LOW 1): Add Section turns `UndoStepLeftPartWayException` and `UndoStepCouldNotFinishException` into `SectionAddException` with the door's own message, the slot's existing sentence; test `UndoAddSectionStepTests.AStepLeftPartWayReachesTheSheet`; must-fail row appended to `vm-tools/guest/899-wu4d-2-mustfail.json`.

## Runs (VM B)

- Tests first af37098e7: `UndoPreviewReportStepTests` 7 failed of 29 (with the Add Section class), as expected.
- Head a16ecb085: 14 classes (`vm-tools/guest/899-wu4d-5-classes.ps1 All`), 577 passed, 0 failed. Commit line checked after every sync.
- Finding while writing: a file saved after the comparison is not refused by the door when the saved change is on other lines or members (editJSON moves only its member; the page's step moves only the build's lines). Tests 6 and 6b therefore assert that every line or member the teacher saved stays, which a plan from a fresh read breaks (must-fail row 2).

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-5-mustfail.json`, 7 rows, each `old` found once at a16ecb085: settings readSha dropped; page from a fresh read; page readSha dropped; splice in UTF-16 units; file SHA dropped; unknown member accepted; backslash or colon path accepted. Plus 1 row in `899-wu4d-2-mustfail.json` (the rider).

## Set aside

- A page path naming a Windows reserved device (`CON.md`, `aux.md`) inside the course: the read fails and nothing lands; the next preview reports it again.
- A report whose two pages name the same file in different capitalisation: the second plan is planned whole over the first; the build never names one page twice.

## Parked

None.
