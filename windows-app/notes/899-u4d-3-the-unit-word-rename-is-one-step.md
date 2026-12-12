# #899 U4d-3: the-unit-word-rename-is-one-step (Mac)

Branch `issue/899-u4d-3-the-unit-word-rename-is-one-step`, built on row 2's head `origin/issue/899-u4d-2-add-section-is-one-step` (9c6e5231d). `origin/dev` is already inside it (0 commits of `dev` missing at hand-back), so no merge commit was needed.

Commits: a5a466f0e tests first; aaaaf9f16 the piece; then these notes and the must-fail file.

## For PROGRESS

Mac, switch off, nothing a teacher sees. The unit-word rename lands as ONE step (`renameUnitWord`, made by the sheet, holds course, no section): each class page a file `move` to its new name and its new text named at the new name after the move; each page whose links change a change planned from the bytes read; `unit_word` an `editJSON`; whole or absent. The door now puts a file's own move that carries an edit before the files, as it did for a folder's. Contract: `undo-action-steps.json` (+`renameUnitWord`), `undo-traces.json` (regenerated: `action-241` to `action-246` added, `actionNote` gains one sentence; no other trace changed).

## For documentation 12

What Windows must build (its unit-word rename):
- Keep the plan (which pages, which new names, the page-in-the-way refusal, the link map, `WikiLinkRewriter`) as it is. Then write nothing until ONE step is made: action `renameUnitWord`, madeBy `sheet`, holds `course`, section none.
- Read first, plan after: every class page that moves (one that cannot be read refuses the rename with `problemPageUnreadable`), then every other Markdown page of the course that links at an old name (one that cannot be read is left out, as the folder rename's relink leaves one out).
- Each class page: a file `move` from its old name to its new name, then, when its text changes (the title set by `settingTitle`, and any link inside it to a renamed page rewritten), its new text named at the NEW name, before = the bytes read at the old name. The move goes FIRST in the step's ops, before the files' ops (`opKinds.wholeOps`: "the same order serves a folder move and a file move alike"); a move that carries no edit keeps its old place after the files. A title-only change is recorded as `editLine` ops by the door's own rule.
- Each other linking page: a change planned from the bytes read. `unit_word`: `editJSON` of `course_config.json`.
- The new name is the name as given: an accented word ("Unité", either spelling) lands, undoes and redoes with exactly the bytes typed. Windows keeps names as given already (U4d-0's line).
- A capitalisation-only rename ("Unit" to "unit"): the move's `to`, and the edit there, are named with `to`'s own spelling, never the spelling the disk lists.
- The record `courses/.internal/renames/<CODE>.unit-word.json`: read what is there first; write it before the step (a failure is `problemRecordNotWritten`, nothing tried); refused step: put the earlier record back byte for byte (or remove it when there was none); step left part way or the process died: keep it; step made: remove it. `interruptedRenameTarget` unchanged.
- The `unitWordRenamed` line for a whole rename after the step, today's words ("renamed the word for a unit in ICS3U from Unit to Module (3 class pages renamed, 5 links updated, backup …)"). A refused step: no line; one left part way: the sheet's "started renaming … and stopped after 0 class pages … — <the door's sentence>".
- Now unreachable from the sheet (kept where they are): `UnitWordRenameWording.halfDone`, `settingsNotWritten`, `doneLinksNotWritten` (the sentence's "N pages could not be written" tail), and the sheet's "but could not write it to this course's settings" trail line. A refused step shows the door's own sentence.
- Contract: `undo-action-steps.json` gains `renameUnitWord` (ops `move`, `editLine`, `writeFile`, `editJSON`: the class page `courses/ICS3U/section1/All Classes/Unit 1, Day 1.md` to `…/Module 1, Day 1.md`, its title as `editLine` at the new name, `courses/ICS3U/Concepts/Loops.md` as `writeFile`, `unit_word`); `undo-traces.json` gains `action-241` to `action-246`.
- Held on Windows, `NamedGapLedger.cs`, the existing `Reason899U4d` (its text widened by one clause for the unit-word rename):
  - `Owed(UndoActionStepsOnWindows, 899, V200, Reason899U4d, "copyAPage", "addSection", "renameUnitWord")`: `UndoActionStepsOnWindowsTests.TheWindowsActionLeavesTheRecordedStep` has no Windows action for `renameUnitWord`.
  - NEW row `Owed(UndoActionTraces, 899, V200, Reason899U4d, "action-241", "action-242", "action-243", "action-244", "action-245", "action-246")`: Windows' replay (`UndoActionTraceContractTests.WhatThisReplayDoesNotMake`) stops by name at any recorded `moves`, so these traces fail there as the rollover's do. Positional, re-checked after each `make_undo_traces.py`.
- The trace generator change Windows' replay will need when it makes `moves`: a recorded file whose path is a non-apart move's `to` is laid only at the move's `from`, and that move's op goes first (`make_undo_traces.py` → `files_step`, `carries_a_change`, `carried_by_a_file_move`; the Mac replay in `UndoActionStepsTests.replayActionTraces` does the same).

## What changed

- `UnitWordRenamer.swift`: `carryOut(_:in:backupURL:)` (main actor, async) makes the step: `planPages` off the main actor through `StepHandedOver`, `planRecordOnDisk` on the main actor, the record claim, `SpecialFolderRenamer.make`, `finishRecord`, the trail line (`renamedLine`). New `planPages(_:facts:into:)`, test seam `afterThePlanIsRead`, `UnitWordRenameRecordClaim`, `UnitWordPlannedPages`, `UnitWordLinkPage`. `plan` names each new place by `UndoPlacePath.url(forPath: join(parent, newTitle + ".md"))`. `record` is gone. `rename` reads, backs up, then `carryOut`.
- `UnitWordRenameSheet.swift`: step 1 reads every page and keeps only the plan; step 3 is the one `carryOut` call; step 4 (`record`) and its failure line gone; the success trail line moved into the renamer. Words on screen unchanged.
- `JournaledStep.swift` (the door, one rule): `placeOnDiskNow` finds a file planned at a file move's `to` at the move's `from`; new `moveCarriesAChange(_:in:)`; `makeAsOps` puts carrying file moves before the files; `makeWithoutARecord` the same (the file staged at its turn); `namedPath` names a file move's `to` by its own last part; `recordableMoves` names a `.move`'s `to` through `namedPath`. No recorded step of any other action changed (the recording is byte-equal for all 40 earlier steps).
- `CourseConfiguration.swift`: unchanged; `recordOnDisk` has no caller left (not removed; for the director).
- Tests: new `UndoUnitWordRenameStepTests` (9) and `UndoActionStepsUnitWordRename.swift`; `UndoActionStepsTests` (41 steps, `renameUnitWord` by `sheet`; the recorder reads a moved page's before at the move's `from`; the replay orders a carrying file move first and lays its page only at `from`); `UnitWordRenamerTests` (the `record` calls gone; three tests that drove the old two-phase code rewritten for the door: something at a new name, a folder that cannot be written, a link page that cannot be written each refuse the whole rename); `UndoWriterScanTests` (below).
- `UndoWriterScanTests`: `"Models/UnitWordRenamer.swift"` from `(6, "waitsFor: U4")` to `(4, "waitsFor: U7 (the rename record … `UnitWordRenameRecordClaim`, U4d-3 …)")`; `"Models/CourseConfiguration.swift"`'s clause "U4b2 (`recordOnDisk`: the unit-word rename; …)" dropped and "Rename folder since U4b and the unit-word rename since U4d-3 (`planRecordOnDisk`); `recordOnDisk` has no caller since U4d-3" added (count 2 unchanged).
- `scripts/make_undo_traces.py` (`files_step`, `action_fixture`, three helpers, the `actionNote` sentence) and `scripts/test_make_undo_traces.py` (two tests know where a carried page's before is).
- Documentation 09: "U4d-3: the-unit-word-rename-is-one-step".

## Runs

- Tests first, a5a466f0e (`.dd/run-red.log`): `UndoUnitWordRenameStepTests` 9 tests, 37 failures in 8: test 1 (line 315, "0 is not equal to 1 - steps on the list"), test 2 (382 "a rename planned from a page changed since went ahead", 385 "a page was moved", 388 "a refused rename left its record"), 2b (408, 411, 412, 413 likewise), test 4 (453 "the step was not made through the door", 455 "the record outlived a whole rename"), 4b (470 "the kill did not stop the rename", 475), test 5 (493 "Undo came to nothingToUndo", 500 "Redo came to nothingToRedo"), test 6 (517, no line), test 7 (547: the names landed `55 6e 69 74 65 cc 81` decomposed whatever was typed; 549 "Undo came to nothingToUndo"). Green at that commit: test 3 (page in the way), which pins what already held.
- After the red run, test 2 was fitted to the door (not the code): the other program first changed only the body, which the step's `editLine` title ops merge (the change is kept and carried by the move, nothing lost); it now also changes the title line, which the step's own change meets, and the step is refused. Same finding as U4d-2's test 4.
- First head run (`.dd/run-write.log`, with the recording written): one real fault found and fixed, `UnitWordRenamerTests.testAChangeOfCapitalisationAloneIsCarriedOut` ("The file “Macintosh HD” couldn’t be saved."): the move's `to` was named by `realpath`'s spelling on a case-insensitive volume; fixed in `namedPath`/`recordableMoves`.
- `UndoActionStepsTests.testEveryActionTraceReplaysAsTheContractSays` was red ("action-241 call 1: the step came to refused(notReadable)") until the Mac replay ordered the carrying move first (`.dd/run-steps.log`, 19 of 19).
- Head (`.dd/run-green.log`): `UndoUnitWordRenameStepTests`, `UnitWordRenamerTests`, `FolderRenameRefusesCopyAndUnitWordTests`, `UndoActionStepsTests`, `UndoWriterScanTests`, `BackupTests`, `SheetTitleScanTests`, `UndoOpKindsTests`, `UndoRenameFolderStepTests`: 169 of 169 passed, 9 classes, 0 failures.
- `python3 scripts/make_undo_traces.py` (246 action traces), then `python3 scripts/test_make_undo_traces.py`: OK (38 tests).
- Classes that read changed files as source text: `BackupTests` (UnitWordRenamer.swift and the sheet), `SheetTitleScanTests` and `FolderRenameRefusesCopyAndUnitWordTests` (the sheet), `UndoWriterScanTests`, `UndoActionStepsTests` (the trace generator); plus `UndoOpKindsTests` and `UndoRenameFolderStepTests` for the door change.

## Must-fail lines

`windows-app/notes/899-u4d-3-mustfail.json`, 5 rows, every `find` checked unique by script at the head; none run by me.
1. A class page moved by `moveItem` before the step instead of planned → `testTheRenameIsOneStep` (no `move` op).
2. `unit_word` written by `recordOnDisk` outside the step (the member planned into a throwaway step). The brief said "after the step"; written after, it writes the same value the step already wrote and nothing turns red, so the row writes it BEFORE the step, where a refused step leaves it changed → `testAClassPageChangedAfterThePlanChangesNothing` ("the settings changed").
3. A linking page planned with `write(_:to:)` instead of `plannedFrom:` → `testALinkingPageChangedAfterThePlanChangesNothing`.
4. The record cleared before `make()` → `testTheRecordIsThereWhileTheStepIsMadeAndGoneAfter`.
5. (The door change) a carrying file move left after the files → `testTheRenameIsOneStep`.

## Set aside

- A course with many hundreds of class pages: every page's new text is held in memory until the step is made. Reached by a very large course; memory rises for the length of the rename.
- Obsidian has a class page open during the rename: Obsidian keeps showing the old name until it notices, as today.
- Another program changes a class page on a line the rename does not touch, between the plan and the step: the change is kept and carried to the new name (the door merges `editLine`), not refused. Reached by saving the page in Obsidian during the rename; nothing is lost.
- Renaming FROM an accented word: the old names come from `FileManager`'s walk, which may spell them decomposed; the move finds the file either way on APFS, but Undo puts it back under that spelling. Reached by renaming "Unité" to something else; the page's name could change normalisation after an Undo.
- A page whose bytes start with a byte-order mark: the old code read it through `String(contentsOf:)`; the step decodes the bytes read, so a mark is kept as it was. Reached only by a page saved with a BOM; no visible change expected.
- The record's put-back failing after a refused step: silent, as `clearRenameRecord` always was (the folder rename notes it on the trail). Reached only when `.internal` cannot be written; `interruptedRenameTarget` clears a stale record later.

## Parked

None.

## For U7

- With Undo live, `UnitWordRenameRecordClaim` and the record go (the folder rename's record goes the same way).

## For the director

- contracts/ touched: `undo-action-steps.json`, `undo-traces.json`: both gates, window E.
- The door gained one rule for this row (`JournaledStep.swift`, five places): a file's own move that carries an edit goes before the files; `namedPath` names a file move's `to`. It is the contract's existing order (`opKinds.wholeOps`), not a new rule, and no earlier recording or trace changed; but it is a door change inside a row piece, so the review should read it.
- Words now unreachable from the sheet, left in place: `UnitWordRenameWording.halfDone`, `settingsNotWritten`, `doneLinksNotWritten` (and the `pagesNotWritten` tail of `doneSentence`; `UnitWordRenameOutcome.pagesNotWritten` is always 0 now), and the sheet's trail line "… but could not write it to this course's settings — …". A refused step shows the door's own sentence (no new sentence).
- A step the door leaves part way says "started renaming … and stopped after 0 class pages … — <the door's sentence>" on the trail: today's words, but "0" is not known to be true then (the door may have swapped some files before it stopped and could not put them back).
- A settings file that cannot be read as JSON when the step is planned now refuses with the settings' own error text (`CourseConfigurationError`), nothing changed; before, the pages moved first and `settingsNotWritten` followed.
- `CourseConfiguration.recordOnDisk` has no caller left; not removed here (outside the brief's files).
- Must-fail row 2 is re-aimed (above), and row 5 is extra (the door change).

## Self-check

1. One invariant; files changed: `UnitWordRenamer.swift`, `UnitWordRenameSheet.swift`, `JournaledStep.swift` (the carrying file move, which the invariant needs), the new test class and recording, `UndoActionStepsTests`, `UnitWordRenamerTests`, `UndoWriterScanTests`, the two contracts, the trace generator and its test, `NamedGapLedger.cs`, documentation 09, these notes and the must-fail file.
2. Tests-first commit a5a466f0e compiles and was seen red (lines above).
3. Own classes only (plus the classes that read the changed files as source text and the two door classes), once green at the head (`.dd/run-green.log`); no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: added Swift lines have no `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0`; MARK sections in the new types and test class.
6. Switch off, nothing offered; no interim state; no link code; nothing a teacher sees changed (the sheet's words and flow unchanged).
7. `renameUnitWord` is in the Mac's recording and replay; held on Windows by exact name under `Reason899U4d` (the step and its six traces).
8. "Set aside" filled.
9. `grep -n "moveItem\|\.write(to:\|recordOnDisk(" UnitWordRenamer.swift`: only the record's own file (`recordRenameStarting`'s `data.write(to: marker…)`, the claim's put-back `earlierRecord.write(to: marker…)`; `clearRenameRecord`'s `removeItem` likewise).
10. Shape copied from `SpecialFolderRenamer`: `rename`'s plan-then-step-then-claim order, `apply`'s "move first, then each page at its place after the move", `make(_:)` (used directly) with `StepHandedOver`, `RenameRecordClaim`'s four exits (`renameIsStarting`, `stepWasNotMade`, `nothingWasChanged`, `renameIsWhole`), and `CourseSettingsView.renameFolder`'s `planRecordOnDisk` then `finishRecord`.
