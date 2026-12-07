# 873-4e: a whole-course restore killed at any point loses nothing, and the next reading settles it (#873, the mac's #909), 2026-12-07

Branch `issue/873-4e-killed-restores`, stacked on `origin/issue/873-4d-written-into-the-backups-items` at 1a6b17c28. Tests first: 12567e3ff. Code: fca0b8353; notes after it (the head the clerk proves is this branch's last commit).

## For PROGRESS

- Built: the whole-course route of `Plantoir.RestoreHarness` (`[route] = course`): `CourseRestorer.RestoreWholeCourseFrom` with real moves, its own `RestoreSwap.Hooks`, stopping at `unpack:<n>`, `record:<phase>`, `move:<k>`, `keep`, `back:<j>`; `<stop at> = list` runs to the end and writes `PASSED <point>` for every point (the harness's own non-kill check). An unknown route now ends with `FAILED unknown route` (the tests-first commit). The section routes are unchanged.
- Two test seams on `RestoreSwap.Hooks`, null in the app: `UnpackedAnEntry` (passed to `UnpackBesideTheCourses`, which took `null` before) and `AfterDoneBeforeTheKeep` (in `FinishAfterTheCommit`, after `done` and before the old copy is kept; the mac's `keep the old copy` step). A new seam rather than a `Reached("keep")` there, because `RestoreRecordTests.ARestoreWritesEachRecordBeforeItsStep` asserts the exact `Reached` sequence of a finished restore.
- `Plantoir.Core` gives its internals to `Plantoir.RestoreHarness` (`RestoreWholeCourseFrom` is internal).
- `RestoreKillTests.AKilledWholeCourseRestoreLosesNothingAndTheNextReadingSettlesIt` (14 kill rows, PC only) and `TheWholeCourseRoutePassesEveryKillPointItsRowsStopAt` (no kill; VM).

## The kill points and why each

The course: `course_config.json`, `Notes`, `section1`, `section2`, backed up, then every top-level item changed (a page in each, a new page, the settings' bytes), so as it was and the backup's differ in every item. Moves: out 1 to 4 (settings first, then `Notes`, `section1`, `section2`), in 5 to 8 (`Notes`, `section1`, `section2`, settings last).

- `unpack:2`: part way through the unpack; nothing of the course moved; the settle removes an unpack (settleCases' only-an-unpack).
- `record:unpacking`, `record:swapping`: before each record is written (the mac's `hooks.step("record …")`); before swapping, nothing has moved and the record on disk is `unpacking`.
- `move:1`: the settings alone aside; the course reads as no course (must-fail 2's row).
- `move:2`, `move:4`: part way out, and every item out.
- `move:5`, `move:7`: part way in, the backup's items without its settings (must-fail 1's rows: settings first in makes these a course that is a mix).
- `move:8`: every move made, before `done` (settleCases 2: put back as it was).
- `record:done`: the same, at the record step.
- `keep`: after `done`, before the old copy is kept (settleCases 3's shape without an archive: finished, the course the backup's, the old copy kept under `_backups\ICS3U\`).
- `back:1` to `back:3`: the harness holds `section2\zz notes\n.md` open without delete sharing, so the fourth move out fails for real and the way back runs; killed after each move back (settleCases 1).

Each row checks, before any settle: every original in the course or in `.internal\restoring\<id>\as-it-was\` beside a record whose moves list its top-level item's move out; with `course_config.json` present, the course exactly as it was or exactly the backup's. Then `Workspace.Classify`, `RestoreSettle.Settle(Workspace.CoursesDirectory(…))`, `Workspace.DiscoverCourses`, in `Reload`'s order: the course exactly as it was (every point but `keep`) or the backup's (`keep`), every original in the course or a kept folder under `_backups`, `.internal\restoring` empty or gone, the zip untouched.

## Red lines (tests first)

12567e3ff, VM B: app built (0 errors), tests and harness built. `RestoreKillTests.TheWholeCourseRoutePassesEveryKillPointItsRowsStopAt` 1 of 1 failed (`FAILED unknown route: course`). No kill row run; the 14 whole-course kill rows fail there the same way (the harness's first line is not `REACHED`).

## Runs (VM B, once each)

At fca0b8353: app build x64 Build succeeded, 0 errors (the first try printed a Parallels `PrlJob_GetRetCode` line instead of its totals; run again); tests and harness built. `RestoreKillTests` filtered to `TheWholeCourseRoutePassesEveryKillPointItsRowsStopAt` only (no kill row) 1 of 1; `RestoreSettleTests` 25 of 25, `NamedGapLedgerTests` 8 of 8, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78. 117 of 117. The non-kill check proves every point the kill rows stop at is passed, that `move:8` is the last move, and that `section2` (move 4) is the move the held file refuses.

## Contract cases now run

`moveOrder.measured` (0 kill points a course that is a mix with its settings) and `settleCases` 1 to 3 end to end with a real kill, on the PC (the clerk's run).

## Must-fail lines

`vm-tools/guest/873-4e-mustfail.json`, three rows, each `old` ASCII and once at the head (checked by script). Not run by the writer. Each has `test` (the kill theory's filter, so `win-proof.ps1` runs it) and `harness` naming the kill rows it turns red.

1. Settings moved in first (`SettingsAtTheEdge(…payload…, first: true)`): rows `move:5`, `move:7` (a course with its settings and a mix, before the settle).
2. The swapping record written after the first move (two edits in `RestoreSwap.cs`): row `move:1` (the settings aside beside an `unpacking` record that lists no move; the settle then removes the staging and the settings with it).
3. The settle not called at the reading: no kill row can read through `Reload` (it is in the app, which the tests do not reference; 4b's source fact `TheSettleComesBeforeTheCoursesAreListed` holds the call's place), so the row breaks the settle's own entry point `RestoreSettle.Settle(string)`, the one `Reload` calls: every row (staging stays).

## For the clerk

The kill rows are xUnit rows of `RestoreKillTests`, run as a class; `--harness` drives `Plantoir.UndoHarness` only and is not used here. On the PC (after `pc-mute.sh` shows `muted=True`):

`win-proof.sh pc 873-4e <this branch's head> RestoreKillTests --red 12567e3ff --mustfail guest/873-4e-mustfail.json`

On red, the 14 whole-course rows and the non-kill check fail (`FAILED unknown route`); the 18 section rows pass on both.

## For documentation 12

A whole-course restore killed at any of its steps leaves every original in the course or in the staging folder beside a record of its move, never a mixed course with its settings, and the next reading puts it back as it was or finishes it (proved by kill on the PC).

## Parked questions

- A kill while the settle itself is moving things back (a second kill, during the next reading) is not a row here; is that 873-5's claim or a row still owed? A teacher reaches it only by losing power twice in a row during a restore and the reading after it.

## Self-check

1. One invariant; nothing out of scope touched (no claim, no settle change, no `contracts/` or Mac change).
2. One harness, the routes by one argument; each kill on the child's `REACHED` line, never a sleep.
3. I ran no kill row and never touched the PC.
4. The tests-first commit 12567e3ff compiled in VM B.
5. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
6. No run left going; only VM B's lock, mine, taken and released; VM B parked.
