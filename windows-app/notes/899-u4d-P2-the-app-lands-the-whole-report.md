# #899 U4d-P2: the app names the report file, lands the whole report, and the shortening goes

Brief: `vm-tools/briefs/2026-12-12-899-u4d-P2-the-app-lands-the-whole-report.md`. Base: P1's head `origin/issue/899-u4d-P1-the-build-writes-its-whole-report-to-a-file` (1312d8365). Merged with P1 only. `origin/dev` was already in the base (checked at hand-back), so there is no merge commit.

## For PROGRESS

- Each preview the app starts (Preview in the section window, the assistant's rebuild) names a new report file, `PreviewSettingsStep.newReportFile(forWorkingFolder:)`: a hidden `.preflight-changes-<UUID>.json` in `BuildOutputLocation.buildsFolder(forWorkingFolder:)`. The file goes after the flag through `appPreviewArguments(_:reportFile:)`, as two arguments, and the closure gets the same URL. `ScriptRunner.preflightReportFile` holds it so that `finishRun` can remove it if the line never came.
- `PreviewSettingsStep.land(line:file:in:by:) -> [String]?` reads the file once, removes it, and checks its SHA-256 against the line's `sha256`. It then parses the file (`report(in: Data)`: `config`, `pages`, `console`) and lands EVERY member and page as the one `preview` step through the unchanged `land(_:in:by:)`. When the step is made it returns the `console` sentences. Otherwise it returns nil and writes nothing.
- `ScriptRunner.whenPreflightReports` is now `(String) -> [String]?`. When the step is made, the held `PLANTOIR_DATED:` and `PLANTOIR_REPAIRED:` lines are written whole. The sentences are then added to the transcript after the chunk that carried the line.
- Removed: `Report.pagesLeftOut`, the `more` reading, `namesOfItsPages()`, `pagesLandedByAShortenedLine`, the shortened-line branch of `writeTheHeldStepTrailLines`, and `PagesDatedByTheBuild.keepingOnly(pagesNamed:)`. `BuildRepairReport`'s instance `noteOnTheTrail()` had no other caller, so it was folded back into the static one.
- Rider from the director, in its own commit (2258a9114): `scripts/test_build_site_page_changes_report.py` now carries the #907 block letter for letter as the other frontmatter files do (copied from `test_front_page_title_repair.py`). `verify.sh` runs it in the image through `ran_by_name` and lists it in `tests_run_by_name_later`. The sibling `test_build_site_preflight_report.py` carries no block and needs none, because it runs on the host.

## For documentation 12

Windows passes no flag and builds no preview step yet. When it does:
- Name a new file for each preview in that folder's builds folder (`%LOCALAPPDATA%\Plantoir\builds\<id>`), hidden, `.preflight-changes-<GUID>.json`. Pass `--report-preflight-changes <path>` as two arguments. The builds sweep for missing courses must skip names that start with `.preflight-changes-`.
- On the `PLANTOIR_PREFLIGHT_CHANGES: {"sha256": "<hex>"}` line (once per run): read the file's bytes once, then delete the file whatever comes next. If the SHA-256 of the bytes (lower-case hex) differs from the line's, or the file is missing or does not parse, land nothing, drop the held DATED and REPAIRED lines, and show nothing.
- Otherwise parse `{config?, pages?, console?}` (`console` is a list of strings; any other type means nothing lands) and land everything as ONE `preview` step, as row 5 and 5b2 describe. Only when the step is made: write the held lines whole, in print order, then show each `console` sentence as its own finished console line, never joined onto a line still being printed.
- When the run ends, delete the file if it is still there.
- No contract key changed in P2. Held under `Reason899U4d` (one clause added). The held names did not change: every trace is byte for byte as before.

## Runs

- Tests first, 4ba7db15c. The production files carried the new signatures, with the SHA check, the file's removal, the console return and the path argument left out. Seen RED (40 tests, 12 failures):
  - `UndoPreviewDatesStepTests.swift:493 testAReportFileChangedAfterItsLineLandsNothingAndIsRemoved: XCTAssertEqual failed: ("1") is not equal to ("0") - no step`; also 494, 495, 497 ("the file is removed") and 499
  - `:510 testTheConsoleSentencesShowAfterTheStepEachOnItsOwnLine: XCTAssertFalse failed - read once and removed`; `:515 XCTUnwrap failed … ["Building ICS3U Section 1", "Serving on port 8081"]`
  - `:549 testARunThatEndsWithoutTheLineRemovesItsReportFile: XCTAssertFalse failed - removed when the run ends`
  - `UndoPreviewFoundFoldersStepTests.swift:456 testTheAppsPreviewsCarryTheFlagAndADeploysBuildNever: failed - the flag and the file: [… "--report-preflight-changes"]`
  - `HeadlessDeployAnswersTests.swift:251/253/254 testAHeadlessRebuildThatMeetsAQuestionSaysSo`
  - `testAReportFileOf32PagesLandsEveryPageInOneStepAndWritesTheHeldLinesWhole` was green there. P1's file already carries every page, and the narrowing it guards against only acted on a shortened line, which the file format no longer has. Must-fail row 4 is what proves it.
- Head, one run of 33 classes: `Executed 496 tests, with 0 failures`. The classes were the brief's six, plus every class that `git grep -l` finds naming a changed file as source text, except `ProgressCancelKeysTests`. That class calls `makeKeyAndOrderFront`, which takes the screen, so it was not run, on the teacher's order. The recordings were written with `TEST_RUNNER_PLANTOIR_WRITE_UNDO_ACTION_STEPS=1` and `contracts/undo-action-steps.json` is unchanged. `make_undo_traces.py`: "wrote undo-traces.json (20 traces, 270 action traces, 524949 bytes)". `git status` showed no change, so every trace is byte for byte the same. `test_make_undo_traces.py`: Ran 38, OK.
- P1's Python under venv `.dd/venv`: preflight_report, page_changes_report, machine_line_length, preflight_exclusions (8), build_reads_settings_once (9), dates_follow_the_class (16), front_page_title_repair and preview_sh_questions all OK. `test_image_only_tests_say_so.py`: Ran 7, OK (under the venv and under the Mac's Python). `test_image_runs_find_their_modules.py`: OK.

