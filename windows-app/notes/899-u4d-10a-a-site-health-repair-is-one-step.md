# #899 U4d-10a: a Site Health repair is one step

Branch `issue/899-u4d-10a-a-site-health-repair-is-one-step`, built on `origin/issue/899-u4d-5f-a-preview-reports-every-page-however-long` (a1dde1034, which holds row 9's head 063387421), as the director named. `origin/dev` (96d81bb91) is an ancestor of that head (`git merge-base --is-ancestor`, checked again before the push), so no merge commit was needed.

## For PROGRESS

Row 10a: one press of a Site Health repair lands every repair it makes as ONE step, `repairSiteHealth`, made by the sheet, `holds: "course"`, section = the front page's section when that is the press's only repair, else none; whole or absent, planned before anything is written. A press that repairs nothing makes no step. Undo stays off; nothing a teacher sees changes (every outcome sentence is today's).

## For documentation 12 (the Windows copy)

- Decide each repairable finding first, reading only, in the order given, also against what this press has already planned:
  - `mediaFolderMissing`: already planned in this press, or a folder at `Media` → `alreadyFine`; a FILE at `Media` → `failed`; nothing there → `restored`, plans `Media`.
  - `sectionIndexMissing` for section N: N not in `section_numbers` → `failed`; N's front page already planned in this press → `alreadyFine`; a folder at `sectionN/index.md` → `refused` (the folder-in-the-way sentence, and its `folderProblemNotRepaired` trail line, as today); a file there → `alreadyFine`; a FILE at `sectionN` → `failed`; `sectionN` a folder → `restored`, plans a new file; `sectionN` missing → `restored`, plans the folder holding the page.
  - A course kept for reference: no attempts at all, nothing planned (as today).
- Plan ONE step: `Media` a `createTree` of an empty folder; a front page a `writeFile` with no before (must not exist) at `courses/<code>/sectionN/index.md`, holding `---\ntitle: <frontmatterTitle(course_name)>\n---\n` (today's text); or one `createTree` of `sectionN` holding only `index.md`. Make it. If the door refuses, nothing is written, and every finding that planned something is `failed` (so the outcome reads as a failed repair in today's words). Then the `folderProblemRepaired` lines, after the step, only for what landed, today's words.
- The two single-repair helpers (`restoreMediaFolder`, `restoreSectionIndex`) are each one repair as one step.
- Contract: `undo-action-steps.json` gains the recorded step `repairSiteHealth` (a `createTree` of `Media` and a `writeFile` of `section1/index.md`); `undo-traces.json` gains `action-259` to `action-264` (no earlier trace renumbered). No sentence changed.
- Held in `NamedGapLedger.cs` under `Reason899U4d` (one clause added to its text): `"repairSiteHealth"` in the `UndoActionStepsOnWindows` row; `action-259` to `action-264` in the `UndoActionTraces` row (each holds `trees`, where Windows' replay stops by name for an unconverted action; checked by script against the regenerated traces, each name exactly once). **Unbuilt: this Mac cannot build Windows; window F's PC run proves it.**

## Runs

- Tests first (76b098489), `.dd/run-red.log`: `UndoSiteHealthRepairStepTests` 6 of 8 red: `testAMissingMediaFolderIsOneStepOfAnEmptyFolder`, `testAMissingFrontPageIsOneNewFile`, `testWithTheSectionFolderMissingTooItIsOneMadeFolder`, `testBothRepairsInOnePressAreOneStep` ("XCTAssertEqual failed: ("0") is not equal to ("1") - steps on the list"), `testAPlaceTakenAfterThePlanWritesNothing` ("is not equal to ([...failed, ...failed])", "Media was made outside the step"), `testUndoTakesTheRepairsAwayAndRedoPutsThemBack` ("Undo came to nothingToUndo"); `UndoActionStepsTests.testEveryDailyActionIsOneStepThroughTheDoor` ("repairSiteHealth: 0 steps, not one").
- In the code commit, test 4's second half now takes Media's place with a folder holding a picture: an EMPTY folder appearing at Media's place is landed onto by the door (it holds exactly the planned empty tree), which is the door's rule, not this row's (Set aside).
- `undo-action-steps.json` written with `TEST_RUNNER_PLANTOIR_WRITE_UNDO_ACTION_STEPS=1`; `python3 scripts/make_undo_traces.py` (264 action traces); `python3 scripts/test_make_undo_traces.py` OK (38 tests).
- At the code, one run (`.dd/run-all.log`): `UndoSiteHealthRepairStepTests` 8/8, `SiteHealthRepairTests` 21/21, `SiteHealthContractTests` 10/10, `ReferenceInterfaceTests` 22/22, `UndoActionStepsTests` 19/19, `UndoWriterScanTests` 6/6: 86 of 86. No other test reads `SiteHealthRepair.swift` as source text; `SectionDetailView.swift` unchanged.

## Must-fail lines

`windows-app/notes/899-u4d-10a-mustfail.json`, 4 rows, all in `SiteHealthRepair.swift`, class `UndoSiteHealthRepairStepTests`: 1, Media made by `createDirectory` instead of planned (`testAPlaceTakenAfterThePlanWritesNothing`); 2, each repair its own step (`testBothRepairsInOnePressAreOneStep`); 3, a trail line before the step (`testAPlaceTakenAfterThePlanWritesNothing`); 4, the reference-course check dropped (`testACourseKeptForReferencePlansNothing`). Every `find` once at head (script); none run by me.

## Set aside

- Two repairs in one press where a file appears at one place in the instant between the plan and the step: both now fail where before one could succeed. Reached only by a save in that instant; pressing the button again repairs both.
- The front page is put back in a section whose folder holds other pages but no `index.md`: a `writeNew` beside them, as today.
- An empty folder made at Media's place in the instant between the plan and the step: the door lands the empty tree onto it and the repair reports put back. Reached only by making that folder in that instant; the result is what the teacher wanted anyway.

## Parked

None.

## For U7

- The menu's words for `repairSiteHealth` (Q-T does not name it yet).

## For the director

- `UndoWriterScanTests`: `Models/SiteHealthRepair.swift` removed (no writing call left in the file).
- `restoreMediaFolder` and `restoreSectionIndex` are still called by `SiteHealthRepairTests` and `ReferenceInterfaceTests` (the brief said only this file called them); kept, each one repair as one step, same answers.
- Contracts touched: `undo-action-steps.json`, `undo-traces.json`. Both gates, window F.

## Self-check

1. One invariant; outside the brief's files only the notes, documentation 09, the scan entry and the ledger rows.
2. Tests-first commit 76b098489 compiles and was seen red (lines above).
3. Own classes only, once green (86 of 86); no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON (4), every `find` unique; none run by me.
5. House style: no `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0` in added Swift; MARK sections in the new types.
6. Switch off (the tests set `modeOverride = .live` for themselves only); nothing offered; no interim state; no link code; no teacher-visible change.
7. `repairSiteHealth` is in the Mac's recording and replay; held on Windows by exact name, `action-259` to `action-264` each once (script).
8. "Set aside" filled.
9. No `createDirectory` or `.write(to` left in `SiteHealthRepair.swift` (grep empty).
10. Every outcome sentence is today's (unchanged functions; `SiteHealthRepairTests` and `SiteHealthContractTests` green).
