# #899 U4c-6: setup builds a new course, or the example course, in a staged folder

Python only. Base `origin/dev` eb495c1ae. Branch `issue/899-u4c-6-setup-builds-a-course-in-a-staged-folder`.

## For PROGRESS

`scripts/setup_course.py --staging-folder NAME` builds a new live course entirely inside `courses/NAME` (a hidden `.plantoir-importing-…` folder the app made, holding the course's `course_config.json`), and `--install-example --staging-folder NAME` copies the example course into the empty `courses/NAME`. Nothing else under `courses/` is written, and a refused or failed run writes nothing outside NAME. Runs without the new flag are unchanged. Row 7 drives it from the Mac app.

## For documentation 12

- New contract block `contracts/course-management.json` → `courseCode.setupNewCourseIntoStaging` (10 cases, keys `mode` (`course`, `example`, `plainCourse`, `plainExample`), `folder`, `settings` (`live`, `reference`, `none`), `code`, `liveExample`, `expect` (`setUp`, `refused`, `exampleInstalled`, `unchanged`), `exampleCode` (`EXC2O` or `another`)). Its refusal sentence is `setupIntoStaging.said.refused`, the same constant (`REFERENCE_STAGING_REFUSED`); no new sentence.
- It is run only by the new `scripts/test_setup_course_staging.py`, which Windows' `PythonToolchainTests` discovers. It is plain Python with no platform code, so it should pass on Windows as it stands; no C# test reads the block, so no ledger row is needed and none was added.
- What Windows must do in its W row (when it moves New Course and Install Example Course onto Undo): claim a staging folder (`ReferenceStaging`'s prefix), write the course's `course_config.json` into it (WITHOUT `kept_for_reference`), run setup with `-- --staging-folder <NAME>` (or `--install-example --staging-folder <NAME>` with the folder left empty), read the code from the config or from `EXAMPLE_COURSE_CODE=<code>`, then take the folder in by one rename to `courses/<CODE>`. On exit 1 it removes the staging folder. Until then Windows keeps calling setup without the flag, which is byte for byte as before.
- The preview and deploy lines after "set up successfully" are printed in staging mode and name the course's CODE (unlike the reference door, which skips them).

## Runs

- Tests-first commit b53e7e419: `python3 scripts/test_setup_course_staging.py` → `FAILED (errors=10)`, every staging case `TypeError: setup_course() got an unexpected keyword argument 'staging_folder'` / `install_example_course_noninteractive() got an unexpected keyword argument 'staging_folder'`, and `test_the_flag_is_read_from_the_command_line` (no `staging_folder` attribute). The two `unchanged` cases (no new flag) passed on the base, as self-check 9 asks.
- At head: `scripts/test_setup_course_staging.py` OK (5 tests, 10 subtests), `scripts/test_setup_course_reference_staging.py` OK (unchanged file), `scripts/test_setup_course_deploy_target.py` OK. Also OK: `test_contracts`, `test_course_code_rule`, `test_graded_folders_rerun`, `test_setup_curriculum_folders`, `test_setup_school_terms`, `test_starting_content_prompts`, `test_club_start`, `test_backup_leaves_plantoir_addons`; `test_graded_folders_new_course` skips one case as on the base.
- pytest is not installed on this Mac (`No module named pytest`); every file was run as `python3 <file>`. The clerk should do the same.

## Must-fail lines

`windows-app/notes/899-u4c-6-mustfail.json`, three rows, every `find` occurring exactly once at head (checked by script). `classes` names the test file; run it with `python3`, and `mustFail` names the test and the subtest that must go red. Not run by the writer.

## Set aside

- A command-line teacher passing `--staging-folder` by hand: refused unless the folder has the shape the app makes; harmless.
- Two Plantoir windows making the same new code at once: the app's claim (`ReferenceStaging.claim`) refuses the second before setup runs (row 7); the script does not check leases.
- Both `--reference-staging-folder` and `--staging-folder` given at once: the reference door wins and the other is ignored; only reachable by hand at the command line; nothing worse than a reference-door run.
- A staged code whose folder is created in `courses/` between this check and the app's take-in: the take-in's rename never replaces anything (row 1), so it is refused there; reachable only by a second process making that exact course in that instant.

## Parked

None.

## For the director

- COMMON asks for a documentation 09 paragraph; the brief's self-check 10 limits the diff to the script, the test, the contract and these notes, so none was written. Row 7 (which drives the flag from the app) is the natural place for the 09 paragraph, and documentation 04 (course setup) could name the flag beside `--reference-staging-folder` then.
- No `UndoWriterScanTests` entries flipped: this piece puts no Swift function through the door.

## Self-check

1. One invariant; diff is the script, the new test, the contract block and these notes (plus the must-fail JSON). Yes.
2. Tests-first commit b53e7e419 compiles (imports) and was seen red (lines above). Yes.
3. Own test files only, once green; no gate, no whole suite, no UI class, no xcodebuild. Yes.
4. Must-fail rows in the JSON, every `find` unique; none run by me. Yes.
5. House style: Python; no comprehensions with `map`/`filter`/`reduce`; explicit loops. Yes.
6. No switch, nothing offered, no interim state, no link code (the reference door's existing "not a link" refusal is reused unchanged, no new link code), no teacher-visible change. Yes.
7. The new contract block is run on the Mac by the Python file and on Windows by the same file through `PythonToolchainTests`; no C# reader, so nothing to hold. Yes.
8. "Set aside" filled. Yes.
9. A run without the new flag is unchanged: both `unchanged` cases pass at b53e7e419 (the base code). Yes.
10. `git diff origin/dev --stat`: see the hand-back. Yes.
