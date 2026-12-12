# #899 U4d-Q: two ruled riders, and the three LOWs of the P1/P2 review

Brief: `vm-tools/briefs/2026-12-12-899-u4d-Q-two-ruled-riders.md`, with the director's three riders from `2026-12-12-899-u4d-P1-P2-review.md` (LOWs 1 to 3). Base: P2's head `origin/issue/899-u4d-P2-the-app-lands-the-whole-report` (91f24da2f). `origin/dev` was already in the base at hand-back (checked with `merge-base --is-ancestor`), so there is no merge commit.

## For PROGRESS

- **Invariant 1 (round 8):** when the unit-word rename's step is left part way, the activity record says "started renaming the word for a unit in <code> from <old> to <new> and may have stopped part way (backup <name>) — <the door's sentence>". The sentence is `UnitWordRenamer.stoppedLine(courseCode:from:to:backupName:sentence:)`, beside `renamedLine`; the sheet calls it. `renamedSoFar` is gone. The smaller change was chosen: `UnitWordRenameProblem.pagesRenamed` stays, because `UnitWordRenamerTests` reads it.
- **Invariant 2 (round 7, Q-F):** `ObsidianFigureAddOns.install` removes Plantoir's own unfinished copy at the add-on's real place (the only folder `decide` answers `.add` for: the marker, no readable manifest) before the step, as it removes a leftover `<id>.plantoir-partial`. The add-on then lands in the ONE `addFigureAddOns` step. A copy that cannot be removed gives that add-on `couldNotWrite` with the error's words (no new outcome, no new sentence). `replacesAnUnfinishedCopy`, `installReplacingAnUnfinishedCopy`, the private `write(_:into:from:)` and the "(U4d-9, parked)" comment are gone. `ObsidianFigureAddOnsTests` had no test of the old in-place write beyond the contract's vault case, whose `expect` (added, written) is still true; only the case set's `why` text, which said how the mac wrote the replacement, was corrected.
- **Rider 1 (review LOW 1):** `BuildOutputLocation.discardBuildsForMissingCourses(workingFolderURL:courseCodesPresent:reportFilesInUse:)` keeps a `.preflight-changes-` file (and its `.tmp-<pid>`) only while its name is in `reportFilesInUse`, and removes any other. `WorkspaceModel` passes `ScriptRunner.reportFileNamesInUse()` (the `preflightReportFile` names of `runsInFlight`).
- **Rider 2 (review LOW 2):** `shared-rules.json` → `buildOutputLocation.keptDownloadsSurviveTheSweep.rule` gains the report-file clause, and two cases gain a `reportFilesInUse` field ("a report file a running preview names stays, a leftover one goes"; "no preview running: every report file goes"). The Mac test reads them. No Windows test reads this member (grep `keptDownloadsSurviveTheSweep`, `coursesPresent` in `windows-app`: none), so nothing is held by name; `Reason899U4d` gains one clause.
- **Rider 3 (review LOW 3):** documentation 09's U4d-5b1 clause now reads "called with a file, as its own tests do, it writes the report and prints the line itself".
- Documentation 09: U4d-9's "parked for the director" sentence replaced; a "U4d-Q: two-ruled-riders" paragraph added after U4d-P.

## For documentation 12

- **The unit-word rename's trail line**, when its step was left part way: "started renaming the word for a unit in <code> from <old> to <new> and may have stopped part way (backup <backup file name>) — <the error's sentence>". Never a count of class pages.
- **The figure add-ons pass:** when the add-on's folder exists with Plantoir's marker (`.plantoir`) and no readable `manifest.json`, remove that folder first, before anything else is written (as a leftover `<id>.plantoir-partial` is), and then add the add-on exactly as for an empty place. Never remove a folder without the marker or one with a readable manifest. If the removal fails, that add-on's outcome is `couldNotWrite` with the error's words and it is not added; the others go on.
- **The builds sweep for missing courses** (`BuildOutputLocation.cs`): a name starting `.preflight-changes-` is kept only when it starts with the name of a report file a run in the app still names (so `<name>.tmp-<pid>` is kept with it), and removed otherwise. Contract: `buildOutputLocation.keptDownloadsSurviveTheSweep`, its two new cases with `reportFilesInUse`. No Windows test reads them yet.
- No contract key added; one rule's text and two cases added (above); the vault cases' `why` text corrected (no case changed). No held name changed.

## Runs

