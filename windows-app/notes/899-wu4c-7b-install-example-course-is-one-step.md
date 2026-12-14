# #899 Win-12 (Windows copy of U4c-7, Install Example Course half): Install Example Course is one step

Started 16:04, hard stop 17:19 (2026-12-13). Branch
`issue/899-wu4c-7b-install-example-course-is-one-step`, built on Win-6's head
6a968e544 (it holds Win-1, Win-3 and Win-5); no other branch merged (the
director's prompt). Brief:
`vm-tools/briefs/2026-12-13-win-12-install-example-course-is-one-step.md`.
The Mac's twin: `899-u4c-7-new-course-is-one-step.md` and the Install Example
tests in `UndoNewCourseStepTests.swift`.

## The one invariant

On Windows, Install Example Course writes nothing under `courses/`: it claims
an EMPTY staged folder named `example_<8 lowercase hex>`, runs setup with
`-- --install-example --staging-folder <staged name>`, reads the code from
`EXAMPLE_COURSE_CODE=<code>`, and, if the run succeeded, was not stopped and
named a code, lands the course at `courses/<code>` as ONE step (one
`createTree` by Win-1's take-in, Win-3's course-folder rule; `madeBy`
`wizard`, action `installExampleCourse`, `holds` `course`, course the code, no
section). Otherwise the staged folder is removed. The claim is given back last
on every path. The `course created` line is written only after the step
landed.

## Premise check (at Win-6's head)

- `scripts/setup_course.py` takes both flags together: `--install-example`
  (3923) calls `install_example_course_noninteractive(courses_root,
  staging_folder)` (1646), which asks `empty_staging_folder_for_the_example`
  (3060: the `.plantoir-importing-` shape and nothing inside it), copies into
  it, chooses the code against `courses/` (never the staged folder) and prints
  `EXAMPLE_COURSE_CODE=<code>`. `setup.ps1` passes everything after `--`
  (Win-6's finding).
- The Mac's claim, quoted (`NewCourseCreator.swift`, `claimForTheExample`):
  `let unique: String = String(UUID().uuidString.replacingOccurrences(of: "-", with: "").prefix(8)).lowercased()`
  then `claimAStagedFolder(named: NewCourseCreator.exampleClaimPrefix + unique, ...)`,
  with `static let exampleClaimPrefix: String = "example_"`; the Mac's
  `claimAStagedFolder` takes the next free name when the name is being made
  elsewhere, so Windows uses Win-5's `ReferenceStaging.ClaimTheNextFreeName`,
  the same claim New Course uses. No second mechanism.

## What changed

- `NewCourseCreator.InstallExampleCourse`: after the readiness check, claims
  `ExampleClaimName()` (`example_` and eight lowercase hex from a new Guid)
  through `ClaimTheNextFreeName`; a claim that could not start gives its own
  reason (no new words). `InstallTheClaimedExample` runs setup with the four
  arguments, waits, reads the code, and only for a succeeded, unstopped run
  with a code lands through Win-6's `NewCourseCreator.Land` with action
  `installExampleCourse`; `InstalledExampleCode` and the trail line follow
  the landing. A refused landing with something at `courses/<code>` gives
  `CourseCodeValidator.AlreadyExists(code)`; any other refusal the door's own
  message. The `finally` removes the staged folder and gives the claim back
  last, as `CreateCourse`'s.
- The dialog is unchanged: `StartExampleInstall` already shows
  `PreparationProblem` after `FinishProgress` and selects
  `InstalledExampleCode`, now null unless the course landed.
- Ledger: `"installExampleCourse"` removed from `UndoActionStepsOnWindows`;
  action-169 to action-174 removed from the `Reason899U4c` trace row. The
  action fixture converts `installExampleCourse`: it lays the recorded tree
  (`courses/EXC2O`) in the staged folder of the claim `example_0123abcd` and
  runs `NewCourseCreator.Land` on the workspace's list and door.

## Tests (added to Win-6's `UndoNewCourseStepTests`)

Lands as one step under the code the run reported; setup is given an empty
`example_<hex>` staged folder and nothing without a leading dot is under
`courses/` meanwhile; the example's claim never collides with a course code's
claim (EXC2O's claim held, the example still lands, the claim name fails the
code rule); a failed run and a run with no code leave nothing, no staged
folder and no lease; something at `courses/EXC2O` refuses with the wizard's
sentence and leaves it as it was; the claim is given back after landing; the
`course created` line only once landed. All through a stand-in `setup.ps1`
on the real runner, as Win-6's. A stopped run is not a test of its own: it
takes the same branch as a failed one (`stopped` in the one condition), as
Win-6 has it for New Course.

## Runs (VM B, writer's own; the proof is the clerk's)

- Tests first abe202df7, `UndoNewCourseStepTests`: 7 of the 8 new tests red,
  as meant (`AnExampleRunThatNamesNoCodeLeavesNothingAndNoStagedFolder`
  passes at the old head: the old run wrote nothing when no code came back);
  Win-6's 8 green.
- f07883007, my classes plus every source-scan class (one filter,
  `vm-tools/guest/899-wu4c-7b-classes.ps1 All`, the same list as Win-6's):
  1,652 of 1,652, `UndoWriterScanTests` and `UndoOpKindsContractTests` among
  them, the `installExampleCourse` fixture row and its six traces included.
- Self-check: in `InstallExampleCourse` and `InstallTheClaimedExample` the
  only paths under `courses/` are the claim, its staged folder, `Land`'s
  place and the refusal's existence check; nothing is written there before
  the landing.

## Must-fail rows

`vm-tools/guest/899-wu4c-7b-mustfail.json`, 4 rows, each `old` found once at
the fix head; not run by the writer.

## Parked

None.

## Set aside

- Setup killed mid-run (as the Mac's): the claim's lease makes the staged
  folder a leftover the existing sweep clears.
