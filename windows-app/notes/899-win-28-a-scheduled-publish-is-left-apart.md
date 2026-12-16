# #899 Win-28: a scheduled publish that cannot be set is left apart at Undo and Redo

Started 22:28 on 2026-12-15; hard stop 23:58. Base `origin/day15/integration-25` b2ba544a9 (as the prompt named). Ruling: `2026-12-12-RULINGS-pm.md` Round 16 ruling 2.

## What landed
- `UndoOp.StandsApart` (`UndoFormat.cs`): an `external` op of the `scheduledDeploy:` family (the mac's `UndoOp.standsApart` for external).
- `UndoCheck.Plan(..., leavesApart:)`: true only from the door's Undo and Redo (never making a step, never recovery, as the mac). A standing-apart op whose verdict is changed since, or whose wanted value's moment has gone by (`UndoScheduledDeployPlaces.MomentHasGoneBy`, now wired), goes to `PlanResult.Ready.LeftApart` by its place name (its target) and the rest goes ahead. Cannot tell stays cannot tell (the mac's order).
- `UndoSwap.Swap(..., leaveApart:)`: a `SetExternal` of that family refused at the swap (changed since at its last look, or `Write` false: Task Scheduler's refusal) is named through `leaveApart`, never set back by the reverse, and the swap goes on (the mac's swap, `leaveApart`, `leftApartAt`).
- `UndoOutcome.LeftApart`: the plan's places then the swap's, on `Undone` and `Redone` (the mac's `.undone(seq:leftApart:)`).
- No word a teacher sees: no mac view reads `leftApart` at `origin/dev`, and the mac writes no trail line for it; the result carries the target exactly as the mac's (`scheduledDeploy:<name>`). No `contracts/` change.

## Old path, kept or dropped
Undo or Redo of a step holding a `scheduledDeploy:` op, in order: (1) unreadable op: not available, kept; (2) plan checks every op in reverse (Undo) or forward (Redo), kept; the external op read now through Task Scheduler, kept; changed since: refused the whole step, DROPPED for this family only (left apart); cannot tell: refused cannot tell now, kept; (3) undoing/redoing line in the lock, kept; (4) swap, the external set after every file, re-read first, kept; re-read changed or `Write` false: put back and `Refused couldNotWrite`/`changedSince`, DROPPED for this family only (left apart, the rest goes on); a gone-by moment: `Write` false (DROPPED, now left apart at the plan); every other refusal (a page, a move, a tree, a preference) kept as today; (5) `undone`/`redone` line, tidy, kept copies, re-derive, kept; (6) the result, kept, now with `LeftApart`; (7) trail lines: unchanged; (8) recovery: unchanged, never leaves apart (settles the step whole by content, as today).

## Rows
- Released: none.
- Kept, narrowed: `UndoStackCases` "U3b: a deploy set for later that cannot be set again at Undo (launchd refuses it) is left as it is and named as left apart, as a record is; the rest is taken back and the Undo is never refused for it": its step is `rollOverTurningOffASchedule` (moveApart, W7c), so it moves to its own hold, `Reason899W28Rollover`, the rollover alone.
- Kept: the u7-9 step cases under `Reason899U7`; `undoScheduleStartsAtTheNextLogin` under `Reason899W7U3b`.
- Win-26 review LOW 1: at this base the `renameCourseWithASchedule` comment already names only the `{plist, script}` value; unchanged.

## Runs (VM B)
- Tests first 34d929a7e: `UndoLeftApartTests` 7 of 7 red. (Five of the seven were red for a reason at the base, not this piece's: see the next point; fixed by 7ef63a641.)
- Found at the base: `UndoRenameCourseStepTests` 4 of 7 failed at b2ba544a9's stack, since Win-25's fix round 2 makes a definition whose program is not there cannot tell, and the fake scheduler's bare `<Task/>` is such a one: no schedule was ever removed. Test-only fix, 226d20fa3: each test's task carries a definition naming a program that is there.
- Head 01a0c056a, every class of the brief plus all 90 source-scan classes: 2223 of 2236; besides the above, `CourseSettingsHeldFileTests.EveryReaderOfTheSettingsGoesThroughTheOneReader` (a product file reads course_config.json directly; this piece adds no file read) and `LauncherRulesContractTests` (this piece touches no launcher) failed, both outside this diff.

## Must-fail
`vm-tools/guest/899-win-28-mustfail.json`, 5 rows, each find once at the head (checked by script).

## Set aside
- A task edited by hand AND its moment gone by: left apart once, named once (the plan's first test wins). Not built further.
- Two schedules in one step, one left apart: each judged on its own, as the mac.
- A job file that cannot be written at the swap (disk full, permissions) counts as a refusal of the place and is left apart too, as the mac's any-`notWritten`; a teacher reaches it only with a full disk during an Undo.

## Parked
None.
