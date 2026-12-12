# #899 U4d-6x: a course folder's move is read as a course folder (Mac)

Base: row 6's pushed head `origin/issue/899-u4d-6-rename-course-is-one-step` (8cb5edc86). `origin/dev` (1a9a99139) was already in it, and had not moved at hand-back (09:33), so there is no merge commit.

## For PROGRESS

A folder `move` whose `from` AND `to` are both a course's own folder (`courses/<name>`) is now listed at both places by the course-folder rule, so Undo Rename Course is no longer refused because `BuildOutputLocation.moveBuild` re-pointed `.merged_output` (or a later preview wrote a links checklist) inside the renamed course. One function decides it, `UndoTreeListing.Rule.forMove(from:to:)` (beside `forPlace`), read by the plan, the pair's judgement (check, swap, recovery), Rename folder's own plan and `make_undo_traces.py`. Every other move lists every item, as before; `undo-traces.json` is unchanged.

## For documentation 12

What Windows must build (unbuilt; window F's PC run proves it):

- One function from a move op's two relative paths: `forMove(from, to)` = the course-folder rule when `forPlace(from)` and `forPlace(to)` are both the course-folder rule (exactly two `/` parts, the first `courses`, the second not empty); otherwise every item. Never decided from a URL or a disk read.
- Every reader of a folder move's listing uses it, on both sides: the plan's listing (`listingSha`), the pair's judgement of `atFrom` and `atTo` including the carried-edit override listing (`opKinds.wholeOps`), the check before a swap, the swap's re-check, recovery. A shadow step with no record must give its move op the same relative paths it planned with, or the swap reads it by another rule. Reads that ask only whether anything is at a place stay every item.
- The course-folder rule is the one U4c-5 and U4d-5b3 already built for tree ops (`.merged_output` at the top; `.publish_state/section<N>.links-checklist.json` and `.section<N>.links-checklist.json.<pid>.tmp` in the top `.publish_state`; that `.publish_state` listed only when something inside it is).
- Contract keys changed: `file-formats.json` -> `undoJournal.opKinds.move` (new sentence: the move's rule), `opKinds.wholeOps` (the carried-edit listing is read by the move's rule), `opKinds.createTree` (its parenthesis points at `opKinds.move` for a folder move); `shared-rules.json` -> `undo.checkCasesHow` (a move's `listing` and `atFrom`/`atTo` trees are listed by the move's rule) and five new `undo.checkCases`:
  - "move of a course's own folder (Rename Course): its built site at the top, made since, is not a change" (canUndo / alreadyRedone) — HELD
  - "move of a course's own folder (Rename Course): its built site and a links checklist at the top, made since, are not a change" (canUndo / alreadyRedone) — HELD
  - "move of a course's own folder (Rename Course), after an Undo: its built site back at the old name is not a change" (alreadyBack / canRedo) — HELD
  - "move of a folder inside a course: a built site inside it, made since, is a change" (changedSince both) — passes on Windows as it is
  - "move of a course's own folder to a place that is not one: a built site at its top, made since, is a change" (changedSince both) — passes on Windows as it is
- Ledger (corrected by the int6 fix, 2026-12-12: Windows reads the move, so `UndoCheckCases`, which holds only an unread op kind, did not fit): a new `Owed(UndoCheckCasesListedEveryItem, 899, V200, Reason899U4d, …)` row, each held case answered changedSince both ways, with comment "#899 U4d-6x" holds the three by exact name (checked by script, byte for byte: 3 of 3 are case names); `Reason899U4d` gains a U4d-6x clause after 5b3's. When Windows builds `forMove`, the three turn green and the row goes.

## Runs

- Tests-first commit 6267a9cc5 (the five cases and `UndoCourseFolderMoveListingTests`), built and run with `UndoRenameCourseStepTests` and `UndoJournalContractTests`: 33 tests, 17 failures. Red lines:
  - `UndoCourseFolderMoveListingTests.swift:164 testTheFiveNewCheckCasesAreTheMacsVerdict : XCTAssertEqual failed: ("["checkCases 'move of a course's own folder (Rename Course): its built sit…`
  - `:181 testARenamedCoursesMoveIsListedAsACourseFolder : XCTAssertEqual failed: ("Optional("dce270a6b4c0…`
  - `:193 testUndoAfterAPreviewedCoursesRenameIsUndoneAndRedone : XCTAssertEqual failed: ("refused(QuartzTeachers.UndoRefusal.changedSince(firstPath: "cour…`
  - `:211 testALinksChecklistWrittenAfterTheRenameDoesNotStopTheUndo : XCTAssertEqual failed: ("refused(QuartzTeachers.UndoRefusal.changedSince(firstPath: …`
  - `UndoJournalContractTests.swift:69 testCheckCases : XCTAssertEqual failed: ("["checkCases 'move of a course's own folder (Rename Course): its built site at the top, made since, is not a change'…`
  - Row 6's test 6: `UndoRenameCourseStepTests.swift:308 testUndoThenRedoPutsTheCourseAndItsSchedulesBackAndRedoesItByteForByte : XCTAssertEqual failed: ("refused(QuartzTeachers.UndoRefusal.changedSince(firstPath: "c…`
  - `testRenameFolderStillListsEveryItemOfAFolderInsideACourse` green at the base, as it must be (nothing changes for it).
- At the head, once: `UndoCourseFolderMoveListingTests`, `UndoRenameCourseStepTests` (all 7, test 6 included), `CourseRenamerTests`, `UndoOpKindsTests`, `UndoRenameFolderStepTests`, `UndoTakeInTreeTests`, `UndoJournalContractTests`, `UndoStoppedStepTests`, `UndoLinksChecklistListingTests`, `UndoWriterScanTests` and `UndoActionStepsTests` (the two classes a `git grep -l` of the changed Swift and script files names as source-text readers): 192 of 192 passed, `** TEST SUCCEEDED **`. `UndoActionStepsTests` rewrote nothing in `undo-action-steps.json`.
- `python3 scripts/test_make_undo_traces.py`: 38 tests OK. `python3 scripts/make_undo_traces.py`: wrote `undo-traces.json` (20 traces, 270 action traces, 524949 bytes) with NO change to the file (`git status` clean for it). With `move_listing_place` forced to every item, the script's test fails (7 failure lines), so the model's rule is what passes the three course-folder cases.

## Must-fail lines

`windows-app/notes/899-u4d-6x-mustfail.json`, 4 rows, every `find` exactly once at the head (checked by script): 1 the judgement reads every item (test 3; case a); 2 the plan reads every item (test 2); 3 one side a course folder is enough (case e); 4 any depth under `courses/` (case d; test 5). Not run by me.

Row 6's must-fail file `windows-app/notes/899-u4d-6-mustfail.json`: every one of its 4 `find` texts is still exactly once at this head (checked by script; this piece does not touch `CourseRenamer.swift`), so row 3 (judging test 6) is provable now.

## Set aside

- After Undo Rename Course the course's `.merged_output` link points at the new code's builds folder, which is not moved back: the next preview builds the site again from nothing (row 6's list).
- A teacher who puts a file of their own inside `.merged_output` at a course's top: it travels with the folder and is never judged (as for a tree op since U4c-5).
- A rename that changes only the case of a course code (`ics3u` to `ICS3U`): both sides are course folders, so the rule holds; whether Rename Course allows it at all is today's behaviour, unchanged (today it answers "same code" and plans nothing).
- A step with two folder moves where the second's `to` lies inside the first's `to`: the plan names the second's `to` with only the moves planned before it, `recordableFolderMoves` with all of them. No action plans such a pair, and neither path can be a course's own folder then, so both decide every item; reached only by a future action that nests moves.

## Parked

None.

## For the director

- No move today has only one side a course folder (the reference shelf's kept copy and Rename folder never touch `courses/<name>` itself), so nothing was parked under the brief's STOP.
- `JournaledStep.makeWithoutARecord` (shadow, no record) now gives its folder move op the relative paths it planned with (`pathsAFolderMoveCarries`) instead of absolute ones, so its swap reads by the planned rule; with absolute paths a shadow Rename Course would have read `.courseFolder` at plan and every item at the swap and refused itself. The swap there has no root, so nothing reads those paths as places.
- `JournaledStep.workingFolder(ofCourseAt:)` is new and `workingFolderURL` calls it, so Rename folder's plan (off the main actor, before any step) finds the same working folder the step will.

## Self-check

1. One invariant; files: `UndoOpKinds.swift`, `JournaledStep.swift`, `SpecialFolderRenamer.swift`, `make_undo_traces.py`, `test_make_undo_traces.py` (its `prepared` lists a move's `listing` by the move's rule), two contract files, the ledger, documentation 09, these notes, the must-fail JSON, the new test class.
2. Tests-first commit 6267a9cc5 compiles and was seen red (above).
3. Own classes and source-text readers only, once green; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: no `DispatchQueue`, `map`, `filter`, `reduce` or `$0` in my lines; MARK sections in the new class.
6. Switch off, nothing offered, no interim state, no link code (`.merged_output` left out by name), nothing a teacher sees.
7. Five new cases in the Mac's replay; the three Windows cannot pass held by exact name under `Reason899U4d` (script check 3 of 3).
8. Set aside filled.
9. One function decides a move's rule; `git grep -n "rule: .everyItem\|rule: .courseFolder"` names only presence reads (`UndoCheck` 1280, 1917, 1924, 2006; `UndoRecovery` 617), no move reader.
10. `make_undo_traces.py` left `undo-traces.json` unchanged.
11. All 7 `UndoRenameCourseStepTests` green (see Runs).
12. Row 6's must-fail `find` texts each exactly once at this head.
