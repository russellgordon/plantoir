# #949 S2 (Windows): Remove Course and Remove Section are one step each

Started 15:21; hard stop 17:41 (120 minutes, plus 20 for S1's review). Branch `issue/949-s2-remove-is-a-step` from S1 6cf24ff13.

## Done in this branch

- d84634d9f "#949 Round 37": number 5 (`otherClassesMoved` loses "“Undo that” will not take this back.", held in the ledger as said differently, `Reason949Round37`) and number 6 (`UndoObsidianAnswer`: go ahead, Cancel, another message open; the assistant's reply letter for letter). Tests: `DuplicateClassTests.AfterOtherClassesMoveTheReplyDoesNotSayUndoWillNotTakeItBack`, `AssistUndoIsEditUndoTests.AQuestionThatCouldNotBeShownSaysAnotherMessageIsOpen`. Edit > Undo itself stays silent when the question cannot be shown. VM A: 2065 of 2065.
- b21a80071 "#949 S1 review": M1 and L1 to L4 (see S1's notes). VM A: 267 passed, 1 skipped, 268.

## Not done

S2 itself: no tests, no code, no must-fail rows. The writer's token budget went on the two pieces above. Read for the next writer: Windows has no `TakeOutTree` on `UndoActionStep` (only `MakeTree`, `TakeInTree`, `MoveFolder`, `SetExternal`); `RecordableTrees` emits `createTree` only; Remove Section's settings edit (`SetSectionNumbers` then `Write`) must join the step as `EditJson`.

## Set aside (very unlikely; nothing built)

- The Obsidian question's window is closed or has no XamlRoot: answered as Cancel, so the assistant says "because you chose Cancel." Trail: none beyond the step's.

## Second writer (2026-12-17, started 15:31, hard stop 17:31)

Remove Course done; Remove Section not (the split the prompt names: Remove Course first).

- `UndoActionStep.TakeOutTree(full, heldBy)`: a `removeTree` whose only blob is its listing, `heldBy` written as given; a link or an unreadable folder refuses before anything is written.
- `CourseArchiver.ArchiveAndRemoveCourse(course, courses, undo)`: the contract's order. Each deploy read BEFORE the zip (one that cannot be read refuses with `couldNotTurnItOff…`, nothing zipped); archive and leftOut zip made under `CourseActivity.BeginCopy` (Quit waits for both), ended before the step; ONE step `removeCourse`, `menu`, `holds: course`: the take-out held by the archive, `leftOut` (`courses/_backups/.plantoir-undo-held/<archive>-left-out.zip`, the folder's name at the top) when anything is left out, one `external` op per deploy. A deploy the scheduler will not let go refuses the whole step with the same sentence; the archive stays, the held zip is deleted. Left part way or not finished: the held zip is kept for recovery and the prune. Reference locks: lifted by the door's take-out (UndoSwap), no longer unlocked before the zip. `RemovalFailedAfterTurningItOff` is no longer reached by Remove Course; Remove Section still calls it, so it stays.
- Not as the contract says: Plantoir's figure add-ons are held in the leftOut zip, not named in `heldBy.addOns` (the unpack's add-ons line from S1 is unchanged). Back exactly either way; the shape is owed with Remove Section.
- Not done: Remove Section as a step (its delete and `SetSectionNumbers`/`Write` as `EditJson`), `heldBy.addOns`, the killed-mid-step test, the VM look (remove, Edit > Undo, picture), the Mac's tests 13 (held zip that cannot be written gives the archive's sentence) and 15 (Quit waits) as tests.
- Tests: `UndoRemoveCourseStepTests` (8). `ScheduledDeployCancellationTests`: the course-removal tests give each deploy a definition that can be read (`Readable`); the old-order test `ARemovalThatFailsAfterTheCancelSaysTheDeployStaysOff` is Remove Section's and stays until it moves. Writer scan: `CourseArchiver.cs` 4 to 8, still W9 (Remove Section).
- Runs (VM A, be585c394): 18 classes, 366 passed, 1 skipped, 367. CourseArchiverTests, CourseRestorerTests, ScheduledDeployRemovalTests and UndoOpKindsTests do not exist. Tests-first 9464a2104 red by build.
- Must-fail: `949-s2-mustfail.json`, 12 rows, not run.

### Set aside (very unlikely; nothing built)

- A link inside the course: not followed into the leftOut zip, not in the archive; Undo comes back without it (#1055). Trail: none.
- Killed after the leftOut zip is made, before the step: a zip left in the held place until the next prune of a list that does not name it. Trail: none beyond the crash.
- A file inside `.git` held open by another program: the leftOut zip fails and the removal fails as the archive's own does, nothing removed. Trail: the removal's error line.
- A deploy set by a copy older than #237 whose definition cannot be read: the removal refuses with "could not turn that off". Trail: none beyond the alert.
