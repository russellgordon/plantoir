# #899 U4d-6: rename-course-is-one-step (Mac), 2026-12-12

Base `origin/issue/899-u4d-5bfix-the-review-s-two-mediums` (9177c35a3, which holds `origin/dev` 1a9a99139; no merge needed). Branch `issue/899-u4d-6-rename-course-is-one-step`.

**STOPPED on two of the brief's own stop conditions; see "For the director". The step is built and lands; its Undo is refused, and it freezes the window past the brief's limit.**

## For PROGRESS

Rename Course plans ONE step through the door (`CourseRenamer.rename`): the course folder's move, then `course_code` (`editJSON` at the new place, `planRecordOnDisk` from the bytes read), then each scheduled publish of the course to nil (standing apart). No `moveItem`, `write(to:` or `cancelScheduledDeploy` is left on the rename's path. Errors are today's `Problem` cases. Its Undo does not work yet (finding 1).

## For documentation 12

Not yet: the Windows copy waits until finding 1 is ruled on. No contract key was added or changed. The recording (`renameCourse` in `undo-action-steps.json`), the traces and the `Reason899U4d` ledger rows are NOT done (left for the next piece, below), so nothing on Windows changes colour.

## Runs

- Tests first, d26278e1d (`UndoRenameCourseStepTests`, red as wanted): 6 of 7 red, for example `testARenameIsOneStepOfTheMoveThenTheCode`: `XCTAssertEqual failed: ("0") is not equal to ("1")` (no step on the list); `testSomethingAtTheNewNameAfterThePlanRefusesTheWholeRename`: `XCTAssertThrowsError failed: did not throw an error`; `testUndoThenRedo…`: `("nothingToUndo") is not equal to ("undone(seq: 1, leftApart: [...section2...])")`. `testTheBuiltSiteMovesWhenTheStepLands` passes before and after (today's behaviour, kept).
- Head: `UndoRenameCourseStepTests` 6 of 7 green; `testUndoThenRedoPutsTheCourseAndItsSchedulesBackAndRedoesItByteForByte` RED by finding 1: `refused(changedSince(firstPath: "courses/ICS4U", others: 0), clearedTheList: true)`. With one line added to remove `.merged_output` before the Undo (a run, not committed) all 7 pass, which pins the cause. `CourseRenamerTests`, `CourseRenameInterfaceTests`, `UndoWriterScanTests`: no failures.
- Not run: `UndoActionStepsTests`, `test_make_undo_traces.py` (nothing recorded, so the contract is unchanged).

## Must-fail lines

`windows-app/notes/899-u4d-6-mustfail.json`, 4 rows, each `find` exactly once at the head (checked by script). Row 3 judges test 6, which is red at the head because of finding 1; the clerk can prove it only once finding 1 is settled.

## Set aside

- After Undo Rename Course the course's `.merged_output` link points at the new code's builds folder, which is not moved back: the next preview builds the site again from nothing (one long build; nothing lost). (Brief.)
- Obsidian's list of vaults is not changed by the step. (Brief.)
- A scheduled publish set between the plan and the step: not in the step, left addressed by the old code, as before. (Brief.)
- A course whose `course_config.json` cannot be read: refused as `settingsCouldNotBeWritten` before anything is planned (today the write would have made a new file); a course with no settings does not appear in the sidebar, so a teacher reaches it only by deleting the file while Plantoir is open.
- The rename no longer writes the copy's other unsaved Course Settings edits along with the code (today `write(to:)` wrote every unsaved value); they stay unsaved, as every other `planRecordOnDisk` writer leaves them. A teacher reaches it only by renaming with Course Settings open and unsaved.

## Parked

- Q (teacher terms): if renaming a course is stopped part way and Plantoir cannot put everything back, the course could be left under its new name while the message says "The course's folder could not be renamed". Should it say instead that the course was renamed only in part and not everything could be put back, as Rename folder does (`undo.wording.renameFolderStoppedPartWay`)? Recommended: yes, a sentence of its own. Today a `leftPartWay` refusal shows `folderCouldNotBeMoved` with the door's sentence (which names any kept file).

## For the director

1. **Undo Rename Course is always refused (the brief's premise does not hold).** The brief says the course-folder listing rule leaves `.merged_output` out. That rule (`UndoTreeListing.Rule.courseFolder`) is used for tree ops only; a folder MOVE is judged by `.everyItem` at any place (`UndoOpKinds.swift` about 1593, "A folder's move lists every item, at any place"; contract `opKinds.move`), which lists links. `BuildOutputLocation.moveBuild` re-points (or makes) `.merged_output` inside the moved folder after the step, so the listing at `courses/<NEW>` never matches and every Undo is `changedSince`, clearing the list. Options I see, not built: (a) a folder move whose place is `courses/<name>` reads by the course-folder rule (contract `opKinds.move` and `wholeOps`, the door, recovery, `make_undo_traces.py`, Windows); (b) re-point the link before the step so the step's listing holds it (would leave the link wrong if the step is refused, and needs putting back). (a) also keeps a later preview's link and links checklist from blocking the Undo.
2. **The window freezes about 1.3 s for a 1 GB course** (fixture of 64 files of random bytes, 1.0 GB, in the scratchpad; this Mac, one run, Debug test build): the plan's listing 0.50 s, the door's check and swap 0.82 s, all on the main actor (it must be, for launchd's runner). Over the brief's half-second limit, so parked: no split step or progress display was invented. A course of a few GB of pictures would freeze for several seconds.
3. Left for the next piece (stop figure passed): the recording `UndoActionStepsRenameCourse.swift` with `renameCourse` in `undo-action-steps.json` (written and reverted, since the contract was not regenerated), traces, the ledger's `UndoActionStepsOnWindows` and `UndoActionTraces` rows and `Reason899U4d` clause. The recording "with a schedule" cannot be written in today's format: `undo-action-steps.json` carries no `external` ops (a recorded step's `ops` would list `external` while its trace makes none), so that half needs a format key first.
4. `UndoWriterScanTests`: `Models/CourseRenamer.swift` removed (no writing call left); `CourseConfiguration.swift`'s reason no longer names Rename Course among `write(to:)`'s callers.

## Self-check

1. One invariant; files: `CourseRenamer.swift`, the new test class, `UndoWriterScanTests`, documentation 09, these notes and the must-fail file. `WorkspaceModel.swift` unchanged (same signature).
2. Tests-first commit d26278e1d compiled and was seen red (lines above).
3. Own classes only; no gate, no whole suite, no UI class. Head NOT all green: test 6 red by finding 1.
4. Must-fail rows written, every `find` unique; none run by me.
5. House style grep empty for my lines; MARK sections present (`PlannedSchedules` sits under the enum's Functions).
6. Switch off, nothing offered, no link code, nothing a teacher sees changes.
7. No contract row added; nothing to hold yet.
8. Set aside filled.
