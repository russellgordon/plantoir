# Win-17 (#899, Windows copy of U4d-3): the unit-word rename is one Undo step

Branch `issue/899-wu4d-3-the-unit-word-rename-is-one-step`, a STACK on Win-16's head `67e91b9b0` (`origin/issue/899-wu4d-2-add-section-is-one-step`), as the director's prompt named. No other branch merged in (the brief's "merge `origin/dev`" is the director's, after Win-16 merges). Writer's start 17:25, hard stop 18:55.

## Old path, kept or dropped

Today's `UnitWordRenamer.Rename` on Windows (the sheet calls it off the UI thread, after `Plan`), in order:

1. `ReadEveryPage`: every class page that moves read as text; one that cannot be read refuses with `problemPageUnreadable` (0 pages, nothing changed). KEPT, read as bytes (the step's before).
2. The plan's problems (a page in the way) refuse with the first problem. KEPT.
3. `CourseArchiver.BackUpCourse(…, BeforeAnAction)`; a refused copy throws the store's problem, nothing changed, no zip. KEPT, before anything is planned into a step.
4. `RecordRenameStarting`: the record `courses/.internal/renames/<CODE>.unit-word.json` written (folder made); a failure is `problemRecordNotWritten`, nothing tried. KEPT, written before the step; now the earlier record's bytes are read first so a refused step puts them back byte for byte (removed when there was none); kept after a step left part way; removed after a step made.
5. Each class page: title set (`PageFrontmatter.SetTitle`), written in place when it changed, then `File.Move` to the new name (a case-only rename moved onto itself). Now ONE `move` op per page, first in the step's ops, and its new text named at the NEW name (before = the bytes read at the old name). The page's own links are rewritten in the same text (today's walk ran after the moves and rewrote them in place); counted as today.
6. A page failing to move stopped the rename with `halfDone` (pages moved so far). DROPPED by the invariant: whole or absent; a refused step shows the door's own sentence (`halfDone` now unreachable, left where it is).
7. Relink walk over every Markdown page of the course: unreadable skipped; a page whose text changes written, its links counted; a page that cannot be written skipped and counted `pagesNotWritten`. KEPT as a change planned from the bytes read (`WriteBytes(…, plannedFrom:)`); unreadable still left out. A page that cannot be written now refuses the whole step (`pagesNotWritten` always 0; `doneLinksNotWritten` unreachable, left where it is).
8. `Record`: `unit_word` written alone by `RecordOnDisk` (other unsaved settings stay unsaved); a failure was `settingsNotWritten` with the stopped trail line. Now `PlanRecordOnDisk` into the same step (`editJSON` `unit_word`, the same one-key rule), `FinishRecord` after the step (`settingsNotWritten` unreachable, left where it is).
9. `ClearRenameRecord` after the settings. KEPT (step made: removed).
10. Trail `word for a unit renamed`, `TrailLine` (counts, backup name) after a whole rename. KEPT, after the step only. A rename that changed the course and stopped: `StoppedTrailLine` (part way) with the backup name. KEPT for a step left part way, in today's Windows words ("… stopped part way: 0 of N class pages had moved — <the door's sentence>"; U4d-Q's ruled "may have stopped part way" line is its own piece, parked below); a refused step writes no line, as a refusal before anything was touched never did.
11. The outcome (`PagesRenamed`, `LinksRewritten`, `PagesNotWritten`, sections, backup) for the sheet's `Done` sentence. KEPT; the sheet is unchanged.

Dropped: only what the invariant drops (items 6, 7's skip, 8's separate failure).

## What changed

- `Plantoir.Core/Undo/UndoActionStep.cs` (the door's step, one rule, the mac's U4d-3 door change): `MoveAFile(from, to)` plans a file's own `move` op `{from, to, sha}`, the sha of the bytes read at plan time (a link, or a file that cannot be read now, refuses `cannotTellNow`); a page planned at its `to` is read at its `from` (`PlaceOnDiskNow`) and named at the new name as given (a capitalisation-only rename keeps the new spelling); a move that carries a change goes before the files' ops, one that carries none after them (`opKinds.wholeOps`); the plain (unrecorded) path moves the file by the swap's own rename and stages the page at its turn. No other action plans a file move, so no other step's ops change.
- `Plantoir.Core/Models/UnitWordRenamer.cs`: `Rename(plan, course, coursesDirectory)` calls the internal `Rename(…, undo, door)`: read bytes, back up, record (earlier bytes read first), `PlanPages` (each class page `MoveAFile` then its new text at the new name planned from the bytes read; each other linking page planned from the bytes read now), `PlanRecordOnDisk` (`unit_word`), the seam `AfterThePlanIsRead`, ONE `renameUnitWord` step; refused: record put back, the door's sentence as `UnitWordRenameProblem`; part way: record kept, today's stopped trail line; made: `FinishRecord`, record removed, trail line. `CarryOut` and `Record` are gone (no caller but the contract test); `ReadEveryPage` stays public, now unused. The sheet (`CourseSettingsView.xaml.cs`) is unchanged.
- Tests: new `UndoUnitWordRenameStepTests` (9); `UndoActionStepsOnWindowsTests`: `renameUnitWord` converted (`LayTheUnitWordCourse`: each moved page at its move's `from`, every other recorded file's before; the action is the sheet's Rename, Unit to Module); `UndoActionTraceContractTests`: the replay makes a converted `renameUnitWord` step's `moves` (laid only at `from`, a recorded file at a move's `to` carried, never laid there), every other `moves` still stopped by name; `UnitWordRenameContractTests`: the end-to-end case carries out the whole rename on a course on disk and writes the record itself for its interrupted half (no `CarryOut` left); `UndoWriterScanTests`: `UnitWordRenamer.cs` from `(6, W8)` to `(4, waitsFor: U7 …)` (the record's own writes); `NamedGapLedger.cs`: `"renameUnitWord"` out of the `UndoActionStepsOnWindows` row and `action-241` to `action-246` out of the `UndoActionTraces` row.
- No byte of what Windows writes in any other action changes.

## Runs

All in VM B, never the PC, never the suite; each run's `commit` line checked against the head synced. Filter `vm-tools/guest/899-wu4d-3-classes.ps1` (own classes, every class that exercises the unit-word rename: `UnitWordRenameContractTests`, `ARefusedCopyTests`, `AddClassContractTests`, `BackupOccasionTests`, `SmallBackupSentenceTests`, `CourseSettingsHeldFileTests`; plus `UndoCaseOnlyMoveTests`, `UndoCarryingMoveTests`, `UndoActionStepsOnWindowsTests`, `UndoActionTraceContractTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests` and every source-scan class). `vm-tools/guest/899-wu4d-3-detail.ps1` prints each failing assertion's message.

- Tests first `5764f36fd` (its parent `6cd803778` did not compile: the class lacked `using Plantoir.Core.Scripting`), `UndoUnitWordRenameStepTests` alone: 9 of 9 failed for the reasons meant (no step on the list; the old rename went ahead past the seam and the changed pages; nothing to undo).
- First head run `7df0da434`: 1703 of 1714; faults found and fixed in three commits: the settings planner was handed the values it compares against, changed in place, so `unit_word` was never planned (`9b35f3711`, `7a8bf1910`: a changed copy); the step's method `MoveFile(` read as the native call to the writer scan (renamed `MoveAFile`); the scan's reason must name a W piece (W8); the recorded-step and trace checks read every `move` as a folder's (`61b7bd44c`: a file's own move, by its `sha`, compared with the recorded `moves`). `ToolchainReadinessTests.ACopyStillWaitingItsTurn…` failed once there and passed on the next two runs (unrelated: no file of this piece is near it).
- Failing classes again at `61b7bd44c`: 403 of 403.
- Head `61b7bd44c` (these notes change no code): 1714 of 1714 passed, the replay of `renameUnitWord` and its traces `action-241` to `action-246` among them.

## Must-fail rows

`vm-tools/guest/899-wu4d-3-mustfail.json`, 4 rows, each `old` found exactly once at the head; not run by me. (1) a file's own move after the files' ops; (2) the new title named at the old name; (3) the earlier record not put back after a refusal; (4) the trail line before the step. A fifth (a linking page planned without the bytes it was read from) was not written: the test's seam is after the plan, where the step's own read at plan time already refuses, so the row would not bite.

## Set aside

- A course with very many class pages: every page's new text held in memory until the step is made. Reached by a very large course.
- Another program changes a class page between the plan and the step on a line the rename does not touch: the door merges editLine ops, so the change is carried to the new name, not refused (the mac's note says the same). Reached by saving the page in Obsidian during the rename.
- A linking page that is read-only: today it was skipped and counted "not written"; now the whole rename is refused with the door's sentence. Reached by a page marked read-only.
- The record's put-back failing after a refused step: silent, as `ClearRenameRecord` always was. Reached only when `.internal` cannot be written.
- `UndoStepCouldNotFinishException` (the step landed, the list could not finish): the rename puts the earlier record back and the sheet shows "the change could not be finished" in its problem slot. Reached only when the list cannot be written after the swap.

## Parked

- (Done in the review's fix round, below: the part-way line is now U4d-Q's ruled words.)
- Director's rider (Win-16 review LOW, Add Section's part-way or not-finished step not reaching the sheet): NOT done here (budget). This piece's own sheet has no such gap: `CourseSettingsView` catches every exception and shows its message in the problem slot.

## Self-check

1. One invariant; files: `UnitWordRenamer.cs`, `UndoActionStep.cs` (the file move the invariant needs), the new test class, `UndoActionStepsOnWindowsTests.cs`, `UndoActionTraceContractTests.cs`, `UnitWordRenameContractTests.cs`, `UndoWriterScanTests.cs`, `NamedGapLedger.cs`, these notes; `vm-tools/guest` class, detail and must-fail files.
2. Tests first `5764f36fd` compiles and was seen red in VM B.
3. Own classes, the classes that exercise the rename, and every source-scan class, in VM B; never the suite or the PC.
4. Must-fail rows written, each `old` unique; none run by me.
5. `grep -nE "File\.(Write|Move|Delete)|Directory\.(Create|Move)" UnitWordRenamer.cs`: only the record's own file (`RecordRenameStarting`, `ClearRenameRecord`, `PutTheRecordBack`); no page written or moved directly.
6. Switch off, nothing offered, no word changes (`halfDone`, `settingsNotWritten`, `doneLinksNotWritten` unreachable, left where they are); no interim state; no timed waits. No byte Windows writes for any other action changes; the bytes of this one are the door's (the Mac's recorded step and traces replay).

## Review fix round (2026-12-13 pm, review `vm-tools/briefs/2026-12-13-pm-review-win-17.md`)

Fix writer's start 18:09, hard stop 19:19. Same branch, stacked as before; VM A only.

- MEDIUM: `UnitWordRenamer.Rename` rethrows `UndoStepStoppedByATestException` before its general catch, so a test's stop (a process that died there, maybe after the swap) keeps the record, as the mac's `stepWasNotMade` does for `.stoppedByATest` and as `SpecialFolderRenamer` does. Tests: `ARunKilledAtTheNewFileMoveKeepsTheRecordAndRecoveryLeavesItWholeOrAbsent` (the mac's 4b at the new file move: killed at `beforeSwap` index 1, the first page's move already in, as a gone process; the record kept; `Recover()` leaves pages, links and word whole or absent, no staged file in the class or Concepts folder, the record still there) and `AStepLeftPartWayKeepsTheRecordAndSaysItMayHaveStoppedPartWay` (the linking page changed at its swap and every put-back failing: the record kept, one trail line after the step).
- LOW 1 (U4d-Q on Windows): `StoppedTrailLine(courseCode, oldWord, newWord, backupName, sentence)` is the mac's `stoppedLine`, letter for letter: "started renaming the word for a unit in <code> from <old> to <new> and may have stopped part way (backup <name>) — <the door's sentence>", after the trail's place (`ICS3U · `). No count of class pages; its unused "did not rename" form is gone (a refusal writes no line since Win-17). Tests: `TheStoppedLineSaysItMayHaveStoppedPartWay` (the mac's test, same strings) and the part-way test above, which finds the line under the event name read from `shared-rules.json` → `activityTrail.mustRecord`. No ledger row held this line (the clause is only in `Reason899U4d`'s text), so no row comes off. Note: that contract entry's `why` still says a stopped rename records "how many pages had moved"; it is authored text, the mac's too, and is left for the mac's side (not a word a teacher sees).
- LOW 2: `UndoStepCouldNotFinishException` after a multi-file step is unreachable here (only a one-file settings step reaches it, `UndoActionStep.cs` 72 to 80); the rename's catch-all puts the earlier record back, as the mac's `default: nothingWasChanged()`. No change.
- LOW 3: the merge of `origin/dev` is the director's, at the merge window. Not done here.
- LOW 4: `UndoActionTraceContractTests` now compares each file's own move (an op with a `sha`) with the recorded `moves`, by from, to and the hash of the content carried, in the recorded order (`LastBeginsFileMoves`); `standsApart` moves are left out as the lay does.

Must-fail rows 5 to 8 added to `vm-tools/guest/899-wu4d-3-mustfail.json` (8 rows; each `old` found once at the fix head; not run by me).

Fix round runs, VM A only, each run's `commit` line checked:
- Tests first `006000918`, `UndoUnitWordRenameStepTests` alone: 9 passed, the 3 new failed for the reasons meant (the killed run's record removed; the old "stopped part way: 0 of …" line; the formatter's old words).
- `466b0de64` (the part-way test reads the line by its words; the trail writes no event name, so the event is pinned through `ActivityTrail.KeyFor` against the contract), the whole class filter `899-wu4d-3-classes.ps1 All` (now also `TrailLinesContractTests`, `ActivityTrailWiringTests`): 1729 of 1731. `SmallBackupSentenceTests.TheTrailKeepsTheRealName` lost its marker (the line moved), fixed at `61990810b`; `LauncherRulesContractTests` timed out at 5 minutes, unrelated (no launcher touched), and passed 17 of 17 on the re-run at `61990810b`. `SmallBackupSentenceTests` 4 of 4 at `61990810b`.
