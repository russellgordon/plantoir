# #899 u7-3: Remove Course and Remove Section are one step each (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-3-remove-course-and-section-as-steps.md`. Base: `origin/dev` 4772789b3 (holds u7-2). Started 13:50, hard stop 15:50. Second fix (Round 14, review MEDIUM 2): started 15:06, hard stop 16:36.

## For PROGRESS

Mac: Remove Course… and Remove Section each make their archive first, as before, then ONE step: the folder taken out as a `removeTree` held by that archive (`heldBy`), each deploy set for later the removal turns off as an `external` op, the reference shelf's placement (course) or the settings' section list (section) in the same step, all or none. Undo brings the folder back from the archive, exactly as it was, what the archive leaves out included (Round 14), and sets the deploys again while their moment is ahead; Redo removes it again; the archive stays in Archived. Switch off; nothing a teacher sees changes.

## For documentation 12

What Windows must do (the Windows copy of u7-3):

- Remove Course and Remove Section: zip first (unchanged), then one step, action keys `removeCourse` and `removeSection` (already in `undoJournal.stepKeys`), `madeBy: menu`, `holds: course`, section set for Remove Section. Ops: `removeTree` at `courses/<CODE>` (or `courses/<CODE>/section<N>`) with `heldBy {zip: courses/_backups/<CODE>/<archive>.zip, identity: {size, fileNumber, modified}, inZip: <folder name>}` and the listing as its only blob; for a course, the shelf file `courses/.internal/reference-shelf.json` as `editJSON` (`placements/<folder>` removed, planned inside the shelf's lock, held until the step is made); for a section, `course_config.json`'s `section_numbers` and `num_sections` as `editJSON`; one `external` op per deploy set for later, to nothing (Windows: its Task Scheduler task's own value).
- Order: read each deploy's value BEFORE the zip; one that cannot be read refuses with `couldNotTurnItOffOneSection`/`SeveralSections` and nothing is zipped. A deploy the scheduler will not let go at the step refuses the whole step with the same sentence; nothing removed, the archive stays.
- Changed behaviour: the deploys are no longer turned off before the zip, so a removal that fails no longer leaves them off; `removalFailedAfterTurningItOff*` is not reached on the Mac any more. Windows cancels on Remove Section today (`ScheduledDeployRemoval.cs`); its copy should move the cancel into the step the same way. The contract now says this (fix of review MEDIUM 1): `shared-rules.json` -> `scheduledDeployCancellation.order` gives the Mac's order (read before the zip, archive, one step all or none, a failed cancel refuses the step, the archive stays) and Windows' cancel-first order until its copy; `wording.rule` says the two `removalFailedAfterTurningItOff*` sentences are reached on Windows only until its copy, which then removes them from the contract; `referenceCourses.frozen` -> `removing.aWholeCourse`, `removing.theOnlySection` and `referenceCourses.interface.whatIsOffered`'s `Remove` line say the door takes a locked course out whole on the Mac and Windows unlocks after the cancel until its copy. Every teacher-visible sentence is unchanged letter for letter. No Windows test reads `order`, `aWholeCourse`, `theOnlySection`, `whatIsOffered` or `wording.rule`, and the two sentences stay, so no Windows test turns red and no ledger row is needed (a `Reason899U5` row needs a test that consults it; none does for prose).
- What the archive leaves out comes back on Undo (Russell, Round 14 of `2026-12-12-RULINGS-pm.md`, "Back exactly"; contract: `file-formats.json` -> `undoJournal.opKinds.removeTree`, heldBy's `leftOut` and `addOns`). The archive is unchanged. Before the step, read what the archive's rules leave out inside the folder, past what the listing leaves out anyway (`.DS_Store`; a course's built site at its top). Plantoir's figure add-ons (folders under `.obsidian/plugins` with Plantoir's marker) found byte for byte as the app's carried copy makes them (Windows: `ObsidianFigureAddOns`' carried folder, the files and the marker, nothing else) go in `heldBy.addOns` by id and are never held. Every other left-out item (`excludedFromArchives`: `.git`, `node_modules`, `build`, `out`, `dist`, `.cache`, `.quartz-cache`, `__pycache__`, deeper `.merged_output`; and any add-on folder of Plantoir's not exactly as carried) is zipped into a new zip in the held place `courses/_backups/.plantoir-undo-held/`, laid out as the archive is (the folder's own name at the top), and named in `heldBy.leftOut {zip, identity}`. The step's listing is the whole folder's. Undo: unzip the archive beside the place, unzip the held zip over it, make each add-on from the carried copy, then check the listing, then the one rename. Redo takes the folder out again; the held zip stays while the step is on the list and the list's prune deletes it once the step leaves (as any zip in the held place). A step refused or not recorded deletes its held zip at once; one stopped part way keeps it for recovery. The held zip is checked by identity as the main zip is (gone or replaced: greyed). Nothing new is said to the teacher.
- Tests to copy for that: `UndoRemoveCourseStepTests` 9 to 12 (add-ons and `.git` back byte for byte, Undo offered; the same for a section; killed mid-step all or none; the held zip pruned when the step leaves the list).
- A reference course is no longer unlocked between the zip and the delete; the door's take-out lifts the locks once the folder is out of its place (U4c-4's rule).
- Tests to copy: `mac-app/Tests/QuartzTeachersTests/UndoRemoveCourseStepTests.swift` (12).

## Runs

- Tests first, e03cc5f9f: `UndoRemoveCourseStepTests` 7 of 8 RED (test 6 is a guard), `UndoWriterScanTests` RED:
  - `UndoRemoveCourseStepTests.swift:215: testRemoveCourseIsOneStepHeldByItsArchive : XCTAssertEqual failed: ("0") is not equal to ("1") - one step for the whole removal`
  - `:250: testUndoBringsTheCourseBackAndTheDeploy : XCTAssertEqual failed: ("nothingToUndo") is not equal to ("undone(seq: 1, ...)")`
  - `:263: testRedoRemovesTheCourseAgain : ... ("nothingToUndo") ...`
  - `:286: testRemoveSectionIsOneStepAndUndoesAndRedoes : ("0") is not equal to ("1")`
  - `:318: testADeployWhoseMomentPassedIsLeftApart : ("nothingToUndo") is not equal to ("undone(seq: 1, leftApart: [...])")`
  - `:352: testKilledMidStepRecoveryIsAllOrNone : XCTAssertFalse failed` (the removal went ahead past the kill point)
  - `:375: testUndoIsGreyedWhileTheArchiveIsInTheTrash : ("nothingToUndo") is not equal to ("notAvailable")`
  - `UndoWriterScanTests.swift:255: ... Models/CourseArchiver.swift has 6 writing calls; the list allows 3`
  - `testStoppedAfterTheZipRemovesNothing` green at that commit: a guard, broken by must-fail row 3.
- After the tests-first commit the test file changed twice, assertions only: the removal op is found by kind (files' `editJSON` ops come before tree ops in a mixed step), the snapshot reads paths inside the course whichever spelling of the temporary folder the walk gives, and the section's settings are compared by value (an `editJSON` Undo puts members back, not the teacher's spacing inside an array).
- `ScheduledDeployCleanupTests.testARemovalThatFailsAfterTheCancelSaysTheDeployStaysOff` encoded the old order; replaced by `testARemovalThatFailsLeavesTheDeploySet` (all or none).
- Head 751a5e44e (merge of `origin/dev`: already up to date at 4772789b3, no merge commit): `UndoRemoveCourseStepTests`, `UndoWriterScanTests`, `ScheduledDeployCleanupTests`, `CourseArchiverTests`, `CourseRestorerTests`, `ReferenceShelfTests`, `ReferenceLockTests`, `WhileACopyIsSavedTests`, `DoorCourseHoldTests`, `AssistBackupOffTheMainActorTests`, `BackUpNowCouldNotBeSavedTests`, `UndoHeldByZipTests`, `UndoTakeInTreeTests`, `UndoLockedTreeTests`, `UndoRenameCourseStepTests`: 196 of 196 passed, once.

- Second fix (Round 14), tests first e9fb9d82c, seen RED: `testUndoBringsBackTheAddOnsAndWhatArchivesLeaveOut` (`:502: ("notAvailable") is not equal to ("undone(seq: 1, ...)") - Undo is offered, not greyed`), `testUndoRemoveSectionBringsBackWhatArchivesLeaveOut` (`:526`, the same), `testKilledMidStepWithWhatArchivesLeaveOutIsAllOrNone` (`:559: ("anotherChangeIsUnderWay")`), `testWhatIsHeldGoesWhenTheStepLeavesTheList` (`:571: ("0") is not equal to ("1") - the left-out items are held while the step is on the list`). After that commit the two kill tests (7 and 11) changed, harness only: recovery runs on a list whose maker is gone (`processIsAlive: { _ in false }`), as at the next launch, and asserts the step was settled; before, recovery ran in the same process, left the step in flight and test 7 passed whatever happened.
- Second fix head: `UndoRemoveCourseStepTests` (12), `UndoHeldByZipTests`, `UndoWriterScanTests` (counts: `CourseArchiver.swift` 8, `UndoHeldByZip.swift` 6, with reasons), `ScheduledDeployCleanupTests`, `CourseArchiverTests`, `CourseRestorerTests`, `ReferenceShelfTests`, `UndoTakeInTreeTests`, `UndoLockedTreeTests`, `UndoOpKindsTests`, `ObsidianFigureAddOnsTests`, `UndoDeleteBackupStepTests`, `UndoRenameCourseStepTests`, `WhileACopyIsSavedTests`, `DoorCourseHoldTests`, `FileFormatsContractTests`, `UndoJournalContractTests`: 17 of 17 classes passed.

## Must-fail lines

`windows-app/notes/899-u7-3-mustfail.json`, 12 rows (deploys not in the step; archive deleted after the removal; folder deleted before the zip; Remove Section made without a record; greyed after Delete Archive becomes offered; the shelf's record not in the step; `heldBy` dropped; Round 14: the held zip not unzipped on Undo; the add-ons not put back; the held zip never pruned; Remove Section holding nothing; the held zip deleted once the step is made). Rows 4 and 7 re-found after the second fix. Every `find` exactly once at the head (checked by script). Not run by the writer.

## Set aside

- A file saved in the course between the end of the zip and the listing the step reads (review LOW 1): the listing differs from the zip, so Undo Remove Course (Remove Section) is greyed for that removal. How reached: a save landing in the moment between the archive finishing and the folder being taken out; what goes wrong: that one removal cannot be undone, the archive still restores it. Reading the listing before the zip only moves the window (a save during the zip differs the other way), so nothing is built.
- A zip whose `zip -r` followed a symbolic link inside the course (it stores the target's content): the listing records a link, the zip a file, so Undo greys. How reached: a link inside a course folder made by hand; what goes wrong: Undo Remove Course greyed for that course. Links get no code (#1055).
- A deploy set for later with a pre-#237 label (no `labelPrefix`): `UndoScheduledDeploys.label(of:)` reads it as not this family's, so it is "cannot tell" and the removal refuses with "could not turn that off". How reached: a job set by a copy of Plantoir older than #237 and never re-set; what goes wrong: the teacher turns it off from the section's menu first (the sentence says so).

- A removal killed after its held zip is made and before the step is recorded: the zip stays in the hidden held place, named by no step, and nothing prunes it. How reached: Plantoir quit or crashed in that moment of a Remove Course of a course holding `.git` or the like; what goes wrong: a hidden zip the size of those folders is left behind (the course itself is untouched, no step was made).
- A path inside a course with a line break in a name that the archive leaves out (`.git` inside a folder whose name holds a newline): the held zip is fed its names one per line, so that item is not held and Undo is greyed for that removal. How reached: a folder named with a line break by hand; what goes wrong: that one removal cannot be undone, the archive still restores it.

## Parked

None. The question parked here (a course holding what every archive leaves out) was ruled by Russell in Round 14 ("Back exactly") and is built.

## For #1002

The "Remove Course…" confirmation, its question and its "…" are left as they are: whether it goes now that Undo brings the course back is #1002's.

## For U7

- Menu titles are u7-13's: the step's action keys are `removeCourse` and `removeSection` ("Undo Remove Course", "Undo Remove Section" by the standing rule).

## For the director

- `contracts/` NOT touched: `undo-action-steps.json` does not record `removeCourse`/`removeSection`. Two reasons: the archive's NAME and its zip bytes carry the moment it was made (`ArchiveStamp`, zip's own timestamps), so the recorded step would differ on every run, and `scripts/make_undo_traces.py` has no `heldBy` (a replay would need the zip in its fixture). Needs a fixed-clock seam for the archive and `heldBy` in the trace script. Named piece: u7-4 (`2026-12-13-u7-4-restore-from-archived-as-a-step.md`), whose brief already owes contract traces for a `createTree` held by an archive and so needs the same seam; it should add the `removeCourse` and `removeSection` traces with its own. If the director would rather not load u7-4, the seam is its own piece to cut before u7-21. `contracts/` IS touched by the review fix (`shared-rules.json`, prose only) and by the second fix (`file-formats.json`, heldBy's `leftOut` and `addOns`, Round 14): both gates. The `heldByCases` in `shared-rules.json` get no row for `leftOut`: the trace script has no `heldBy` (above); u7-4's seam should add one.
- `ReferenceShelfTests.testEveryArrivalDoorWritesItsPlacement` reads `CourseArchiver.swift` for `ReferenceShelfStore.forgetRemoved(`; the function keeps its name and now plans into the step.

## Self-check

1. One invariant; files changed: `CourseArchiver.swift`, `ScheduledDeployCleanup.swift`, `ReferenceShelfStore.swift` (`forgetRemoved` plans into a step), `JournaledStep.swift` (`takeOutTree`), the new test class, `ScheduledDeployCleanupTests` (one old-order test replaced), the scan entries, documentation 09, these notes, the must-fail JSON. Yes.
2. Tests-first commit e03cc5f9f compiles and was seen red (lines above). Yes.
3. Own classes and the readers of changed files only, through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. Seven must-fail rows, every `find` unique; none run. Yes.
5. House style grep empty for my lines; MARK sections present. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. Second fix: `file-formats.json` -> `undoJournal.opKinds.removeTree` gains heldBy's optional `leftOut` and `addOns` (a contract change: both gates); no teacher-visible sentence. Before it: no contract row new; prose of `order`, `aWholeCourse`, `theOnlySection`, `whatIsOffered` and `wording.rule` changed by the review fix, no sentence a teacher reads changed. Yes.
8. Set aside filled. Yes.