## Must-fail lines

`windows-app/notes/899-u4d-P2-mustfail.json` has 5 rows. Every `find` occurs exactly once at head (checked by script). None was run by me:
1. SHA comparison skipped → `testAReportFileChangedAfterItsLineLandsNothingAndIsRemoved`
2. File not removed after reading → `testTheConsoleSentencesShowAfterTheStepEachOnItsOwnLine`
3. Sentences returned when no step was made → `testNoStepShowsNoConsoleSentence`
4. Only the first 20 pages planned → `testAReportFileOf32PagesLandsEveryPageInOneStepAndWritesTheHeldLinesWhole`
5. `finishRun` does not remove an unread file → `testARunThatEndsWithoutTheLineRemovesItsReportFile`

Earlier rows checked by script at head:
- 5 rows 1 to 5: each `find` is still there once.
- 5b2 rows 1 to 4: each is still there once. Row 3 (`writeTheHeldStepTrailLines()`) had been stale since 5bfix and now matches again. Its decision is unchanged.
- 5bfix row 2 (`keepingOnly`) is removed: the narrowing is gone. 5bfix row 1 (Python) is unchanged.

## Set aside

- A report file left behind when the Mac loses power or Plantoir is force-quit mid-preview. A teacher reaches it by losing power during a preview. The cost is a small hidden JSON in the builds folder until that working folder's builds are swept. The sweep for missing courses now skips such files, so they stay.
- The builds folder deleted by hand during a build. A teacher reaches it through Finder in Application Support. The build cannot write the file, so no line is printed and nothing lands. The next preview reports it again.
- Console sentences that arrive after a line the build has not finished go before that line. They never go inside it. Their order against lines later in the same output chunk is "after the chunk", not "exactly at the marker". Nobody can see the difference within one chunk.

## Parked

None.

## For the director

- `BuildOutputLocation.discardBuildsForMissingCourses` deleted every entry that was not a course code, the marker or the kept downloads. It runs on a folder refresh (`WorkspaceModel` about 2412) and could have deleted a report file during a build. It now skips names starting with `.preflight-changes-` (`PreviewSettingsStep.isAReportFile`). `discardBuildsForMissingWorkingFolders` removes a whole builds folder only when its working folder is gone, when no preview of it can be running, so it does not trip over the file.
- `preview.sh` makes the builds folder in `ensure_build_root`, called from `link_course_build_output "$COURSE"` (line 1389). That call is on every build path after stop mode, before the build at 4056, and also before container creation. It returns early only when the course or its `course_config.json` is missing, and then the build fails before any line.
- Transcript ordering: `receiveOutput` reads complete lines before it appends the chunk to the transcript, so the sentences are queued and added after `transcript.append(rawText:)` (and after `flushPendingLine` in `finishRun`). They go through the new `TranscriptBuilder.appendFinishedLines`, which appends finished lines and leaves `currentLine` alone, so none is glued onto an unfinished line (test 3 sends "Serving on" in the line's chunk and " port 8081" in the next).
- Scan: `PreviewSettingsStep.swift` gains an entry (1, notAStep). `ScriptRunner.swift` goes from 2 to 3 (the `finishRun` removal). The AssistSiteWork and SectionDetailView texts were updated with unchanged counts.
- The shared files with 6x/6y are as the brief says. P2's traces are unchanged, so only 6y's would move.

## Self-check

1. One invariant. Files changed: the brief's files, plus `BuildOutputLocation.swift` (the sweep's skip, which the brief's read made necessary) and `TranscriptBuilder.swift` (`appendFinishedLines`). Also the notes, documentation 09, the scan, the ledger text, and the 5bfix must-fail file. The rider changed `scripts/test_build_site_page_changes_report.py` and `verify.sh`.
2. Tests-first commit 4ba7db15c compiles and was seen red (above).
3. Own classes only, once, green. No gate, no whole suite, no UI class, and `ProgressCancelKeysTests` was skipped (it takes the screen).
4. Must-fail rows are in the JSON, every `find` unique. None was run by me.
5. House style: `git diff <P1 head> -- '*.swift' | grep "^+.*\(DispatchQueue\|\.map {\|\.filter {\|\.reduce(\|\$0\)"` is empty. MARK sections are present.
6. Switch off, nothing offered, no interim state, no link code. The only change a teacher sees is when the console sentences appear.
7. No contract row changed. The traces are byte for byte the same, so the held names are unchanged. The ledger text has one clause added.
8. "Set aside" is filled.
9. `git grep -n "pagesLeftOut\|keepingOnly(\|namesOfItsPages\|pagesLandedByAShortenedLine" -- mac-app windows-app/notes/*.json` finds nothing.
10. Every trace is unchanged ("wrote undo-traces.json (20 traces, 270 action traces, 524949 bytes)", no diff).
11. House style grep is empty for my lines.