- Tests first (ae9e34320, 6cb425154, 7f6784b1f; the stubs of the first and third kept today's behaviour), one run of `UnitWordRenamerTests`, `UndoFigureAddOnsStepTests`, `BuildOutputLocationTests` on the combined tree: `Executed 57 tests, with 5 failures`:
  - `UnitWordRenamerTests.swift:557 testTheStoppedLineSaysItMayHaveStoppedPartWay: XCTAssertEqual failed: ("started renaming … and stopped after 0 class pages (backup …) — The disk is full.") is not equal to ("… and may have stopped part way (backup …) — The disk is full.")`
  - `UndoFigureAddOnsStepTests.swift:407 testAnUnfinishedCopyIsClearedThenTheAddOnIsOneStep: XCTAssertEqual failed: ("0") is not equal to ("1") - steps on the list`; `:408 XCTUnwrap failed`
  - `BuildOutputLocationTests.swift:695 testKeptDownloadsSurviveTheSweepForCoursesThatAreGone` twice ("a report file a running preview names stays, a leftover one goes"; "no preview running: every report file goes")
  - `testAFolderWithoutTheMarkerIsNeverRemoved` was green there, as the brief expected (the guard).
- Head: one run of 19 classes (the brief's, plus every class `git grep -l` names for a changed file as source text: UnitWordRenamerTests, UndoUnitWordRenameStepTests, FolderRenameRefusesCopyAndUnitWordTests, BackupTests, SheetTitleScanTests, UndoFigureAddOnsStepTests, ObsidianFigureAddOnsTests, UndoActionStepsTests, UndoWriterScanTests, BuildOutputLocationTests, DeployTokenTests, BackupProblemTitleTests, CourseArchiverTests, NoBackupShowsASizeTests, PrintablePagesTests, SectionRunsTests, WorkingFolderReachTests, ObsidianNeverClosedUnaskedTests, PreferencesSeamTripwireTests): `Executed 273 tests, with 1 failure`, the scan's counts (BuildOutputLocation 26, ObsidianFigureAddOns 2); fixed in ce0eb3605 and `UndoWriterScanTests` run again: `Executed 6 tests, with 0 failures`. No UI class, nothing on the screen, the app not launched.
- `test_make_undo_traces.py`: OK. `make_undo_traces.py`: "wrote undo-traces.json (20 traces, 270 action traces, 524949 bytes)", and `git status` shows no change: every trace byte for byte as before (the recordings hold no unfinished copy).

## Must-fail lines

`windows-app/notes/899-u4d-Q-mustfail.json`, 6 rows, every `find` exactly once at head (checked by script). None run by me.
1. The stopped line says "and stopped after 0 class pages" again → `testTheStoppedLineSaysItMayHaveStoppedPartWay`.
2. The unfinished copy is not removed before the step → `testAnUnfinishedCopyIsClearedThenTheAddOnIsOneStep`.
3. `decide` answers `.add` for a folder without the marker → `testAFolderWithoutTheMarkerIsNeverRemoved`.
4. The add-on written in place instead of planned into the step → `testAnUnfinishedCopyIsClearedThenTheAddOnIsOneStep`.
5. The sweep never removes a leftover report file → `testKeptDownloadsSurviveTheSweepForCoursesThatAreGone`.
6. The sweep keeps no report file a run names → `testKeptDownloadsSurviveTheSweepForCoursesThatAreGone`.

## Set aside

- An unfinished copy that a sync client re-creates between the clearing and the step: a teacher syncing the course folder could reach it; the step's `makeTree` meets a folder and refuses, so that pass adds nothing and says `couldNotWrite`; the next pass clears it again.
- A preview's report file named by a run that is between `newReportFile` and `run()` when the sweep runs: both are on the main actor with no suspension between them, so a teacher cannot reach it; if it happened the file would be removed before the build wrote it, and the build's write would simply land later with no reader (removed by the next sweep).
- A build still running inside the container after its run ended (Stop, quit) whose `.tmp-<pid>` the sweep removes mid-write: reached by pressing Stop and then reloading the course list quickly; the build's `os.replace` fails, no line is printed, and nothing lands, which is right for a run nobody reads.

## Parked

None.

## For the director

- contracts/ touched (`shared-rules.json`: `keptDownloadsSurviveTheSweep` rule and two cases; the figure add-ons' `why`), so both gates, window F.
- Shared with 6x/6y: documentation 09 (U4d-9, U4d-5b1 and a new paragraph after U4d-P), `UndoWriterScanTests` (BuildOutputLocation and ObsidianFigureAddOns entries), `NamedGapLedger.cs` (`Reason899U4d`'s text), `shared-rules.json`. Traces untouched.
- The commits are in three pairs plus the documentation rider and a scan-count fix-up, so any one invariant can be reverted alone (the scan fix-up holds both counts).

## Self-check

1. Two invariants and three riders, as the brief and the director gave; nothing outside their files changed except notes, documentation 09, the scan entries and the ledger text.
2. Tests-first commits compile and were seen red (lines above).
3. Own classes only, once at head green after the scan-count fix; no gate, no whole suite, no UI class.
4. Must-fail rows written (6), every `find` unique; none run by me.
5. `git diff 91f24da2f -- '*.swift' | grep "^+" | grep "DispatchQueue\|\.map {\|\.filter {\|\.reduce(\|\$0"`: empty. MARK sections unchanged where present.
6. Switch off, nothing offered; no interim state; no link code; the only teacher-visible change is the activity record's ruled words.
7. No undo row changed; no Windows test reads the changed cases; no held name changed.
8. Set aside filled.
9. `git grep -n "installReplacingAnUnfinishedCopy" -- mac-app`: nothing. `git grep -n "stopped after" -- mac-app`: only comments (`UnitWordRenamer.swift:786`, the problem type's doc comment, `FakePreview.swift:8`, `ReferenceReplacerTests.swift:1121`), no trail line.
10. Traces unchanged: "wrote undo-traces.json (20 traces, 270 action traces, 524949 bytes)" with no diff.
