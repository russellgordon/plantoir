# #899 Win-6 (Windows copy of U4c-6 and U4c-7, New Course half): New Course is one step

Started 15:30, hard stop 17:00 (2026-12-13). Branch
`issue/899-wu4c-7-new-course-is-one-step`, built on Win-5's head 8b671e8ee
with Win-3's head 10e2bde11 merged in (a418b3027). Brief:
`vm-tools/briefs/2026-12-13-win-6-new-course-is-one-step.md`. The Mac's twin:
`899-u4c-6-setup-builds-a-course-in-a-staged-folder.md`,
`899-u4c-7-new-course-is-one-step.md`.

## The one invariant

On Windows, New Course writes nothing under `courses/<CODE>`: it writes
`course_config.json` into the staged folder Win-5 claimed, runs `setup.ps1 --
--staging-folder <staged name>` (the Mac's arguments), and, if the run
succeeded and was not stopped, lands the course at `courses/<CODE>` as ONE
Undo step (one `createTree` by Win-1's take-in, listed by Win-3's course-folder
rule; `madeBy` `wizard`, action `newCourse`, `holds` `course`, course the code,
no section). Otherwise the staged folder is removed. The claim is given back
last on every path. The `course created` line is written only after the step
landed.

## Premise check

`setup.ps1` 69 to 75 passes everything after `--` to `setup_course.py`
(`$PassthruArgs`); nothing reads `courses/<CODE>` before that. Proved in the
VM by `SetupRunsInTheStagedFolderAndNothingIsUnderTheCourseCodeMeanwhile`,
whose stand-in setup.ps1 records its `$args`.

## What changed

- `NewCourseCreator.MakeTheClaimedCourse`: writes the configuration into the
  staged folder; runs setup with the staging arguments; waits for the run;
  lands through `NewCourseCreator.Land` (new, internal static, the Mac's
  `land`) and only then writes the `course created` line, same words. A
  refused landing with something at the place gives the wizard's sentence
  (`CourseCodeValidator.AlreadyExists`); any other refusal gives the door's
  own message. The `finally` in `CreateCourse` removes the staged folder
  (already gone when the course landed) and gives the claim back last.
- `NewCourseCreator.Undo` / `UndoDoorOfATest` (internal, init): a test's list
  and door; this process's by default. Shadow, as every converted action.
- Win-5 review LOW 1 (director's rider; the Mac's f0c883264): the trail line
  claims ready-made pages or curriculum pages only when the course landed
  under the code typed; "ICS3U 2" never says it got them (setup finds them by
  the exact code). LOW 2 (the failed-run assertion) is turned round in
  `NewCourseClaimTests.TheClaimIsGivenBackAfterARunThatFailed`.
- `NewCourseDialog`: a problem that comes after the run started (a refused
  landing) makes Close usable before the sentence is shown; nothing else a
  teacher sees changes.
- Ledger: `"newCourse"` removed from `UndoActionStepsOnWindows`
  (`installExampleCourse` stays, the next piece); New Course's traces
  action-163 to action-168 removed from the `Reason899U4c` trace row. The
  action fixture converts `newCourse`: it lays the recorded tree in the claim's
  staged folder and runs `NewCourseCreator.Land` on the workspace's list and
  door.

## Tests

`UndoNewCourseStepTests` (7): lands as one step; setup runs with
`--staging-folder` and nothing is at the place meanwhile; a failed run leaves
nothing, no staged folder, claim given back, no line; something at the place
refuses with the wizard's sentence and is left as it was; claim given back
after landing; the line after landing; "ICS3U 2" never says ready-made pages.

## Runs (VM B, writer's own; the proof is the clerk's)

- Tests first 76acf4f6f, `UndoNewCourseStepTests`: 5 of 6 red, as meant
  (`TheClaimIsGivenBackAfterTheCourseLanded` passes at the old head: the old
  direct landing also frees the name).
- 9b01c9458, my classes plus every source-scan class (95 classes, one filter,
  `vm-tools/guest/899-wu4c-7-classes.ps1 All`): 1,634 of 1,642. Seven were
  the `newCourse` fixture row and its six traces (`SurfaceFor` knew no
  "wizard"; mapped like "sheet" in a9c180b9d); one,
  `ToolchainReadinessTests.ACopyStillWaitingItsTurnIsNotWaitedForAndDoesNotStartOnceTheCloseBegins`
  (line 778), a timing test nothing here touches, passed in the next run.
- a9c180b9d (adds Win-5 LOW 1 and its test): 1,643 of 1,643.

## Review LOW (Win-6 review)

The window selected a course that did not exist after a failed or stopped
run. `NewCourseCreator.LandedCourseCode` (null unless the course landed) is
what the wizard now sets `CreatedCourseCode` from, as the Mac selects nothing.
Test `AFailedRunLandsNoCourseForTheWindowToSelect`: red at d4b67df47 in VM B
(Actual "ICS3U"), green at fe92270bc (8 of 8), `UndoWriterScanTests` 5 of 5.
Must-fail row 6.

## Must-fail rows

`vm-tools/guest/899-wu4c-7-mustfail.json`, 6 rows, each `old` found once at
the fix head; not run by the writer.

## Parked

None.

## Set aside

- Setup killed mid-run (as the Mac's): the claim's lease makes the staged
  folder a leftover the existing sweep clears.
