# #899 U4c-2: a step with no course (Mac)

Branch `issue/899-u4c-2-a-step-with-no-course`, from `origin/dev` 6b50bb2fd. Tests-first commit aa4adc6b9.

## For PROGRESS

A change to a file of the working folder that belongs to no course (today `courses/.internal/reference-shelf.json`) can now be made through the door as ONE step whose begin has no `course`, no `section` and no `holds`, recorded, read back, undone and redone like any other. Nothing in the app makes one yet: the shelf's own changes are U4c-3, which uses this planner. The switch stays off; nothing a teacher sees changes.

## For documentation 12

What Windows must do (the Windows copy of U4c):

- A planner for a working-folder step, given the working folder itself (never worked out from a course's folder) and the maker, with no course, no section and no holds. Every file it plans (editJSON, write, setAside, remove) is named relative to that folder. It is always made as ops (the ops draft takes no course); a file outside the working folder refuses live and is written plainly in shadow with one trail line, as for a course's step.
- The begin of such a step carries no `course`, no `section` and no `holds` keys at all (absent, not empty).
- When such a step cannot be recorded (shadow, list not writable), the "undo could not record a step" trail line has no course prefix: it starts at "the undo list could not record <action>".
- Teach the stackCases replay the call `changeTheShelfWithNoCourse` and the keys `theShelfAfterEachCall` and `theShelfStepCarries` (`undo.stackCasesHow`, end of the text, "U4c-2:").

Contract keys added or changed (every one in `contracts/`):

- `file-formats.json` → `undoJournal.stepKeys.holds`: one clause added: absent is also what a step with no course carries, and it takes no course's or section's lease.
- `shared-rules.json` → `undo.stackCases`: one new row, "U4c-2: a step with no course over the Reference Courses shelf's file: no course, no section, no holds, undone and redone like any other" (calls `changeTheShelfWithNoCourse`, `undo`, `redo`; keys `theShelfAfterEachCall`, `theShelfStepCarries`).
- `shared-rules.json` → `undo.stackCasesHow`: one passage at its end describing that call and the two keys.
- `shared-rules.json` → `activityTrail.mustRecord` "undo could not record a step" → `carries`: says neither course nor section is carried for a step with no course, and the line then starts at "the undo list" (rule 5; the Mac line already left the prefix out for an empty course, so no Swift line changed).

Held on Windows: the new stackCases row, by exact name, under `Reason899U4c` (new) in `windows-app/Plantoir.Tests/NamedGapLedger.cs`, checked by script byte for byte. Turns red on Windows when the ledger row is removed before the replay knows the call. The shared Python model (`scripts/test_make_undo_traces.py`) runs the row already (it now knows the call and `theShelfAfterEachCall`; `theShelfStepCarries` is a Swift-replay-only key, as `keptWhatItReplacedSays` is), so `PythonToolchainTests` on Windows runs it too.

## Runs

- Tests first (aa4adc6b9, with an init shim that built the old course-step shape), `UndoNoCourseStepTests` + `UndoJournalContractTests`: 23 run, 3 failures (red as wanted):
  - `UndoNoCourseStepTests.swift:145: testAShelfChangeIsOneStepWithNoCourseNoSectionAndNoHolds : XCTAssertNil failed: "" - a step with no course carries no course`
  - `UndoNoCourseStepTests.swift:147: ... XCTAssertNil failed: "section" - a step with no course takes no course's or section's lease`
  - `UndoJournalContractTests.swift:118: testStackCases : ... 'U4c-2: a step with no course over the Reference Courses shelf's file: ...': the shelf's step carries course , holds section, not noCourseNoSectionNoHolds`
  - (Tests 2 to 4 passed at the shim: the shim's empty course already left the trail prefix out, and its working folder was the right one. Their must-fail rows 2 and 3 below are what prove them.)
- Head (1373bd833; `origin/dev` was still 6b50bb2fd at hand-back, so no merge commit was needed): `UndoNoCourseStepTests`, `UndoJournalContractTests`, `UndoFilesContractTests`, `UndoWriterScanTests`, `UndoOpKindsTests`: 71 of 71 passed, 5 classes.
- `python3 scripts/test_make_undo_traces.py`: 38 tests OK; `make_undo_traces.py` not needed (no trace changed).
- `UndoOpKindsContractTests` (named by the director) does not exist; `UndoOpKindsTests` was run in its place.

## Must-fail lines

`windows-app/notes/899-u4c-2-mustfail.json`, 3 rows, every `find` checked by script to occur exactly once at the head. Not run by the writer.

1. The begin written with `holds: "course"` for a step with no course → `testAShelfChangeIsOneStepWithNoCourseNoSectionAndNoHolds`.
2. The working folder found as the given folder's grandparent → `testAShelfChangeIsOneStepWithNoCourseNoSectionAndNoHolds` (and test 4).
3. The trail line given a placeholder course → `testInShadowAListThatCannotBeWrittenStillMakesTheChangeAndTheLineNamesNoCourse`.

## Set aside

- A working folder whose `courses/.internal` cannot be written (read-only disk): the step refuses as any write does; no new handling. A teacher reaches it with a working folder on a locked or read-only volume; never handled, the shelf change fails with the ordinary could-not-save sentence.

## Parked

None.

## For U7

None.

## For the director

- Choice: a step with no course is always made as ops (`makeAsOps`), and `UndoStepDraft.course` stays required. Why: the ops draft already takes `course: nil` and `holds: nil`, so no draft type changes; one path; the files path's shadow ticket and trail (`UndoTrailHook.couldNotRecord(draft:)`) keep their non-optional course.
- `JournaledStep.courseCode`, `courseDirectory` and `holds` are now optional (nil only for the new init). No other file read them; the build proved it.
- The `holds` clause's "takes no course's or section's lease" is the brief's wording; which lease an Undo of it takes when live stays U7h's (`holdCases`).
- Row 1 may also add `Reason899U4c` to the ledger: on merge keep one constant and both rows.

## Self-check

1. One invariant; files changed: `JournaledStep.swift`, the two contract files, the two replay test files plus the new test class, `scripts/test_make_undo_traces.py` (the shared Python replay of stackCases, which refused the new keys), documentation 09, the ledger, notes. `UndoAppSeams.swift` needed no change (its line already omits an empty course). No scan entry flipped: this piece puts no app writer through the door.
2. Tests-first commit compiles and was seen red (lines above).
3. Own classes only, once green; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run.
5. House style: no `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0` in my lines; MARK sections present in the new class and its nested type.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change.
7. The new row is in the Mac's replay (`UndoJournalContractTests.testStackCases`) and held on Windows by exact name under `Reason899U4c` (checked byte for byte).
8. "Set aside" filled.
9. Every existing course step's begin unchanged: `git diff origin/dev -- contracts/undo-action-steps.json` empty; `UndoActionStepsTests` not regenerated.
10. The new row held on Windows by exact name, checked by script.
