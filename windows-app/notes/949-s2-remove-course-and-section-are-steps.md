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

- A link inside the course (#1055): the take-out cannot list it, so the whole removal is refused with the door's reason after the archive is made (one archive left in Archived per try); nothing removed, nothing held (test 18). The Mac goes ahead and greys Undo. Trail: the door's refusal line.
- Killed after the leftOut zip is made, before the step: a zip left in the held place until the next prune of a list that does not name it. Trail: none beyond the crash.
- A file inside `.git` held open by another program: the leftOut zip fails and the removal fails as the archive's own does, nothing removed. Trail: the removal's error line.
- A deploy set by a copy older than #237 whose definition cannot be read: the removal refuses with "could not turn that off". Trail: none beyond the alert.

## Third writer (2026-12-17, started 15:41, hard stop 17:56 with the review's 25 minutes)

- Remove Section is ONE step (`removeSection`, `menu`, holds course, section set): its deploy read before the zip, the section archived under `BeginCopy`, then the take-out held by its archive, the left-out zip, the settings' section list planned in the step (`PlanWrite`, as Add Section; two `editJSON` members), its deploy turned off inside it; a step not made puts this copy's settings back. The cancel-first order is gone. `RemovalFailedAfterTurningItOff` is reached by nothing now; kept, because `EverySentenceIsTheContractsOwn` checks the contract's wording (`contracts/` not touched). The old-order test `ARemovalThatFailsAfterTheCancelSaysTheDeployStaysOff` is removed; tests 11 and 12 replace it.
- `heldBy.addOns`: an add-on exactly as a pass makes it (`ObsidianFigureAddOns.IsExactlyAsCarried`) is named, never held; one changed is held in leftOut. Undo makes the named ones again from the carried copy (`PutBack`) before the listing check; S1's greying line is gone. Carried copy: beside the program (`CarriedPath`; tests name the Vendor copy).
- Review 949-s2a: M1 every folder's own entry in the archive (`AddFolder`, as `zip -r`); every reader already takes folder entries (RestoreSwap listing and unpack, OneSectionRestore, SharedMediaStore read-back); older archives without them restore as before; `CourseArchiverWalkTests` and `SharedMediaWalkTests` now count the folder entries. M2: tests 14 to 16 and 18. L1 above. L2 a top-level `.merged_output` is not held. L3 done. L4 comments. L5: zip and unzip drop read-only and hidden attributes, so `.git` comes back not hidden and its objects writable; the listing does not see attributes. L6 one trail line per section. Redo-with-Obsidian question: parked, unchanged.
- Row 7 stayed green on test 3: why a refusal at the make leaves no held zip without that catch was not traced (not proven redundant). The row now points at test 18 (refused before the step reaches the list), where the catch is the only thing that deletes the held zip.
- Quit on Windows: the window's quit question counts `SidebarPane._zipping`, and Remove runs on the UI thread, so Quit cannot be chosen mid-removal; test 16 proves the held zip is written under `BeginCopy` (Undo holds back).
- Tests: `UndoRemoveCourseStepTests` 19 (tests-first ceb023030, plus 4e5686647 for M1 and a3d4bd005 for 18). VM A at 662ae9b96: 23 classes, 626 passed, 1 skipped, 627 (census classes included); a3d4bd005: UndoRemoveCourseStepTests 19 of 19. `ScheduledDeployRemovalTests`, `CourseArchiverTests`, `CourseRestorerTests`, `UndoOpKindsTests` do not exist.
- Must-fail: rows 13 to 21 added; rows 2, 7, 8, 10 and 12 follow the renamed code; not run.
- Not done: the VM look (remove a course and a section, Edit > Undo, Redo, window pictures): token budget spent.

### Set aside (very unlikely; nothing built)

- A carried copy missing or not matching its pins at Undo time: Undo greyed for that removal; the archive still restores the course. Trail: "undo menu judged".
- A section's settings saved by another program between the plan and the make: the step is refused as changed since, the archive stays. Trail: the door's refusal line.
