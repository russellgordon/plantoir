# #899 U4d-5b2: a preview's dates and title quotes are in its step (Mac)

Base `origin/issue/899-u4d-5b1-a-preview-reports-its-dates-and-title-quotes` (973bc7e01), which already holds `origin/dev` (1a9a99139): no merge commit was needed. Brief: `vm-tools/briefs/2026-12-12-899-u4d-5b2-a-preview-s-dates-are-in-its-step.md`. Rulings carried: Q-P ("Yes, both. The links checklist is left out of a course's tree like the built site; the preview's dates and title quotes land in the preview's own step.") and Q-T ("As you said, but “Undo Preview” for the last one. Generally, the Undo command names the action the teacher took.").

## For PROGRESS

- `PreviewSettingsStep`'s one step now lands every page the `PLANTOIR_PREFLIGHT_CHANGES:` line carries, whichever pass reported it (a folder note, a class's date, a front page's title quotes): the path check (`isAPageInsideTheCourse`, renamed from the folder-note check) accepts a relative, `/` separated path with no empty, `.` or `..` part ending in `.md`. The landing itself is row 5's, unchanged: each page a `write(_:to:plannedFrom:)` of the splice applied to bytes whose SHA-256 equals its `readSha`, all or nothing.
- Action key `preview` (`PreviewSettingsStep.actionKey`), taken by the Preview button (`UndoStepMaker.sheet(PreviewSettingsStep.actionKey)`) and the assistant's rebuild (`undoMaker(PreviewSettingsStep.actionKey)`); U7g's title: Undo Preview.
- `ScriptRunner`: `whenPreflightReports` now answers whether the step was made (`(String) -> Bool`). On a run where it is set, `rememberHealthFindings` holds the `PLANTOIR_DATED:` and `PLANTOIR_REPAIRED:` lines (`heldStepTrailLines`) instead of writing them; `handPreflightReport` writes them, in the order printed, through the same readers (`PagesDatedByTheBuild.reports`, `BuildRepairReport.noteOnTheTrail`, so one sentence builder each) only when the closure answers true, and drops them otherwise. No report line (a build that stopped first): never written. Cleared in `forgetWhatThePreviousRunSaid`. A run with no closure (a deploy's build, scheduled deploys, setup) records them at once, as at the base. Neither reader was split.
- Design choice: the runner writes the held lines on the closure's answer rather than each caller writing them (the brief's wording). One copy of the hold, and tests 4 and 5 drive the real order through `receiveOutput`; the callers only `return PreviewSettingsStep.land(…)`.
- Recordings: the first recording is renamed `preview`; a second, `previewDatedAndQuoted` (action `preview`), lands a front page dated and its title quoted as one splice. `undo-action-steps.json` regenerated (45 steps), `undo-traces.json` regenerated (270 action traces; the new ones are `action-253` to `action-258`, which pushed add-ons to 259 to 264 and Site Health to 265 to 270).
- Kept names: `UndoActionStepsPreviewFoundFolders.swift`, its function `recordThePreviewFoundFoldersActions`, and `UndoPreviewFoundFoldersStepTests` keep their names (renaming churns every reader for no gain).

## For documentation 12

- Windows' preview step (when built) uses the action key `preview`, and accepts any page path that is relative, `/` separated, has no empty, `.` or `..` part and ends in `.md` (not only `…/index.md`).
- On a run whose report line goes to the step, Windows holds the dated-pages and repair lines and writes them, in the order printed and in today's words, only after the step lands; none when no step is made or no report line arrives. Runs without a step record them at once.
- Contract: `undo-action-steps.json` renames `previewFoundFolders` to `preview` and adds `previewDatedAndQuoted` (action `preview`, files only); `undo-traces.json` regenerated. Ledger (`Reason899U4d`, one clause added): `UndoActionStepsOnWindows` holds `"preview"` and `"previewDatedAndQuoted"`; `UndoActionTraces` holds `action-235` to `action-252` and `action-259` to `action-270`. `action-253` to `action-258` (pages only, `files`) are NOT held, since this replay makes files; checked by script against the regenerated traces, byte for byte on the names. Unbuilt; window F's PC run proves it.

## Runs

