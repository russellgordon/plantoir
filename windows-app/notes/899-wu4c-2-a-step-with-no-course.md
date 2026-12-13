# #899 W-U4c-2 (Win-4): a step with no course, on Windows

Windows copy of the mac's U4c-2 (`windows-app/notes/899-u4c-2-a-step-with-no-course.md`,
`mac-app/Tests/QuartzTeachersTests/UndoNoCourseStepTests.swift`). Base `origin/dev` 4772789b3.
Started 15:06 on 2026-12-13; hard stop 16:16.

## The one invariant

A change to a file of the working folder that belongs to no course is made through the door as
ONE step whose begin has no `course`, no `section` and no `holds` keys (absent, not empty),
recorded, read back, undone and redone like any other; when it cannot be recorded, its "undo
could not record a step" trail line starts at "the undo list could not record <action>", with no
course in front.

## What changed

- `UndoActionStep.WithNoCourse(maker, workingFolder, undo, door)`: the planner given the working
  folder itself (never a course folder's grandparent), with course, section and holds null.
  `holds` became `string?` on the constructor and its field; nothing else moved. The door already
  wrote `course`, `section` and `holds` only when not null (`UndoDoor.Header`), and
  `UndoTrail.ToTheActivityTrail` already writes a line with no course with nothing in front.
- A file planned outside the working folder: as a course's step, refused live, written plainly
  in shadow with one trail line, which here names no course.
- No caller on Windows: the mac's caller is the Reference Courses shelf's groups (U4c-3), which
  wait on #827. Switch off; nothing a teacher sees changes; no word changes.

## Tests

- New `UndoNoCourseStepTests` (four facts, the mac's four).
- `UndoStackContractTests` replays `changeTheShelfWithNoCourse` through the real planner and
  checks `theShelfAfterEachCall` and `theShelfStepCarries` (`stackCasesHow`, "U4c-2:"); the
  stackCases U4c-2 row left `NamedGapLedger`. The `UndoActionStepsOnWindows`, `UndoActionTraces`
  and `UndoListingCases` rows under `Reason899U4c` stay (group actions wait on #827).
- No `scripts/` change, so no `win-precheck.sh`.

## Must-fail rows

`vm-tools/guest/899-wu4c-2-mustfail.json`, three rows, each `old` found once at the head:
(1) the begin given `holds: "course"`; (2) the working folder worked out as the given folder's
grandparent; (3) the trail line given a placeholder course. Written, not run (the clerk runs them).

## Parked

None.

## Set aside

- A working folder whose `courses/.internal` cannot be written (as the mac's): a teacher reaches it
  only by changing the folder's permissions by hand; the shelf's change would refuse live or be
  written plainly in shadow, as any unwritable file is. Not built.
