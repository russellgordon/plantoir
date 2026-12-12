# #899 U4d-5: a preview's found folders are one step

Branch `issue/899-u4d-5-a-preview-s-found-folders-are-one-step`, built on row 4's pushed head `origin/issue/899-u4d-4-a-preview-build-reports-its-settings-changes-and-writes-none` (4af536ad0). `origin/dev` (96d81bb91) is already an ancestor of that head (`git merge-base --is-ancestor`), so no merge commit was needed.

## Rides first: row 4's review MEDIUM 1 (687d881da, its own commit)

- `build_site.py`: `PREFLIGHT_CHANGES_MARKER = "PLANTOIR_PREFLIGHT_CHANGES:"`; the line is made by the new `preflight_changes_line(report, limit=None)`: `machine_line.listed(marker, {"config": …}, "pages", pages)` when there are pages, else `machine_line.text(marker, {"config": …})`. A report with neither still prints nothing.
- **One change from the brief, for the director:** the brief said to add the prefix to `machineLineLength.lists`. Both apps' tests require every `lists` marker to have a `readerExamples` row read by a trail reader with a `trailLine` (`MachineLineLengthReaderTests.testEveryListTheRuleNamesHasAReaderExample` on the Mac, `MachineLineLengthContractTests.EveryListTheRuleNamesHasAReaderExample` and the `AShortenedLineIsReadWithItsTrueCount` theory on Windows). This line has no trail line (no new sentence allowed), so adding it to `lists` would turn both suites red, Windows' unbuildable from here. Instead it is a new sibling key, `machineLineLength.listsReadByAStep: {"PLANTOIR_PREFLIGHT_CHANGES:": "pages"}`, with `listsReadByAStepRule` saying why it is kept apart. `test_machine_line_length.py` gains `test_a_preflight_report_with_many_long_pages_stays_under_the_cap` (200 long pages through the real emitter, under the cap, first pages kept, `count` and `more`). If you would rather have it in `lists`, it needs a reader-example row and a change to both reader tests.
- The contract sentence lives in `file-formats.json` → `buildKeepsHidden.rule` only, naming the new prefix, `machine_line.text`'s JSON form and the shortening; `course-management.json`'s case `why` is back to exactly its text before row 4 (review LOW 1).
- `test_build_site_preflight_report.py`: the new `MARKER`, test 5 asserts the line equals `machine_line.text(MARKER, report)` and that the prefix matches `PLANTOIR_[A-Z_]+:`; new `test_a_report_too_long_for_the_cap_keeps_the_first_pages_that_fit`.
- Documentation 03 and 09 and two comments name the new prefix. Row 4's three must-fail `find`s still occur once each (checked by script).

## For PROGRESS

