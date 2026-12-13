# #899 U4d-11 (late-1): no writer still says `waitsFor: U4`

Brief: `vm-tools/briefs/2026-12-12-late-1-no-waits-for-u4-left.md` with its rider `2026-12-12-night2-5-late-1-rider.md`. Base `origin/dev` 731944ff4. Branch `issue/899-late-1-no-waits-for-u4`.

## For PROGRESS

Every `UndoWriterScanTests.allowed` entry on the Mac now says what is true; none says `waitsFor: U4`. Test file and documentation 09 only; no product code.

| Entry (count unchanged) | Was | Now | Why (read at 731944ff4) |
|---|---|---|---|
| `AgentGuidance.swift` (2) | `waitsFor: U4` | `notAStep` | Q-G (2026-12-12 morning): not an Undo step; written outside every course |
| `CourseConfiguration.swift` (2) | `waitsFor: U4c … U4d … U5` | `waitsFor: U5` | `write(to:)` callers: `CourseArchiver` 252 and `CourseRestorer` 1458 (U5); `ReferenceCopier` 434, `ReferenceCreation` 359, `ReferenceImporter` 741 write a staged folder; Add Section is a step (U4d-2); `recordOnDisk` has no caller |
| `DeployCommand.swift` (3) | `waitsFor: U4` | `notAStep` + "For #1071" | `releaseSite`'s only caller is `makeIntoAReferenceCourse` (ReferenceCopier 422), whose every caller passes a staging URL (ReferenceCopier 353, ReferenceCreation 408/473, ReferenceImporter 618/747); the third count is the name `deploy.sh` |
| `ReferenceLock.swift` (1) | `waitsFor: U4` | `notAStep` | the immutable flag only; set on a staged copy, cleared on staging folders and in the door, re-asserted on a kept reference course (upkeep); restore and remove unlocks are U5's files |
| `ReferenceReadingView.swift` (2) | `waitsFor: U4` | `notAStep` | only caller `makeIntoAReferenceCourse` (ReferenceCopier 469), a staged copy |
| `ReferenceTreeCopier.swift` (5) | `waitsFor: U4` | `notAStep` | callers `ReferenceCopier.copyContents` (into `stagingURL`, 325) and `ReferenceImporter` 590/683/799 (into `stagingURL`) |
| `WorkspaceModel.swift` (25) | `waitsFor: U4 and U5 (…)` | `waitsFor: U5` | writes: `deleteBackups` 3645 (U5b), `deleteArchive` 4075 (U5c); toolchain mirror and root launchers (outside every course); the rest are launcher names in quotes and `renameFromTheField`'s `rename(` call, counted by name. Add Section (U4d-2) and New Course (U4c-7) leave no write here |
| `MultiDestinationDeployRunner.swift` (1) | `waitsFor: U4` | `waitsFor: #1071` ("For #1071") | the deploy's build runs `preview.sh … --for-deploy` without `--report-preflight-changes`, so its preflight still writes `course_config.json` (documentation 09, U4d-5) |

## For documentation 12

No contract key changed. The Windows scan (`windows-app/Plantoir.Tests/UndoWriterScanTests.cs`) uses W-piece labels (`W7`, `W8`), not `waitsFor: U4`, so it does not lag in the same words; whether its W8 entries (the Windows copy of U4) can be relabelled the same way is the Windows line's own sweep once W8 is finished: reference copies written in a staging folder are `notAStep`, agent guidance is `notAStep` (Q-G), a deploy's build "For #1071".

## Runs

- Tests-first `bf034aa3c`, `UndoWriterScanTests` only: 7 tests, 1 failure, red as meant: `testNoWriterStillWaitsForU4` named `AgentGuidance.swift`, `CourseConfiguration.swift`, `DeployCommand.swift`, `ReferenceLock.swift`, `ReferenceReadingView.swift`, `ReferenceTreeCopier.swift`, `WorkspaceModel.swift`, `MultiDestinationDeployRunner.swift`.
- Head: `UndoWriterScanTests` 7 of 7 green.

## Must-fail lines

`windows-app/notes/899-late-1-mustfail.json`, 2 rows, each `find` once at head (checked by script): (1) AgentGuidance's reason back to `waitsFor: U4` (red: `testNoWriterStillWaitsForU4`); (2) WorkspaceModel's count 25 to 26 (red: `testEveryWriterIsTheDoorOrNamedWithAReason`). Not run by the writer.

## Set aside

none

## Parked

none

## For the director

- `MultiDestinationDeployRunner` is now `waitsFor: #1071`, so `testTheSwitchStaysOffWhileWritersWait` holds Undo off until #1071 relabels it. That is the ruling (a deploy is an Undo item, design first), but U7 should know.
- `ScriptRunner`'s and `ScheduledDeploy`'s `notAStep` entries still say "deploy.sh is not counted, rulings 17 and 18" / "the deploy when it runs is not (rulings 17 and 18)", which ruling 3 of 2026-12-11 replaced. They do not name U4, so they were left as they are (brief: only U4 entries); a later sweep can say "For #1071" there too.
- No writer was found that changes a course outside a step with no ruling covering it.

## Self-check

1. One invariant; only the scan test, documentation 09 and these notes changed.
2. Tests-first `bf034aa3c` compiles and was seen red (above).
3. `UndoWriterScanTests` only, once green; no gate, no suite, no UI class.
4. Must-fail JSON written, 2 rows, each `find` unique; none run.
5. House style: the new test uses a `for` loop, explicit types, no `$0`/`map`/`filter`; it sits in the existing class's MARK sections.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change (no HIG page applies).
7. No contract row changed.
8. Set aside: none.
