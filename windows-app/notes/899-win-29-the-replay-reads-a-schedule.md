# Win-29 (#899): the replay of a renamed course with a schedule

Started 23:00, 2026-12-15; hard stop 00:29 (90 minutes). Base 55f549a99 (Win-28's head).

## Base faults first (branch `issue/899-win-26-base-faults`)

- 7b0158a15: `CourseRenamer.cs` read the settings with `File.ReadAllBytes`; now through
  `CourseConfiguration.ReadBytes`, a missing file still `FileNotFoundException`, a held one
  `HeldFiles.Refusal` (an `IOException`, so the same catch and sentence). The review's exact fix.
- 5f29a7ff6: `ScheduledDeployCancellationTests.RenamingACourseTurnsOffThisFoldersDeploysByTheirRealNames`
  was a stale test, not a product fault: the same cause as Win-28's 226d20fa3. `FakeScheduler.AddOld`
  sets no definition, so `/Query /XML` answers the bare `<Task/>`; since Win-25's fix round 2
  `TaskScheduling.DefinitionCanBeTrusted` needs a `<Command>` whose program is there, so the rename
  read the old task as cannot tell and left it standing. The test now gives the old task a
  definition naming its wrapper (which `AddOld` lays down). The fake's default is left alone: other
  classes may rely on the bare definition being cannot tell.

## The choice: (b), skip by name

(a) cannot produce a stable value. Windows' `{xml, job}` carries the token `TaskScheduling.Schedule`
draws fresh for each setting (`Guid.NewGuid()`, in the job's `token` and in the definition's
`--token` argument), and the definition carries the machine's user. The mac's plist holds no token,
so no value rebuilt from it can equal Windows' byte for byte without a product hook, and the brief
expects no product change.

So `WindowsActionsOnTheMacFixture.MatchTheExternal` (one helper, used by the step replay and the
trace replay) does this for a recorded external whose before is exactly `{plist, script}` at
`scheduledDeploy:`:
- the Windows op's target must be `scheduledDeploy:` + `TaskScheduling.NameFor(course, section, working folder)`,
  course and section read from the plist's `--scheduled-section` arguments, compared byte for byte;
- its after is compared byte for byte (both absent: the task is removed);
- its before is skipped, by the recorded target, with `MacScheduleValueSkipped` as the reason; the
  step replay asserts the reason is returned for that op and for no other.
Every other external is compared whole: target, before and after, byte for byte (both sides spelled
by the same JSON serializer, never trimmed). A mismatch names the target, the side, the byte offset
and each side's byte there.

The schedule is laid by `LayTheSchedules`: the plist's course, section and `PLANTOIR_SCHEDULED_FOR`,
a task by the working folder's own name on the stand-in scheduler (`FakeScheduler.AddNew`, its job)
and a definition from Windows' own `TaskScheduling.TaskXml` whose program is there.

Both replay classes now sit in the `SharedActivityState` collection: `FakeScheduler` sets
process-wide statics on `TaskScheduling`.

## Old path, kept

`renameCourse` in the step replay: Lay (LayTheMovedCourse), Run (CourseRenamer.Rename to ICS4U), one
new step under the recorded key, madeBy, op kinds, file paths (externals now left out of the path
list), folder moves, file moves, recomputes, members, each file's after. All kept; the only change is
the external ops collected apart and matched by the helper. The trace replay: every call compared as
before; after the Windows action, each external op through the helper; `LastBeginsFilePaths` leaves
externals out.

## Traces action-277 to action-282

Each `action` call's ops are `move, editJSON, external`. The `external` is the one schedule turned off
by the action; Undo puts it back through `UndoScheduledDeployPlaces` on the stand-in (2099, so its
moment has not gone by) and Redo removes it again. No trace expects `leftApart`.

## Runs

- VM B, 6ff4b55ee: UndoActionStepsOnWindowsTests, UndoActionTraceContractTests, UndoRenameCourseStepTests,
  UndoLeftApartTests, UndoOpKindsContractTests, UndoWriterScanTests, CourseSettingsHeldFileTests,
  ScheduledDeployCancellationTests: 525 of 525 passed.
- VM B, tests first 9d911d567: the two replay classes 7 of 358 failed, exactly renameCourseWithASchedule
  and action-277 to action-282 (red as intended).
- `Reason899U4d` is now used by no row (these two were its only rows); the constant is kept.

## Parked

None.

## Set aside

None.
