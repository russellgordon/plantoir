# #899 u7-7b: Replace Reference Course is one step (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-7b-replace-reference-course-is-one-step.md`, run brief `2026-12-15-RUN.md`. Started 00:33 on 2026-12-16 (after the u7-7a LOWs); hard stop 02:35 for both. Base: u7-7a's fixed head 00a23c87a. Branch `issue/899-u7-7b-replace-reference-course-is-one-step` (the prompt's name; the brief said `-replace-as-a-step`), worktree `wt-899-u7-7b`. No `origin/dev` merge: a stack on `day15/mac-stack`.

## Premise check (00:33 to 00:50, at 00a23c87a)

- Holds: `ReferenceReplacer.replace` (now 448) stages under `.plantoir-importing-<OLD>`, backs up, checks, then renames aside (5), renames in (6), removes the aside (7); `sweepLeftovers` settles `.plantoir-replacing-<OLD>`. The three doors (`ReferenceCreation` wizard, `ReferenceCopier`, `ReferenceImporter.land`) call `ReferenceReplacer.replace` directly and never `landAsOneStep` on that path, so Replace's step is the only one there once made. Scan entries as the brief says.
- Changed: no shelf record exists on this path. Replace never wrote the shelf (the new course keeps the old one's folder name and group), so the step holds the pair alone; no shelf op was added (that would be new behaviour).
- Changed: the Mac-only contract `referenceCourses.replacing.sequence` described steps 5 to 7 by their renames (`asideOld`, `renameNew`, `putAsideBack`, `removeAside`) and `ReferenceReplacer.World.move` was their seam. Both re-cut (below). Windows reads none of it (it replaces no reference course until #826; `git grep asideOld -- windows-app` empty).
- New (from u7-7a's writer): Undo makes the old course again from its backup unlocked, and Redo the new one from the list, unlocked; the list keeps no lock. No Undo door exists yet (u7-14). A `recompute` maintainer cannot do it: it would name the pair's path, which `wholeOps` forbids. So the door locks: `ReferenceCourseUpkeep.lockAfterAnUndoOrRedo(of:inWorkingFolder:)`, called from `WorkspaceModel.afterUndoMove`, the one call point u7-14 makes after every move.
- Sweep vs recovery: no conflict. The swap's staged names are `.<OLD>.plantoir-undo-<seq>-...`, never `.plantoir-replacing-<OLD>`, so the sweep never acts on a place the list names.
- Words: no ruled sentence for "Replace refused because another change is being made" (`undo.wording.refusedForAnotherChange` has none). Parked; meanwhile the replace's existing `couldNotReplace` sentence, and the trail detail "the Undo list was held", which names no other change.

## The invariant (as built)

`ReferenceReplacer.replace` steps 5 to 7 are one step, `replaceReferenceCourse`, `madeBy` `wizard` (wizard) or `sheet` (Keep a Copy, import), `holds: course`: `JournaledStep.replaceTree(at:heldBy:inZip:leftOut:addOns:withStagedAt:)` plans a `removeTree` of the old course held by the backup just checked (`inZip` the backup's top folder; `leftOut` and `addOns` from `CourseArchiver.leftOutOfTheArchive`/`holdLeftOut`, as Remove Course), then the staged course's `createTree` with its files as blob files, adjacent (u7-7a's pair). Shadow mode: `.takeTree` then `.takeInTree` targets, same order. The swap is made through `World.swap` (default `step.make()`). A refusal: `couldNotReplace`, staged course removed, old in place; left part way: `couldNotPutBackYet`. The built site is discarded after, as before. Undo and Redo then lock the course at the place again.

## For PROGRESS

u7-7b: Replace Reference Course is one Undo step, a replacement pair held by its backup; Undo puts the old course back, Redo replaces again, the door locks the course again after each; the backup stays.

## For documentation 12 (what Windows must do, when #826 brings Replace)

- Replace's steps 5 to 7 are one step: action `replaceReferenceCourse`, ops `[removeTree courses/<OLD> heldBy {zip: the backup, identity, inZip: its top folder, leftOut?, addOns?}, createTree courses/<OLD>]`, the createTree's files read from the staged folder. No shelf op.
- The swap (u7-7a's pair rules) does the renames; never a separate aside folder. A take-in refused puts the old course back.
- After an Undo or a Redo, lock the course at the step's place again when it is kept for reference.
- Contract changed: `shared-rules.json` -> `referenceCourses.replacing.sequence` (rule text; steps now `backUp, checkTheBackUp, replaceAsOneStep, removeStaged`; rows "the step is refused before anything moved" and "the new course cannot be taken in, and the old one goes back" replace the three rename rows; the two rows for an aside that could not be put back or removed went). Mac only: no Windows test reads it, no ledger row needed.

## Runs

- Tests first 14d762de8 (the class and an empty `lockAfterAnUndoOrRedo`). Red in a real build, 00:39: `testReplaceIsOneStepHoldingTheReplacementPair` ("XCTAssertEqual failed: ("0") is not equal to ("1") - one step, no second landing step"), `testUndoPutsTheOldCourseBackLockedAndKeepsTheBackup` ("XCTAssertTrue failed - the Undo went ahead"), `testRedoReplacesAgainLockedAndKeepsTheBackup`, `testAStopAtEachMoveThenRecoveryLeavesOneWholeCourse` ("before the take-out: Replace went ahead past the stop", and each point). `testANewCourseChangedSinceIsNotUndone` was green at red (no step to undo); it turns meaningful once the step exists and must-fail row 4 aims at it.
- Green at the head: 20 of 20 classes (UndoReplaceReferenceStepTests 5, ReferenceReplacerTests 22, UndoReplacementPairTests, UndoWriterScanTests, UndoReferenceLandingTests, UndoReferenceImportStepTests, ReferenceCopierTests, ReferenceCreationTests, ReferenceImportTests, ReferenceShelfTests, ReferenceLockTests, BackupTests, NoBackupShowsASizeTests, SharedRulesContractTests, ContractTextShapeTests, FileFormatsContractTests, UndoHeldByZipTests, UndoActionStepsTests, UndoRemoveCourseStepTests, UndoMadeFolderCheckTests), 325 tests, 0 failures. `test_make_undo_traces.py` OK.

## Must-fail lines

`windows-app/notes/899-u7-7b-mustfail.json`, 6 rows, every `find` once at the head (checked by script), ASCII. Not run by the writer.

## Set aside

- The backup deleted or replaced by hand in Backups after Replace: Undo greys (the zip's identity), as for every held step. A teacher reaches it by deleting the backup in Finder; Undo is then unavailable, nothing is lost.
- A small backup whose pictures the shared store no longer holds: Undo greys (u7-5c's put-back fails). Reached only if the store is damaged by hand.

## Parked (for Russell)

1. When Replace Reference Course is refused because another change is still being made, what should the teacher read? Recommendation, in the u7-22 pattern: "ICS3U-2025 could not be replaced because another change to ICS3U-2025 is still being made." then "Wait a moment for it to finish, then try again." (and "because another change is still being made." when the list is busy). Until ruled, the replace's own "could not be replaced" sentence is shown.

## For the director

- Contract touched (`shared-rules.json`): both gates. Traces owed (Replace's backup name and bytes carry its moment; `make_undo_traces.py` not edited).
- u7-14: `afterUndoMove` now locks a reference course at the step's place first; keep it the one call after every move.

## Self-check

1. One invariant; outside the brief's files: notes, documentation 09, the scan entries, `ReferenceCourseUpkeep` and `afterUndoMove` (the lock the prompt asked for), the Mac-only sequence contract and its test harness. Yes.
2. Tests-first commit compiles, seen red (lines above). Yes.
3. Own classes and source readers only, through xlock; no gate, no suite, no UI class. Yes.
4. Must-fail rows written, finds unique; none run by me. Yes.
5. House style: no map/filter/reduce/$0/GCD in my lines; MARK sections present. Yes.
6. Switch off, nothing offered; no interim state; no link code; no new teacher-visible sentence. Yes.
7. Changed contract rows replayed by the Mac (`testEverySequenceCase`); Windows reads none. Yes.
8. Set aside filled. Yes.
