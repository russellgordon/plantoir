# #899 U4d-5bfix: the review's two MEDIUMs and two LOWs (Mac and Python)

Base `origin/issue/899-u4d-5b3-the-links-checklist-is-not-a-change-to-a-course` (862c53db2), then `origin/day12/integration-2` merged in (merge commit 63770cbc6, no conflict; it brings fixW). Brief: `vm-tools/briefs/2026-12-12-899-u4d-5bfix-the-review-s-two-mediums.md`; work list: `2026-12-12-899-u4d-fixW-5b1-5b2-review.md`.

## For PROGRESS

- MEDIUM 1: fixW's test helper `written_and_spliced` (`scripts/test_build_site_preflight_report.py`) reads the splice through `build_site._pages_the_build_changes(report)`, since 5b1 records into `report["pending"]`. The file is 17 of 17 OK on the merged head.
- MEDIUM 2: when the `PLANTOIR_PREFLIGHT_CHANGES:` line is shortened (it carries `more`), the step lands only the pages the line carries, so `ScriptRunner.writeTheHeldStepTrailLines(landedBy:)` now writes each held `PLANTOIR_DATED:` report with only the pages that landed, counted as named (`PagesDatedByTheBuild.keepingOnly(pagesNamed:)`), and a `PLANTOIR_REPAIRED:` line only if its page landed. A report none of whose pages landed is not written; those pages are named by the preview that lands them. Same sentence builders, today's words. A whole report line writes the held lines exactly as before. `PreviewSettingsStep.Report` gains `pagesLeftOut` (the line's `more`, a whole number of 0 or more, else the line is refused, as for `from`) and `namesOfItsPages()` (each path without `.md`, which is how the dated and repair lines name a page: `_name_in_the_course`). `BuildRepairReport` gains an instance `noteOnTheTrail()`, which the static one now calls.
- LOW 1: fixW's rewritten test (`test_a_page_too_long_to_carry_never_holds_back_the_pages_after_it`) uses a 98-character folder name (was 235), so the page's whole path under a Windows `%TEMP%` is about 175 characters, under 240 with no long-path setting. The test's own guard (`assertLess(... cap)`) still holds; green.
- LOW 2: `_report_sentinel_note`'s docstring says it records into `report["pending"]` through `_record_page_change`, with the splice made at print time by `_pages_the_build_changes`.

## For documentation 12

- Windows, when it holds the preview's activity lines (5b2's rule), reads the report line's `more`. When it is above 0, it writes each held dated-pages report with only the pages the line carried (a page path without `.md` equals a name in the dated line), its count being the number kept, and drops the report when none landed; a repair line is written only if its `page` is among them. A whole line: as 5b2. No contract key added or changed; no ledger row.
- The Python test change is shared: the PC's `SharedPythonTestFilePasses` runs it.

## Runs

- Python (system `python3`, scripts folder): `test_build_site_preflight_report` 17 of 17 OK at head.
- Tests-first commit ec1266886, seen RED (`.dd/run-red.log`, `UndoPreviewDatesStepTests`, 11 run, 8 failures, all in the two new tests):
  - `testAShortenedLineNamesAndCountsOnlyThePagesThatLanded`: line 458 `XCTAssertEqual failed: ("0") is not equal to ("1")` (no sentence for the 18 landed pages); 459 to 461 (the trail says "the build gave 31 pages", names lesson 19 and lesson 30); 462 "the front page did not land"; 463 "its repair did not land".
  - `testAShortenedLineKeepsTheRepairLineWhenTheFrontPageLanded`: line 472 `("0") is not equal to ("1")`; 474 (lesson 18, not landed, is named).
  - The other 9 tests green, as designed.
- Head, one run (`.dd/run-head.log`), 6 classes: `UndoPreviewDatesStepTests`, `UndoPreviewFoundFoldersStepTests`, `BuildRepairReportTests`, `PagesDatedByTheBuildTests`, and the source-text readers of the changed files `DeployTokenTests` and `UndoWriterScanTests`: 70 run, 0 failures.

## Must-fail lines

`windows-app/notes/899-u4d-5bfix-mustfail.json`, 2 rows, every `find` once at head (checked by script): (1) `_report_sentinel_note` records nothing (`test_a_page_with_crlf_line_ends_keeps_them_around_the_note`, through the fixed helper); (2) the held dated report is written whole after a shortened line (`testAShortenedLineNamesAndCountsOnlyThePagesThatLanded`). Not run by me.

## Set aside

- Both the report line and the dated line shortened (more than about 20 pages in the report and more names than the dated line's own cap of 4,000 characters, roughly 80 or more pages): pages that landed but are not named in the dated line are not counted; a teacher reaches it on a first preview dating 80 or more pages; the record under-counts for that preview (never names a page that did not land), and the next previews name the rest as they land.
- A page whose name ends `.MD` in capitals: the report line is refused as at 5b2 (`isAPageInsideTheCourse` wants `.md`), so no step and no lines; unchanged here.

## Parked

None.

## For the director

- Merge order: this branch holds day12/integration-2 (fixW) and 5b3, so it can go in after them without the helper conflict.
- fixW's must-fail rows 1 to 3 judge the write and the read, not the helper; the clerk may re-run them on this head as the review asked.

## Self-check

1. Files: the fixW test helper and long name, `build_site.py` docstring, `ScriptRunner.swift`, `PreviewSettingsStep.swift`, `PagesDatedByTheBuild.swift`, `BuildRepairReport.swift`, `UndoPreviewDatesStepTests.swift`, notes. Yes.
2. Tests-first commit ec1266886 compiles and was seen red (above). Yes.
3. Own classes and source-text readers only, once; no gate, no whole suite, no UI class. Yes.
4. Two rows, every `find` once; none run by me. Yes.
5. House style grep empty for my lines; MARK sections added to `Report`. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change beyond the record now telling the truth in today's words. Yes.
7. No contract row added or changed. Yes.
8. "Set aside" filled. Yes.