Row 5: a preview the app starts (the section window's Preview and the assistant's rebuild) passes `--report-preflight-changes`, and the build's `PLANTOIR_PREFLIGHT_CHANGES:` line lands as ONE step, `previewFoundFolders`: the settings members as `editJSON`, each folder note's page as a write planned from the bytes read, every file compared with the line's `readSha` on those bytes; a difference makes no step and writes nothing. No line, no step. A deploy's build is unchanged (For #1071). Undo stays off; nothing a teacher sees changes.

## For documentation 12 (the Windows copy)

- Windows' preview (the section window's and the assistant's rebuild; not a deploy's build) passes `--report-preflight-changes` to `preview.ps1`, which must pass it to `build_site.py` as `preview.sh` does (row 4 added it to `preview.sh` only; `preview.ps1` needs the same pass-through).
- Read the stdout line starting `PLANTOIR_PREFLIGHT_CHANGES: ` (a machine line: the console hides it already, `transcriptStripping.machineLines`). Hand it once per run to the step. Its JSON: `{"config": {"readSha": <hex>, "members": {<key>: {"before": v | "absentBefore": true, "after": v}}}, "pages": [{"path": "<…/index.md inside the course, / separators>", "readSha": <hex>, "text": <full text>}], "count": n, "more": m}`; `config` and `pages` each optional; `count`/`more` only when the pages list was shortened (`machineLineLength.listsReadByAStep`).
- Refuse the whole line (no step) if: it does not parse; a member is not one of `shared_folders`, `shared_files`, `per_section_folders`, `per_section_files`, `expandable`; a page path is empty, absolute, has an empty, `.` or `..` part, or does not end in `index.md`.
- Read every named file once; if any file's SHA-256 (lower-case hex) differs from its `readSha`, or it cannot be read, make no step and write nothing. Otherwise one step, maker the window's sheet (`madeBy: "sheet"`, action `previewFoundFolders`) or the assistant runner's maker, `holds: "course"`, no section: each member set to `after` planned as `editJSON` from the bytes compared (the settings file's member rule, as Course Settings' record-on-disk does), each page's `text` as UTF-8 written over the bytes compared. After it, the app's copy of the settings follows the file.
- Contract: `undo-action-steps.json` gains the recorded step `previewFoundFolders` (members and files); `undo-traces.json` gains `action-247` to `action-252`. Held in `NamedGapLedger.cs` under `Reason899U4d`: `"previewFoundFolders"` in the `UndoActionStepsOnWindows` row and `action-247` to `action-252` in the `UndoActionTraces` row (each recorded step holds `members`, where Windows' replay stops by name for an unconverted action). `shared-rules.json` → `machineLineLength.listsReadByAStep` and `listsReadByAStepRule` are new; no Windows test reads them (the Windows reader tests iterate `lists` only). Unbuilt; window F's PC run proves the holds.

## Runs

- Riding fix (Python, unittest; pytest is not installed): `test_build_site_preflight_report` 9 OK, `test_preflight_exclusions` 8 OK, `test_build_reads_settings_once` 9 OK, `test_machine_line_length` OK, `test_sidebar_hiding` OK, `test_course_code_rule` OK.
- Tests first (3758a20b2, against a stub `PreviewSettingsStep` and `ScriptRunner.whenPreflightReports`), `run-red.log`: 29 run, 21 failures. Red: `UndoPreviewFoundFoldersStepTests` `testFoundFoldersInTheSettingsAreOneStepOfOneEditPerMember`, `testTwoFolderNotesAreOneStepAndEachPageHoldsTheReportedText`, `testAShortenedLineLandsWhatItCarries`, `testUndoPutsEverythingBackAndRedoLandsItAgainByteForByte`, `testTheAppsPreviewsCarryTheFlagAndADeploysBuildNever`, `testTheLineIsHiddenFromTheConsoleAndHandedOverOnce`; `UndoActionStepsTests.testEveryDailyActionIsOneStepThroughTheDoor` ("XCTAssertTrue failed - the preview's found folders made no step", "XCTUnwrap failed: expected non-nil value of type Recorded"). Green with the stub, as guards: the changed-since tests (the stub lands nothing), no line, the prefix. `testAPageSavedAfterTheComparisonIsNeverWrittenOver` was added to the tests-first commit after that run (green with the stub, which lands nothing; it is must-fail row 2's).
- First run at the code: two of my own test faults fixed, not the code: the list keeps a step the door refused when it was made (closed, not `done`), so the class counts only `done` steps; an `editJSON` undone on a hand-spaced file takes an absent member out again member by member, so the undone settings are compared by value (review LOW 2), the pages and the Redo byte for byte.
- `undo-action-steps.json` written with `TEST_RUNNER_PLANTOIR_WRITE_UNDO_ACTION_STEPS=1`, then `python3 scripts/make_undo_traces.py` (252 action traces), `python3 scripts/test_make_undo_traces.py` OK.
- At the code, one run (`run-all.log`) of 45 classes: the brief's `UndoPreviewFoundFoldersStepTests` (11 of 11), `UndoActionStepsTests` (19 of 19), `UndoWriterScanTests` (6 of 6), every class that reads `ScriptRunner.swift`, `AssistSiteWork.swift`, `SectionDetailView.swift`, `AssistToolRunner.swift` or `CourseConfiguration.swift` as source text, the classes whose fakes or calls changed, and `MachineLineLengthReaderTests`: 638 run, 23 skipped (`ProgressCancelKeysTests` and other window-reading tests, which skip when the screen is not available, each saying so), 1 failure: `HeadlessDeployAnswersTests.testAHeadlessRebuildThatMeetsAQuestionSaysSo` pinned the assistant's rebuild arguments without the flag, which this row adds on purpose; its expectation now carries `--report-preflight-changes` and the class ran again, 11 of 11.

## Must-fail lines

`windows-app/notes/899-u4d-5-mustfail.json`, 5 rows, all class `UndoPreviewFoundFoldersStepTests`: 1, the settings' `readSha` comparison dropped (`testSettingsChangedAfterTheLineMakeNoStepAndWriteNothing`); 2, a page planned with `write(_:to:)` (a fresh read) instead of `plannedFrom:` the bytes compared (`testAPageSavedAfterTheComparisonIsNeverWrittenOver`); 3, the flag dropped from `appPreviewArguments` (`testTheAppsPreviewsCarryTheFlagAndADeploysBuildNever`); 4, the once-per-run guard dropped in `ScriptRunner.handPreflightReport` (`testTheLineIsHiddenFromTheConsoleAndHandedOverOnce`); 5, a page's `readSha` comparison dropped (`testOnePageOfTwoChangedAfterTheLineMakesNoStepAndWritesNothing`). Every `find` occurs once at head (checked by script); none run by me. Row 4's brief wording "the closure called for every chunk" is met as "more than once per run": the line arrives whole only from complete lines, so the real decision to break is the once guard.

## Rebuilds (the brief's check)

The step lands within moments of the line, which the build prints right after preflight and before Quartz builds or serves, as preflight's own write did. The folder note goes into an excluded folder's page, which the build leaves off the site, so the build's output cannot depend on whether the note has landed yet. The settings land after `.build-started`, so the next deploy's freshness check (`BuildFreshness.whyRebuild`) builds once, exactly as after preflight's own write; the next preview reports nothing, so no further step and no further write. No more rebuilds than before.

## Set aside

- A teacher saves Course Settings while a preview builds: `readSha` no longer matches, no step; the next preview reports the folder again. Reached by a Save in that window. One preview's found folder waits a build.
- A course kept for reference whose build reports a found folder: `build_site.py` runs preflight for a frozen course too, so the line can come; `course_config.json` is in `ReferenceLock.neverLocked`, so a settings-only step lands as before; a folder note's `index.md` is locked, so a step carrying one fails at `make()`, `land` returns false and nothing is written (not run here, read from `ReferenceLock`), and every later preview reports it again. Reached by excluding a folder inside a reference course. Its found folders are then never added to its settings (before this row preflight's own note write would have failed the same way on the lock).
- The settings' lists alone pass 4,000 characters (hundreds of folders): only `pages` is shortened, so the line passes the cap; on the Mac it is still read whole. Reached by hundreds of shared folders.
- A step the door refused at `make()` stays on the list closed (not `done`); Undo skips it as for every other action. Reached by a save between the comparison and the step. Nothing visible.

## Parked

None.

## For U7

None.

## For the director

- `machineLineLength.lists` vs the new `listsReadByAStep` (above): your call if you want it in `lists`.
- The assistant's maker is threaded by a new parameter on `AssistSiteWork.rebuildPreview(course:sectionNumber:maker:)`; `AssistToolRunner` passes `undoMaker("previewFoundFolders")`. Four test fakes and three test callers changed for the signature only.
- `SectionDetailView.startPreview`: the arguments go through the helper and the closure is set before `run` (six lines); `PreviewBuildRecordTests`' pinned order (`previewRunner.run(` after the start check) is unchanged.
- `UndoWriterScanTests`: `AssistSiteWork.swift`, `ScriptRunner.swift` and `SectionDetailView.swift` flipped from `waitsFor: U4` to `notAStep` (preview.sh started by the app writes nothing in a course; setup.sh's part as `NewCourseCreator`'s entry says; a deploy's build is `MultiDestinationDeployRunner`'s, left for row 11).
- The activity record and `PreviewBuildRecord` say nothing about preflight's write (grep of `ActivityTrail.swift` and `PreviewBuildRecord.swift` for preflight: nothing), so no words became untrue.

## Self-check

1. One invariant (the app's step of a reported preflight); outside the brief's files: the riding fix's files, the four test fakes and three callers (signature), `CourseConfiguration.swift` (the `read:` seam the brief allows), documentation 03 and 09, notes, scan entries, ledger rows.
2. Tests-first commit compiles and was seen red (lines above).
3. Own classes only, once, plus every class that reads a changed file as source text; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON (5), every `find` unique; none run by me.
5. House style: `git diff 4af536ad0 -- '*.swift' | grep "DispatchQueue\|.map {\|.filter {\|.reduce(\|$0"` empty; MARK sections in `PreviewSettingsStep` and the new test class.
6. Switch off (the tests set `modeOverride = .live` only for themselves); nothing offered; no interim state; no link code; no teacher-visible change (the line is a machine line the console hides).
7. `previewFoundFolders` is in the Mac's recording and replay (`testEveryActionTraceReplaysAsTheContractSays`); held on Windows by exact name, `action-247` to `action-252` checked once each by script against the regenerated traces.
8. "Set aside" filled.
9. The riding fix is its own commit (687d881da), its Python files green, row 4's must-fail `find`s once each.
10. No write into a course on a flagged preview's path outside the step: the diff's `write(to:`, `createDirectory`, `moveItem` are all in test fixtures.
11. The deploy's arguments are byte for byte as before (`buildArguments` unchanged; test 6 pins `[…, "--build-only", "--non-interactive", "--for-deploy"]`).