- Tests-first commit 748fc8e0c, seen RED (`run-red.log`): 7 of 9 failed. `testADatedPageAndAQuotedAndDatedFrontPageAreOneStep` ("XCTAssertTrue failed", "("0") is not equal to ("1") - one step"); `testAPathThatIsNotAPageLandsNothingOfTheLine` (Loops.md not a page); `testTheActivityLinesAreWrittenAfterTheStepLands` ("held until the step is decided: … the build put quotes around the title of the front page (section1/index) so it could be read"); `testAReportWhosePageNoLongerMatchesLeavesNeitherLine` and `testHeldLinesWithNoReportLineAreNeverWritten` (the repair line on the trail); `testTheStepsActionKeyIsPreviewForBothCallers` ("("previewFoundFolders") is not equal to ("preview")"); `testUndoPutsBothPagesBackAndRedoLandsThemAgainByteForByte` ("Undo came to nothingToUndo"). Green at the commit, as designed: tests 2 and 6.
- Head, one run (`run-all.log`), 38 classes: `UndoPreviewDatesStepTests`, `UndoPreviewFoundFoldersStepTests`, `UndoActionStepsTests`, `UndoWriterScanTests`, `HeadlessDeployAnswersTests`, `WhileACopyIsSavedTests`, `WorkLeaseDecliningTests`, `BuildRepairReportTests`, `PagesDatedByTheBuildTests` (self-check 11) and every class that reads `ScriptRunner.swift`, `SectionDetailView.swift`, `AssistSiteWork.swift`, `AssistToolRunner.swift` or `PreviewSettingsStep.swift` as source text: 545 run, 23 skipped (window-reading classes, each saying so), 0 failures.
- `python3 scripts/test_make_undo_traces.py`: 38 OK.

## Must-fail lines

`windows-app/notes/899-u4d-5b2-mustfail.json`, 4 rows, every `find` once at head: (1) the path check back to `index.md` only; (2) held lines written as they arrive (`holdsTheStepsLines` false); (3) held lines dropped when the step lands; (4) the Preview button's key spelled as the old key.

Rider: `windows-app/notes/899-u4d-5-mustfail.json` rows 2 and 5 rewritten against today's code (both still judge their named tests): row 2 `step.write(pageRead.planned, to: pageRead.url, plannedFrom: pageRead.read)` to the same without `plannedFrom:` (`testAPageSavedAfterTheComparisonIsNeverWrittenOver`); row 5 drops `sha256Hex(read) == page.readSha,` from the page guard (`testOnePageOfTwoChangedAfterTheLineMakesNoStepAndWritesNothing`). Every `find` of that file is once at head. Neither row removed.

## Rebuilds (the brief's check)

The report line is printed right after the date pass and before the links checklist and Quartz (5b1), so the step lands during the build where the date pass's own write used to be. Before, the build wrote the same pages at that point; now the step writes them a moment later, still before Quartz. The build's copy is dated from the build's own text, never from the teacher's file, so what is served is the same. The next deploy's freshness check builds once, as after the date pass's write; the next preview finds the pages already dated and reports nothing, so no further step. No more rebuilds than before.

## Set aside

- A teacher saves a dated page in that instant between the line and the step: no step, the console has already said the page was dated, the activity record says nothing; the next preview dates it.
- A preview stopped by the teacher after the report line and before the build ends: the step has landed (the dates were the build's to write), as a stopped build's preflight write did before.
- A shortened report line (`more`): the dated-pages line names every page the build dated, but the step lands only the pages the line carries, so the activity record names pages that wait for the next preview. Reached only by a preview that dates hundreds of pages at once; the record over-reports for one preview.
- A dated-pages or repair line printed after the report line (5b1 prints none): held and never written. Reached only if a later build pass dated a page; the record would miss it.
- A page named only `.md` inside a folder (a file with no name before the extension) is accepted as a page; the build never names such a file, and the splice is still checked against its bytes.

## Parked

None.

## For the director

- `git grep previewFoundFolders` at head finds nothing in `mac-app/`, `contracts/` or `documentation/`; it finds only the earlier pieces' notes (`899-u4d-5-…md`, `899-u4d-5f-…md`), left as their records. The file and class names kept are `UndoActionStepsPreviewFoundFolders.swift` and `UndoPreviewFoundFoldersStepTests` (they say "PreviewFoundFolders", not the key).
- `UndoWriterScanTests`' `ScriptRunner` entry: its text now says the dates and title quotes land in the step and that the links checklist is U4d-5b3's; its count is unchanged.

## Self-check

1. One invariant; files: `PreviewSettingsStep.swift`, `ScriptRunner.swift`, the two callers and `AssistSiteWork.swift`'s comment, tests and recordings, the two contracts (regenerated), the scan entry, the ledger, documentation 09, notes. Yes.
2. Tests-first commit 748fc8e0c compiles and was seen red (above). Yes.
3. Own classes and source-text readers only, once green; no gate, no whole suite, no UI class. Yes.
4. Four rows in the JSON, every `find` once; none run by me. Yes.
5. House style grep empty for my lines; MARK sections present. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change (the activity record's words are today's). Yes.
7. The new and renamed contract rows replay on the Mac (`UndoActionStepsTests` green); held on Windows by exact name, checked by script. Yes.
8. "Set aside" filled. Yes.
9. `git grep previewFoundFolders`: see "For the director". Yes.
10. No write into a course on a flagged preview's path outside the step: the diff's `write(to:`, `createDirectory`, `moveItem` are all in tests. Yes.
11. Runs without a report closure record their lines as at the base (test 6; `BuildRepairReportTests`, `PagesDatedByTheBuildTests` green). Yes.
